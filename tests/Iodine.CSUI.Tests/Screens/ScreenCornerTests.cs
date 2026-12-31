using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Corners on a screen that moves, with either curve: the card's own, those of what it clips, and of glass on it.</summary>
public class ScreenCornerTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const int Width = 400, Height = 800, Radius = 62, Gone = 120;

    static readonly Rgba Beneath = Rgba.Hex(0x0000FF), Card = Rgba.Hex(0x00FF00), Held = Rgba.Hex(0xFF0000), After = Rgba.Hex(0xFF00FF), Menu = Rgba.Hex(0xFFFF00);

    static App Phone(CornerCurve curve, Func<Screen<string>, Node> page, params ReadOnlySpan<string> path)
    {
        var a = new App(path).Show(page, around: host => Div().SizeFull().CornerCurve(curve).Child(host));
        a.Window.SetInsets(new WindowInsets(default, 0) { CornerRadius = Radius });
        return a;
    }

    /// <summary>A finger takes the front screen some way to the right, and stays down.</summary>
    static void Swipe(App a)
    {
        a.Window.Window.Dispatch(new MouseDownEvent(new Point(5, 400), MouseButton.Left, Pointer: PointerKind.Touch));
        for (int i = 0; i <= 10; i++)
        {
            a.Window.Advance(Ms(10));
            a.Window.Window.Dispatch(new MouseMoveEvent(new Point(5 + 14 + (Gone * i / 10f), 400), Pointer: PointerKind.Touch));
            a.Window.Draw();
        }

        a.X("B").Should().BeApproximately(Gone, 0.01f);
    }

    byte[] Pixels(TestWindow w, float scale)
    {
        using var host = new HeadlessHost(gpu.Gpu ?? throw gpu.Missing(), w.Window.Host.Text, new Size(Width, Height), scale);
        host.Present(w.Window.Scene);
        return host.ReadPixels();
    }

    static Node Page(string screen) => screen == "A"
        ? Div().SizeFull().Bg(Beneath).Child(Div().Absolute().Left(100).Top(0).W(60).H(Height).Bg(Held))
        : Div().SizeFull().Bg(Card).Children(
            Div().Absolute().Left(20).Top(150).W(300).H(200).Rounded(50).OverflowHidden().Child(Div().SizeFull().Bg(Held)),
            Div().Absolute().Left(0).Bottom(0).W(100).H(60).Bg(Held),
            Div().Absolute().Left(0).Top(0).W(Width).H(90).Glass(),
            Div().Absolute().Left(30).Top(420).W(200).H(80).Rounded(30).Glass());

    /// <summary>The two screens of a swipe as boxes that lie where it has got to.</summary>
    static Node Still(CornerCurve curve)
    {
        const float cover = 1 - (Gone / (float)Width);
        var slide = ScreenMotion.Slide;
        return Div().SizeFull().CornerCurve(curve).Child(Div().SizeFull().OverflowHidden().Children(
            Div().Absolute().Left(-0.3f * cover * Width).Top(0).W(Width).H(Height).OverflowHidden().Child(Page("A")),
            Div().Absolute().Left(0).Top(0).SizeFull().Bg(slide.Shade).Opacity(cover),
            Div().Absolute().Left(Gone).Top(0).W(Width).H(Height).Rounded(Radius).Shadow(slide.Shadow!.Value).OverflowHidden().Child(Page("B"))));
    }

    [Theory, InlineData(CornerCurve.Circular), InlineData(CornerCurve.Continuous)]
    public void A_card_on_its_way_has_the_corners_of_one_that_lies_there(CornerCurve curve) => OnPhone(() =>
    {
        const int scale = 2;
        using var a = Phone(curve, static s => Page(s.Value), "A", "B");
        Swipe(a);
        var moving = Pixels(a.Window, scale);
        byte[] Boxes(CornerCurve curve)
        {
            using var w = new TestWindow(() => Still(curve), new Size(Width, Height), scale);
            w.Draw();
            return Pixels(w, scale);
        }

        Most(moving, Boxes(curve)).Should().BeLessThanOrEqualTo(1);
        Most(moving, Boxes(curve == CornerCurve.Circular ? CornerCurve.Continuous : CornerCurve.Circular)).Should().BeGreaterThan(50, "the other curve is seen");

        static int Most(byte[] a, byte[] b) => a.Zip(b, static (x, y) => Math.Abs(x - y)).Max();
    });

    [Theory]
    [InlineData(CornerCurve.Circular, true)]
    [InlineData(CornerCurve.Circular, false)]
    [InlineData(CornerCurve.Continuous, true)]
    [InlineData(CornerCurve.Continuous, false)]
    public void A_card_on_its_way_is_pressed_where_it_shows_and_what_leaves_is_not(CornerCurve curve, bool arrives) => OnPhone(() =>
    {
        var heard = new List<string>();
        Node Pressed(Screen<string> s) => Div().SizeFull().Bg(s.Value == "A" ? Beneath : Card).OnClick(_ => heard.Add(s.Value)).Child(
            s.Value == "A" ? Div() : Div().Absolute().Left(20).Top(150).W(200).H(200).Rounded(50).OverflowHidden().Child(Div().SizeFull().Bg(Held).OnClick(_ => heard.Add("held"))));
        using var a = Phone(curve, Pressed, arrives ? ["A"] : ["A", "B"]);
        if (arrives)
        {
            a.Path.Push("B");
        }
        else
        {
            a.Path.Pop();
        }

        a.Window.Draw().Advance(Ms(100));
        float left = a.X("B");
        left.Should().BeInRange(20, 300);
        var px = Pixels(a.Window, 1);
        int asked = 0, inCorners = 0;
        foreach (int top in (ReadOnlySpan<int>)[0, 150, 300, Height - 70])
        {
            for (int y = top; y < Math.Min(top + 70, Height); y += 3)
            {
                for (int x = Math.Max(0, (int)left - 10); x < Math.Min(left + 90, Width); x += 3)
                {
                    var (red, green, blue) = (px[((y * Width) + x) * 4], px[(((y * Width) + x) * 4) + 1], px[(((y * Width) + x) * 4) + 2]);
                    string? shown = red > 250 && green < 5 ? "held" : green > 250 && red < 5 ? "B" : red < 5 && green < 5 && blue > 150 ? "A" : null;
                    if (shown == null)
                    {
                        continue;
                    }

                    heard.Clear();
                    a.Window.Click(new Point(x + 0.5f, y + 0.5f));
                    bool overCard = x + 0.5f >= left;
                    string[] expected = arrives ? shown == "A" ? [] : [shown] : shown == "A" && !overCard ? ["A"] : [];
                    heard.FirstOrDefault().Should().Be(expected.FirstOrDefault(), "{0} shows at {1}, {2}, with the card from {3}", shown, x, y, left);
                    asked++;
                    inCorners += shown == "A" && overCard ? 1 : 0;
                }
            }
        }

        a.X("B").Should().Be(left);
        asked.Should().BeGreaterThan(1500);
        inCorners.Should().BeGreaterThan(40);
    });

    [Theory, InlineData(CornerCurve.Circular), InlineData(CornerCurve.Continuous)]
    public void What_opens_on_a_moving_screen_leaves_the_curve_around_the_stack_as_it_was(CornerCurve curve) => OnPhone(() =>
    {
        var other = curve == CornerCurve.Circular ? CornerCurve.Continuous : CornerCurve.Circular;
        var a = new App("A", "B").Show(
            s => Div().SizeFull().Bg(s.Value == "A" ? Beneath : Card).Child(s.Value == "A" ? Div() : Div().CornerCurve(other).Child(
                Div().Absolute().Left(100).Top(100).Overlay().Child(Div().Size(40).Rounded(10).Bg(Menu)))),
            around: host => Div().SizeFull().CornerCurve(curve).Children(host, Div().Absolute().Left(10).Top(10).Size(40).Rounded(10).Bg(After)));
        using (a)
        {
            a.Window.Draw();
            Swipe(a);
            var quads = a.Window.Window.Scene.SortedQuads[..a.Window.Window.Scene.QuadCount];
            quads.Single(static q => q.Background == Menu).CornerRadii.TopLeft.Should().Be(other == CornerCurve.Continuous ? -20 : 20);
            quads.Single(static q => q.Background == After).CornerRadii.TopLeft.Should().Be(curve == CornerCurve.Continuous ? -20 : 20);
        }
    });

    [Theory, InlineData(CornerCurve.Circular), InlineData(CornerCurve.Continuous)]
    public void A_view_of_the_systems_on_a_card_is_cut_to_its_corners(CornerCurve curve) => OnPhone(() =>
    {
        var item = ScreenLayersTests.Item();
        using var a = Phone(curve, s => Div().SizeFull().Bg(Card).Child(s.Value == "B" ? HostView(item).Absolute().Left(0).Top(0).W(Width).H(200) : Div()), "A", "B");
        Swipe(a);
        var scene = a.Window.Window.Scene;
        ref readonly var clip = ref scene.Clips[scene.Layers[scene.Natives[0].Layer].Clip];
        clip.Radii.Should().Be(Corners.All(curve == CornerCurve.Continuous ? -2 * Radius : 2 * Radius));
        a.Window.Window.Dispatch(new MouseUpEvent(new Point(5, 400), MouseButton.Left, Pointer: PointerKind.Touch) { IsCanceled = true });
        a.Settle();
    });
}
