using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A virtual list whose items change above what it shows: what is on screen stays where it is, in the rows that showed it,
/// whatever the rows' heights, and a scroll under way goes on.
/// </summary>
public class ListKeepsPlaceTests
{
    public static TheoryData<int> Seeds() => FuzzSeeds.Range(12);

    sealed class Board
    {
        public readonly Signal<IReadOnlyList<int>> Items;
        public readonly TestWindow Window;
        public readonly Dictionary<Node, VirtualRow<int>> Rows = new();
        public VirtualList<int> List = null!;

        public Board(IReadOnlyList<int> items, Func<int, float> size, Orientation orientation = Orientation.Vertical, bool rightToLeft = false, Func<VirtualRow<int>, Node>? inside = null)
        {
            bool along = orientation == Orientation.Horizontal;
            Items = Signal(items);
            Node Build() => Div().SizeFull().Child((List = VirtualList<int>(() => Items.Value, 30, row =>
            {
                var node = Div();
                node = along ? node.W(() => size(row.Item)) : node.H(() => size(row.Item));
                Rows[node] = row;
                return inside is null ? node : node.Child(inside(row));
            }, orientation: orientation)).W(300).H(300));
            Window = new TestWindow(() => rightToLeft ? Provide(ReadingDirection, TextDirection.RightToLeft, Build) : Build());
            Window.Draw();
        }

        /// <summary>Where each item with a row is in the window, along the list, from the edge the list starts at.</summary>
        public Dictionary<int, float> Places()
        {
            var tree = UiStore.Current.Tree;
            var view = List.Node.WindowBounds().Box;
            var places = new Dictionary<int, float>();
            foreach (var (node, row) in Rows)
            {
                if (!node.IsAlive || tree.Parent(node.Id) != List.Node.Id)
                {
                    continue;
                }

                var box = node.WindowBounds().Box;
                places.Add(row.ItemSignal.Peek(), List.Orientation == Orientation.Vertical ? box.Y - view.Y
                    : tree.IsRightToLeft(List.Node.Id) ? view.Right - box.Right : box.X - view.X);
            }

            return places;
        }

        public Node RowOf(int item) => Rows.Single(r => r.Key.IsAlive && r.Value.ItemSignal.Peek() == item && UiStore.Current.Tree.Parent(r.Key.Id) == List.Node.Id).Key;

        public float At => List.Orientation == Orientation.Vertical ? List.Node.ScrollOffset.Y : MathF.Abs(List.Node.ScrollOffset.X);

        public void ScrollTo(float at)
        {
            var view = List.Node;
            view.ScrollOffset = List.Orientation == Orientation.Vertical ? new Point(0, at) : new Point(UiStore.Current.Tree.IsRightToLeft(List.Node.Id) ? -at : at, 0);
            Window.Draw().Draw();
        }
    }

    static float Even(int item) => 30;

    static float Mixed(int item) => 18 + Math.Abs(item * 37 % 61);

    [Theory]
    [InlineData(false, Orientation.Vertical, false)]
    [InlineData(true, Orientation.Vertical, false)]
    [InlineData(true, Orientation.Horizontal, false)]
    [InlineData(true, Orientation.Horizontal, true)]
    public void Items_that_come_and_go_above_leave_what_shows_where_it_is(bool mixed, Orientation orientation, bool rightToLeft) => TestWindow.Run(() =>
    {
        var b = new Board([.. Enumerable.Range(0, 200)], mixed ? Mixed : Even, orientation, rightToLeft);
        using var w = b.Window;
        b.ScrollTo(1500);

        void Keeps(string how, params IReadOnlyList<int> items)
        {
            var before = b.Places();
            b.Items.Value = items;
            w.Draw();
            var after = b.Places();
            var shown = before.Where(p => p.Value > -10 && p.Value < 250 && items.Contains(p.Key)).ToList();
            shown.Should().NotBeEmpty();
            foreach (var (item, place) in shown)
            {
                after.Should().ContainKey(item, how);
                after[item].Should().BeApproximately(place, 0.01f, $"{how}, item {item} stays");
            }
        }

        var now = b.Items.Peek();
        Keeps("two arrived at the top", now = [-2, -1, .. now]);
        Keeps("the top ten went", now = [.. now.Skip(10)]);
        Keeps("one arrived at the top and the last went", now = [-9, .. now.Take(now.Count - 1)]);
        Keeps("more came at the end", now = [.. now, .. Enumerable.Range(300, 50)]);
        Keeps("some came at both ends", now = [.. Enumerable.Range(400, 7), .. now, .. Enumerable.Range(500, 3)]);
        Keeps("the one before what shows went", now = [.. now.Where(i => i != now[b.List.IndexAtOffset(b.At - 100)])]);
    });

    [Fact]
    public void A_list_at_its_start_shows_what_arrives_there() => TestWindow.Run(() =>
    {
        var b = new Board([.. Enumerable.Range(0, 200)], Even);
        using var w = b.Window;
        b.Items.Value = [-1, .. b.Items.Peek()];
        w.Draw();
        b.Places()[-1].Should().Be(0);
    });

    [Fact]
    public void A_list_sorted_another_way_or_given_other_items_stays_at_its_offset() => TestWindow.Run(() =>
    {
        var b = new Board([.. Enumerable.Range(0, 200)], Even);
        using var w = b.Window;
        b.ScrollTo(1500);
        b.Items.Value = [.. b.Items.Peek().Reverse()];
        w.Draw();
        b.List.Node.ScrollOffset.Y.Should().Be(1500);
        b.Items.Value = [.. Enumerable.Range(1000, 150)];
        w.Draw();
        b.List.Node.ScrollOffset.Y.Should().Be(1500);
        b.Items.Value = [1, 2, 3];
        w.Draw();
        b.List.Node.ScrollOffset.Y.Should().Be(0);
    });

    [Fact]
    public void Rows_go_on_showing_their_items_and_keep_their_focus() => TestWindow.Run(() =>
    {
        var drafts = RowState("", static (int i) => i);
        var fields = new Dictionary<VirtualRow<int>, Node>();
        var b = new Board([.. Enumerable.Range(0, 200)], Even, inside: row => fields[row] = TextField(drafts.For(row)));
        using var w = b.Window;
        b.ScrollTo(1500);
        var row = b.RowOf(53);
        var field = fields[b.Rows[row]];
        field.Focus();
        w.Type("ab");

        b.Items.Value = [-2, -1, .. b.Items.Peek()];
        w.Draw();
        w.Type("c");

        b.RowOf(53).Should().Be(row);
        b.Rows[row].Index.Should().Be(55);
        field.IsFocused.Should().BeTrue();
        drafts[53].Should().Be("abc");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_glide_goes_on_when_items_arrive_above(bool mixed) => TestWindow.Run(() =>
    {
        var b = new Board([.. Enumerable.Range(0, 200)], mixed ? Mixed : Even);
        using var w = b.Window;
        b.ScrollTo(1500);
        w.Window.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, -120), Precise: false));
        w.Advance(TimeSpan.FromMilliseconds(40));
        var before = b.Places();

        b.Items.Value = [.. Enumerable.Range(400, 40), .. b.Items.Peek()];
        w.Draw();
        var arrived = b.Places();
        foreach (var (item, place) in before.Where(p => p.Value is > -10 and < 250))
        {
            arrived[item].Should().BeApproximately(place, 0.01f);
        }

        int seen = before.First(p => p.Value is > 100 and < 200).Key;
        float last = before[seen];
        bool moved = false;
        for (int i = 0; i < 12; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
            if (!b.Places().TryGetValue(seen, out float at))
            {
                break;
            }

            at.Should().BeLessThanOrEqualTo(last + 0.01f, "the glide goes on the way it was going");
            (last - at).Should().BeLessThan(60, "it doesn't jump");
            moved |= at < last - 1;
            last = at;
        }

        moved.Should().BeTrue();
    });

    [Fact]
    public void Rows_of_other_heights_than_assumed_never_turn_a_glide_back() => TestWindow.Run(() =>
    {
        var b = new Board([.. Enumerable.Range(0, 400)], Mixed);
        using var w = b.Window;
        b.ScrollTo(6000);
        for (int notch = 0; notch < 12; notch++)
        {
            w.Window.Dispatch(new ScrollWheelEvent(new Point(100, 100), new Point(0, 120), Precise: false));
            var before = b.Places();
            for (int i = 0; i < 6; i++)
            {
                w.Advance(TimeSpan.FromMilliseconds(16));
                var after = b.Places();
                foreach (var (item, place) in before.Where(p => p.Value is > 0 and < 200 && after.ContainsKey(p.Key)))
                {
                    after[item].Should().BeGreaterThanOrEqualTo(place - 0.01f, $"notch {notch}, frame {i}: scrolling up moves item {item} down");
                }

                before = after;
            }
        }
    });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void What_shows_stays_through_random_edits_elsewhere(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var b = new Board([.. Enumerable.Range(0, 120)], rng.Next(2) == 0 ? Even : Mixed);
        using var w = b.Window;
        int next = 1000;
        for (int step = 0; step < FuzzSeeds.Steps(150); step++)
        {
            if (rng.Next(3) == 0)
            {
                b.ScrollTo(rng.Next(1, 3000));
            }

            var items = b.Items.Peek().ToList();
            var shown = b.Places().Where(p => p.Value > -80 && p.Value < 300).Select(p => p.Key).ToHashSet();
            int edits = rng.Next(1, 4);
            for (int e = 0; e < edits; e++)
            {
                int at = rng.Next(items.Count + 1), count = rng.Next(1, 12);
                if (rng.Next(2) == 0 || items.Count < 60)
                {
                    bool splits = at > 0 && at < items.Count && shown.Contains(items[at - 1]) && shown.Contains(items[at]);
                    if (!splits)
                    {
                        items.InsertRange(at, Enumerable.Range(next, count));
                        next += count;
                    }
                }
                else
                {
                    items = [.. items.Where((item, i) => i < at || i >= at + count || shown.Contains(item))];
                }
            }

            float offset = b.List.Node.ScrollOffset.Y;
            var before = b.Places();
            b.Items.Value = items;
            w.Draw();
            if (offset <= 0 || b.List.Node.ScrollOffset.Y <= 0 || AtEnd(b))
            {
                continue;
            }

            var after = b.Places();
            foreach (var (item, place) in before.Where(p => p.Value > -10 && p.Value < 290))
            {
                after.Should().ContainKey(item, $"seed {seed}, step {step}");
                after[item].Should().BeApproximately(place, 0.02f, $"seed {seed}, step {step}: item {item} stays");
            }
        }
    });

    static bool AtEnd(Board b)
    {
        var tree = UiStore.Current.Tree;
        int id = b.List.Node.Id;
        return b.List.Node.ScrollOffset.Y >= tree.ContentSize(id).Height - tree.Box(id).Height - 0.5f;
    }
}
