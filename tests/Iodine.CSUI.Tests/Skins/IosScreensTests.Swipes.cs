using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Tests;

/// <summary>Rows swiped aside, shut again and deleted, while something else goes on: that each delete is done once, for its own row, and that no row is left half open.</summary>
public partial class IosScreensTests
{
    static void Tap(TestWindow w, Point at) => w.TouchDown(1, at).TouchUp(1).Draw();

    /// <summary>Swipes Ben aside far enough to show its buttons, and not to do the first.</summary>
    static void Open(Mail m, string name = "Ben")
    {
        Finger(m.Window, m.At(name), -110, rests: true);
        Settle(m.Window);
        m.Shows("Delete").Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_row_pushed_shut_is_shut_and_the_next_tap_is_the_apps(bool rests) => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Finger(m.Window, new Point(60, m.At("Ben").Y), 260, rests: rests);
        Settle(m.Window);
        m.Shows("Delete").Should().BeFalse();
        Tap(m.Window, m.At("Cleo"));
        m.Done.Should().Equal("open Cleo");
        Finger(m.Window, new Point(60, m.At("Ben").Y), 60, rests: true);
        Settle(m.Window);
        m.Shows("Read").Should().BeTrue("it opens the other way too");
    });

    [Fact]
    public void Only_a_row_that_stands_open_keeps_a_tap_from_the_others() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, m.At("Cleo"));
        m.Window.Advance(TimeSpan.FromMilliseconds(48)).Draw();
        m.Done.Should().BeEmpty("that one closed the row");
        Tap(m.Window, m.At("Cleo"));
        m.Done.Should().Equal("open Cleo");

        Finger(m.Window, m.At("Ben"), -110, rests: true);
        Finger(m.Window, new Point(60, m.At("Ben").Y), 260, lifts: false, rests: true);
        m.Window.TouchDown(2, m.At("Cleo")).TouchUp(2).Draw();
        m.Done.Should().Equal("open Cleo", "open Cleo");
        m.Window.TouchUp(1);
    });

    [Fact]
    public void A_row_on_its_way_out_isnt_deleted_a_second_time() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(32)).Draw();
        m.Done.Should().BeEmpty();
        m.Window.Do(m.Window.Get(Role.ListItem, "Ben"), "Delete");
        m.Window.Do(m.Window.Get(Role.ListItem, "Ben"), "Flag");
        Settle(m.Window);
        m.Done.Should().Equal("delete Ben");
    });

    [Theory]
    [InlineData(874, 402)]
    [InlineData(300, 874)]
    public void A_row_is_deleted_though_the_window_turns_as_it_slides_out(float width, float height) => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(48)).Draw();
        m.Window.Resize(new(width, height));
        Settle(m.Window);
        m.Done.Should().Equal("delete Ben");
        m.Has("Ben").Should().BeFalse();
        Tap(m.Window, m.At("Cleo"));
        m.Done.Should().Equal("delete Ben", "open Cleo");
    });

    [Fact]
    public void A_swipe_that_ends_at_the_far_edge_deletes() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Finger(m.Window, new Point(400, m.At("Ben").Y), -402, rests: true);
        Settle(m.Window);
        m.Done.Should().Equal("delete Ben");
    });

    [Fact]
    public void With_less_motion_a_row_is_gone_at_once_and_deleted_once() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(16)).Draw();
        m.Done.Should().Equal("delete Ben");
        m.Has("Ben").Should().BeFalse();
    });

    [Fact]
    public void Rows_are_deleted_one_right_after_the_other() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(48)).Draw();
        Finger(m.Window, new Point(390, m.At("Cleo").Y), -340, rests: true);
        Settle(m.Window);
        m.Done.Should().BeEquivalentTo("delete Ben", "delete Cleo");
        m.Items.Peek().Should().Equal("Ana");
    });

    [Fact]
    public void The_minus_sign_opens_a_row_again_and_again() => TestWindow.Run(() =>
    {
        var (w, _, editing) = Playlist();
        using var _w = w;
        editing.Value = true;
        Settle(w);
        IReadOnlyList<AccessNode> Deletes() => [.. w.Get(Role.ListItem, "Two").QueryAll(Role.Button, "Delete").OrderBy(static b => b.Bounds.X)];
        for (int i = 0; i < 2; i++)
        {
            w.Do(Deletes()[0], AccessAction.Click);
            Settle(w);
            Deletes().Should().HaveCount(2, "the minus sign and the button it shows");
            Deletes()[1].Bounds.Right.Should().BeInRange(300, 390);
            w.Do(Deletes()[0], AccessAction.Click);
            Settle(w);
            Deletes().Should().HaveCount(2, "it stays open");
            Tap(w, Middle(w.Get(Role.ListItem, "Four")));
            Settle(w);
            Deletes().Should().HaveCount(1);
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_touch_right_after_a_minus_leaves_no_button_unseen(bool twice) => OnPhone(() =>
    {
        for (int frames = 0; frames < 10; frames++)
        {
            var (w, _, editing) = Playlist();
            using var _w = w;
            editing.Value = true;
            Settle(w);
            var minus = Middle(w.Get(Role.ListItem, "Two").Get(Role.Button, "Delete"));
            Tap(w, minus);
            for (int i = 0; i < frames; i++)
            {
                w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
            }

            Tap(w, twice ? minus : Middle(w.Get(Role.ListItem, "Four")));
            Settle(w, 3000);
            var all = w.Get(Role.ListItem, "Two").QueryAll(Role.Button, "Delete");
            all.Count(static b => !b.Node.IsInReach() || !SeenWhole(b.Node)).Should().Be(0, $"{frames} frames after it, each button that is read can be seen");
        }

        static bool SeenWhole(Node n)
        {
            for (; n.IsAlive; n = n.Parent)
            {
                if (n.Style.Hidden || n.Store.EffectsRef(n.Id).Opacity < 0.98f)
                {
                    return false;
                }
            }

            return true;
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_drag_that_was_cut_off_at_the_pages_end_scrolls_nothing_after_it(bool editingEnds) => OnPhone(() =>
    {
        var items = Signal<IReadOnlyList<string>>([.. Enumerable.Range(1, 40).Select(static i => $"Item {i}.")]);
        var editing = Signal(true);
        using var w = Whole(() => Ios.Page(new() { Title = static () => "All" }, () => Ios.List(IosListStyle.InsetGrouped, () => Ios.Section(() => items.Value, static i => Ios.Row(i), editing: () => editing.Value, onMove: static (_, _) => { }))));
        Point Handle(string name) => Middle(w.Get(Role.ListItem, name).QueryAll(Role.Image).First(static n => n.Name == IosStrings.Reorder));
        var from = Handle("Item 8.");
        w.TouchDown(1, from);
        for (int i = 1; i <= 12; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(from.X, from.Y + (850 - from.Y) * i / 12)).Draw();
            if (i == 10)
            {
                editing.Value = !editingEnds;
                items.Value = editingEnds ? items.Peek() : [.. items.Peek().Where(static i => i != "Item 8.")];
                w.Draw();
            }
        }

        w.TouchUp(1).Draw();
        editing.Value = true;
        Settle(w);
        var at = Handle("Item 5.");
        w.TouchDown(1, at);
        w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(at.X, at.Y + 12)).Draw();
        float before = w.Get(Role.ListItem, "Item 2.").Bounds.Y;
        Settle(w, 500);
        w.Get(Role.ListItem, "Item 2.").Bounds.Y.Should().BeApproximately(before, 1, "the finger is in the middle of the page");
        w.TouchUp(1).Draw();
    });

    /// <summary>A long list whose rows are used again. Its actions keep the item they were asked for, or ask the row again as they run.</summary>
    static (TestWindow Window, Signal<IReadOnlyList<string>> Items, List<string> Done) Endless(bool keeps)
    {
        var items = Signal<IReadOnlyList<string>>([.. Enumerable.Range(0, 200).Select(static i => "Row " + i)]);
        List<string> done = [];
        var box = new HL.ListBox<string>(new ListCollection<string, string>(() => items.Value, static i => i, static i => i));
        var w = Phone(() => Ios.List(IosListStyle.Plain, box, () => items.Value, static i => i, 60, row => Ios.SwipeActions(Ios.Row(Text(() => row.Item), IosAccessory.None), () =>
        {
            string item = row.Item;
            return
            [
                new("Delete", () =>
                {
                    string gone = keeps ? item : Untrack(() => row.Item);
                    done.Add("delete " + gone);
                    items.Value = [.. items.Peek().Where(i => i != gone)];
                }) { Destructive = true },
            ];
        })).H(874));
        Settle(w);
        return (w, items, done);
    }

    /// <summary>Where a row's first button is, or would be.</summary>
    static Point Edge(TestWindow w, string row) => w.Get(Role.Option, row).Bounds is var b ? new(b.Right - 30, b.Y + b.Height / 2) : default;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void In_a_long_list_a_swiped_rows_buttons_never_stand_beside_another_item(bool keeps) => TestWindow.Run(() =>
    {
        var (w, items, done) = Endless(keeps);
        using var _w = w;
        Finger(w, Middle(w.Get(Role.Option, "Row 3")), -110, rests: true);
        Settle(w);
        w.Query(Role.Option, "Row 3 Delete").Should().NotBeNull();
        items.Value = [.. items.Peek()];
        Settle(w);
        w.Query(Role.Option, "Row 3 Delete").Should().NotBeNull("it still is the same item's");
        items.Value = ["New", .. items.Peek()];
        w.Draw();
        w.QueryAll(Role.Option).Should().OnlyContain(static o => !o.Name!.Contains("Delete"));
        Tap(w, Edge(w, "Row 3"));
        Tap(w, Edge(w, "Row 2"));
        Settle(w);
        done.Should().BeEmpty();

        Finger(w, Middle(w.Get(Role.Option, "Row 3")), -110, rests: true);
        for (int i = 0; i < 12; i++)
        {
            w.Wheel(new Point(200, 500), 150);
            Settle(w, 100);
            w.QueryAll(Role.Option).Select(static o => o.Name).Where(static n => n!.Contains("Delete") && n != "Row 3 Delete").Should().BeEmpty();
        }
    });

    [Theory]
    [InlineData(false, "arrives")]
    [InlineData(true, "arrives")]
    [InlineData(false, "scrolls")]
    [InlineData(true, "scrolls")]
    public void In_a_long_list_a_row_on_its_way_out_is_the_one_deleted(bool keeps, string meanwhile) => TestWindow.Run(() =>
    {
        var (w, items, done) = Endless(keeps);
        using var _w = w;
        Finger(w, Middle(w.Get(Role.Option, "Row 3")), -110, rests: true);
        Settle(w);
        Tap(w, Edge(w, "Row 3 Delete"));
        w.Advance(TimeSpan.FromMilliseconds(48)).Draw();
        done.Should().BeEmpty("it slides out first");
        if (meanwhile == "arrives")
        {
            items.Value = ["New", .. items.Peek()];
        }
        else
        {
            w.Wheel(new Point(200, 500), 3000);
        }

        Settle(w);
        done.Should().Equal("delete Row 3");
        items.Peek().Should().NotContain("Row 3").And.HaveCount(meanwhile == "arrives" ? 200 : 199);
        w.Wheel(new Point(200, 500), -5000);
        Settle(w);
        w.QueryAll(Role.Option).Select(static o => o.Bounds.Height).Should().OnlyContain(static h => h == 60);
        w.Query(Role.Option, "Row 4").Should().NotBeNull();
    });

    [Fact]
    public void A_swipe_on_a_row_that_leaves_goes_back_no_screen() => OnPhone(() =>
    {
        var items = Signal<IReadOnlyList<string>>(["Ana", "Ben", "Cleo"]);
        var path = new ScreenPath<string>("Boxes", "Inbox");
        using var w = Stack(path, _ => Ios.Page(new(), () => Ios.List(IosListStyle.Plain, () => Ios.Section(() => items.Value, name =>
            Ios.SwipeActions(Ios.Row(name), () => [new("Delete", () => items.Value = [.. items.Peek().Where(i => i != name)]) { Destructive = true }])))));
        Settle(w);
        var ben = Middle(w.Get(Role.ListItem, "Ben"));
        Finger(w, ben, -300, rests: true);
        w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
        items.Value.Should().HaveCount(3, "it is still on its way out");
        Finger(w, new(60, ben.Y), 250, steps: 6);
        Settle(w);
        (path.Current, string.Join(' ', items.Value)).Should().Be(("Inbox", "Ana Cleo"));
    });
}
