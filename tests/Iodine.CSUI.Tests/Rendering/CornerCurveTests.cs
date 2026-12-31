using System.Numerics;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Continuous corners: the shape against Apple's own, and that all that follows a box's corners has the same one.</summary>
public class CornerCurveTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba Black = Rgba.Hex(0x000000), White = Rgba.Hex(0xFFFFFF);

    const int Side = 240;

    byte[] Render(Func<Node> app, float scale = 1)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        return TestWindow.Run(() =>
        {
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(Side, Side), scale);
            using var w = SignalWindow.Mount(host, app);
            w.Draw();
            return host.ReadPixels();
        });
    }

    static Node On(Rgba under, params ReadOnlySpan<Node> nodes) => Div().SizeFull().Bg(under).Children(nodes);

    static Node Box(float width, float height, float radius, CornerCurve curve = CornerCurve.Continuous) =>
        Div().Absolute().Left(20).Top(20).W(width).H(height).Rounded(radius).CornerCurve(curve);

    /// <summary>How much of a pixel white covers over black, from 0 to 1.</summary>
    static float Cover(byte[] px, int x, int y, int width = Side) => px[(y * width + x) * 4] / 255f;

    /// <summary>
    /// The top left corner as SwiftUI's <c>RoundedRectangle(cornerRadius:style:)</c> gives it for <c>.continuous</c>, on macOS
    /// 27: three curves, from the left side to the top. The last number is how far off the corner may be, in radii.
    /// </summary>
    public static TheoryData<float, float, float, float[], float> Apples() => new()
    {
        { 200, 200, 50, [0, 76.4332f, 0, 54.4245f, 0, 43.4204f, 3.7456f, 31.5747f, 8.453f, 18.6412f, 18.6412f, 8.453f, 31.5747f, 3.7456f, 43.4204f, 0, 54.4245f, 0, 76.4332f, 0], 0.0040f },
        { 200, 200, 70, [0, 100, 0, 74.4914f, 0, 60.1469f, 5.2438f, 44.2046f, 11.8342f, 26.0977f, 26.0977f, 11.8342f, 44.2046f, 5.2438f, 60.1469f, 0, 74.4914f, 0, 100, 0], 0.0040f },
        { 200, 200, 80, [0, 100, 0, 81.6609f, 0, 67.4313f, 5.9929f, 50.5195f, 13.5248f, 29.8259f, 29.8259f, 13.5248f, 50.5195f, 5.9929f, 67.4313f, 0, 81.6609f, 0, 100, 0], 0.0040f },
        { 200, 200, 90, [0, 100, 0, 88.8305f, 0, 74.7156f, 6.742f, 56.8345f, 15.2154f, 33.5542f, 33.5542f, 15.2154f, 56.8345f, 6.742f, 74.7156f, 0, 88.8305f, 0, 100, 0], 0.0040f },
        { 200, 100, 30, [0, 45.86f, 0, 32.6547f, 0, 26.0522f, 2.24735f, 18.9448f, 5.0718f, 11.1847f, 11.1847f, 5.0718f, 18.9448f, 2.24735f, 26.0522f, 0, 32.6547f, 0, 45.86f, 0], 0.0040f },
        { 200, 100, 45, [0, 50, 0, 44.41525f, 0, 37.3578f, 3.371f, 28.41725f, 7.6077f, 16.7771f, 16.7771f, 7.6077f, 28.41725f, 3.371f, 39.0783f, 0, 48.98205f, 0, 68.7899f, 0], 0.0080f },
    };

    [Theory]
    [MemberData(nameof(Apples))]
    public void A_corner_is_Apples_within_a_sliver_of_its_radius(float width, float height, float radius, float[] path, float off)
    {
        const int Scale = 4;
        var px = Render(() => On(Black, Box(width, height, radius).Bg(White)), Scale);
        var points = Points(path, Scale);
        float allowed = off * radius * Scale + 1.5f / 255, worst = 0;
        int reach = (int)points[^1].X + 4;
        for (int y = 0; y < height / 2 * Scale; y++)
        {
            for (int x = 0; x < reach; x++)
            {
                float cover = Cover(px, 20 * Scale + x, 20 * Scale + y, Side * Scale);
                if (cover is 0 or 1 && (x + y) % 7 != 0)
                {
                    continue;
                }

                float apples = Distance(points, new Vector2(x + 0.5f, y + 0.5f)), ours = 0.5f - cover;
                worst = MathF.Max(worst, cover == 0 ? 0.5f - apples : cover == 1 ? apples + 0.5f : MathF.Abs(ours - apples));
            }
        }

        worst.Should().BeLessThan(allowed);
    }

    static Vector2[] Points(float[] path, float scale)
    {
        const int Steps = 200;
        var points = new List<Vector2>();
        for (int c = 0; c + 6 < path.Length; c += 6)
        {
            Vector2 At(int i) => new Vector2(path[c + 2 * i], path[c + 2 * i + 1]) * scale;
            for (int i = 0; i <= Steps; i++)
            {
                float t = i / (float)Steps, u = 1 - t;
                points.Add(u * u * u * At(0) + 3 * u * u * t * At(1) + 3 * u * t * t * At(2) + t * t * t * At(3));
            }
        }

        return [.. points];
    }

    /// <summary>How far a point is outside a corner's path, which runs up the left side and along the top; less than 0 inside.</summary>
    static float Distance(Vector2[] path, Vector2 p)
    {
        float least = float.MaxValue;
        bool outside = false;
        for (int i = 1; i < path.Length; i++)
        {
            Vector2 a = path[i - 1], b = path[i], d = b - a;
            float along = d.LengthSquared() > 0 ? Math.Clamp(Vector2.Dot(p - a, d) / d.LengthSquared(), 0, 1) : 0;
            least = MathF.Min(least, Vector2.Distance(p, a + d * along));
            outside |= p.X >= a.X && p.X < b.X && p.Y < a.Y + d.Y * (p.X - a.X) / d.X;
        }

        float side = p.Y > path[0].Y ? p.X : p.X > path[^1].X ? p.Y : float.MaxValue;
        least = MathF.Min(least, side);
        return outside ? least : -least;
    }

    [Theory]
    [InlineData(200, 60, 30)]
    [InlineData(200, 60, 9999)]
    [InlineData(100, 100, 50)]
    [InlineData(60, 200, 9999)]
    public void A_pill_and_a_circle_stay_what_they_are(float width, float height, float radius)
    {
        var circular = Render(() => On(White, Box(width, height, radius, CornerCurve.Circular).Bg(Black).Border(3).BorderColor(Rgba.Hex(0xFF0000)).ShadowSm()));
        var continuous = Render(() => On(White, Box(width, height, radius).Bg(Black).Border(3).BorderColor(Rgba.Hex(0xFF0000)).ShadowSm()));
        continuous.Should().Equal(circular);
    }

    public static TheoryData<string, float> UnevenPills()
    {
        var all = new TheoryData<string, float>();
        foreach (string kind in new[] { "below", "a thick side", "above and below", "clip", "turned clip", "image", "inset", "soft inset", "each its own radius" })
        {
            all.Add(kind, 1);
            all.Add(kind, 2);
        }

        return all;
    }

    /// <summary>A border on some sides leaves the inside of a pill more room than its corners take, which isn't theirs to turn in.</summary>
    [Theory]
    [MemberData(nameof(UnevenPills))]
    public void A_pill_with_an_uneven_border_stays_what_it_is(string kind, float scale)
    {
        var red = Rgba.Hex(0xFF0000);
        var circular = Render(() => On(White, Pill(CornerCurve.Circular)), scale);
        Render(() => On(White, Pill(CornerCurve.Continuous)), scale).Should().Equal(circular);

        Node Pill(CornerCurve curve)
        {
            var pill = Box(100, 40, 9999, curve).Bg(Black).BorderColor(red);
            return kind switch
            {
                "below" => pill.BorderB(2),
                "a thick side" => pill.BorderL(4),
                "above and below" => pill.BorderT(1).BorderB(3),
                "clip" => pill.BorderB(4).OverflowHidden().Child(Div().SizeFull().Bg(White)),
                "turned clip" => pill.BorderL(4).OverflowHidden().Transform(Transform.Rotate(20)).Child(Div().SizeFull().Bg(White)),
                "image" => Image(ImageData.FromRgba(1, 1, [255, 255, 255, 255], true)).Absolute().Left(20).Top(20).W(100).H(40).RoundedFull().CornerCurve(curve).BorderB(4).BorderColor(red),
                "inset" => pill.BorderB(4).Shadow(new BoxShadow(White, new Point(0, 3), 0, 1, true)),
                "soft inset" => pill.BorderL(6).Shadow(new BoxShadow(White, default, 8, 2, true)),
                _ => pill.Rounded(new Corners(20, 0, 20, 0)).BorderL(4),
            };
        }
    }

    /// <summary>The border's inner edge has the bend of the box's own; what is clipped to it is a circle's or a full one, the nearer.</summary>
    [Theory]
    [InlineData(12)]
    [InlineData(17)]
    [InlineData(18)]
    [InlineData(19)]
    [InlineData(19.9f)]
    public void What_an_uneven_border_clips_ends_nearly_where_the_border_does(float radius)
    {
        var border = Render(() => On(Black, Box(100, 40, radius).Bg(White).BorderL(4).BorderR(4).BorderColor(Black)), 2);
        var clip = Render(() => On(Black, Box(100, 40, radius).BorderL(4).BorderR(4).BorderColor(Black).OverflowHidden().Child(Div().SizeFull().Bg(White))), 2);
        Largest(border, clip).Should().BeLessThan(0.2f);
    }

    [Fact]
    public void A_corner_that_turns_into_a_circles_does_so_without_a_jump()
    {
        var pill = Render(() => On(Black, Box(200, 100, 50).Bg(White)));
        var near = Render(() => On(Black, Box(200, 100, 49.9f).Bg(White)));
        Largest(pill, near).Should().BeLessThan(0.15f);
    }

    static float Largest(byte[] a, byte[] b)
    {
        int most = 0;
        for (int i = 0; i < a.Length; i++)
        {
            most = Math.Max(most, Math.Abs(a[i] - b[i]));
        }

        return most / 255f;
    }

    /// <summary>Everything that takes a box's shape, over black, white where the box is.</summary>
    public static TheoryData<string> Shapes() => ["clip", "turned clip", "live clip", "border", "ring", "shadow", "wide shadow", "image", "canvas"];

    static Node Shaped(string how)
    {
        const float R = 80;
        return how switch
        {
            "clip" => Box(200, 200, R).OverflowHidden().Child(Div().SizeFull().Bg(White)),
            "turned clip" => Box(200, 200, R).OverflowHidden().Transform(Transform.Rotate(90)).Child(Div().SizeFull().Bg(White)),
            "live clip" => Box(200, 200, R).OverflowHidden().Transform(() => Transform.Identity).Child(Div().SizeFull().Bg(White)),
            "border" => Box(200, 200, R).Border(100).BorderColor(White),
            "ring" => Div().Absolute().Left(30).Top(30).W(180).H(180).Rounded(R - 10).CornerCurve(CornerCurve.Continuous).Bg(White).Outline(12, -2, White),
            "shadow" => Box(200, 200, R).Shadow(new BoxShadow(White, default, 0, 0)),
            "wide shadow" => Div().Absolute().Left(30).Top(30).W(180).H(180).Rounded(R - 10).CornerCurve(CornerCurve.Continuous).Shadow(new BoxShadow(White, default, 0, 10)),
            "image" => Box(200, 200, R).OverflowHidden().Child(Image(ImageData.FromRgba(1, 1, [255, 255, 255, 255], true)).SizeFull()),
            _ => Div().SizeFull().CornerCurve(CornerCurve.Continuous).Child(
                Canvas(static c => c.FillRect(new Bounds(20, 20, 200, 200), Rgba.White, Corners.All(R))).SizeFull()),
        };
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void What_follows_a_boxs_corners_has_their_shape(string how)
    {
        var box = Render(() => On(Black, Box(200, 200, 80).Bg(White)));
        var shaped = Render(() => On(Black, Shaped(how)));
        Largest(box, Render(() => On(Black, Box(200, 200, 80, CornerCurve.Circular).Bg(White)))).Should().BeGreaterThan(0.5f, "the test tells the two curves apart");
        Largest(box, shaped).Should().BeLessThan(how is "wide shadow" ? 0.12f : 0.02f);
    }

    [Fact]
    public void A_border_is_as_thick_round_the_corner_as_along_the_sides()
    {
        var px = Render(() => On(Black, Box(200, 200, 80).Border(10).BorderColor(White)));
        for (int i = 0; i < 6; i++)
        {
            float angle = i * MathF.PI / 20, thick = 0;
            var from = new Vector2(120, 120);
            var way = -new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            for (float t = 60; t < 140; t += 0.05f)
            {
                var at = from + way * t;
                thick += at.X >= 0 && at.Y >= 0 ? Cover(px, (int)at.X, (int)at.Y) * 0.05f : 0;
            }

            thick.Should().BeInRange(9.6f, 11.6f, "the way across is a little longer where it isn't square to the edge, at {0} degrees", angle * 180 / MathF.PI);
        }
    }

    [Fact]
    public void Frost_and_glass_fill_the_box_and_no_more()
    {
        var box = Render(() => On(Black, Box(200, 200, 80).Bg(White)));
        var over = Render(() => Div().SizeFull().Bg(Black).Children(Stripes(), Box(200, 200, 80).BackdropBlur(8)));
        var plain = Render(() => Div().SizeFull().Bg(Black).Children(Stripes()));
        var glass = Render(() => ProvideTheme(static () => Theme.Light, () => On(Black, Box(200, 200, 80).Glass(new Glass()))));
        int frosted = 0;
        for (int y = 0; y < Side; y++)
        {
            for (int x = 0; x < Side; x++)
            {
                float inside = Cover(box, x, y);
                bool changed = MathF.Abs(Cover(over, x, y) - Cover(plain, x, y)) > 0.02f;
                frosted += changed ? 1 : 0;
                (changed && inside == 0).Should().BeFalse("no frost lies outside, at {0}, {1}", x, y);
                (Cover(glass, x, y) > 0.02f && inside == 0).Should().BeFalse("no glass lies outside, at {0}, {1}", x, y);
                (Cover(glass, x, y) < 0.05f && inside == 1).Should().BeFalse("glass is everywhere inside, at {0}, {1}", x, y);
                if (inside is > 0.1f and < 0.9f && Cover(plain, x, y) == 1)
                {
                    float blurred = (1 - Cover(over, x, y)) / 0.5f;
                    blurred.Should().BeApproximately(inside, 0.12f, "frost ends with the box, at {0}, {1}", x, y);
                }
            }
        }

        frosted.Should().BeGreaterThan(20000);

        static Node Stripes() => Div().SizeFull().FlexRow().Children(Enumerable.Range(0, Side / 2).Select(static _ => Div().W(1).HFull().Bg(White).Me(1)).ToArray());
    }

    [Fact]
    public void A_soft_shadow_follows_the_curve()
    {
        const int Middle = 120;
        var sharp = Render(() => On(Black, Box(200, 200, 80).Shadow(new BoxShadow(White, default, 0, 0))));
        var soft = Render(() => On(Black, Box(200, 200, 80).Shadow(new BoxShadow(White, default, 3, 0))));
        var round = Render(() => On(Black, Box(200, 200, 80, CornerCurve.Circular).Shadow(new BoxShadow(White, default, 3, 0))));
        double off = 0, offRound = 0;
        for (int y = 24; y < 100; y++)
        {
            off = Math.Max(off, Math.Abs(WhiteLeftOfTheMiddle(sharp, y) - WhiteLeftOfTheMiddle(soft, y)));
            offRound = Math.Max(offRound, Math.Abs(WhiteLeftOfTheMiddle(sharp, y) - WhiteLeftOfTheMiddle(round, y)));
        }

        off.Should().BeLessThan(offRound / 2);

        static double WhiteLeftOfTheMiddle(byte[] px, int y) => Enumerable.Range(0, Middle).Sum(x => (double)Cover(px, x, y));
    }

    [Theory]
    [InlineData(200, 200, 80, CornerCurve.Continuous)]
    [InlineData(200, 200, 80, CornerCurve.Circular)]
    [InlineData(200, 120, 58, CornerCurve.Continuous)]
    [InlineData(200, 120, 9999, CornerCurve.Continuous)]
    public void A_press_meets_what_a_clip_shows(float width, float height, float radius, CornerCurve curve)
    {
        var px = Render(() => On(Black, Box(width, height, radius, curve).Bg(White)));
        var scene = new Scene();
        scene.Begin(new Size(Side, Side));
        scene.Curve = curve;
        scene.PushClip(new Bounds(20, 20, width, height), Corners.All(radius));
        uint clip = scene.CurrentClip;
        for (int y = 0; y < Side; y++)
        {
            for (int x = 0; x < Side; x++)
            {
                if (Cover(px, x, y) is var cover && (cover < 0.45f || cover > 0.55f))
                {
                    scene.InsideClips(clip, new Vector2(x + 0.5f, y + 0.5f)).Should().Be(cover > 0.5f, "at {0}, {1}", x, y);
                }
            }
        }
    }

    [Theory]
    [InlineData(CornerCurve.Continuous, false, 0, 1)]
    [InlineData(CornerCurve.Circular, false, 0, 2)]
    [InlineData(CornerCurve.Continuous, true, 0, 1)]
    [InlineData(CornerCurve.Continuous, false, 30, 1)]
    [InlineData(CornerCurve.Circular, true, 200, 2)]
    public void What_a_box_clips_is_pressed_only_where_it_shows_though_nothing_moves(CornerCurve curve, bool scrolls, float turn, float scale)
    {
        int heard = 0;
        Node Page() => On(Black, Div().Absolute().Left(40).Top(40).W(160).H(110).Rounded(50).CornerCurve(curve).Border(4).Transform(Transform.Rotate(turn))
            .Child(Div().SizeFull().Child(scrolls
                ? Div().SizeFull().Rounded(46).OverflowYScroll().Child(Div().W(152).H(400).FlexNone().Bg(White).OnClick(_ => heard++))
                : Div().SizeFull().Rounded(46).OverflowHidden().Child(Div().SizeFull().Bg(White).OnClick(_ => heard++)))));
        var px = Render(Page, scale);
        int side = (int)(Side * scale), wrong = 0, asked = 0;
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(Page, new Size(Side, Side), scale);
            w.Draw();
            for (int y = 1; y < side; y += 5)
            {
                for (int x = 1; x < side; x += 5)
                {
                    float cover = Cover(px, x, y, side);
                    if (cover is > 0.1f and < 0.9f)
                    {
                        continue;
                    }

                    heard = 0;
                    w.Click(new Point((x + 0.5f) / scale, (y + 0.5f) / scale));
                    asked++;
                    wrong += heard > 0 == cover > 0.5f ? 0 : 1;
                }
            }
        });
        asked.Should().BeGreaterThan(1500);
        wrong.Should().Be(0);
    }
}
