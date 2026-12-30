using System.Numerics;
using System.Runtime.ExceptionServices;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Steps easing, and style transitions: a property given a new value (by a state style, a binding, a theme or a
/// write) moves there over time through the cheapest path that draws it. Each test runs on a thread of its own
/// with manual time.
/// </summary>
public class TransitionTests
{
    static readonly Rgba Red = new(1, 0, 0, 1), Blue = new(0, 0, 1, 1), White = new(1, 1, 1, 1);

    static void Run(Action<Dispatcher> body)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var d = Dispatcher.Current;
                d.UseManualTime();
                body(d);
            }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 16 << 20);
        t.Start();
        t.Join();
        error?.Throw();
    }

    static WindowHostTests.RecordingHost NewHost() => new(TextSystem.CreateDefault());

    static void Advance(Dispatcher d, double ms) => d.UseManualTime(d.Now + (long)(ms * System.Diagnostics.Stopwatch.Frequency / 1000));

    /// <summary>The colour the node's quad is drawn with now (it is the scene's last quad).</summary>
    static Rgba Drawn(SignalWindow w) => w.Scene.Quad(w.Scene.QuadCount - 1).Background;

    static void Near(Rgba expected, Rgba actual, float tolerance = 0.02f) =>
        (MathF.Abs(expected.R - actual.R) <= tolerance && MathF.Abs(expected.G - actual.G) <= tolerance
            && MathF.Abs(expected.B - actual.B) <= tolerance && MathF.Abs(expected.A - actual.A) <= tolerance).Should().BeTrue($"expected {expected}, got {actual}");

    [Fact]
    public void Steps_jump_where_css_says()
    {
        var end = Easing.Steps(4);
        new[] { 0f, 0.24f, 0.25f, 0.99f, 1f }.Select(end.Evaluate).Should().Equal([0f, 0f, 0.25f, 0.75f, 1f]);
        var start = Easing.Steps(4, StepPosition.JumpStart);
        new[] { 0f, 0.25f, 0.8f, 1f }.Select(start.Evaluate).Should().Equal([0.25f, 0.5f, 1f, 1f]);
        var none = Easing.Steps(5, StepPosition.JumpNone);
        new[] { 0f, 0.2f, 0.79f, 1f }.Select(none.Evaluate).Should().Equal([0f, 0.25f, 0.75f, 1f]);
        var both = Easing.Steps(3, StepPosition.JumpBoth);
        new[] { 0f, 0.34f, 0.99f, 1f }.Select(both.Evaluate).Should().Equal([0.25f, 0.5f, 0.75f, 1f]);
        Easing.StepStart.Evaluate(0).Should().Be(1f);
        Easing.StepEnd.Evaluate(0.99f).Should().Be(0f);
        end.Evaluate(-1).Should().Be(0f);
        end.Should().Be(Easing.Steps(4));
        end.Should().NotBe(Easing.Steps(4, StepPosition.JumpStart));
        end.Should().NotBe(Easing.Linear);
        FluentActions.Invoking(() => Easing.Steps(0)).Should().ThrowExactly<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Easing.Steps(1, StepPosition.JumpNone)).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_hover_colour_moves_there_in_place_and_settles() => Run(d =>
    {
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(Red).Hover(s => s.Bg(Blue))
                .Transition(StyleProps.Background, 100, Easing.Linear)));
        w.Draw();
        int version = w.Scene.Version;
        w.Dispatch(new MouseMoveEvent(new Point(50, 30)));
        w.Draw();
        Near(Red, Drawn(w));
        w.IsDirty.Should().BeTrue();
        Advance(d, 50);
        w.Draw();
        Near(new Rgba(0.5f, 0, 0.5f, 1), Drawn(w));
        w.Scene.Version.Should().Be(version);
        Advance(d, 60);
        w.Draw();
        Drawn(w).Should().Be(Blue);
        box.Background.Should().Be(Blue);
        w.IsDirty.Should().BeFalse();
        w.Scene.Version.Should().Be(version);
    });

    [Fact]
    public void Leaving_half_way_turns_back_from_where_it_is_as_quickly_as_it_came() => Run(d =>
    {
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(Red).Hover(s => s.Bg(Blue))
                .Transition(StyleProps.Background, 100, Easing.Linear)));
        w.Draw();
        w.Dispatch(new MouseMoveEvent(new Point(50, 30)));
        w.Draw();
        Advance(d, 40);
        w.Draw();
        var there = Drawn(w);
        Near(new Rgba(0.6f, 0, 0.4f, 1), there);
        w.Dispatch(new MouseMoveEvent(new Point(500, 500)));
        w.Draw();
        Near(there, Drawn(w));
        Advance(d, 20);
        w.Draw();
        Near(new Rgba(0.8f, 0, 0.2f, 1), Drawn(w));
        Advance(d, 21);
        w.Draw();
        Drawn(w).Should().Be(Red);
        w.IsDirty.Should().BeFalse();
    });

    [Fact]
    public void A_binding_moves_and_a_value_written_before_the_first_draw_does_not() => Run(d =>
    {
        var color = Signal(Red);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(() => color.Value).Transition(StyleProps.Colors, 100, Easing.Linear)));
        color.Value = White;
        w.Draw();
        Drawn(w).Should().Be(White);
        w.IsDirty.Should().BeFalse();
        color.Value = Blue;
        w.Draw();
        Advance(d, 25);
        w.Draw();
        Near(new Rgba(0.75f, 0.75f, 1, 1), Drawn(w));
        color.Value = Red;
        w.Draw();
        var from = Drawn(w);
        Advance(d, 50);
        w.Draw();
        Near(new Rgba((from.R + 1) / 2, from.G / 2, from.B / 2, 1), Drawn(w));
        Advance(d, 60);
        w.Draw();
        Drawn(w).Should().Be(Red);
    });

    [Fact]
    public void A_value_written_on_the_frame_one_ends_starts_the_next() => Run(d =>
    {
        var color = Signal(Red);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(() => color.Value).Transition(StyleProps.Background, 100, Easing.Linear)));
        w.Draw();
        color.Value = Blue;
        w.Draw();
        Advance(d, 100);
        color.Value = Red;
        w.Draw();
        Advance(d, 50);
        w.Draw();
        Drawn(w).Should().NotBe(Blue);
        Advance(d, 60);
        w.Draw();
        Drawn(w).Should().Be(Red);
    });

    [Fact]
    public void A_transition_asked_for_again_takes_the_place_of_the_one_before() => Run(d =>
    {
        var speed = Signal(100);
        var on = Signal(false);
        Node box = default;
        var host = NewHost();
        using var w = SignalWindow.Mount(host, () => Div().SizeFull().Child(box = Div().W(50).H(50)
            .Transition(StyleProps.Colors | StyleProps.Opacity, 400)
            .Bind(() => speed.Value, static (n, ms) => n.Transition(StyleProps.Background, ms))
            .Bg(() => on.Value ? Blue : Red).Opacity(() => on.Value ? 0 : 1)));
        w.Draw();
        w.Draw();
        for (int i = 0; i < 200; i++)
        {
            speed.Value = 100 + i % 2;
            w.Draw();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 4096; i++)
        {
            speed.Value = 100 + i % 2;
            w.Draw();
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(4096 * 8, "none of those before is kept");
        speed.Value = 200;
        w.Draw();
        on.Value = true;
        w.Draw();
        Advance(d, 200);
        w.Draw();
        Near(Blue, Drawn(w));
        box.IsTransitioning().Should().BeTrue("its opacity takes the time asked for first");
        Advance(d, 200);
        w.Draw();
        box.IsTransitioning().Should().BeFalse();
    });

    [Fact]
    public void Leaving_during_the_delay_never_moves() => Run(d =>
    {
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(Red).Hover(s => s.Bg(Blue))
                .Transition(StyleProps.Background, TimeSpan.FromMilliseconds(100), Easing.Linear, TimeSpan.FromMilliseconds(50))));
        w.Draw();
        w.Dispatch(new MouseMoveEvent(new Point(50, 30)));
        w.Draw();
        Advance(d, 20);
        w.Dispatch(new MouseMoveEvent(new Point(500, 500)));
        w.Draw();
        for (int i = 0; i < 10; i++) { Advance(d, 20); w.Draw(); Drawn(w).Should().Be(Red); }
        w.IsDirty.Should().BeFalse();
    });

    [Fact]
    public void A_style_write_equal_to_what_shows_is_a_new_target_and_others_keep_going() => Run(d =>
    {
        var round = Signal(false);
        var pad = Signal(0f);
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(Red)
                .Bind(() => round.Value, static (n, v) => n.Rounded(v ? 20 : 0))
                .Bind(() => pad.Value, static (n, v) => n.P(v))
                .Transition(StyleProps.CornerRadii, TimeSpan.FromMilliseconds(100), Easing.Linear, TimeSpan.FromMilliseconds(50))));
        w.Draw();
        round.Value = true;
        w.Draw();
        Advance(d, 20);
        w.Draw();
        round.Value = false;
        w.Draw();
        Advance(d, 200);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().Be(0);
        round.Value = true;
        w.Draw();
        Advance(d, 100);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().BeApproximately(10, MathF.Pow(10, -3));
        pad.Value = 4;
        box.Style.CornerRadii.TopLeft.Should().Be(20);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().BeApproximately(10, MathF.Pow(10, -3));
        box.Style.Padding.Left.Should().Be(4);
        Advance(d, 25);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().BeApproximately(15, MathF.Pow(10, -3));
        Advance(d, 30);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().Be(20);
    });

    [Fact]
    public void A_property_not_listed_jumps_and_one_listed_moves_after_its_delay() => Run(d =>
    {
        var on = Signal(false);
        Node box = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            box = Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(Red).Border(2).BorderColor(() => on.Value ? Blue : Red)
                .Bind(() => on.Value, static (n, v) => n.Rounded(v ? 20 : 0))
                .Transition(StyleProps.CornerRadii, TimeSpan.FromMilliseconds(100), Easing.Linear, delay: TimeSpan.FromMilliseconds(50))));
        w.Draw();
        on.Value = true;
        w.Draw();
        box.Style.BorderColor.Should().Be(Blue);
        box.Style.CornerRadii.TopLeft.Should().Be(0);
        Advance(d, 40);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().Be(0);
        Advance(d, 60);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().BeApproximately(10, MathF.Pow(10, -3));
        (w.Scene.Quad(w.Scene.QuadCount - 1).CornerRadii.TopLeft / 2).Should().BeApproximately(10, MathF.Pow(10, -3));
        Advance(d, 100);
        w.Draw();
        box.Style.CornerRadii.TopLeft.Should().Be(20);
    });

    static float OpacityOf(Node n)
    {
        ref var e = ref n.Store.EffectsOf(n.Id);
        return System.Runtime.CompilerServices.Unsafe.IsNullRef(ref e) ? 1 : e.Opacity;
    }

    static Transform? TransformOf(Node n)
    {
        ref var e = ref n.Store.EffectsOf(n.Id);
        return System.Runtime.CompilerServices.Unsafe.IsNullRef(ref e) ? null : e.Transform;
    }

    [Fact]
    public void A_state_fades_and_scales_a_node_and_its_own_opacity_and_transform_come_back_after() => Run(d =>
    {
        Node card = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            card = Div().W(200).H(100).Bg(White).Opacity(0.8f).OnClick(_ => { })
                .Hover(s => s.Opacity(0.4f)).Active(s => s.Scale(0.9f))));
        w.Draw();
        OpacityOf(card).Should().Be(0.8f);
        w.Dispatch(new MouseMoveEvent(new Point(50, 30)));
        w.Draw();
        OpacityOf(card).Should().Be(0.4f);
        TransformOf(card).Should().BeNull();

        w.Dispatch(new MouseDownEvent(new Point(50, 30), MouseButton.Left));
        w.Draw();
        TransformOf(card).Should().Be(Transform.Scale(0.9f));
        card.Opacity(0.6f);
        w.Draw();
        OpacityOf(card).Should().Be(0.4f, "the hovered state holds its opacity while it lasts");

        w.Dispatch(new MouseUpEvent(new Point(50, 30), MouseButton.Left));
        w.Draw();
        TransformOf(card).Should().BeNull();
        w.Dispatch(new MouseMoveEvent(new Point(500, 500)));
        w.Draw();
        OpacityOf(card).Should().Be(0.6f, "the node's own opacity, written while hovered, shows once the state ends");
        w.Dispose();
    });

    [Fact]
    public void A_bound_opacity_is_the_base_a_state_overrides_and_a_transition_moves_between_them_in_place() => Run(d =>
    {
        var fade = Signal(1f);
        Node card = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            card = Div().W(200).H(100).Bg(White).Opacity(() => fade.Value)
                .Hover(s => s.Opacity(0.2f)).Transition(StyleProps.Opacity, 100, Easing.Linear)
                .Child(Div().W(50).H(20).Bg(Red))));
        w.Draw();
        w.Dispatch(new MouseMoveEvent(new Point(50, 30)));
        w.Draw();
        Advance(d, 50);
        int version = w.Scene.Version;
        w.Draw();
        w.Scene.Version.Should().Be(version, "the fade rewrites the layer, it doesn't repaint");
        int layer = (int)w.Scene.Quad(w.Scene.QuadCount - 1).Layer;
        w.Scene.LayerOpacity(layer).Should().BeApproximately(0.6f, MathF.Pow(10, -3));
        fade.Value = 0.5f;
        Advance(d, 60);
        w.Draw();
        w.Scene.LayerOpacity(layer).Should().BeApproximately(0.2f, MathF.Pow(10, -5));

        w.Dispatch(new MouseMoveEvent(new Point(500, 500)));
        w.Draw();
        Advance(d, 200);
        w.Draw();
        w.Scene.LayerOpacity(layer).Should().BeApproximately(0.5f, MathF.Pow(10, -5));
        w.Draw();
        w.IsDirty.Should().BeFalse();
        w.Dispose();
    });

    [Fact]
    public void Opacity_and_a_turn_move_their_layers_in_place() => Run(d =>
    {
        var on = Signal(false);
        Node card = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            card = Div().Absolute().Left(100).Top(100).W(200).H(100).Bg(White)
                .Opacity(() => on.Value ? 0.2f : 1f).Transform(() => on.Value ? Transform.Rotate(90) : Transform.Identity)
                .Transition(StyleProps.Opacity | StyleProps.Transform, 100, Easing.Linear)
                .Child(Div().W(50).H(20).Bg(Red))));
        w.Draw();
        on.Value = true;
        w.Draw();
        Advance(d, 50);
        int version = w.Scene.Version;
        w.Draw();
        w.Scene.Version.Should().Be(version);
        int layer = (int)w.Scene.Quad(w.Scene.QuadCount - 1).Layer;
        w.Scene.LayerOpacity(layer).Should().BeApproximately(0.6f, MathF.Pow(10, -3));
        var m = w.Scene.LayerLocalTransform(layer);
        MathF.Atan2(m.M12, m.M11).Should().BeApproximately(MathF.PI / 4, MathF.Pow(10, -3));
        MathF.Sqrt(m.M11 * m.M11 + m.M12 * m.M12).Should().BeApproximately(1, MathF.Pow(10, -3));
        Advance(d, 60);
        w.Draw();
        w.Scene.LayerOpacity(layer).Should().BeApproximately(0.2f, MathF.Pow(10, -5));
        m = w.Scene.LayerLocalTransform(layer);
        MathF.Atan2(m.M12, m.M11).Should().BeApproximately(MathF.PI / 2, MathF.Pow(10, -3));
        w.Draw();
        w.IsDirty.Should().BeFalse();
    });

    [Fact]
    public void A_turn_goes_the_short_way_round() => Run(d =>
    {
        var on = Signal(false);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Absolute().Left(100).Top(100).W(200).H(100).Bg(White)
                .Transform(() => Transform.Rotate(on.Value ? -170 : 170))
                .Transition(StyleProps.Transform, 100, Easing.Linear)));
        w.Draw();
        on.Value = true;
        w.Draw();
        Advance(d, 50);
        w.Draw();
        int layer = (int)w.Scene.Quad(w.Scene.QuadCount - 1).Layer;
        var m = w.Scene.LayerLocalTransform(layer);
        m.M11.Should().BeApproximately(-1, MathF.Pow(10, -3));
        m.M12.Should().BeApproximately(0, MathF.Pow(10, -3));
    });

    [Fact]
    public void Size_padding_and_gaps_move_by_laying_out_each_frame() => Run(d =>
    {
        var wide = Signal(false);
        Node box = default, row = default;
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            row = Div().Flex().Bind(() => wide.Value, static (n, v) => n.Gap(v ? 20 : 0)).Children(
                box = Div().H(40).Bg(Red).Bind(() => wide.Value, static (n, v) => n.W(v ? 200 : 100).P(v ? 10 : 0)),
                Div().W(10).H(10)).Transition(StyleProps.Gap, 100, Easing.Linear)));
        box.Transition(StyleProps.Width | StyleProps.Padding, 100, Easing.Linear);
        w.Draw();
        wide.Value = true;
        w.Draw();
        Advance(d, 50);
        w.Draw();
        var store = box.Store;
        store.Tree.Box(box.Id).Width.Should().BeApproximately(150, MathF.Pow(10, -2));
        box.Style.Padding.Left.Should().BeApproximately(5, MathF.Pow(10, -3));
        row.Style.ColumnGap.Should().BeApproximately(10, MathF.Pow(10, -3));
        Advance(d, 60);
        w.Draw();
        store.Tree.Box(box.Id).Width.Should().Be(200);
        row.Style.ColumnGap.Should().Be(20);
        box.StyleRef.Width = Length.Auto;
        w.Draw();
        box.Style.Width.IsAuto.Should().BeTrue();
    });

    [Fact]
    public void A_theme_switch_moves_token_colours() => Run(d =>
    {
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Child(
            Div().Absolute().Left(10).Top(10).W(100).H(40).Bg(t => t.Surface).Transition(StyleProps.Background, 100, Easing.Linear)));
        Themes.Mode = ThemeMode.Dark;
        try
        {
            w.Draw();
            var dark = Drawn(w);
            Themes.Mode = ThemeMode.Light;
            w.Draw();
            Near(dark, Drawn(w));
            Advance(d, 50);
            w.Draw();
            var light = Theme.Light.Surface;
            Near(new Rgba((dark.R + light.R) / 2, (dark.G + light.G) / 2, (dark.B + light.B) / 2, 1), Drawn(w));
        }
        finally { Themes.Mode = ThemeMode.System; }
    });

    [Fact]
    public void A_node_freed_while_moving_stops_moving() => Run(d =>
    {
        var show = Signal(true);
        var on = Signal(false);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull()
            .Show(() => show.Value, () => Div().W(100).H(40).Bg(() => on.Value ? Blue : Red).Transition(StyleProps.Background, 100)));
        w.Draw();
        on.Value = true;
        w.Draw();
        Advance(d, 10);
        w.Draw();
        UiStore.Current.TransitionsRunning.Should().Be(1);
        show.Value = false;
        w.Draw();
        Advance(d, 10);
        w.Draw();
        UiStore.Current.TransitionsRunning.Should().Be(0);
        w.IsDirty.Should().BeFalse();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Glass_and_frost_follow_corners_that_move(bool glass) => Run(d =>
    {
        var round = Signal(false);
        var w = SignalWindow.Mount(NewHost(), () => Div().SizeFull().Bg(Red).Child(
            (glass ? Div().Glass(new Glass()) : Div().BackdropBlur(10)).W(100).H(100).Rounded(10)
                .Transition(StyleProps.CornerRadii, 100, Easing.Linear)
                .State(NodeStates.Open, () => round.Value).When(NodeStates.Open, static s => s.Rounded(30))));
        w.Draw();
        Drawn().Should().Be(10);
        round.Value = true;
        w.Draw();
        Advance(d, 50);
        w.Draw();
        Drawn().Should().BeInRange(11, 29);
        Advance(d, 100);
        w.Draw();
        Drawn().Should().Be(30);

        float Drawn() => (glass ? w.Scene.SortedGlass[0].Shape : w.Scene.SortedBackdrops[0].Shape).CornerRadii.TopLeft / 2;
    });
}
