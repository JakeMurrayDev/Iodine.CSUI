using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using Silk.NET.WebGPU;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Corners of either kind in a window that shows more than sRGB, and the pipelines made for the two together.</summary>
public class WideCornerTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const int Side = 120;
    const float Headroom = 4;
    static readonly ScreenColors Phone = new(true, 8, 8);
    static readonly Rgba Black = Rgba.Hex(0x000000), White = Rgba.Hex(0xFFFFFF);

    GpuContext Gpu => gpu.Gpu ?? throw gpu.Missing();

    public static TheoryData<int, bool> SeedsAndCurves
    {
        get
        {
            var all = new TheoryData<int, bool>();
            foreach (var seed in FuzzSeeds.Range(40))
            {
                all.Add(seed.Data, false);
                all.Add(seed.Data, true);
            }

            return all;
        }
    }

    /// <summary>
    /// Whatever lies over whatever, a pixel is a mix of what was drawn: 8 bits would hide one that isn't, by cutting it off.
    /// The bounds are those of Display P3's colors at the headroom's light, in sRGB's channels.
    /// </summary>
    [Theory]
    [MemberData(nameof(SeedsAndCurves))]
    public unsafe void Bright_colors_stay_within_the_light_there_is_with_the_shortcuts_and_without(int seed, bool curves)
    {
        var text = TextSystem.CreateDefault();
        using var target = new OffscreenTarget(Gpu, (uint)PrimitiveScenes.Viewport.Width, (uint)PrimitiveScenes.Viewport.Height, SceneRenderer.WideFormat);
        using var quick = new SceneRenderer(Gpu, SceneRenderer.WideFormat, text, ranged: true) { Headroom = Headroom };
        using var full = new SceneRenderer(Gpu, SceneRenderer.WideFormat, text, shortcuts: false, ranged: true) { Headroom = Headroom };
        var scene = new Scene();
        PrimitiveScenes.Fill(scene, text, seed, curves, wide: true);
        scene.HasCurves.Should().Be(curves);

        var expected = Draw(full);
        var drawn = Draw(quick);

        float most = WideColor.FromLinear(1.225f * Headroom) + 0.005f, least = WideColor.FromLinear(-0.225f * Headroom) - 0.005f;
        int at = 0;
        while (at < drawn.Length && Fits(at))
        {
            at++;
        }

        at.Should().Be(drawn.Length, $"seed {seed} has {(at < drawn.Length ? drawn[at] : default)} for {(at < drawn.Length ? expected[at] : default)} at x = {at / 4 % target.Width}, y = {at / 4 / target.Width}");
        quick.Brightest.Should().BeGreaterThan(Headroom);

        bool Fits(int i)
        {
            float v = (float)drawn[i], full = (float)expected[i];
            return MathF.Abs(v - full) <= 0.006f && v >= (i % 4 == 3 ? 0 : least) && v <= (i % 4 == 3 ? 1.0005f : most);
        }

        Half[] Draw(SceneRenderer renderer)
        {
            renderer.Render(scene, target.Texture, target.View, wait: true).Errors.Should().Be(0);
            return target.ReadColors();
        }
    }

    static readonly Dictionary<string, Func<Rgba, Node>> s_kinds = new()
    {
        ["Box"] = static c => Box().Bg(c),
        ["Border"] = static c => Box().Border(7).BorderColor(c),
        ["Border over the same"] = static c => Box().Bg(c).Border(7).BorderColor(c),
        ["Border of four sides"] = static c => Box().Border(7).BorderColor(c).BorderTColor(c).BorderLColor(c),
        ["Ring"] = static c => Box().Outline(3, 2, c),
        ["Shadow"] = static c => Box().Shadow(new BoxShadow(c, new Point(3, 4), 12, 2)),
        ["Sharp shadow"] = static c => Box().Shadow(new BoxShadow(c, default, 0, 6)),
        ["Inset shadow"] = static c => Box().Shadow(new BoxShadow(c, new Point(2, 3), 10, 4, Inset: true)),
        ["Gradient"] = static c => Box().Bg(Gradient.Linear(90, c, c)),
        ["Clip"] = static c => Box().OverflowHidden().Child(Div().SizeFull().Bg(c)),
        ["Turned clip"] = static c => Box().Transform(Transform.Rotate(20)).OverflowHidden().Child(Div().SizeFull().Bg(c)),
        ["Faded"] = static c => Box().Opacity(0.5f).Bg(c),
        ["Photo"] = static c => Image(Filled(c)).Absolute().Left(20).Top(20).W(80).H(70).Rounded(28),
        ["Turned photo"] = static c => Image(Filled(c)).Absolute().Left(20).Top(20).W(80).H(70).Rounded(28).Transform(Transform.Rotate(30)),
    };

    static Node Box() => Div().Absolute().Left(20).Top(20).W(80).H(70).Rounded(28);

    static ImageData Filled(Rgba color)
    {
        var colors = new Rgba[16 * 16];
        colors.AsSpan().Fill(color);
        return ImageData.FromColors(16, 16, colors);
    }

    public static TheoryData<string, CornerCurve> Kinds()
    {
        var all = new TheoryData<string, CornerCurve>();
        foreach (var kind in s_kinds.Keys)
        {
            all.Add(kind, CornerCurve.Circular);
            all.Add(kind, CornerCurve.Continuous);
        }

        return all;
    }

    /// <summary>
    /// An edge covers as much of a pixel whatever the color, so over black each channel is white's times the color's: above
    /// white, and below nothing for a red sRGB doesn't have.
    /// </summary>
    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_color_beyond_srgb_has_the_same_edges_as_white(string kind, CornerCurve curve)
    {
        var white = Drawn(White);
        int edges = 0;
        for (int i = 0; i < white.Length; i += 4)
        {
            edges += (float)white[i] is > 0.1f and < 0.9f ? 1 : 0;
        }

        edges.Should().BeGreaterThan(40);
        foreach (var color in new[] { White.Brighten(4), Rgba.P3(1, 0, 0), Rgba.P3(1, 0.5f, 0).Brighten(3) })
        {
            var drawn = Drawn(color);
            float worst = 0;
            for (int i = 0; i < white.Length; i += 4)
            {
                float cover = (float)white[i];
                worst = MathF.Max(worst, MathF.Abs((float)drawn[i] - cover * color.R));
                worst = MathF.Max(worst, MathF.Abs((float)drawn[i + 1] - cover * color.G));
                worst = MathF.Max(worst, MathF.Abs((float)drawn[i + 2] - cover * color.B));
            }

            worst.Should().BeLessThan(0.015f, $"it is {color}");
        }

        Half[] Drawn(Rgba color) => Colors(() => Div().SizeFull().Bg(Black).CornerCurve(curve).Child(s_kinds[kind](color)));
    }

    Half[] Colors(Func<Node> page) => TestWindow.Run(() =>
    {
        using var host = new HeadlessHost(Gpu, TextSystem.CreateDefault(), new Size(Side, Side), 1) { ColorRange = ColorRange.High, ScreenColors = Phone };
        using var w = SignalWindow.Mount(host, page);
        w.Draw();
        return host.ReadColors();
    });

    [Theory]
    [InlineData(CornerCurve.Circular)]
    [InlineData(CornerCurve.Continuous)]
    public void A_blur_of_one_light_is_that_light_and_glass_over_it_ends_in_it_without_a_gap(CornerCurve curve)
    {
        var light = White.Brighten(4);
        var blurred = Colors(() => Div().SizeFull().Bg(light).CornerCurve(curve).Child(Box().BackdropBlur(8)));
        var glazed = Colors(() => Div().SizeFull().Bg(light).CornerCurve(curve).Child(Box().Glass()));
        int inside = 0;
        for (int i = 0; i < blurred.Length; i++)
        {
            float full = i % 4 == 3 ? 1 : light.R;
            ((float)blurred[i]).Should().BeApproximately(full, 0.005f);
            float glass = (float)glazed[i];
            (glass >= (i % 4 == 3 ? 0.999f : 0) && glass <= full + 0.005f).Should().BeTrue($"it was {glass}");
            inside += i % 4 == 0 && glass <= 1.001f ? 1 : 0;
        }

        inside.Should().BeInRange(70 * 80 - 900, 70 * 80);
    }

    static readonly (TextureFormat Format, bool Ranged)[] s_targets =
        [(OffscreenTarget.Format, false), (OffscreenTarget.Format, true), (SceneRenderer.WideFormat, true)];

    /// <summary>The sets of pipelines a context has made, once the threads that make some of them are done.</summary>
    static string Sets(GpuContext context, TextSystem text, string expected)
    {
        SpinWait.SpinUntil(() => Sets(context, text, whole: true) == expected, TimeSpan.FromSeconds(20));
        return Sets(context, text, whole: false);
    }

    static string Sets(GpuContext context, TextSystem text, bool whole)
    {
        var kinds = new[] { PipelineKind.Quad, PipelineKind.Sprite, PipelineKind.Shadow, PipelineKind.Image, PipelineKind.ColorSprite, PipelineKind.Backdrop };
        bool subpixel = text.Atlas.BytesPerPixel == 4;
        var made = new List<string>();
        foreach (var (format, ranged) in s_targets)
        {
            var pipelines = context.Pipelines(format, subpixel, shortcuts: true, ranged);
            foreach (bool curves in new[] { false, true })
            {
                if (whole ? kinds.All(k => pipelines.Has(k, curves)) : kinds.Any(k => pipelines.Has(k, curves)))
                {
                    made.Add($"{(format == SceneRenderer.WideFormat ? "wide" : ranged ? "ranged" : "plain")}{(curves ? ", curved" : "")}");
                }
            }
        }

        return string.Join("; ", made);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_window_makes_the_pipelines_for_what_it_shows_as_it_first_shows_it_on_a_new_device_too(bool ahead) => TestWindow.Run(() =>
    {
        _ = Gpu;
        using var context = GpuContext.CreateHeadless();
        context.MakesAhead = ahead;
        var text = TextSystem.CreateDefault();
        using var host = new HeadlessHost(context, text, new Size(Side, Side), 1) { ColorRange = ColorRange.High, ScreenColors = Phone };
        (Themes.LightTheme, Themes.Mode) = (Theme.Light with { CornerCurve = CornerCurve.Continuous }, ThemeMode.Light);
        using var w = SignalWindow.Mount(host, () => Div().SizeFull().Bg(White).Children(
            Box().Bg(Rgba.P3(1, 0, 0)).Border(3).BorderColor(White.Brighten(3)).ShadowLg(), Div().Absolute().Left(40).Top(40).Size(50).Rounded(14).BackdropBlur(4)));
        Made(ahead ? "wide, curved" : "");
        w.Draw();
        Made("wide, curved");
        var wide = host.ReadColors();

        host.ColorRange = ColorRange.Standard;
        w.Draw();
        Made("plain, curved; wide, curved");
        var plain = host.ReadPixels();

        host.ScreenColors = ScreenColors.Standard;
        host.ColorRange = ColorRange.High;
        w.Draw();
        Made("plain, curved; ranged, curved; wide, curved");

        context.Lose(GpuLossReason.Unknown, "Lost on purpose.");
        host.ScreenColors = Phone;
        w.Draw();
        Made("wide, curved");
        host.ReadColors().Should().Equal(wide);
        host.ColorRange = ColorRange.Standard;
        w.Draw();
        host.ReadPixels().Should().Equal(plain);
        context.ErrorCount.Should().Be(0);

        void Made(string sets) => Sets(context, text, sets).Should().Be(sets);
    });
}
