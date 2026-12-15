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

        Runner.Add("pad.scaled", Outcome.Holds, "The pad aims right inside a scaled ancestor", () =>
        {
            var pad = new WindPad();
            return Kit.Window(() => Div().Flex().P(20).Child(s_view = pad.Build().Transform(Transform.Scale(0.5f))), w =>
            {
                var c = pad.Pad.ToWindow(new Point(80, 80));
                w.Click(new Point(c.X + 36, c.Y));
                var v = pad.Value.Peek();
                var helpers = typeof(Node).Assembly.GetExportedTypes().SelectMany(static t => t.GetMethods()).Where(static m => m.ReturnType == typeof(Point)).Select(static m => m.DeclaringType!.Name + "." + m.Name).Distinct();
                return new(MathF.Abs(v.Bearing - 90) < 2 && v.Force > 0.95f, $"a press on the pad's right edge gives {v.Bearing:0}° at {v.Force:0.00}, not 90° at 1.00. Public methods that return a Point: {string.Join(", ", helpers)}");
            });
        });

        Runner.Add("slider.scaled", Outcome.Holds, "The headless Slider tracks the pointer inside a scaled ancestor", () =>
        {
            var value = Signal(0d);
            var slider = new Slider(value);
            Node control = default;
            return Kit.Window(() => Div().P(100).Flex().Child(s_view = slider.Root(Div().W(400)).Transform(Transform.Scale(0.5f)).Child(
                control = slider.Control(Div().H(20).WFull().Child(slider.Track(Div().H(4).WFull().Children(slider.Indicator(Div().H(4)), slider.Thumb(Div().Size(16)))))))), w =>
            {
                var box = control.WindowBounds().Box;
                w.Click(new Point(box.X + box.Width * 0.75f, box.Y + box.Height / 2));
                double got = value.Peek();
                return new(Math.Abs(got - 75) < 4, $"a press three quarters along the drawn track gives {got:0}, not 75");
            });
        });

        Runner.Add("pad.touch-scroll", Outcome.Holds, "A touch drag on the pad inside a drag-scrolled view moves the pad alone", () =>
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
                return new(s_view.ScrollOffset.Y == 0 && v.Force > 0.7f, $"the view scrolled {s_view.ScrollOffset.Y:0} px while the pad went to {v.Bearing:0}° at {v.Force:0.00}");
            });
        });

        Runner.Add("gesture.long-press", Outcome.Holds, "A long press, or any gesture with a threshold and cancellation, is a public building block", () =>
        {
            int holds = 0, clicks = 0, canceled = 0;
            Node card = default;
            return Kit.Window(() => s_view = Div().H(300).OverflowYScroll().DragScroll().Children(
                card = Div().Size(100).FlexNone().OnLongPress(_ => ++holds > 0).OnClick(_ => clicks++).OnMouseUp(e => canceled += e.IsCanceled ? 1 : 0), Div().H(900).FlexNone()), w =>
            {
                var c = card.ToWindow(new Point(50, 50));
                void Press(Point to, int ms)
                {
                    w.Window.Dispatch(new MouseDownEvent(c, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch));
                    w.Window.Dispatch(new MouseMoveEvent(to, Modifiers.None, PointerKind.Touch));
                    w.Advance(TimeSpan.FromMilliseconds(ms));
                    w.Window.Dispatch(new MouseUpEvent(to, MouseButton.Left, Modifiers.None, PointerKind.Touch));
                    w.Draw();
                }

                Press(c, 600);
                var held = (holds, clicks, canceled);
                Press(new Point(c.X, c.Y - 20), 600);
                var scrolled = (holds, clicks, canceled);
                Press(c, 100);
                var tapped = (holds, clicks, canceled);
                return new(held == (1, 0, 0) && scrolled == (1, 0, 1) && tapped == (1, 1, 1),
                    $"held: {held}; scrolled instead: {scrolled}; tapped: {tapped} (long presses, clicks, presses canceled)");
            });
        });
    }
}
