using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// A finger that stays down on what opens a menu: the menu opens under it, it slides to an item, and lifting chooses that one, as
/// UIKit's menus have it (<c>_UITouchDownGestureRecognizer</c> waits 0.15 s, or 0.3 s in a scroll view, for a finger that keeps within 10 points).
/// </summary>
public class HeldMenuTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static readonly string[] Titles = ["Cut", "Copy", "Paste"];

    static ListCollection<string, string> Items(params string[] titles) => new(() => titles, static t => t, static t => t, static t => t == "Paste");

    static void OnPhone(Action<List<Haptic>> test) => TestWindow.Run(() =>
    {
        var felt = new List<Haptic>();
        PlatformConventions.Current = PlatformConventions.IOS;
        Haptics.t_heard = (haptic, _) => felt.Add(haptic);
        try { test(felt); }
        finally { Haptics.t_heard = null; }
    });

    static Node Opener(string kind, List<string> chosen, SelectionModel<string> selection)
    {
        switch (kind)
        {
            case "pull-down":
                var menu = new Menu<string>(Items(Titles)) { OnAction = (key, _) => chosen.Add(key) };
                return Ios.PullDownButton("Edit", menu, () => [.. Titles.Select(t => Ios.MenuItem(menu, t))]);
            case "pop-up":
                return Ios.PopUpButton(Items(Titles), selection, label: "Edit");
            default:
                var context = new ContextMenu<string>(Items(Titles)) { OnAction = (key, _) => chosen.Add(key) };
                return Ios.ContextMenu(Div().Size(100).FlexNone().Label("Edit").Role(Role.Button), context, () => [.. Titles.Select(t => Ios.MenuItem(context, t))]);
        }
    }

    static TestWindow Window(string kind, List<string> chosen, bool scrolls = false)
    {
        var selection = new SelectionModel<string>(SelectionMode.Single) { OnChange = (keys, ref _) => chosen.Add(keys[0]) };
        return new(() => Ios.Root((scrolls ? Div().SizeFull().OverflowYScroll() : Div().SizeFull()).FlexCol().ItemsStart().P(100).Children(
            Opener(kind, chosen, selection), Div().FlexNone().H(2000).W(10))));
    }

    static Role RowOf(string kind) => kind == "pop-up" ? Role.Option : Role.MenuItem;

    static AccessNode Button(TestWindow w) => w.Get(Role.Button, "Edit", exact: false);

    static TestWindow Hold(string kind, TestWindow w) => w.TouchDown(1, Button(w)).Advance(Ms(kind == "context" ? 520 : 170));

    [Theory]
    [InlineData("pull-down")]
    [InlineData("pop-up")]
    [InlineData("context")]
    public void A_finger_held_down_opens_the_menu_and_chooses_the_item_it_slides_to(string kind) => OnPhone(felt =>
    {
        var chosen = new List<string>();
        using var w = Window(kind, chosen);
        Hold(kind, w).Advance(Ms(600));
        var row = w.Get(RowOf(kind), "Copy");
        felt.Clear();
        w.TouchMove(1, w.Get(RowOf(kind), "Cut")).TouchMove(1, row);
        w.Get(RowOf(kind), "Copy").Node.IsFocused.Should().BeTrue("what the finger is over is lit");
        felt.Should().Contain(Haptic.Selection);
        chosen.Should().BeEmpty();
        w.TouchUp(1).Advance(Ms(1000));
        chosen.Should().Equal("Copy");
        w.QueryAll(RowOf(kind)).Should().BeEmpty("choosing closes the menu");
    });

    [Theory]
    [InlineData("pull-down")]
    [InlineData("pop-up")]
    [InlineData("context")]
    public void Lifting_where_it_rested_off_the_menu_or_on_a_disabled_item_leaves_the_menu_open(string kind) => OnPhone(_ =>
    {
        var chosen = new List<string>();
        foreach (string where in new[] { "where it was", "off the menu", "on a disabled item" })
        {
            using var w = Window(kind, chosen);
            Hold(kind, w).Advance(Ms(600));
            if (where != "where it was")
            {
                w.TouchMove(1, w.Get(RowOf(kind), "Cut"));
                if (where == "off the menu")
                {
                    w.TouchMove(1, new Point(700, 600));
                }
                else
                {
                    w.TouchMove(1, w.Get(RowOf(kind), "Paste"));
                }
            }

            w.TouchUp(1).Advance(Ms(1000));
            w.QueryAll(RowOf(kind)).Should().HaveCount(3, where);
            chosen.Should().BeEmpty(where);
            var row = w.Get(RowOf(kind), "Copy");
            w.TouchDown(1, row).TouchUp(1).Advance(Ms(1000));
            chosen.Should().Equal(["Copy"], "a tap chooses then, from a menu opened by a hold too");
            chosen.Clear();
        }
    });

    [Theory]
    [InlineData("pull-down")]
    [InlineData("pop-up")]
    public void A_finger_in_a_view_that_scrolls_rests_twice_as_long_and_one_that_scrolls_opens_nothing(string kind) => OnPhone(_ =>
    {
        var chosen = new List<string>();
        using var w = Window(kind, chosen, scrolls: true);
        Hold(kind, w);
        w.QueryAll(RowOf(kind)).Should().BeEmpty();
        w.Advance(Ms(150));
        w.QueryAll(RowOf(kind)).Should().HaveCount(3);
        w.TouchUp(1).Key(Key.Escape).Advance(Ms(1000));
        var box = Button(w).Bounds;
        var at = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        w.TouchDown(1, at).Advance(Ms(50)).TouchMove(1, new Point(at.X, at.Y - 8)).Advance(Ms(1000));
        w.QueryAll(RowOf(kind)).Should().BeEmpty("the finger scrolls");
        w.TouchUp(1).Advance(Ms(1000));
        w.QueryAll(RowOf(kind)).Should().BeEmpty();
    });

    [Theory]
    [InlineData("pull-down")]
    [InlineData("pop-up")]
    public void A_tap_opens_the_menu_as_it_lifts(string kind) => OnPhone(_ =>
    {
        var chosen = new List<string>();
        using var w = Window(kind, chosen);
        w.TouchDown(1, Button(w)).Advance(Ms(60));
        w.QueryAll(RowOf(kind)).Should().BeEmpty();
        w.TouchUp(1).Advance(Ms(1000));
        w.QueryAll(RowOf(kind)).Should().HaveCount(3);
    });

    [Theory]
    [InlineData("pull-down", false)]
    [InlineData("pull-down", true)]
    [InlineData("pop-up", false)]
    [InlineData("pop-up", true)]
    public void A_button_that_holds_its_menu_keeps_the_long_press_from_what_is_around_it(string kind, bool scrolls) => OnPhone(felt =>
    {
        var (chosen, around, held) = (new List<string>(), new List<string>(), 0);
        var row = new ContextMenu<string>(Items("Pin")) { OnAction = (key, _) => around.Add(key) };
        using var w = new TestWindow(() => Ios.Root((scrolls ? Div().SizeFull().OverflowYScroll() : Div().SizeFull()).FlexCol().ItemsStart().P(100)
            .OnLongPress(_ => { held++; return true; }).Children(
                Ios.ContextMenu(Div().P(20).Child(Opener(kind, chosen, new(SelectionMode.Single) { OnChange = (keys, ref _) => chosen.Add(keys[0]) })), row, () => [Ios.MenuItem(row, "Pin")]),
                Div().FlexNone().H(2000).W(10))));
        w.TouchDown(1, Button(w)).Advance(Ms(350));
        felt.Clear();
        w.Advance(Ms(1000));
        w.QueryAll(RowOf(kind)).Select(static r => r.Name).Should().Equal(Titles);
        (held, felt.Count).Should().Be((0, 0));
        w.TouchMove(1, w.Get(RowOf(kind), "Cut")).TouchMove(1, w.Get(RowOf(kind), "Copy")).TouchUp(1).Advance(Ms(1000));
        chosen.Should().Equal("Copy");
        around.Should().BeEmpty();
    });

    [Theory]
    [InlineData("pull-down", 170)]
    [InlineData("pull-down", 1000)]
    [InlineData("pop-up", 170)]
    [InlineData("pop-up", 1000)]
    public void A_held_menu_that_closed_before_the_finger_lifts_stays_closed(string kind, int held) => OnPhone(_ =>
    {
        foreach (string how in new[] { "another finger chooses", "Escape" })
        {
            var chosen = new List<string>();
            using var w = Window(kind, chosen);
            w.TouchDown(1, Button(w)).Advance(Ms(held));
            if (how == "Escape")
            {
                w.Key(Key.Escape);
            }
            else
            {
                w.Advance(Ms(600)).TouchDown(2, w.Get(RowOf(kind), "Copy")).TouchUp(2);
                chosen.Should().Equal("Copy");
            }

            w.Advance(Ms(1000)).TouchUp(1).Advance(Ms(1000));
            w.QueryAll(RowOf(kind)).Should().BeEmpty(how);
            w.TouchDown(1, Button(w)).TouchUp(1).Advance(Ms(1000));
            w.QueryAll(RowOf(kind)).Should().HaveCount(3, "the next tap opens it, after " + how);
        }
    });

    [Fact]
    public void Sliding_to_a_submenus_item_opens_it() => OnPhone(_ =>
    {
        var chosen = new List<string>();
        var menu = new Menu<string>(Items("Cut", "Share"));
        var share = new Menu<string>(Items("Email", "Messages")) { Parent = menu, OnAction = (key, _) => chosen.Add(key) };
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().P(100).Child(Ios.PullDownButton("Edit", menu, () =>
            [Ios.MenuItem(menu, "Cut"), Ios.Submenu(menu, "Share", share, () => [Ios.MenuItem(share, "Email"), Ios.MenuItem(share, "Messages")])]))));
        Hold("pull-down", w).Advance(Ms(600));
        w.TouchMove(1, w.Get(Role.MenuItem, "Cut")).TouchMove(1, w.Get(Role.MenuItem, "Share")).TouchUp(1).Advance(Ms(1000));
        w.TouchDown(1, w.Get(Role.MenuItem, "Email")).TouchUp(1).Advance(Ms(1000));
        chosen.Should().Equal("Email");
    });

    [Fact]
    public void Where_menus_dont_open_under_a_finger_holding_does_nothing() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Android;
        var chosen = new List<string>();
        using var w = Window("pull-down", chosen);
        w.TouchDown(1, Button(w)).Advance(Ms(1000));
        w.QueryAll(Role.MenuItem).Should().BeEmpty();
        w.TouchUp(1).Advance(Ms(1000));
        w.QueryAll(Role.MenuItem).Should().HaveCount(3);
    });
}
