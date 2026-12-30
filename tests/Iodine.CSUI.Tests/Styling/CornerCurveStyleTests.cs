using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Who says how a box's corners turn: the box, what it is in, or the theme; and what a change of it draws again.</summary>
public class CornerCurveStyleTests
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Green = Rgba.Hex(0x00FF00), Blue = Rgba.Hex(0x0000FF),
        Yellow = Rgba.Hex(0xFFFF00), Cyan = Rgba.Hex(0x00FFFF), White = Rgba.Hex(0xFFFFFF), Black = Rgba.Hex(0x000000), Gray = Rgba.Hex(0x808080), Pink = Rgba.Hex(0xFF80C0);

    static readonly Theme Curved = Theme.Light with { Name = "Curved", CornerCurve = CornerCurve.Continuous };

    /// <summary>The radius of the box with a background, as the shaders read it: below 0 for a continuous corner.</summary>
    static float Radius(TestWindow w, Rgba background)
    {
        var scene = w.Window.Scene;
        return scene.SortedQuads.Take(scene.QuadCount).Single(q => q.Background == background).CornerRadii.TopLeft;
    }

    static Node Box(Rgba color, float radius = 10) => Div().W(40).H(40).Bg(color).Rounded(radius);

    static void In(Func<Node> app, Action<TestWindow> test) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(app, new Size(300, 300), 1);
        w.Draw();
        test(w);
    });

    [Fact]
    public void A_corner_is_circular_until_something_says_otherwise() => In(() => Div().Child(Box(Red)), w =>
    {
        Radius(w, Red).Should().Be(10);
        new Style().CornerCurve.Should().BeNull();
        Theme.Light.CornerCurve.Should().Be(CornerCurve.Circular);
    });

    [Fact]
    public void What_is_in_a_box_has_its_curve_unless_it_says_another() => In(
        () => Div().Children(
            Div().CornerCurve(CornerCurve.Continuous).Child(Div().Children(Box(Red), Box(Green).CornerCurve(CornerCurve.Circular))),
            Box(Blue)),
        w =>
        {
            Radius(w, Red).Should().Be(-10);
            Radius(w, Green).Should().Be(10);
            Radius(w, Blue).Should().Be(10, "what follows the box is outside it");
        });

    [Fact]
    public void What_opens_over_the_window_has_the_curve_of_where_it_is_written() => In(
        () => Div().Children(
            Div().CornerCurve(CornerCurve.Continuous).Child(Div().Absolute().Left(100).Top(100).Overlay().Child(Box(Red))),
            Div().Absolute().Left(200).Top(100).Overlay().Child(Box(Green))),
        w =>
        {
            Radius(w, Red).Should().Be(-10);
            Radius(w, Green).Should().Be(10);
        });

    [Fact]
    public void A_theme_sets_the_curve_of_what_it_is_provided_to_and_changes_it() => TestWindow.Run(() =>
    {
        var theme = Signal(Curved);
        using var w = new TestWindow(() => Div().Children(ProvideTheme(() => theme.Value, () => Div().Children(
            Box(Red), ProvideTheme(static () => Theme.Dark, static () => Div().Child(Box(Green))))), Box(Blue)), new Size(300, 300), 1);
        w.Draw();
        (Radius(w, Red), Radius(w, Green), Radius(w, Blue)).Should().Be((-10, 10, 10));
        theme.Value = Theme.Light;
        w.Draw();
        Radius(w, Red).Should().Be(10);
        theme.Value = Curved;
        w.Draw();
        Radius(w, Red).Should().Be(-10);
    });

    [Fact]
    public void The_apps_theme_sets_the_curve_of_a_window_and_the_root_can_say_another() => TestWindow.Run(() =>
    {
        (Themes.LightTheme, Themes.Mode) = (Curved, ThemeMode.Light);
        using (var w = new TestWindow(static () => Div().Child(Box(Red)), new Size(300, 300), 1))
        {
            w.Draw();
            Radius(w, Red).Should().Be(-10);
            Themes.LightTheme = Theme.Light;
            w.Draw();
            Radius(w, Red).Should().Be(10);
            Themes.LightTheme = Curved;
        }

        using var own = new TestWindow(static () => Div().CornerCurve(CornerCurve.Circular).Child(Box(Red)), new Size(300, 300), 1);
        own.Draw();
        Radius(own, Red).Should().Be(10);
    });

    [Fact]
    public void A_state_changes_the_curve_of_a_box_and_of_what_it_holds() => TestWindow.Run(() =>
    {
        Node box = default;
        using var w = new TestWindow(() => Div().Child(
            box = Box(Red).Hover(static s => s.CornerCurve(CornerCurve.Continuous)).Child(Box(Green, 4).W(10).H(10))), new Size(300, 300), 1);
        w.Draw();
        (Radius(w, Red), Radius(w, Green)).Should().Be((10, 4));
        w.Hover(box).Draw();
        (Radius(w, Red), Radius(w, Green)).Should().Be((-10, -4));
        w.Hover(new Point(290, 290)).Draw();
        (Radius(w, Red), Radius(w, Green)).Should().Be((10, 4));
    });

    [Fact]
    public void A_box_restyled_where_it_is_keeps_its_curve() => TestWindow.Run(() =>
    {
        var color = Signal(Red);
        Node box = default;
        using var w = new TestWindow(() => Div().CornerCurve(CornerCurve.Continuous).Child(
            box = Box(Red, 0).Bg(() => color.Value).Transition(StyleProps.CornerRadii, 100, Easing.Linear).Hover(static s => s.Rounded(20))), new Size(300, 300), 1);
        w.Draw();
        color.Value = Blue;
        w.Draw();
        Radius(w, Blue).Should().Be(0);
        w.Hover(box).Draw();
        int version = w.Window.Scene.Version;
        w.Advance(TimeSpan.FromMilliseconds(50)).Draw();
        Radius(w, Blue).Should().BeInRange(-19, -1, "a corner that was square is a continuous one as it grows");
        w.Advance(TimeSpan.FromMilliseconds(100)).Draw();
        Radius(w, Blue).Should().Be(-20);
        w.Window.Scene.Version.Should().Be(version, "no frame painted the window again");
    });

    [Fact]
    public void Text_in_text_says_how_its_corners_turn_and_passes_it_on() => TestWindow.Run(() =>
    {
        Node code = default;
        using var w = new TestWindow(() => Div().Children(
            Div().Child(Text("some ",
                code = Text("code ", Text("in it").Bg(Green).Rounded(3), Canvas(static _ => { }).Size(12).Bg(Blue).Rounded(4))
                    .Bg(Red).Rounded(6).Outline(2, 1, Yellow).CornerCurve(CornerCurve.Continuous).Hover(static s => s.CornerCurve(CornerCurve.Circular)),
                " and ", Text("more").Bg(Cyan).Rounded(5))),
            Div().Child(Text("a ", Text("part").Bg(Gray).Rounded(2).CornerCurve(CornerCurve.Continuous), Canvas(static _ => { }).Size(12).Bg(Pink).Rounded(9))),
            Div().CornerCurve(CornerCurve.Continuous).Child(Text("some ",
                Text("code").Bg(White).Rounded(7).CornerCurve(CornerCurve.Circular),
                Text("last").Bg(Black).Rounded(8)))), new Size(300, 300), 1);
        w.Draw();
        (Radius(w, Red), Radius(w, Green), Radius(w, Blue)).Should().Be((-6, -3, -4), "a part, a part in it and a drawing in it");
        Radius(w, Cyan).Should().Be(5, "what follows the part is outside it");
        (Radius(w, Gray), Radius(w, Pink)).Should().Be((-2, 9), "and a drawing after it too");
        (Radius(w, White), Radius(w, Black)).Should().Be((7, -8));
        var scene = w.Window.Scene;
        scene.SortedQuads.Take(scene.QuadCount).Single(q => q.BorderColor == Yellow).CornerRadii.TopLeft.Should().Be(-9, "its outline goes round it");
        scene.Curve.Should().Be(CornerCurve.Circular);

        w.Hover(code).Draw();
        (Radius(w, Red), Radius(w, Green), Radius(w, Blue)).Should().Be((6, 3, 4));
    });

    [Fact]
    public void A_radius_below_zero_is_a_square_corner_with_either_curve() => In(
        () => Div().Children(Box(Red, -6), Div().CornerCurve(CornerCurve.Continuous).Child(Box(Green, -6))),
        w => (Radius(w, Red), Radius(w, Green)).Should().Be((0, 0)));

    [Fact]
    public void A_drags_preview_has_its_themes_curve() => TestWindow.Run(() =>
    {
        (Themes.LightTheme, Themes.Mode) = (Curved, ThemeMode.Light);
        Node source = default;
        using var w = new TestWindow(() => Div().Child(source = Box(Red).Draggable(static () => "it", static _ => Box(Green))), new Size(300, 300), 1);
        w.Draw();
        w.Press(source).Hover(new Point(150, 150)).Draw();
        Radius(w, Green).Should().Be(-10);
        w.Release();
    });
}
