using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Popups, selects, toasts, dialogs and drawers in a window a phone's bars and keyboard cover part of: each stays in what is
/// left, and what covers the window still covers all of it.
/// </summary>
public class SafeAreaPopupTests
{
    static readonly Size Phone = new(402, 874);
    static readonly WindowInsets Bars = new(new Edges(62, 0, 34, 0), 0);
    const float KeyboardUp = 336, Clear = 874 - KeyboardUp;

    static TestWindow PhoneWindow(Func<Node> app) => new TestWindow(app, Phone).SetInsets(Bars);

    static TestWindow Keyboard(TestWindow w, float height = KeyboardUp) => w.SetInsets(w.Insets with { Keyboard = height });

    static TestWindow Later(TestWindow w) => w.Advance(TimeSpan.FromMilliseconds(600));

    static Bounds At(Node n) => n.WindowBounds().Box;

    static Node Trigger(float top) => Div().Absolute().Left(100).Top(top).W(100).H(30);

    [Fact]
    public void A_popup_keeps_within_the_clear_part_of_the_window() => TestWindow.Run(() =>
    {
        Node popup = default;
        var pop = new Popover();
        using var w = PhoneWindow(() => Div().SizeFull().Children(
            pop.Trigger(Trigger(400)),
            pop.Portal(() => pop.Positioner(popup = Div().Child(pop.Popup(Div().W(120).H(200)))))));
        pop.Show();
        Later(w);
        At(popup).Y.Should().Be(430, "there is room under the trigger");
        Keyboard(w);
        At(popup).Bottom.Should().Be(400, "under it is the keyboard, so it goes above");
        pop.Placement.Available.Height.Should().BeInRange(400 - 62 - 10, 400 - 62);
        Keyboard(w, 0);
        At(popup).Y.Should().Be(430);
    });

    /// <summary>The room is counted from the popup's own box, so it can be a rounding error off the height that came of it.</summary>
    [Theory]
    [InlineData(Side.Top)]
    [InlineData(Side.Bottom)]
    public void A_popup_as_high_as_its_room_settles_wherever_its_trigger_is(Side side) => TestWindow.Run(() =>
    {
        var pop = new Popover();
        var top = Signal(0f);
        using var w = PhoneWindow(() => Div().SizeFull().Children(
            pop.Trigger(Trigger(0).H(36.98f).Bind(top, static (n, y) => n.Top(y))),
            pop.Portal(() => pop.Positioner(Div().Child(pop.Popup(Div().W(120).H(2000).MaxH(() => pop.Placement.Available.Height))), new PositionerOptions { Side = side, SideOffsetBy = static info => -info.Anchor.Height, CollisionPadding = Edges.All(28) }))));
        Keyboard(w, 300);
        pop.Show();
        Later(w);
        for (int i = 0; i < 200; i++)
        {
            top.Value = 70.53f + i;
            w.Draw();
            w.Window.LayoutProblem.Should().BeNull();
        }
    });

    [Fact]
    public void A_popup_stays_on_its_triggers_side_of_the_fold() => TestWindow.Run(() =>
    {
        Node popup = default;
        var pop = new Popover();
        using var w = PhoneWindow(() => Div().SizeFull().Children(
            pop.Trigger(Trigger(340)),
            pop.Portal(() => pop.Positioner(popup = Div().Child(pop.Popup(Div().W(120).H(200)))))));
        pop.Show();
        Later(w);
        At(popup).Y.Should().Be(370, "there is room under the trigger");
        w.SetInsets(Bars with { Fold = new Bounds(0, 420, 402, 34) });
        At(popup).Bottom.Should().Be(340, "under it the phone bends");
        w.SetInsets(Bars);
        At(popup).Y.Should().Be(370);
    });

    [Fact]
    public void A_popup_at_a_point_and_one_with_a_boundary_keep_clear_too() => TestWindow.Run(() =>
    {
        Node popup = default, pane = default;
        var pop = new Popover();
        using var w = PhoneWindow(() => Div().SizeFull().Children(
            pane = Div().Absolute().Left(0).Top(300).W(402).H(574),
            pop.Trigger(Trigger(450)),
            pop.Portal(() => pop.Positioner(popup = Div().Child(pop.Popup(Div().W(120).H(120))), new PositionerOptions { CollisionBoundary = pane }))));
        Keyboard(w);
        pop.Show();
        Later(w);
        At(popup).Bottom.Should().Be(450, "the pane's lower part is under the keyboard");

        var options = new PositionerOptions();
        var at = pane.WindowBounds();
        options.BoundaryIn(at).Should().Be(new Bounds(0, 62, 402, Clear - 62));
        options.BoundaryIn(Phone).Should().Be(new Bounds(0, 0, 402, 874), "a size says nothing of what covers it");
        (options with { CollisionBoundary = pane }).BoundaryIn(at).Should().Be(new Bounds(0, 300, 402, Clear - 300));
    });

    [Fact]
    public void A_select_opens_over_its_trigger_inside_the_clear_part() => TestWindow.Run(() =>
    {
        string[] names = [.. Enumerable.Range(0, 40).Select(static i => $"Item {i}")];
        var select = new Select<string>(new ListCollection<string, string>(() => names, static s => s, static s => s));
        Node popup = default, trigger = default;
        using var w = PhoneWindow(() => Div().SizeFull().Children(
            select.Trigger(trigger = Trigger(300)).Child(select.ValueText(Div(), placeholder: "Pick")),
            select.Popover(() => popup = Div().W(180).FlexCol().Child(
                select.List(Div().FlexCol().Children([.. names.Select(n => select.Item(Div().H(24).Child(select.ItemText(Div().Child(Text(n)))), n))]))))));
        Keyboard(w);
        w.Click(trigger);
        Later(w);
        At(popup).Y.Should().BeGreaterThanOrEqualTo(62);
        At(popup).Bottom.Should().BeLessThanOrEqualTo(Clear);
    });

    [Fact]
    public void A_dialog_is_centred_in_the_clear_part_and_its_backdrop_covers_the_window() => TestWindow.Run(() =>
    {
        Node box = default, backdrop = default, viewport = default;
        var dialog = new Dialog();
        using var w = PhoneWindow(() => Div().SizeFull().Child(dialog.Portal(() => Div().Children(
            backdrop = dialog.Backdrop(Div()),
            (viewport = dialog.Viewport(Div().FlexCol().ItemsCenter().JustifyCenter().P(10))).Child(box = dialog.Popup(Div().W(200).H(100)))))));
        dialog.Show();
        Later(w);
        At(backdrop).Should().Be(new Bounds(0, 0, 402, 874));
        At(viewport).Should().Be(new Bounds(0, 0, 402, 874), "a press beside the dialog lands on it anywhere");
        (At(box).Y + 50).Should().Be((62 + 840) / 2f);
        Keyboard(w);
        (At(box).Y + 50).Should().Be((62 + Clear) / 2);
        At(backdrop).Should().Be(new Bounds(0, 0, 402, 874));
    });

    [Fact]
    public void A_dialog_whose_viewport_says_otherwise_is_left_alone() => TestWindow.Run(() =>
    {
        Node before = default, after = default;
        var one = new Dialog();
        var two = new Dialog();
        using var w = PhoneWindow(() => Div().SizeFull().Children(
            one.Portal(() => before = one.Viewport(Div().SafeArea(SafeAreaEdges.Top)).Child(one.Popup(Div()))),
            two.Portal(() => after = two.Viewport(Div()).SafeArea(SafeAreaEdges.None).Child(two.Popup(Div())))));
        one.Show();
        two.Show();
        Later(w);
        before.Style.Padding.Should().Be(new Edges(62, 0, 0, 0));
        after.Style.Padding.Should().Be(Edges.Zero);
    });

    [Fact]
    public void A_drawer_reaches_its_edge_and_its_content_is_clear() => TestWindow.Run(() =>
    {
        Node sheet = default, content = default, viewport = default;
        var drawer = new Drawer();
        using var w = PhoneWindow(() => Div().SizeFull().Child(drawer.Portal(() => (viewport = drawer.Viewport(Div())).Child(
            sheet = drawer.Popup(Div().Fixed().Left(0).Right(0).Bottom(0).P(16).FlexCol().Child(content = Div().H(100).FlexNone()))))));
        drawer.Show();
        Later(w);
        viewport.Style.Padding.Should().Be(Edges.Zero, "its popup keeps clear itself");
        At(sheet).Should().Be(new Bounds(0, 874 - 34 - 132, 402, 34 + 132), "its background reaches the bottom of the window");
        At(content).Bottom.Should().Be(874 - 34 - 16);
        Keyboard(w);
        At(sheet).Bottom.Should().Be(874);
        At(content).Bottom.Should().Be(Clear - 16);
    });

    [Fact]
    public void A_drawer_at_the_side_keeps_clear_of_the_top_and_the_bottom() => TestWindow.Run(() =>
    {
        Node sheet = default;
        var drawer = new Drawer { SwipeDirection = SwipeDirection.Left };
        using var w = PhoneWindow(() => Div().SizeFull().Child(drawer.Portal(() =>
            sheet = drawer.Popup(Div().Fixed().Left(0).Top(0).Bottom(0).W(280)))));
        w.SetInsets(new WindowInsets(new Edges(62, 20, 34, 10), 0));
        drawer.Show();
        Later(w);
        sheet.Style.Padding.Should().Be(new Edges(62, 0, 34, 10));
    });

    [Fact]
    public void A_drawer_resting_part_open_shows_as_much_above_the_keyboard() => TestWindow.Run(() =>
    {
        Node sheet = default;
        var drawer = new Drawer { SnapPoints = [300, 0.9f] };
        using var w = PhoneWindow(() => Div().SizeFull().Child(drawer.Portal(() =>
            sheet = drawer.Popup(Div().Fixed().Left(0).Right(0).Bottom(0).H(800)))));
        drawer.Show();
        Later(w);
        At(sheet).Y.Should().Be(574);
        Keyboard(w, 200);
        At(sheet).Y.Should().Be(374);
        Keyboard(w, 700);
        At(sheet).Y.Should().Be(74, "it shows no more than all of it");
        Keyboard(w, 0);
        At(sheet).Y.Should().Be(574);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Toasts_stand_as_far_from_the_insets_as_from_the_windows_edges_before(bool atBottom) => TestWindow.Run(() =>
    {
        Node region = default;
        var toasts = new Toasts();
        using var w = PhoneWindow(() => Div().SizeFull().Child(region = toasts.Viewport(
            (atBottom ? Div().Fixed().Bottom(16) : Div().Fixed().Top(16)).Right(16).W(300),
            t => toasts.Root(t, Div().H(60).Child(toasts.Title(t))))));
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        Later(w);
        At(region).Should().Be(new Bounds(86, atBottom ? 840 - 16 - 60 : 78, 300, 60));
        Keyboard(w);
        At(region).Y.Should().Be(atBottom ? Clear - 16 - 60 : 78);
        w.SetInsets(default);
        At(region).Y.Should().Be(atBottom ? 874 - 76 : 16);
        region.SafeArea(SafeAreaEdges.None);
        w.SetInsets(Bars);
        At(region).Y.Should().Be(atBottom ? 874 - 76 : 16, "the app places it itself");
    });

    [Fact]
    public void A_toast_beside_its_anchor_keeps_clear() => TestWindow.Run(() =>
    {
        Node anchor = default, box = default;
        var toasts = new Toasts();
        using var w = PhoneWindow(() => Div().SizeFull().Children(
            anchor = Trigger(70),
            toasts.Viewport(Div().Fixed().Left(0).Top(0), t => box = toasts.Positioner(t, Div().W(100).H(40)).Child(toasts.Root(t, Div().SizeFull())))));
        toasts.Add(new ToastOptions { Title = "Copied", Anchor = anchor, Timeout = TimeSpan.Zero });
        Later(w);
        At(box).Y.Should().Be(100, "above the anchor is the status bar");
    });
}
