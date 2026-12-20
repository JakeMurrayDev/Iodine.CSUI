using Iodine.CSUI;

using C = Iodine.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class MotionPage
{
    enum Motion { Linear, Ease, EaseIn, EaseOut, EaseInOut, Overshoot, Steps, Spring, Gentle, Wobbly, Stiff }

    static readonly Easing Overshoot = new(0.34f, 1.56f, 0.64f, 1);

    static Easing CurveOf(Motion m) => m switch
    {
        Motion.Linear => Easing.Linear,
        Motion.EaseIn => Easing.EaseIn,
        Motion.EaseOut => Easing.EaseOut,
        Motion.EaseInOut => Easing.EaseInOut,
        Motion.Overshoot => Overshoot,
        Motion.Steps => Easing.Steps(6),
        _ => Easing.Ease,
    };

    static bool IsSpring(Motion m) => m >= Motion.Spring;

    public static Node Build(PlaygroundApp app) => Kit.Page("Motion",
        "Animated values move to a target along a curve or as a spring, and bindings that read them follow every " +
        "frame. Style transitions move a property whatever changed it. While anything moves the window asks for " +
        "frames; once all stop it sleeps.",
        Curves(), Transitions(), Appearing(), Timers());

    static Node Curves()
    {
        var motion = Signal(Motion.Ease);
        var duration = Signal(600.0);
        var x = Animated(0f);
        var y = Animated(0f);
        const float Travel = 420;

        void Go(float tx, float ty)
        {
            var m = motion.Peek();
            if (IsSpring(m))
            {
                var spring = m switch
                {
                    Motion.Gentle => SpringOptions.Gentle,
                    Motion.Wobbly => SpringOptions.Wobbly,
                    Motion.Stiff => SpringOptions.Stiff,
                    _ => SpringOptions.Default,
                };
                x.SpringTo(tx, spring);
                y.SpringTo(ty, spring);
            }
            else
            {
                var d = TimeSpan.FromMilliseconds(duration.Peek());
                x.AnimateTo(tx, d, CurveOf(m));
                y.AnimateTo(ty, d, CurveOf(m));
            }
        }

        var stage = Div().H(170).Relative().Rounded(8).Bg(static t => t.Background).Border(1).BorderColor(static t => t.Border)
            .Child(Div().Absolute().Left(20).Top(20).Size(44).RoundedFull().ShadowMd()
                .Bg(Gradient.Radial(Kit.Palette[0], Kit.Palette[1]))
                .Transform(() => Transform.Translate(x.Value, y.Value)));
        stage.OnClick(e => Go(Math.Clamp(e.LocalPosition.X - 42, 0, Travel + 60), Math.Clamp(e.LocalPosition.Y - 42, 0, 106)));

        var plot = Canvas(() => motion.Value, (c, m) =>
        {
            var s = c.Size;
            c.FillRect(new Bounds(0, 0, s.Width, s.Height), Themes.Current.Background, Corners.All(8));
            const float Pad = 14;
            float w = s.Width - Pad * 2, h = s.Height - Pad * 2;
            var axis = new PathBuilder().MoveTo(Pad, Pad).LineTo(Pad, Pad + h).LineTo(Pad + w, Pad + h).ToPath();
            c.Stroke(axis, new StrokeStyle(1), Themes.Current.Border);
            if (IsSpring(m))
            {
                var spring = m switch { Motion.Gentle => (120f, 14f), Motion.Wobbly => (180f, 12f), Motion.Stiff => (210f, 20f), _ => (170f, 26f) };
                // Simulate the spring from 0 to 1 over 1.2 s, as the animated value does.
                var b = new PathBuilder();
                float pos = 0, vel = 0;
                for (int i = 0; i <= 288; i++)
                {
                    float px = Pad + w * i / 288f, py = Pad + h - Math.Clamp(pos, -0.2f, 1.3f) * h / 1.3f;
                    if (i == 0)
                    {
                        b.MoveTo(px, py);
                    }
                    else
                    {
                        b.LineTo(px, py);
                    }

                    float force = -spring.Item1 * (pos - 1) - spring.Item2 * vel;
                    vel += force / 240f;
                    pos += vel / 240f;
                }
                c.Stroke(b.ToPath(), new StrokeStyle(2, LineCap.Round, LineJoin.Round), Themes.Current.Accent);
            }
            else
            {
                var e = CurveOf(m);
                var b = new PathBuilder();
                for (int i = 0; i <= 100; i++)
                {
                    float t = i / 100f, v = e.Evaluate(t);
                    float px = Pad + w * t, py = Pad + h - v * h / 1.3f;
                    if (i == 0)
                    {
                        b.MoveTo(px, py);
                    }
                    else
                    {
                        b.LineTo(px, py);
                    }
                }
                c.Stroke(b.ToPath(), new StrokeStyle(2, LineCap.Round, LineJoin.Round), Themes.Current.Accent);
            }
        }).H(160).WFull();

        return Kit.Section("Curves and springs",
            "Click anywhere on the stage to send the ball there, even mid-flight: a curve starts again from where it " +
            "is, and a spring keeps its speed. The plot shows the value over time for the motion chosen.",
            Kit.Split(Div().FlexCol().Gap(12).Children(stage, plot),
                Kit.Column(
                    Kit.Labelled("Curve", Div().FlexCol().Gap(6).Children(
                        Kit.Segmented(motion, (Motion.Linear, "Linear"), (Motion.Ease, "Ease"), (Motion.EaseIn, "In"), (Motion.EaseOut, "Out")),
                        Kit.Segmented(motion, (Motion.EaseInOut, "In-out"), (Motion.Overshoot, "Overshoot"), (Motion.Steps, "Steps(6)")))),
                    Kit.Labelled("Spring", Kit.Segmented(motion,
                        (Motion.Spring, "Default"), (Motion.Gentle, "Gentle"), (Motion.Wobbly, "Wobbly"), (Motion.Stiff, "Stiff"))),
                    Kit.Slider("Duration (ms, curves)", duration, 100, 2000, 50),
                    Kit.Row(
                        Kit.Button("Left", () => Go(0, 0)),
                        Kit.Button("Right", () => Go(Travel, 0)),
                        Kit.Button("Corner", () => Go(Travel, 106))))));
    }

    static Node Transitions()
    {
        var duration = Signal(250.0);
        var big = Signal(false);

        return Kit.Section("Style transitions",
            "Each box lists the properties that move, and moves them whatever gives the new value: hover, a press, " +
            "or the Big switch, which sets a state its style reads. Leave a box half way and it turns back in half the time.",
            Kit.Split(
                Kit.Rebuild(() => (int)duration.Value, ms => Div().Flex().FlexWrap().Gap(20).ItemsCenter().MinH(200).Children(
                    Div().Size(110).Rounded(12).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                        .Bg(static t => t.SurfaceRaised).TextSm()
                        .Hover(static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
                        .Transition(StyleProps.Colors, ms)
                        .Child(Text("colours")),
                    Div().Size(110).Rounded(12).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                        .Bg(static t => t.SurfaceRaised).TextSm()
                        .Hover(static s => s.Rounded(55))
                        .Transition(StyleProps.CornerRadii, ms)
                        .Child(Text("corners")),
                    Div().P(12).Rounded(12).Cursor(CursorStyle.Pointer).Bg(static t => t.SurfaceRaised).TextSm()
                        .Hover(static s => s.P(28))
                        .Transition(StyleProps.Padding, ms, Easing.EaseOut)
                        .Child(Text("padding")),
                    Turner(ms),
                    Div().W(110).H(70).Rounded(12).Flex().ItemsCenter().JustifyCenter().Bg(static t => t.Selection).TextSm()
                        .State(NodeStates.Selected, () => big.Value)
                        .When(NodeStates.Selected, static s => s.W(200).H(140).Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
                        .Transition(StyleProps.Width | StyleProps.Height | StyleProps.Colors, ms, Easing.EaseInOut)
                        .Child(Text("size")))),
                Kit.Column(
                    Kit.Slider("Duration (ms)", duration, 0, 1500, 25),
                    Kit.Switch("Big", big))));
    }

    // Transforms are a node's effect, not a style a state style sets: a binding gives the target, and the
    // transition moves to it.
    static Node Turner(int ms)
    {
        var hovered = Signal(false);
        var pressed = Signal(false);
        return Div().Size(110).Rounded(12).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
            .Bg(static t => t.SurfaceRaised).TextSm()
            .OnHover(h => hovered.Value = h)
            .OnMouseDown(_ => pressed.Value = true)
            .OnMouseUp(_ => pressed.Value = false)
            .Transform(() => Transform.Rotate(hovered.Value ? 12 : 0).Then(Transform.Scale(pressed.Value ? 0.9f : 1)))
            .Transition(StyleProps.Transform, ms, Overshoot)
            .Child(Text("turn, press"));
    }

    static Node Appearing()
    {
        var open = Signal(true);
        return Kit.Section("Enter and exit",
            "Presence keeps a part in the tree while it animates out: it mounts with Starting for one frame, so its " +
            "transitions run from the starting style, and unmounts once its Ending transitions finish.",
            Kit.Split(
                C.Presence.Root(() => open.Value, static () => Div().MinH(120).Show(static () => C.Presence.Current!.Mounted, static () => C.Presence.Part(
                    Div().P(16).Rounded(10).Bg(static t => t.SurfaceRaised).Border(1).BorderColor(static t => t.Border)
                        .Child(Text("Hello! Toggle me again while I'm still moving."))
                        .Opacity(static () => C.Presence.Current!.Status is TransitionStatus.None ? 1 : 0)
                        .Transform(static () => C.Presence.Current!.Status switch
                        {
                            TransitionStatus.Starting => Transform.Translate(0, 16),
                            TransitionStatus.Ending => Transform.Translate(0, -16).Then(Transform.Scale(0.96f)),
                            _ => Transform.Identity,
                        })
                        .Transition(StyleProps.Opacity | StyleProps.Transform, 300, Easing.EaseOut)))),
                Kit.Column(Kit.Switch("Shown", open))));
    }

    static Node Timers()
    {
        var now = Signal(DateTime.Now);
        Every(TimeSpan.FromSeconds(1), () => now.Value = DateTime.Now);

        var running = Signal(false);
        var elapsed = Signal(TimeSpan.Zero);
        var frames = EveryFrame(dt => elapsed.Value = elapsed.Peek() + dt);
        Effect(() =>
        {
            if (running.Value)
            {
                frames.Resume();
            }
            else
            {
                frames.Pause();
            }
        });

        var remaining = Signal(0);
        TimerHandle countdown = default;
        void Start(int seconds)
        {
            countdown.Cancel();
            remaining.Value = seconds;
            countdown = Every(TimeSpan.FromSeconds(1), () =>
            {
                remaining.Value = Math.Max(0, remaining.Peek() - 1);
                if (remaining.Peek() == 0)
                {
                    countdown.Cancel();
                }
            });
        }

        return Kit.Section("Timers and frames",
            "Timers live on the UI thread's dispatcher and end with the component that made them. The loop sleeps " +
            "until the next one is due: the clock wakes it once a second. The stopwatch runs a frame callback, which " +
            "keeps frames coming only while it runs.",
            Kit.Row(
                Kit.Stat("clock (Every 1 s)", t => t.Append(now.Value, "HH:mm:ss")).SelfStart(),
                Div().FlexCol().Gap(8).Children(
                    Kit.Stat("stopwatch (EveryFrame)", t => t.Append(elapsed.Value, @"mm\:ss\.ff")),
                    Kit.Row(
                        Kit.Button("Start / stop", () => running.Value = !running.Peek()),
                        Kit.Button("Reset", () => elapsed.Value = TimeSpan.Zero))),
                Div().FlexCol().Gap(8).Children(
                    Kit.Stat("countdown", t => t.Append(remaining.Value)),
                    Kit.Row(Kit.Button("5 s", () => Start(5)), Kit.Button("10 s", () => Start(10))))));
    }
}
