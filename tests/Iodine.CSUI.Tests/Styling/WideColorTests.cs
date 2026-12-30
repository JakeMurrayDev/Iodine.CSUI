using System.Numerics;
using System.Runtime.CompilerServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Colours sRGB doesn't have: how they are written, kept in styles, and moved between.</summary>
public class WideColorTests
{
    static readonly Rgba P3Red = Rgba.P3(1, 0, 0), P3Green = Rgba.P3(0, 1, 0);

    static void Near(Rgba expected, Rgba actual, float tolerance = 0.003f) =>
        (MathF.Abs(expected.R - actual.R) <= tolerance && MathF.Abs(expected.G - actual.G) <= tolerance
            && MathF.Abs(expected.B - actual.B) <= tolerance && MathF.Abs(expected.A - actual.A) <= tolerance).Should().BeTrue($"expected {expected}, got {actual}");

    [Fact]
    public void Display_p3s_primaries_lie_beyond_srgb_and_its_greys_are_srgbs()
    {
        Near(new Rgba(1.0930f, -0.2267f, -0.1501f, 1), P3Red);
        Near(new Rgba(-0.5116f, 1.0183f, -0.3107f, 1), P3Green);
        Near(new Rgba(0, 0, 1.0420f, 1), Rgba.P3(0, 0, 1));
        foreach (float grey in new[] { 0f, 0.02f, 0.5f, 1f })
        {
            Near(new Rgba(grey, grey, grey, 0.5f), Rgba.P3(grey, grey, grey, 0.5f), 0.0001f);
        }

        (P3Red.IsWide, Rgba.Hex(0xFF0000).IsWide, Rgba.P3(1, 1, 1).IsWide).Should().Be((true, false, false));
    }

    [Fact]
    public void A_color_made_brighter_keeps_the_proportions_of_its_light()
    {
        var orange = Rgba.Hex(0xFF9500);
        var bright = orange.Brighten(4);
        (WideColor.ToLinear(bright.R) / WideColor.ToLinear(orange.R)).Should().BeApproximately(4, 0.001f);
        (WideColor.ToLinear(bright.G) / WideColor.ToLinear(orange.G)).Should().BeApproximately(4, 0.001f);
        (bright.B, bright.A).Should().Be((0f, 1f));
        orange.Brighten(1).Should().Be(orange);
        WideColor.Brightness(Rgba.White.Brighten(3)).Should().BeApproximately(3, 0.001f);
        WideColor.Brightness(P3Red).Should().BeApproximately(1, 0.001f, "all of Display P3 is at most as bright as white");
    }

    [Fact]
    public void Every_color_of_srgb_packs_as_it_did_and_every_one_of_p3_comes_back_as_it_was()
    {
        for (uint v = 0; v < 256; v++)
        {
            Rgba.Hex(v << 16 | v << 8 | (255 - v), v / 255f).Pack(out bool wide).Should().Be(v | v << 8 | (255 - v) << 16 | v << 24);
            wide.Should().BeFalse();
        }

        var random = new Random(1);
        for (int i = 0; i < 20_000; i++)
        {
            var (r, g, b) = (random.Next(256) / 255f, random.Next(256) / 255f, random.Next(256) / 255f);
            var color = Rgba.P3(r, g, b);
            uint packed = color.Pack(out bool wide);
            var back = Rgba.Unpack(packed, wide);
            if (wide)
            {
                back.Pack(out bool again).Should().Be(packed);
                again.Should().BeTrue();
                Near(color, back, 0.0001f);
            }
            else
            {
                Near(color, back, 0.6f / 255);
            }
        }
    }

    [Fact]
    public void A_bright_color_packs_within_a_hundredth_and_stops_at_the_brightest_there_is()
    {
        foreach (float times in new[] { 1.5f, 2, 4, 8 })
        {
            var color = new Rgba(1, 0.8f, 0.3f, 0.5f).Brighten(times);
            Near(color, Rgba.Unpack(color.Pack(out bool wide), wide), 0.01f);
        }

        var most = Rgba.Unpack(Rgba.White.Brighten(1000).Pack(out bool w), w);
        Near(new Rgba(WideColor.Brightest, WideColor.Brightest, WideColor.Brightest, 1), most, 0.001f);
    }

    [Fact]
    public void Styles_keep_a_wide_color_wherever_they_hold_one_and_are_no_larger()
    {
        Unsafe.SizeOf<Gradient>().Should().Be(48);
        var shadow = new BoxShadow(P3Green, new Point(0, 2), 4, 0);
        var st = new Style
        {
            Background = P3Red,
            TextColor = P3Green,
            BorderTopColor = P3Red,
            BorderLeftColor = Rgba.Hex(0x336699),
            Shadows = new BoxShadows(shadow, shadow with { Color = Rgba.Hex(0x112233), Inset = true }),
        };
        (st.Background, st.TextColor).Should().Be((P3Red, P3Green));
        Near(P3Red, st.BorderTopColor!.Value, 0.0001f);
        Near(Rgba.Hex(0x336699), st.BorderLeftColor!.Value, 0.0001f);
        (st.BorderRightColor, st.BorderBottomColor).Should().Be((null, null));
        Near(P3Green, st.Shadows[0].Color, 0.0001f);
        Near(Rgba.Hex(0x112233), st.Shadows[1].Color, 0.0001f);
        (st.Shadows[0].Inset, st.Shadows[1].Inset).Should().Be((false, true));

        var gradient = Gradient.Linear(90, P3Red, Rgba.Hex(0x102030), P3Green);
        Near(P3Red, gradient[0].Color, 0.0001f);
        gradient[1].Color.Should().Be(Rgba.Hex(0x102030));
        Near(P3Green, gradient[2].Color, 0.0001f);
        gradient.Equals(Gradient.Linear(90, P3Red, Rgba.Hex(0x102030), P3Green)).Should().BeTrue();
        gradient.Equals(Gradient.Linear(90, Rgba.Hex(0xFF0000), Rgba.Hex(0x102030), P3Green)).Should().BeFalse();
    }

    static (Rgba Highest, Rgba Last) Bounce(Rgba from, Rgba to)
    {
        (Rgba, Rgba) result = default;
        var thread = new Thread(() =>
        {
            var d = Dispatcher.Current;
            d.UseManualTime();
            var color = new Animated<Rgba>(from);
            color.SpringTo(to, new SpringOptions(300, 6));
            var highest = from;
            for (int i = 0; i < 600; i++)
            {
                d.UseManualTime(d.Now + System.Diagnostics.Stopwatch.Frequency / 60);
                Animator.Current.Tick(d.Now);
                highest = color.Value.R > highest.R ? color.Value : highest;
            }

            result = (highest, color.Value);
        });
        thread.Start();
        thread.Join();
        return result;
    }

    [Fact]
    public void A_spring_between_srgbs_colors_stays_in_srgb_and_one_to_a_wide_color_reaches_it()
    {
        var (highest, last) = Bounce(Rgba.Hex(0x000000), Rgba.Hex(0xFF0000));
        highest.R.Should().Be(1);
        last.Should().Be(Rgba.Hex(0xFF0000));

        (highest, last) = Bounce(Rgba.Hex(0x000000), P3Red);
        highest.R.Should().BeGreaterThan(P3Red.R);
        Near(P3Red, last, 0.001f);
    }

    [Fact]
    public void A_transition_goes_through_wide_colors_only_to_or_from_one()
    {
        foreach (bool wide in new[] { false, true })
        {
            TestWindow.Run(() =>
            {
                using var w = new TestWindow(() =>
                {
                    var on = Signal(false);
                    return Div().SizeFull().Child(Div().Role(Role.Button).Label("Go").W(50).H(50)
                        .Bg(() => on.Value ? wide ? P3Red : Rgba.Hex(0xFF0000) : Rgba.Hex(0x200000))
                        .Transition(StyleProps.Background, 200, new Easing(0.3f, 2.5f, 0.5f, 1))
                        .OnClick(_ => on.Value = true));
                });
                w.Click(w.Get(Role.Button, "Go"));
                float highest = 0;
                for (int i = 0; i < 40; i++)
                {
                    w.Advance(TimeSpan.FromMilliseconds(10));
                    highest = MathF.Max(highest, w.Window.Scene.Quad(w.Window.Scene.QuadCount - 1).Background.R);
                }

                var last = w.Window.Scene.Quad(w.Window.Scene.QuadCount - 1).Background;
                Near(wide ? P3Red : Rgba.Hex(0xFF0000), last, 0.0001f);
                (highest > 1.0001f).Should().Be(wide);
            });
        }
    }

    [Fact]
    public void A_brightness_of_nothing_is_black_and_the_sign_of_a_channel_is_kept()
    {
        Rgba.White.Brighten(0).Should().Be(Rgba.Hex(0x000000));
        WideColor.FromLinear(WideColor.ToLinear(-0.2267f)).Should().BeApproximately(-0.2267f, 0.0001f);
        var there = new Vector3(0.3f, 0.6f, 0.1f);
        Vector3.Distance(there, WideColor.P3FromSrgb(WideColor.SrgbFromP3(there))).Should().BeLessThan(1e-5f);
    }
}
