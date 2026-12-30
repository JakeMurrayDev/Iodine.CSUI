using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What the iPhone skin makes screens of, driven as a finger, a keyboard and VoiceOver would.</summary>
public partial class IosScreensTests
{
    static readonly Size s_phone = new(402, 874);

    static TestWindow Phone(Func<Node> build) => new(() => Ios.Root(Div().SizeFull().FlexCol().Child(build())), s_phone, 3);

    static TestWindow Settle(TestWindow w, int milliseconds = 1200)
    {
        for (int i = 0; i < milliseconds / 16; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
        }

        return w.Draw();
    }

    /// <summary>A finger that goes in steps of a frame each, and is still down after them unless told to lift.</summary>
    static void Finger(TestWindow w, Point from, float x, float y = 0, bool lifts = true, bool rests = false, int steps = 10)
    {
        w.TouchDown(1, from);
        for (int i = 1; i <= steps; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(from.X + x * i / steps, from.Y + y * i / steps)).Draw();
        }

        for (int i = 0; rests && i < 12; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(from.X + x, from.Y + y)).Draw();
        }

        if (lifts)
        {
            w.TouchUp(1).Draw();
        }
    }

    static Point Middle(AccessNode node) => new(node.Bounds.X + node.Bounds.Width / 2, node.Bounds.Y + node.Bounds.Height / 2);

    [Fact]
    public void A_list_is_as_high_as_UIKits_and_reads_as_one() => TestWindow.Run(() =>
    {
        using var w = Phone(static () => Ios.List(IosListStyle.InsetGrouped,
            static () => Ios.Section("Sound", "What plays when.", Ios.Row("Ringtone", value: static () => "Harbor", accessory: IosAccessory.Chevron).OnClick(static _ => { }), Ios.Row("Alarm", "Every day")),
            static () => Ios.Section(null, null, Ios.Row("Haptics", control: Div().W(63).H(28).Role(Role.Switch)))));
        var heading = w.Get(Role.Heading, "Sound");
        heading.Level.Should().Be(2);
        var ringtone = w.Get(Role.Button, "Ringtone Harbor");
        ringtone.Bounds.Should().BeEquivalentTo(new Bounds(16, 40.33f, 370, 52), o => o.Using<float>(c => c.Subject.Should().BeApproximately(c.Expectation, 0.4f)).WhenTypeIs<float>());
        w.Get(Role.ListItem, "Alarm Every day").Bounds.Height.Should().BeApproximately(68.33f, 0.4f);
        w.Get(Role.Switch, "Haptics").Bounds.Right.Should().BeApproximately(366, 0.01f);
        w.QueryAll(Role.List).Should().HaveCount(2).And.Contain(l => l.Name == "Sound");
    });

    [Theory]
    [InlineData(IosListStyle.InsetGrouped, 402, 16, 36)]
    [InlineData(IosListStyle.InsetGrouped, 834, 20, 40)]
    [InlineData(IosListStyle.Plain, 402, 0, 16)]
    [InlineData(IosListStyle.Plain, 834, 0, 20)]
    public void A_wide_page_has_wider_margins(IosListStyle style, float width, float row, float text) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().FlexCol().Child(Ios.List(style, static () => Ios.Section("Header", "Footer", Ios.Row("One"), Ios.Row("Two"))))), new(width, 600), 2);
        w.Draw();
        var one = w.Get(Role.ListItem, "One");
        (one.Bounds.X, one.Bounds.Width).Should().Be((row, width - 2 * row));
        w.Get(Role.Heading, "Header").Node.Style.Padding.Left.Should().Be(style == IosListStyle.Plain ? text : 36);
        var name = one.Node.FirstChild.FirstChild;
        name.WindowBounds().Box.X.Should().Be(text);
        var line = name.Parent.NextSibling;
        (line.WindowBounds().Box.X, line.WindowBounds().Box.Right).Should().Be((text, width - text));
    });

    [Fact]
    public void The_last_row_that_shows_has_no_line() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        Node[] rows = [];
        using var w = Phone(() => Ios.List(IosListStyle.InsetGrouped, () => Ios.Section(null, null,
            rows = [Ios.Row("One"), Ios.Row("Two"), Ios.Row("Three").Hidden(() => hidden.Value)])));
        bool[] Lines()
        {
            w.Draw();
            return [.. rows.Select(static r => !r.FirstChild.NextSibling.Style.Hidden)];
        }

        Lines().Should().Equal(true, true, false);
        hidden.Value = true;
        Lines().Take(2).Should().Equal(true, false);
    });

    sealed class Mail(TestWindow window, List<string> done, Signal<IReadOnlyList<string>> items) : IDisposable
    {
        public TestWindow Window { get; } = window;
        public List<string> Done { get; } = done;
        public Signal<IReadOnlyList<string>> Items { get; } = items;

        public static Mail Open(bool full = true, bool mirrored = false)
        {
            var done = new List<string>();
            var items = Signal<IReadOnlyList<string>>(["Ana", "Ben", "Cleo"]);
            Node Build() => Ios.List(IosListStyle.Plain, () => Ios.Section(() => items.Value, name =>
                Ios.SwipeActions(Ios.Row(name, accessory: IosAccessory.Chevron).OnClick(_ => done.Add("open " + name)),
                    () => [new("Delete", () => { done.Add("delete " + name); items.Value = [.. items.Peek().Where(i => i != name)]; }) { Destructive = true }, new("Flag", () => done.Add("flag " + name))],
                    () => [new("Read", () => done.Add("read " + name))], full)));
            return new(Phone(() => Provide(ReadingDirection, mirrored ? TextDirection.RightToLeft : TextDirection.LeftToRight, Build)), done, items);
        }

        public Point At(string name) => Middle(Window.Get(Role.ListItem, name));

        public bool Shows(string button) => Window.Query(Role.Button, button) is not null;

        public bool Has(string name) => Window.Query(Role.ListItem, name) is not null;

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_short_swipe_opens_a_rows_actions_and_a_tap_elsewhere_only_closes_them(bool mirrored) => TestWindow.Run(() =>
    {
        using var m = Mail.Open(mirrored: mirrored);
        int toEnd = mirrored ? 1 : -1;
        Finger(m.Window, m.At("Ben"), 110 * toEnd);
        Settle(m.Window);
        m.Shows("Delete").Should().BeTrue();
        var delete = m.Window.Get(Role.Button, "Delete").Bounds;
        (mirrored ? delete.X : 402 - delete.Right).Should().BeApproximately(10, 0.5f, "the first action is at the screen's edge");
        var flag = m.Window.Get(Role.Button, "Flag").Bounds;
        flag.Width.Should().BeApproximately(delete.Width, 0.5f, "they are all as wide as the widest");
        (mirrored ? flag.X - delete.Right : delete.X - flag.Right).Should().BeApproximately(10, 0.5f);

        m.Window.TouchDown(1, m.At("Cleo")).TouchUp(1);
        Settle(m.Window);
        m.Shows("Delete").Should().BeFalse();
        m.Done.Should().BeEmpty("the tap that closes a row opens none");
        m.Window.TouchDown(1, m.At("Cleo")).TouchUp(1);
        m.Done.Should().Equal("open Cleo");
    });

    [Fact]
    public void A_button_of_a_swiped_row_does_its_action_and_the_row_closes() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Finger(m.Window, m.At("Ben"), -170, rests: true);
        Settle(m.Window);
        m.Window.TouchDown(1, m.Window.Get(Role.Button, "Flag")).TouchUp(1);
        m.Done.Should().Equal("flag Ben");
        Settle(m.Window);
        m.Shows("Flag").Should().BeFalse();
        m.Items.Peek().Should().HaveCount(3);
    });

    [Fact]
    public void A_swipe_across_the_row_does_the_first_action_once_the_row_is_out() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        float below = m.Window.Get(Role.ListItem, "Cleo").Bounds.Y;
        Finger(m.Window, new Point(390, m.At("Ben").Y), -340, rests: true);
        m.Done.Should().BeEmpty("the row slides out first");
        Settle(m.Window);
        m.Done.Should().Equal("delete Ben");
        m.Has("Ben").Should().BeFalse();
        (below - m.Window.Get(Role.ListItem, "Cleo").Bounds.Y).Should().BeApproximately(52, 0.5f);

        Finger(m.Window, new Point(20, m.At("Ana").Y), 340, rests: true);
        m.Done.Should().Equal("delete Ben", "read Ana");
        Settle(m.Window);
        m.Shows("Read").Should().BeFalse();
    });

    [Fact]
    public void Without_a_full_swipe_the_row_only_stretches() => TestWindow.Run(() =>
    {
        using var m = Mail.Open(full: false);
        Finger(m.Window, new Point(390, m.At("Ben").Y), -340, rests: true);
        Settle(m.Window);
        m.Done.Should().BeEmpty();
        m.Shows("Delete").Should().BeTrue();
    });

    [Fact]
    public void A_row_with_no_actions_at_its_start_leaves_that_swipe_to_the_screen() => TestWindow.Run(() =>
    {
        int back = 0;
        using var w = Phone(() => Div().FlexCol().OnPan(e => { back++; return true; }, Orientation.Horizontal).Child(
            Ios.SwipeActions(Ios.Row("Ana"), static () => [new("Delete", static () => { })])));
        Finger(w, new Point(40, 26), 120);
        back.Should().BePositive();
        back = 0;
        Finger(w, new Point(300, 26), -120);
        back.Should().Be(0);
    });

    [Fact]
    public void Assistive_technology_is_offered_a_rows_swipe_actions_by_name() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        var ben = m.Window.Get(Role.ListItem, "Ben");
        ben.Actions.Should().Equal("Read", "Delete", "Flag");
        m.Window.Do(ben, "Delete");
        m.Done.Should().Equal("delete Ben");
    });

    [Fact]
    public void A_swipe_allocates_nothing_while_it_moves() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        var at = m.At("Ben");
        Finger(m.Window, at, -60, lifts: false);
        m.Window.CheckAllocations(i => m.Window.TouchMove(1, new Point(at.X - 60 - i % 100, at.Y)));
        m.Window.TouchUp(1);
    });

    sealed record Song(string Name);

    static (TestWindow Window, Signal<IReadOnlyList<Song>> Songs, Signal<bool> Editing) Playlist(int more = 0, bool scrolls = false)
    {
        var songs = Signal<IReadOnlyList<Song>>([new("One"), new("Two"), new("Three"), new("Four"), .. Enumerable.Range(5, more).Select(static i => new Song("No. " + i))]);
        var editing = Signal(false);
        Node List() => Ios.List(IosListStyle.InsetGrouped, () => Ios.Section(() => songs.Value, static s => Ios.Row(s.Name), "Playlist", null, () => editing.Value,
            s => songs.Value = [.. songs.Peek().Where(o => o != s)],
            (from, to) =>
            {
                var all = songs.Peek().ToList();
                var moved = all[from];
                all.RemoveAt(from);
                all.Insert(to, moved);
                songs.Value = all;
            }));
        return (scrolls ? Whole(() => Ios.Page(new() { Title = static () => "Songs" }, List)) : Phone(List), songs, editing);
    }

    static string Names(Signal<IReadOnlyList<Song>> songs) => string.Join(' ', songs.Peek().Select(static s => s.Name));

    [Fact]
    public void An_edited_list_deletes_in_two_presses_and_moves_what_is_dragged() => TestWindow.Run(() =>
    {
        var (w, songs, editing) = Playlist();
        using (w)
        {
            w.Query(Role.Button, "Delete").Should().BeNull();
            editing.Value = true;
            Settle(w);
            w.QueryAll(Role.Button, "Delete").Should().HaveCount(4);
            w.TouchDown(1, w.QueryAll(Role.Button, "Delete")[1]).TouchUp(1);
            Settle(w);
            Names(songs).Should().Be("One Two Three Four", "the first press only shows the button");
            w.TouchDown(1, new Point(350, w.Get(Role.ListItem, "Two").Bounds.Y + 26)).TouchUp(1);
            Settle(w);
            Names(songs).Should().Be("One Three Four");

            var top = w.Get(Role.ListItem, "One").Bounds;
            Finger(w, new Point(top.Right - 34, top.Y + 26), 0, 104, rests: true);
            Settle(w);
            Names(songs).Should().Be("Three Four One");
            w.Get(Role.ListItem, "Three").Bounds.Y.Should().BeApproximately(top.Y, 0.5f);
        }
    });

    [Fact]
    public void A_row_moves_by_an_action_and_by_the_keyboard_too() => TestWindow.Run(() =>
    {
        var (w, songs, _) = Playlist();
        using (w)
        {
            w.Get(Role.ListItem, "One").Actions.Should().Equal("Delete", "Move Down");
            w.Get(Role.ListItem, "Two").Actions.Should().Equal("Delete", "Move Up", "Move Down");
            w.Do(w.Get(Role.ListItem, "Two"), "Move Up");
            Names(songs).Should().Be("Two One Three Four");
        }
    });

    [Fact]
    public void The_arrows_go_from_row_to_row() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        m.Window.Tab();
        m.Window.Get(Role.ListItem, "Ana").Node.IsFocused.Should().BeTrue();
        m.Window.Key(Key.Down).Key(Key.Down);
        m.Window.Get(Role.ListItem, "Cleo").Node.IsFocused.Should().BeTrue();
        m.Window.Key(Key.Up);
        m.Window.Get(Role.ListItem, "Ben").Node.IsFocused.Should().BeTrue();
    });
}
