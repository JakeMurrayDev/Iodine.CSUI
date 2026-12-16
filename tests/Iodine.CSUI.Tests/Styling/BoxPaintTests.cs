using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class BoxPaintTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba White = Rgba.Hex(0xFFFFFF), Black = Rgba.Hex(0x000000), Red = Rgba.Hex(0xFF0000),
        Green = Rgba.Hex(0x00FF00), Blue = Rgba.Hex(0x0000FF), Yellow = Rgba.Hex(0xFFFF00);

    static readonly Point Middle = new(50, 50), Away = new(190, 190);

    /// <summary>Draw a white window with a box whose corner is at (20, 20).</summary>
    void Show(Func<Node> box, Action<TestWindow> test, float scale = 2)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Bg(White).P(20).ItemsStart().Child(box()), new Size(200, 200), scale);
            test(w);
        });
    }

    static void ShouldShow(TestWindow w, params (Point At, Rgba Color)[] points)
    {
        var picture = w.Picture();
        foreach (var (at, color) in points)
        {
            picture.ColorAt(at).Should().Be(color, "that is what is drawn at {0}, {1}", at.X, at.Y);
        }
    }

    [Fact]
    public void A_gradient_a_state_changes_is_drawn()
    {
        Show(() => Div().Size(60).Bg(Gradient.Linear(90, Red, Red)).Hover(static s => s.Bg(Gradient.Linear(90, Blue, Blue, Blue))), w =>
        {
            ShouldShow(w, (Middle, Red));
            w.Hover(Middle);
            ShouldShow(w, (Middle, Blue));
            w.Hover(Away);
            ShouldShow(w, (Middle, Red));
        });
    }

    [Fact]
    public void A_gradient_a_state_adds_comes_and_goes()
    {
        Show(() => Div().Size(60).Bg(Red).Hover(static s => s.Bg(Gradient.Linear(90, Blue, Blue))), w =>
        {
            ShouldShow(w, (Middle, Red));
            w.Hover(Middle);
            ShouldShow(w, (Middle, Blue));
            w.Hover(Away);
            ShouldShow(w, (Middle, Red));
        });
    }

    [Fact]
    public void A_hover_background_covers_a_gradient_and_gives_it_back()
    {
        Show(() => Div().Size(60).Bg(Gradient.Linear(90, Red, Red)).HoverBg(Blue), w =>
        {
            ShouldShow(w, (Middle, Red));
            w.Hover(Middle);
            ShouldShow(w, (Middle, Blue));
            w.Hover(Away);
            ShouldShow(w, (Middle, Red));
        });
    }

    static readonly (Point At, Rgba Color)[] s_fourSides =
        [(new(50, 22), Red), (new(78, 50), Green), (new(50, 78), Blue), (new(22, 50), Yellow), (Middle, White)];

    [Fact]
    public void Each_side_of_a_border_has_its_own_colour()
    {
        Show(() => Div().Size(60).Border(4).BorderTColor(Red).BorderRColor(Green).BorderBColor(Blue).BorderLColor(Yellow), w =>
            ShouldShow(w, s_fourSides));
    }

    [Fact]
    public void Two_sides_meet_on_the_line_between_the_corners_of_the_border()
    {
        Show(() => Div().Size(80).BorderT(10).BorderL(20).BorderColor(Red).BorderLColor(Blue), w =>
            ShouldShow(w, (new(30, 23), Red), (new(22, 23), Blue), (new(37, 27), Red), (new(30, 27), Blue), (new(90, 25), Red), (new(25, 90), Blue)));
    }

    [Fact]
    public void One_side_has_a_border_in_its_own_colour()
    {
        Show(() => Div().Size(60).Bg(Green).BorderL(4).BorderColor(Red).BorderLColor(Blue), w =>
        {
            ShouldShow(w, (new(22, 50), Blue), (new(30, 50), Green));
            w.Window.LastStats.Quads.Should().BePositive();
        });
    }

    [Fact]
    public void A_colour_for_every_side_replaces_those_before_it_and_one_after_it_replaces_its_side()
    {
        Show(() => Div().Size(60).Border(4).BorderTColor(Blue).BorderColor(Red).BorderBColor(Green), w =>
            ShouldShow(w, (new(50, 22), Red), (new(78, 50), Red), (new(50, 78), Green), (new(22, 50), Red)));
    }

    [Fact]
    public void A_bound_side_colour_changes_in_the_kept_drawing()
    {
        var on = new Signal<Rgba>[1];
        Show(() =>
        {
            on[0] = Signal(Blue);
            return Div().Size(60).Border(4).BorderColor(Red).BorderBColor(() => on[0].Value);
        }, w =>
        {
            ShouldShow(w, (new(50, 78), Blue), (new(50, 22), Red));
            var painted = w.Window.Scene.Version;
            on[0].Value = Green;
            w.Draw();
            w.Window.Scene.Version.Should().Be(painted);
            ShouldShow(w, (new(50, 78), Green), (new(50, 22), Red));
            on[0].Value = Red;
            ShouldShow(w, (new(50, 78), Red), (new(50, 22), Red));
        });
    }

    [Fact]
    public void A_bound_colour_for_every_side_leaves_the_side_declared_after_it()
    {
        var all = new Signal<Rgba>[1];
        Show(() =>
        {
            all[0] = Signal(Red);
            return Div().Size(60).Border(4).BorderTColor(Yellow).BorderColor(() => all[0].Value).BorderBColor(Blue);
        }, w =>
        {
            ShouldShow(w, (new(50, 22), Red), (new(50, 78), Blue));
            all[0].Value = Green;
            ShouldShow(w, (new(50, 22), Green), (new(50, 78), Blue), (new(22, 50), Green));
        });
    }

    [Fact]
    public void A_state_changes_one_side()
    {
        Show(() => Div().Size(60).Border(4).BorderColor(Red).Hover(static s => s.BorderBColor(Blue)), w =>
        {
            w.Hover(Middle);
            ShouldShow(w, (new(50, 78), Blue), (new(50, 22), Red));
            w.Hover(Away);
            ShouldShow(w, (new(50, 78), Red), (new(50, 22), Red));
        });
    }

    [Theory]
    [InlineData(TextDirection.LeftToRight)]
    [InlineData(TextDirection.RightToLeft)]
    public void Start_and_end_colours_follow_the_reading_direction(TextDirection direction)
    {
        Show(() => Provide(ReadingDirection, direction, static () => Div().Size(60).Border(4).BorderColor(Red).BorderSColor(Blue).BorderEColor(() => Green)), w =>
        {
            bool ltr = direction == TextDirection.LeftToRight;
            ShouldShow(w, (new(22, 50), ltr ? Blue : Green), (new(78, 50), ltr ? Green : Blue));
        });
    }

    [Fact]
    public void A_border_the_background_shows_through_is_drawn_over_it()
    {
        Show(() => Div().Size(60).Bg(Blue).Border(4).BorderColor(Red.WithAlpha(0.2f)), w =>
            ShouldShow(w, (new(50, 22), Rgba.Hex(0x3300CC)), (Middle, Blue)));
    }

    [Fact]
    public void A_clear_side_shows_the_background()
    {
        Show(() => Div().Size(60).Bg(Green).Border(4).BorderColor(Rgba.Transparent).BorderBColor(Blue), w =>
            ShouldShow(w, (new(50, 22), Green), (new(50, 78), Blue)));
    }

    [Fact]
    public void A_side_colour_moves_in_a_transition_and_ends_where_it_was_sent()
    {
        Show(() => Div().Size(60).Border(4).BorderColor(Rgba.Transparent).Transition(StyleProps.BorderColor, 100)
            .Hover(static s => s.BorderBColor(Blue)), w =>
        {
            w.Hover(Middle).Advance(TimeSpan.FromMilliseconds(50));
            var half = w.Picture().ColorAt(new(50, 78));
            half.R.Should().BeInRange(0.05f, 0.95f);
            w.Advance(TimeSpan.FromMilliseconds(100));
            ShouldShow(w, (new(50, 78), Blue), (new(50, 22), White));
            w.Hover(Away).Advance(TimeSpan.FromMilliseconds(200));
            ShouldShow(w, (new(50, 78), White), (new(50, 22), White));
        });
    }

    [Fact]
    public void Sides_with_no_colour_of_their_own_move_with_the_border()
    {
        var all = new Signal<Rgba>[1];
        Show(() =>
        {
            all[0] = Signal(Red);
            return Div().Size(60).Border(4).BorderColor(() => all[0].Value).BorderBColor(Blue).Transition(StyleProps.BorderColor, 100);
        }, w =>
        {
            w.Draw();
            all[0].Value = Green;
            w.Draw().Advance(TimeSpan.FromMilliseconds(50));
            var picture = w.Picture();
            picture.ColorAt(new(50, 22)).Should().Be(picture.ColorAt(new(22, 50)));
            picture.ColorAt(new(50, 22)).R.Should().BeInRange(0.05f, 0.95f);
            all[0].Value = Yellow;
            w.Draw().Advance(TimeSpan.FromMilliseconds(200));
            ShouldShow(w, (new(50, 22), Yellow), (new(22, 50), Yellow), (new(50, 78), Blue));
        });
    }

    [Fact]
    public void Shadows_are_drawn_the_first_on_top()
    {
        Show(() => Div().Size(60).Bg(White).Shadow(new BoxShadow(Blue, default, 0, 4), new BoxShadow(Red, default, 0, 8)), w =>
        {
            ShouldShow(w, (new(18, 50), Blue), (new(14, 50), Red), (new(10, 50), White), (Middle, White));
            w.Window.LastStats.Shadows.Should().Be(2);
        });
    }

    [Fact]
    public void An_inset_shadow_is_drawn_inside_the_border_and_under_the_content()
    {
        Show(() => Div().Size(60).Bg(White).Border(4).BorderColor(Green).Shadow(new BoxShadow(Red, default, 0, 6, Inset: true))
            .Child(Div().Absolute().Top(0).Left(20).Size(10).Bg(Blue)), w =>
            ShouldShow(w, (new(22, 50), Green), (new(26, 50), Red), (new(32, 50), White), (new(74, 50), Red), (new(49, 27), Blue), (new(18, 50), White)));
    }

    [Fact]
    public void An_inset_shadow_moves_by_its_offset()
    {
        Show(() => Div().Size(60).Bg(White).Shadow(new BoxShadow(Red, new Point(0, 5), 0, 0, Inset: true)), w =>
            ShouldShow(w, (new(50, 22), Red), (new(50, 28), White), (new(22, 50), White), (new(50, 78), White)));
    }

    [Fact]
    public void A_ring_made_of_a_shadow_follows_the_corners_it_grew()
    {
        Show(() => Div().Size(60).Rounded(10).Bg(White).Shadow(new BoxShadow(Red, default, 0, 6)), w =>
            ShouldShow(w, (new(16, 50), Red), (new(15.5f, 15.5f), White), (new(21, 21), Red)));
    }

    [Fact]
    public void Shadows_come_and_go_in_a_transition()
    {
        Show(() => Div().Size(60).Bg(White).Transition(StyleProps.Shadow, 100)
            .Hover(static s => s.Shadow(new BoxShadow(Blue, default, 0, 4), new BoxShadow(Red, default, 0, 4, Inset: true))), w =>
        {
            w.Hover(Middle).Advance(TimeSpan.FromMilliseconds(50));
            w.Window.LastStats.Shadows.Should().Be(2);
            w.Advance(TimeSpan.FromMilliseconds(100));
            ShouldShow(w, (new(18, 50), Blue), (new(22, 50), Red), (new(26, 50), White));
            w.Hover(Away).Advance(TimeSpan.FromMilliseconds(200));
            ShouldShow(w, (new(18, 50), White), (new(22, 50), White));
            w.Window.LastStats.Shadows.Should().Be(0);
        });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25f)]
    [InlineData(2)]
    public void A_side_with_no_border_shows_none_where_its_edge_lies_between_pixels(float scale)
    {
        for (float off = 0; off < 1; off += 0.1f)
        {
            Show(() => Div().Absolute().Left(20 + off).Top(20 + off).W(60.3f).H(40.7f).Bg(White).BorderL(3).BorderColor(Black), w =>
            {
                var picture = w.Picture();
                for (float y = 18; y < 64; y += 0.5f)
                {
                    for (float x = 25; x < 84; x += 0.5f)
                    {
                        picture.ColorAt(new Point(x, y)).Should().Be(White, "{0}, {1} is past the border on the left of a box at {2}", x, y, 20 + off);
                    }
                }

                picture.ColorAt(new Point(21.9f + off, 40)).Should().Be(Black);
            }, scale);
        }
    }

    [Fact]
    public void A_thin_border_weighs_the_same_on_a_pixels_edge_and_inside_it()
    {
        foreach (float off in new[] { 0, 0.1f, 0.25f, 0.4f, 0.5f })
        {
            Show(() => Div().Absolute().Left(20).Top(20 + off).W(60).H(40).Bg(White).Border(0.5f).BorderColor(Black), w =>
            {
                var picture = w.Picture();
                float ink = 0;
                for (int y = 18; y < 24; y++)
                {
                    ink += 1 - picture.ColorAt(new Point(50, y + 0.5f)).R;
                }

                ink.Should().BeApproximately(0.5f, 0.02f, "a half-pixel line is half a pixel of ink at {0}", 20 + off);
            }, scale: 1);
        }
    }

    [Fact]
    public void A_box_takes_four_shadows_and_says_so()
    {
        var one = new BoxShadow(Red, new Point(1.5f, -2), 3, 4, Inset: true);
        var four = new BoxShadows(one, one with { Inset = false }, one, one);
        four.Count.Should().Be(BoxShadows.MaxCount);
        four[0].Should().Be(one);
        four[1].Inset.Should().BeFalse();
        default(BoxShadows).IsNone.Should().BeTrue();
        FluentActions.Invoking(() => new BoxShadows(one, one, one, one, one)).Should().Throw<ArgumentException>().WithMessage("*4 shadows*");
        FluentActions.Invoking(() => default(BoxShadows)[0]).Should().Throw<ArgumentOutOfRangeException>();
    }
}
