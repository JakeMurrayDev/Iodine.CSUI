using System.Reflection;
using System.Text;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Harbor.Probes;

/// <summary>What another program's loop (a game engine, a server) can do with a window today, from public members alone.</summary>
public static class HostProbes
{
    public static void Register()
    {
        Runner.Add("host.implement", Outcome.Fails, "An app can write its own IRenderHost and IWindowHost", Implement);
        Runner.Add("host.embedded.input", Outcome.Holds, "Another loop can feed a window pointer, keys, text and a composition, and read its pixels", Input);
        Runner.Add("host.embedded.wake", Outcome.Holds, "A post from another thread tells the loop to run, through the dispatcher's hook", Wake);
        Runner.Add("host.embedded.resize", Outcome.Fails, "An offscreen window can change size and keep its nodes", Resize);
        Runner.Add("host.embedded.feedback", Outcome.Holds, "The loop learns the cursor to show, where the caret is, and that a frame is wanted", Feedback);
        Runner.Add("host.embedded.idle", Outcome.Holds, "An idle window says so, so the loop can skip it", Idle);
        Runner.Add("host.threads", Outcome.Holds, "Two threads can each run a window of their own at once", Threads);
    }

    static Finding Implement()
    {
        var present = typeof(IRenderHost).GetMethod("Present", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        var host = typeof(IRenderHost).Assembly.GetType("Iodine.CSUI.IWindowHost")!;
        return new(present.IsPublic && host.IsPublic, $"IRenderHost.Present is {(present.IsPublic ? "public" : "internal")} with no default body, IWindowHost is {(host.IsPublic ? "public" : "internal")}: the compiler refuses any other implementation");
    }

    static Finding Input()
    {
        var text = Signal("");
        int presses = 0;
        return Kit.Gpu(() => Div().Flex().FlexCol().SizeFull().Bg(Rgba.White).Children(
            Div().H(40).W(100).Bg(new Rgba(1, 0, 0, 1)).Focusable().OnClick(_ => presses++),
            TextField(text).H(40)), (w, host) =>
        {
            w.Dispatch(new MouseDownEvent(new(20, 20), MouseButton.Left));
            w.Dispatch(new MouseUpEvent(new(20, 20), MouseButton.Left));
            w.Dispatch(new MouseDownEvent(new(20, 60), MouseButton.Left));
            w.Dispatch(new MouseUpEvent(new(20, 60), MouseButton.Left));
            w.Draw();
            w.Dispatch(new TextInputEvent(new Rune('a')));
            w.Dispatch(new CompositionEvent("か", 0, 1));
            w.Draw();
            w.Dispatch(new CompositionEvent(""));
            w.Dispatch(new TextInputEvent(new Rune('火')));
            w.Draw();
            var pixel = host.Pixel(50, 20);
            return new Finding(presses == 1 && text.Value == "a火" && pixel == (255, 0, 0), $"presses={presses}, field=\"{text.Value}\", pixel in the box={pixel}");
        });
    }

    static Finding Wake()
    {
        var on = Signal(false);
        return Kit.Gpu(() => Div().SizeFull().Bg(() => on.Value ? new Rgba(0, 1, 0, 1) : new Rgba(1, 0, 0, 1)), (w, host) =>
        {
            using var woken = new ManualResetEventSlim();
            var dispatcher = Dispatcher.Current;
            dispatcher.WakeHook = woken.Set;
            try
            {
                var before = host.Pixel(10, 10);
                new Thread(() => dispatcher.Post(() => on.Value = true)).Start();
                bool told = woken.Wait(2000);
                dispatcher.RunDue();
                w.Draw();
                var after = host.Pixel(10, 10);
                return new Finding(told && after == (0, 255, 0), $"told={told}, {before} became {after}");
            }
            finally
            {
                dispatcher.WakeHook = null;
            }
        });
    }

    static Finding Resize()
    {
        var size = typeof(HeadlessHost).GetProperty("LogicalSize")!;
        var scale = typeof(HeadlessHost).GetProperty("ScaleFactor")!;
        bool moves = typeof(SignalWindow).GetMethods().Any(static m => m.Name != nameof(SignalWindow.OpenDevTools) && m.GetParameters().Any(static p => p.ParameterType == typeof(IRenderHost)) && !m.IsStatic);
        return new(size.CanWrite || moves, $"HeadlessHost.LogicalSize set={size.CanWrite}, ScaleFactor set={scale.CanWrite}, a window can move to another host={moves}. A new size needs a new host and a new mount, which loses focus, scroll and text selection");
    }

    static Finding Feedback()
    {
        Node button = default, field = default;
        return Kit.Gpu(() => Div().SizeFull().FlexCol().Children(
            button = Div().W(100).H(40).Focusable().Cursor(CursorStyle.Pointer),
            field = TextField().W(100)), (w, host) =>
        {
            w.Draw();
            int cursors = 0, areas = 0;
            host.CursorChanged += _ => cursors++;
            host.TextInputChanged += _ => areas++;
            w.Dispatch(new MouseMoveEvent(new Point(20, 20)));
            var shown = host.Cursor;
            field.Focus();
            bool wanted = w.IsDirty;
            w.Draw();
            var typing = host.TextInput;
            button.Focus();
            w.Draw();
            return new Finding(shown == CursorStyle.Pointer && cursors > 0 && wanted && typing is { Line.Width: > 0 } && areas > 1 && host.TextInput is null,
                $"over a button the cursor is {shown}, told {cursors}×; with a field focused a frame is wanted={wanted} and the line is {typing?.Line}; with the button focused the area is {(host.TextInput is null ? "none" : "still there")}, told {areas}×");
        });
    }

    static Finding Idle() => Kit.Gpu(() => Div().SizeFull().Bg(Rgba.White), (w, _) =>
    {
        w.Draw();
        bool clean = !w.IsDirty;
        bool drew = w.Draw();
        return new Finding(clean && !drew, $"dirty={!clean}, Draw on an idle window presented={drew}");
    });

    static Finding Threads()
    {
        var results = new (byte, byte, byte)[2];
        var threads = new Thread[2];
        for (int i = 0; i < 2; i++)
        {
            int at = i;
            threads[i] = new Thread(() => results[at] = Kit.Gpu(() => Div().SizeFull().Bg(at == 0 ? new Rgba(1, 0, 0, 1) : new Rgba(0, 0, 1, 1)), (w, host) =>
            {
                for (int k = 0; k < 50; k++) { w.InvalidatePaint(); w.Draw(); }
                return host.Pixel(10, 10);
            }));
        }

        foreach (var t in threads) { t.Start(); }
        foreach (var t in threads) { t.Join(); }
        return new(results[0] == (255, 0, 0) && results[1] == (0, 0, 255), $"one window {results[0]}, the other {results[1]}");
    }
}
