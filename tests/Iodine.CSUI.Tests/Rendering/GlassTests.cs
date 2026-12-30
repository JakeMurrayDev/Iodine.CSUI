using System.Runtime.InteropServices;

using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Glass the framework draws: what it shows of what is under it, how pieces join, and what a press does to it.</summary>
public class GlassTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba Black = Rgba.Hex(0x000000), White = Rgba.Hex(0xFFFFFF);

    byte[] Render(Func<Node> app, int width = 200, int height = 100, Action<SignalWindow>? then = null)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        byte[]? pixels = null;
        TestWindow.Run(() =>
        {
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(width, height), 1f);
            using var w = SignalWindow.Mount(host, app);
            w.Draw();
            then?.Invoke(w);
            pixels = host.ReadPixels();
        });
        return pixels!;
    }

    static (int R, int G, int B) At(byte[] px, int x, int y, int width = 200)
    {
        int at = (y * width + x) * 4;
        return (px[at], px[at + 1], px[at + 2]);
    }

    static Node Over(Rgba under, params ReadOnlySpan<Node> glass) => Div().SizeFull().Bg(under).Children(glass);

    static Node Halves(params ReadOnlySpan<Node> over) => Div().SizeFull().Children(
        [Div().Absolute().Left(0).Top(0).W(100).H(100).Bg(Black), Div().Absolute().Left(100).Top(0).W(100).H(100).Bg(White), .. over]);

    static Node Bar(Glass glass) => Div().Absolute().Left(20).Top(18).W(160).H(64).Rounded(32).Glass(glass);

    static Node Under(Theme theme, Func<Node> content) => ProvideTheme(() => theme, content);

    /// <summary>What the system's own glass was measured to show, 64 px high, in the middle over a flat grey.</summary>
    [Theory]
    [InlineData(GlassVariant.Regular, false, 0x00, 133)]
    [InlineData(GlassVariant.Regular, false, 0x40, 164)]
    [InlineData(GlassVariant.Regular, false, 0x80, 195)]
    [InlineData(GlassVariant.Regular, false, 0xBF, 225)]
    [InlineData(GlassVariant.Regular, false, 0xFF, 253)]
    [InlineData(GlassVariant.Regular, true, 0x00, 32)]
    [InlineData(GlassVariant.Regular, true, 0x40, 89)]
    [InlineData(GlassVariant.Regular, true, 0x80, 134)]
    [InlineData(GlassVariant.Regular, true, 0xBF, 166)]
    [InlineData(GlassVariant.Regular, true, 0xFF, 185)]
    [InlineData(GlassVariant.Clear, false, 0x80, 154)]
    [InlineData(GlassVariant.Clear, true, 0x80, 154)]
    public void The_middle_takes_the_tone_the_systems_own_does(GlassVariant variant, bool dark, int grey, int expected)
    {
        var under = Rgba.Hex((uint)(grey * 0x010101));
        var px = Render(() => Under(dark ? Theme.Dark : Theme.Light, () => Over(under, Bar(new Glass { Variant = variant }))));
        At(px, 100, 50).R.Should().BeCloseTo(expected, 3);
        At(px, 100, 5).R.Should().BeCloseTo(grey, 1, "above the glass nothing changes");
    }

    [Fact]
    public void Dark_writing_can_be_read_on_light_glass_and_light_writing_on_dark_glass_over_anything()
    {
        static double Contrast(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        static double Linear(int v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        foreach (int grey in (ReadOnlySpan<int>)[0, 0x40, 0x80, 0xC0, 0xFF])
        {
            var under = Rgba.Hex((uint)(grey * 0x010101));
            int light = At(Render(() => Under(Theme.Light, () => Over(under, Bar(Glass.Regular)))), 100, 50).R;
            Contrast(Linear(light), 0).Should().BeGreaterThan(4.5, $"black on light glass over grey {grey}");
            int dark = At(Render(() => Under(Theme.Dark, () => Over(under, Div().Absolute().Left(0).Top(0).W(200).H(200).Glass())), 200, 200), 100, 100).R;
            Contrast(1, Linear(dark)).Should().BeGreaterThan(3, $"white on large dark glass over grey {grey}");
        }
    }

    [Fact]
    public void The_rim_bends_what_is_further_in_and_the_middle_shows_what_is_under_it()
    {
        var px = Render(() => Div().SizeFull().Bg(White).Children(
            Div().Absolute().Left(0).Top(0).W(200).H(40).Bg(Black), Bar(Glass.Clear)));
        At(px, 100, 30).R.Should().BeLessThan(70, "over the black, well inside, the glass shows black");
        At(px, 100, 70).R.Should().BeGreaterThan(200, "and white over the white");
        At(px, 100, 19).R.Should().BeGreaterThan(180, "a pixel in at the top the rim shows the white from further in, though black lies under it");
    }

    [Fact]
    public void Light_runs_along_its_top_and_bottom_edge_and_not_its_sides()
    {
        var px = Render(() => Under(Theme.Dark, () => Over(Rgba.Hex(0x808080), Div().Absolute().Left(40).Top(10).W(120).H(80).Rounded(20).Glass())));
        int middle = At(px, 100, 50).R;
        At(px, 100, 10).R.Should().BeGreaterThan(middle + 25, "the top edge is lit");
        At(px, 100, 89).R.Should().BeGreaterThan(middle + 25, "and the bottom edge");
        At(px, 40, 50).R.Should().BeLessThan(middle + 5, "but not a side");
    }

    [Fact]
    public void Regular_glass_casts_a_shadow_below_it_and_clear_glass_none()
    {
        static Node Card(Glass glass) => Over(White, Div().Absolute().Left(50).Top(20).W(200).H(200).Rounded(30).Glass(glass));
        At(Render(() => Card(Glass.Regular), 300, 260), 150, 226, 300).R.Should().BeInRange(225, 246);
        At(Render(() => Card(Glass.Clear), 300, 260), 150, 226, 300).R.Should().Be(255);
    }

    [Fact]
    public void Pieces_of_a_group_flow_together_as_they_come_near_and_apart_again()
    {
        static Node Two(float gap, bool group)
        {
            var holder = Div().Absolute().Left(0).Top(0).W(200).H(100).Children(
                Div().Absolute().Left(100 - gap / 2 - 60).Top(20).Size(60).Rounded(30).Glass(),
                Div().Absolute().Left(100 + gap / 2).Top(20).Size(60).Rounded(30).Glass());
            return Over(Black, group ? holder.GlassGroup(40) : holder);
        }

        At(Render(() => Two(12, group: true)), 100, 50).R.Should().BeGreaterThan(100, "at 12 px of a spacing of 40 there is a neck between them");
        At(Render(() => Two(30, group: true)), 100, 50).R.Should().BeLessThan(5, "at 30 px there is none");
        At(Render(() => Two(12, group: false)), 100, 50).R.Should().BeLessThan(5, "and two that aren't in a group stay apart");
    }

    [Fact]
    public void Overlapping_pieces_of_a_group_are_one_and_show_nothing_of_each_other()
    {
        static Node Two(bool group)
        {
            var holder = Div().Absolute().Left(0).Top(0).W(200).H(100).Children(
                Div().Absolute().Left(20).Top(18).W(100).H(64).Rounded(32).Glass(),
                Div().Absolute().Left(80).Top(18).W(100).H(64).Rounded(32).Glass());
            return Over(Rgba.Hex(0x404040), group ? holder.GlassGroup(20) : holder);
        }

        int alone = At(Render(() => Over(Rgba.Hex(0x404040), Bar(Glass.Regular))), 100, 50).R;
        At(Render(() => Two(group: true)), 100, 50).R.Should().BeCloseTo(alone, 2);
        At(Render(() => Two(group: false)), 100, 50).R.Should().BeGreaterThan(alone + 20, "out of a group the second is glass over glass");
    }

    [Fact]
    public void What_a_group_holds_is_drawn_over_all_of_its_glass()
    {
        var px = Render(() => Over(White, Div().Absolute().Left(0).Top(0).W(200).H(100).GlassGroup(20).Children(
            Div().Absolute().Left(20).Top(18).W(100).H(64).Rounded(32).Glass().Child(Div().Absolute().Left(70).Top(22).Size(20).Bg(Black)),
            Div().Absolute().Left(80).Top(18).W(100).H(64).Rounded(32).Glass())));
        At(px, 100, 50).R.Should().BeLessThan(3, "what the first piece holds isn't under the second");
    }

    [Fact]
    public void A_tint_covers_it_by_its_alpha()
    {
        var blue = Rgba.Hex(0x0088FF);
        var (r, g, b) = At(Render(() => Over(White, Bar(new Glass { Tint = blue }))), 100, 50);
        r.Should().BeLessThan(6);
        g.Should().BeCloseTo(136, 5);
        b.Should().BeGreaterThan(250);
        At(Render(() => Over(White, Bar(new Glass { Tint = blue.WithAlpha(0.5f) }))), 100, 50).R.Should().BeCloseTo(127, 5);
    }

    [Fact]
    public void Opacity_clips_and_transforms_act_on_it_as_on_anything()
    {
        int full = At(Render(() => Over(Black, Bar(Glass.Regular))), 100, 50).R;
        At(Render(() => Over(Black, Bar(Glass.Regular).Opacity(0.5f))), 100, 50).R.Should().BeCloseTo(full / 2, 2);
        var clipped = Render(() => Over(Black, Div().Absolute().Left(0).Top(0).W(100).H(100).OverflowHidden().Child(Bar(Glass.Regular))));
        At(clipped, 95, 50).R.Should().BeCloseTo(full, 2);
        At(clipped, 105, 50).R.Should().BeLessThan(3, "outside the clip it isn't drawn");
        var turned = Render(() => Over(Black, Div().Absolute().Left(20).Top(34).W(160).H(32).Rounded(16).Glass().Transform(Transform.Rotate(90))));
        At(turned, 100, 5).R.Should().BeGreaterThan(100, "turned upright it reaches the window's top");
        At(turned, 30, 50).R.Should().BeLessThan(3, "and no longer its sides");
    }

    [Fact]
    public void With_less_transparency_it_shows_nothing_of_what_is_under_it()
    {
        TestWindow.Run(() =>
        {
            Preferences.ReduceTransparency = true;
            var px = Pixels(() => Halves(Bar(Glass.Clear)));
            At(px, 60, 50).Should().Be(At(px, 140, 50));
            At(px, 60, 50).R.Should().BeGreaterThan(235);
        });
    }

    [Fact]
    public void With_more_contrast_it_has_a_border()
    {
        static Node Card() => Over(Rgba.Hex(0x808080), Div().Absolute().Left(40).Top(10).W(120).H(80).Rounded(20).Glass());
        TestWindow.Run(() =>
        {
            int plain = At(Pixels(Card), 40, 50).R;
            Preferences.IncreaseContrast = true;
            At(Pixels(Card), 40, 50).R.Should().BeLessThan(plain - 60);
            At(Pixels(Card), 100, 50).R.Should().BeGreaterThan(235, "and its surface is stronger");
        });
    }

    byte[] Pixels(Func<Node> app)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(200, 100), 1f);
        using var w = SignalWindow.Mount(host, app);
        w.Draw();
        return host.ReadPixels();
    }

    [Fact]
    public void Glass_apart_from_other_glass_is_drawn_in_one_batch_and_glass_over_glass_after_it()
    {
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Bg(White).Children(
                Div().Absolute().Left(0).Top(0).Size(40).Glass(),
                Div().Absolute().Left(300).Top(0).Size(40).Glass(),
                Div().Absolute().Left(0).Top(300).Size(200).Glass().Child(Div().Size(20).Glass())), new Size(800, 600));
            w.Window.Draw();
            w.Window.Scene.Batches.Where(b => b.Kind == PrimitiveKind.Glass).Select(b => b.Count).Should().Equal([3, 1]);
        });
    }

    [Fact]
    public void A_piece_of_glass_is_restyled_in_place_when_its_tint_changes()
    {
        TestWindow.Run(() =>
        {
            var on = Signal(false);
            using var w = new TestWindow(() => Over(White, Bar(default).Glass(() => new Glass { Tint = on.Value ? Black : null })));
            w.Window.Draw();
            int version = w.Window.Scene.Version;
            on.Value = true;
            w.Window.Draw();
            w.Window.Scene.Version.Should().Be(version);
            w.Window.Scene.SortedGlass[0].Tint.Should().Be(Black);
        });
    }

    [Fact]
    public void It_is_light_or_dark_as_its_theme_is_and_follows_the_persons_settings()
    {
        TestWindow.Run(() =>
        {
            var dark = Signal(false);
            using var w = new TestWindow(() => ProvideTheme(() => dark.Value ? Theme.Dark : Theme.Light, () => Over(White, Bar(Glass.Clear))));
            GlassLook Look()
            {
                w.Window.Draw();
                return w.Window.Scene.SortedGlass[0].Look;
            }

            Look().Should().Be(GlassLook.Clear);
            dark.Value = true;
            Look().Should().Be(GlassLook.Clear | GlassLook.Dark);
            Preferences.ReduceTransparency = true;
            Look().Should().Be(GlassLook.Solid | GlassLook.Dark);
            Preferences.ReduceTransparency = false;
            Preferences.IncreaseContrast = true;
            Look().Should().Be(GlassLook.Contrast | GlassLook.Dark);
        });
    }

    static float Width(TestWindow w, Node n)
    {
        w.Window.Draw();
        ref readonly var glass = ref w.Window.Scene.SortedGlass[0];
        return glass.Shape.Bounds.Width / 2 * w.Window.Scene.Layers[glass.Shape.Layer].Transform.M11;
    }

    static readonly TimeSpan s_moment = TimeSpan.FromMilliseconds(200), s_while = TimeSpan.FromSeconds(1);

    [Fact]
    public void Interactive_glass_swells_under_a_press_past_its_size_and_settles_when_it_is_let_go()
    {
        TestWindow.Run(() =>
        {
            Node button = default;
            using var w = new TestWindow(() => Over(White, button = Div().Absolute().Left(100).Top(100).Size(44).Rounded(22).Glass(Glass.Regular with { Interactive = true })));
            Width(w, button).Should().Be(44);
            int version = w.Window.Scene.Version;
            w.Press(button);
            w.Advance(s_moment);
            Width(w, button).Should().BeInRange(60, 62, "a fifth of a second in it is a little past its size");
            w.Window.Scene.SortedGlass[0].Glow.Strength.Should().BeGreaterThan(1);
            w.Advance(s_while);
            Width(w, button).Should().BeApproximately(44 * 1.36f, 0.1f);
            w.Release();
            w.Advance(s_while);
            Width(w, button).Should().Be(44);
            w.Window.Scene.SortedGlass[0].Glow.Strength.Should().Be(0);
            w.Window.Scene.Version.Should().BeLessThanOrEqualTo(version + 3, "only its layer coming and going repaints");
        });
    }

    /// <summary>Glass that stops answering while it is pressed: nothing told it that the press was over, and it stayed as it was.</summary>
    [Theory]
    [InlineData("disabled")]
    [InlineData("around it disabled")]
    [InlineData("no glass")]
    [InlineData("not interactive")]
    public void Pressed_glass_that_stops_answering_settles_at_once_and_stays_so(string how)
    {
        TestWindow.Run(() =>
        {
            Node button = default;
            var over = Signal(false);
            var answers = Glass.Regular with { Interactive = true };
            using var w = new TestWindow(() => Over(White, Div().SizeFull().Disabled(() => over.Value && how == "around it disabled").Child(
                button = Div().Absolute().Left(100).Top(100).Size(44).Rounded(22).Disabled(() => over.Value && how == "disabled")
                    .Glass(() => !over.Value ? answers : how switch { "no glass" => null, "not interactive" => Glass.Regular, _ => answers }).Child(Div().Size(10).Bg(Black)))));
            w.Press(button);
            w.Advance(s_while);
            Grown(w).Should().BeGreaterThan(1.3f);
            over.Value = true;
            w.Draw();
            w.Advance(s_while);
            Grown(w).Should().Be(1);
            w.Release();
            w.Advance(s_while);
            Grown(w).Should().Be(1);

            over.Value = false;
            w.Draw();
            w.Advance(s_while);
            Grown(w).Should().Be(1, "the press was over long before it answers again");
            w.Window.Scene.SortedGlass[0].Glow.Strength.Should().Be(0);
            w.Press(button);
            w.Advance(s_while);
            Grown(w).Should().BeGreaterThan(1.3f);
        });

        static float Grown(TestWindow w)
        {
            var scene = w.Window.Scene;
            return scene.Layers[scene.SortedQuads[..scene.QuadCount].ToArray().Single(static q => q.Background == Black).Layer].Transform.M11;
        }
    }

    [Fact]
    public void A_large_piece_swells_by_as_many_pixels_and_less_of_its_size()
    {
        TestWindow.Run(() =>
        {
            Node bar = default;
            using var w = new TestWindow(() => Over(White, bar = Div().Absolute().Left(100).Top(100).W(200).H(64).Rounded(32).Glass(Glass.Regular with { Interactive = true })));
            w.Press(bar);
            w.Advance(s_while);
            Width(w, bar).Should().BeApproximately(212.5f, 0.2f);
        });
    }

    [Fact]
    public void With_less_motion_a_press_lights_it_and_moves_nothing()
    {
        TestWindow.Run(() =>
        {
            Node button = default;
            using var w = new TestWindow(() => Over(White, button = Div().Absolute().Left(100).Top(100).Size(44).Rounded(22).Glass(Glass.Regular with { Interactive = true })));
            Preferences.ReduceMotion = true;
            w.Press(button);
            w.Advance(s_while);
            Width(w, button).Should().Be(44);
            w.Window.Scene.SortedGlass[0].Glow.Strength.Should().BeApproximately(1, 0.01f);
        });
    }

    [Fact]
    public void Glass_that_isnt_interactive_answers_no_press()
    {
        TestWindow.Run(() =>
        {
            Node bar = default;
            using var w = new TestWindow(() => Over(White, bar = Bar(Glass.Regular)));
            w.Window.Draw();
            int version = w.Window.Scene.Version;
            w.Press(bar);
            w.Advance(s_while);
            w.Window.Scene.Version.Should().Be(version);
            Width(w, bar).Should().Be(160);
        });
    }

    [Fact]
    public void Incremental_frames_with_glass_match_full_repaints_pixel_for_pixel()
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() => Bench.GlassVerification.Run(gpu.Gpu, TextSystem.CreateDefault(), 2));
    }

    [Fact]
    public void What_the_shader_reads_is_a_quad() => Marshal.SizeOf<GlassPrim>().Should().Be(Marshal.SizeOf<QuadPrim>());
}
