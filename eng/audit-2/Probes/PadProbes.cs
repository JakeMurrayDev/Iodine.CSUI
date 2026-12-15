using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

public static class PadProbes
{
    [ThreadStatic] static Node s_view;

    static Point Center(WindPad pad)
    {
        var at = pad.Pad.WindowPosition;
        return new Point(at.X + 80, at.Y + 80);
    }

    public static void Register()
    {
        Runner.Add("pad.pointer", Outcome.Holds, "The invented pad follows a drag past its edge and commits once", () =>
        {
            var pad = new WindPad();
            return Kit.Window(() => Div().Flex().P(20).Child(pad.Build()), w =>
            {
                var c = Center(pad);
                w.Drag(c, new Point(c.X + 300, c.Y));
                var v = pad.Value.Peek();
                return new(MathF.Abs(v.Bearing - 90) < 1 && v.Force == 1 && pad.Commits == 1, $"{v.Bearing:0}° force {v.Force}, {pad.Commits} commit");
            });
        });

        Runner.Add("pad.keys", Outcome.Holds, "Arrow keys move both axes and assistive technology reads and steps it", () =>
        {
            var pad = new WindPad();
            return Kit.Window(() => Div().Flex().P(20).Child(pad.Build()), w =>
            {
                pad.Pad.Focus();
                w.Key(Key.Right).Key(Key.Up);
                var node = w.Get(Role.Slider, "Wind");
                string said = node.Value ?? "";
                w.Do(node, AccessAction.Increment);
                return new(said == "50° at 45%" && pad.Value.Peek().Bearing == 55, $"reads \"{said}\", Increment → {pad.Value.Peek().Bearing}°. A range holds one number, so force is only in the text");
            });
        });

        Runner.Add("pad.presets", Outcome.Holds, "The preset chips reuse Composite: one Tab stop, arrows move, Enter presses", () =>
        {
            var pad = new WindPad();
            return Kit.Window(() => Div().Flex().P(20).Child(pad.Build()), w =>
            {
                pad.Pad.Focus();
                w.Tab().Key(Key.Right).Key(Key.Enter);
                bool trade = pad.Value.Peek().Bearing == 70;
                w.Tab();
                return new(trade && w.Get(Role.Toolbar, "Presets").Descendants().All(static n => !n.Has(AccessStates.Focused)), $"Tab, Right, Enter → {pad.Value.Peek().Bearing}°, and the next Tab leaves the group");
            });
        });

        Runner.Add("pad.scaled", Outcome.Fails, "The pad aims right inside a scaled ancestor", () =>
        {
            var pad = new WindPad();
            return Kit.Window(() => Div().Flex().P(20).Child(s_view = pad.Build().Transform(Transform.Scale(0.5f))), w =>
            {
                var box = s_view.WindowBounds().Box;
                var mid = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
                var c = Center(pad);
                var drawn = new Point(mid.X + (c.X - mid.X) * 0.5f, mid.Y + (c.Y - mid.Y) * 0.5f);
                w.Click(new Point(drawn.X + 36, drawn.Y));
                var v = pad.Value.Peek();
                var helpers = typeof(Node).Assembly.GetExportedTypes().SelectMany(static t => t.GetMethods()).Where(static m => m.ReturnType == typeof(Point)).Select(static m => m.DeclaringType!.Name + "." + m.Name).Distinct();
                return new(MathF.Abs(v.Bearing - 90) < 2 && v.Force > 0.95f, $"a press on the pad's right edge gives {v.Bearing:0}° at {v.Force:0.00}, not 90° at 1.00. Public methods that return a Point: {string.Join(", ", helpers)}");
            });
        });

        Runner.Add("slider.scaled", Outcome.Fails, "The headless Slider tracks the pointer inside a scaled ancestor", () =>
        {
            var value = Signal(0d);
            var slider = new Slider(value);
            Node control = default;
            return Kit.Window(() => Div().P(100).Flex().Child(s_view = slider.Root(Div().W(400)).Transform(Transform.Scale(0.5f)).Child(
                control = slider.Control(Div().H(20).WFull().Child(slider.Track(Div().H(4).WFull().Children(slider.Indicator(Div().H(4)), slider.Thumb(Div().Size(16)))))))), w =>
            {
                var box = control.WindowBounds().Box;
                float left = box.X + box.Width * 0.25f, width = box.Width * 0.5f;
                w.Click(new Point(left + width * 0.75f, box.Y + box.Height / 2));
                double got = value.Peek();
                return new(Math.Abs(got - 75) < 4, $"a press three quarters along the drawn track gives {got:0}, not 75");
            });
        });

        Runner.Add("pad.touch-scroll", Outcome.Fails, "A touch drag on the pad inside a drag-scrolled view moves the pad alone", () =>
        {
            var pad = new WindPad();
            return Kit.Window(() => s_view = Div().H(300).OverflowYScroll().DragScroll().Children(Div().FlexNone().Child(pad.Build()), Div().H(900).FlexNone()), w =>
            {
                var c = Center(pad);
                w.Window.Dispatch(new MouseDownEvent(c, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch));
                for (int i = 1; i <= 10; i++)
                {
                    w.Window.Dispatch(new MouseMoveEvent(new Point(c.X, c.Y - i * 6), Modifiers.None, PointerKind.Touch));
                    w.Draw();
                }

                w.Window.Dispatch(new MouseUpEvent(new Point(c.X, c.Y - 60), MouseButton.Left, Modifiers.None, PointerKind.Touch));
                w.Draw();
                var v = pad.Value.Peek();
                return new(s_view.ScrollOffset.Y == 0 && v.Force > 0.7f, $"the view scrolled {s_view.ScrollOffset.Y:0} px while the pad went to {v.Bearing:0}° at {v.Force:0.00}: neither claims the gesture");
            });
        });

        Runner.Add("gesture.long-press", Outcome.Fails, "A long press, or any gesture with a threshold and cancellation, is a public building block", () =>
        {
            var names = new[] { typeof(Node).Assembly, typeof(Slider).Assembly }.SelectMany(static a => a.GetExportedTypes()).SelectMany(static t => t.GetMembers().Select(m => t.Name + "." + m.Name))
                .Where(static n => n.Contains("LongPress", StringComparison.Ordinal) || n.Contains("Gesture", StringComparison.Ordinal) || n.Contains("OnPan", StringComparison.Ordinal) || n.Contains("Capture", StringComparison.Ordinal)).Distinct().ToList();
            return new(names.Count > 0, names.Count == 0 ? "no member names a long press, pan, gesture or capture; OnPinch and DragScroll are the only gestures" : string.Join(", ", names));
        });
    }
}
