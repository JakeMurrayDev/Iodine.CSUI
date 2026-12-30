using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Rows dragged to another place while the list changes under the finger.</summary>
public partial class IosScreensTests
{
    static (TestWindow Window, Signal<IReadOnlyList<Song>> Songs, Signal<bool> Editing) Edited(int more = 0)
    {
        var list = Playlist(more);
        list.Editing.Value = true;
        Settle(list.Window);
        return list;
    }

    static Point Handle(TestWindow w, string name) => w.Get(Role.ListItem, name).Bounds is var b ? new(b.Right - 34, b.Y + 26) : default;

    static IEnumerable<Node> Within(Node node)
    {
        yield return node;
        foreach (var child in node.ChildNodes)
        {
            foreach (var inside in Within(child))
            {
                yield return inside;
            }
        }
    }

    /// <summary>How many texts of the window say this, seen or not: a row left behind says it twice.</summary>
    static int Says(TestWindow w, string text) => Within(w.Window.Root).Count(n => (n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0 && n.Text == text);

    [Theory]
    [InlineData(0, "Zero One Three Four Two")]
    [InlineData(1, "One Zero Three Four Two")]
    [InlineData(3, "One Three Zero Four Two")]
    [InlineData(4, "One Three Four Zero Two")]
    public void A_song_that_arrives_goes_around_the_one_that_is_dragged(int at, string then) => TestWindow.Run(() =>
    {
        var (w, songs, _) = Edited();
        using var _w = w;
        var two = Handle(w, "Two");
        Finger(w, two, 0, 150, lifts: false, rests: true);
        Says(w, "Two").Should().Be(2, "the finger has one");
        songs.Value = [.. songs.Peek().Take(at), new("Zero"), .. songs.Peek().Skip(at)];
        w.Draw().Advance(TimeSpan.FromMilliseconds(16)).Draw();
        var lifted = Within(w.Window.Root).Last(static n => (n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0 && n.Text == "Two").WindowBounds().Box;
        (lifted.Y + lifted.Height / 2).Should().BeApproximately(two.Y + 150, 1, "it stays under the finger");
        w.TouchUp(1);
        Settle(w);
        Names(songs).Should().Be(then);
        Says(w, "Two").Should().Be(1);
    });

    [Fact]
    public void A_song_taken_away_under_the_finger_leaves_nothing_behind() => TestWindow.Run(() =>
    {
        var (w, songs, _) = Edited();
        using var _w = w;
        var two = Handle(w, "Two");
        Finger(w, two, 0, 60, lifts: false, rests: true);
        songs.Value = [.. songs.Peek().Where(static s => s.Name != "Two")];
        w.Draw().Advance(TimeSpan.FromMilliseconds(16)).Draw();
        Says(w, "Two").Should().Be(0);
        w.TouchMove(1, two + new Point(0, 90)).Draw().TouchUp(1);
        Settle(w);
        Names(songs).Should().Be("One Three Four");
        w.Get(Role.ListItem, "Three").Bounds.Y.Should().BeApproximately(w.Get(Role.ListItem, "One").Bounds.Y + 52, 0.5f);
    });

    [Fact]
    public void Songs_taken_away_beside_the_one_that_is_dragged_leave_it_a_place() => TestWindow.Run(() =>
    {
        var (w, songs, _) = Edited();
        using var _w = w;
        Finger(w, Handle(w, "One"), 0, 160, lifts: false, rests: true);
        songs.Value = [songs.Peek()[0]];
        w.Draw().Advance(TimeSpan.FromMilliseconds(16)).Draw().TouchUp(1);
        Settle(w);
        Names(songs).Should().Be("One");
        Finger(w, Handle(w, "One"), 0, 160, rests: true);
        Names(songs).Should().Be("One");
    });

    [Fact]
    public void Editing_that_ends_under_the_finger_puts_the_row_back() => TestWindow.Run(() =>
    {
        var (w, songs, editing) = Edited();
        using var _w = w;
        Finger(w, Handle(w, "Two"), 0, 60, lifts: false, rests: true);
        editing.Value = false;
        w.Draw();
        Says(w, "Two").Should().Be(1);
        Settle(w);
        w.TouchUp(1);
        Settle(w);
        Names(songs).Should().Be("One Two Three Four");
    });

    [Fact]
    public void A_second_finger_takes_no_other_row() => TestWindow.Run(() =>
    {
        var (w, songs, _) = Edited(2);
        using var _w = w;
        var four = Handle(w, "Four");
        Finger(w, Handle(w, "One"), 0, 60, lifts: false, rests: true);
        w.TouchDown(2, four).TouchMove(2, four + new Point(0, 20)).TouchMove(2, four + new Point(0, 90)).Draw();
        Says(w, "Four").Should().Be(1);
        w.TouchUp(2).Draw().TouchUp(1);
        Settle(w);
        Names(songs).Should().Be("Two One Three Four No. 5 No. 6");
    });

    [Fact]
    public void A_row_dragged_over_others_allocates_nothing() => TestWindow.Run(() =>
    {
        var (w, _, _) = Edited(6);
        using var _w = w;
        var one = Handle(w, "One");
        Finger(w, one, 0, 60, lifts: false);
        w.CheckAllocations(i => w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, one + new Point(0, 20 + i * 13 % 300)).Draw());
        w.TouchUp(1);
    });
}
