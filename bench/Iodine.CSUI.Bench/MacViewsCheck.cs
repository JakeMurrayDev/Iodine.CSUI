using System.Runtime.InteropServices;

using Iodine.CSUI;

using SDL;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

/// <summary>
/// AppKit's own views in a real window: a press on one as AppKit delivers it, the keyboard going to one and coming back,
/// and the window closing with some in it.
/// </summary>
static unsafe class MacViewsCheck
{
    static IntPtr New(string cls) => ObjC.Send(ObjC.Send(ObjC.Class(cls), "alloc"), "init");

    static nint Retains(IntPtr o) => ObjC.GetInt(o, ObjC.Selector("retainCount"));

    public static void Run(TextSystem text, Action<int> pump, Func<Func<bool>, bool> pumpUntil, Action<string, bool, string> check)
    {
        pump(1);
        LetsGo(pump, check);
        var window = new PlatformWindow(new WindowOptions { Title = "Native views", Size = new Size(480, 360), Position = new Point(80, 120) }, text);
        IntPtr button = New("NSButton"), field = New("NSTextField");
        Node list = default, trigger = default;
        string typed = "";
        List<Key> up = [];
        var popup = new Popup(Signal(false));
        var page = SignalWindow.Mount(window, () => Div().SizeFull().Children(
            NativeView(button).Absolute().Left(20).Top(20).W(200).H(60),
            NativeView(field).Absolute().Left(20).Top(100).W(200).H(30),
            Div().Absolute().Left(30).Top(30).Size(20).Bg(Rgba.Black),
            list = Div().Absolute().Left(20).Top(160).W(200).H(60).Focusable().OnTextInput(t => { typed += t.Text; return true; }).OnKeyUp(k => { up.Add(k.Key); return true; }),
            trigger = Div().Absolute().Left(300).Top(20).Size(40),
            popup.Portal(() => popup.Positioner(Div()).Child(popup.Surface(Div().Size(60), Role.Dialog)))));
        window.Frame += () => page.Draw();
        window.Input += e => page.Dispatch(e);
        popup.AddTrigger(trigger);
        popup.Show(trigger);
        pump(5);

        Click(window, new Point(180, 50));
        check("a press on a view closes a popup it lies outside of", pumpUntil(() => !popup.Open), "");

        Keyboard(window, page, list, field, pump, check, () => typed, up);
        InFront(window, text, pump, check);

        page.Dispose();
        window.Dispose();
        pump(2);
        Closes(text, pump, check);
        ObjC.Release(button);
        ObjC.Release(field);
    }

    /// <summary>What a pass of the loop autoreleases goes at its end, as it would in AppKit's own loop.</summary>
    static void LetsGo(Action<int> pump, Action<string, bool, string> check)
    {
        var held = New("NSObject");
        Platform.Post(() => ObjC.Send(ObjC.Send(held, "retain"), "autorelease"));
        pump(1);
        check("what a pass of the loop autoreleases is let go at its end", Retains(held) == 1, $"{Retains(held)} hold it");
        ObjC.Release(held);
    }

    /// <summary>A press that one of the views takes is one in its window all the same, over which a dialog that names none opens next.</summary>
    static void InFront(PlatformWindow window, TextSystem text, Action<int> pump, Action<string, bool, string> check)
    {
        using var other = new PlatformWindow(new WindowOptions { Title = "Another", Size = new Size(200, 200), Position = new Point(620, 120) }, text);
        pump(2);
        Platform.Used(other);
        bool before = Platform.FrontWindow == other;
        ((INativeStackHost)window).NativePressed(180, 50, MouseButton.Left, PointerKind.Mouse);
        pump(1);
        check("a press on a view makes its window the one in use", before && Platform.FrontWindow == window, Platform.FrontWindow?.Title ?? "none");
    }

    static void Click(PlatformWindow window, Point at)
    {
        const nuint Down = 1, Up = 2;
        foreach (nuint type in (ReadOnlySpan<nuint>)[Down, Up])
        {
            var e = MacDrag.MouseEvent(ObjC.Class("NSEvent"), ObjC.Selector("mouseEventWithType:location:modifierFlags:timestamp:windowNumber:context:eventNumber:clickCount:pressure:"),
                type, new ObjC.CGPoint(at.X, window.Size.Height - at.Y), 0, 0, ObjC.GetInt(window.NativeWindow, ObjC.Selector("windowNumber")), 0, 0, 1, type == Down ? 1 : 0);
            ObjC.Send(ObjC.Send(ObjC.Class("NSApplication"), "sharedApplication"), ObjC.Selector("postEvent:atStart:"), e, 0);
        }
    }

    /// <summary>A list that takes text for its type-ahead has the focus, a field of AppKit's is typed into, and the list gets the keyboard back.</summary>
    static void Keyboard(PlatformWindow window, SignalWindow page, Node list, IntPtr field, Action<int> pump, Action<string, bool, string> check, Func<string> typed, List<Key> up)
    {
        page.SetFocus(list);
        pump(2);
        Type(window, SDL_Scancode.SDL_SCANCODE_A, "a");
        bool before = window.IsTextInputActive;
        ObjC.Send(window.NativeWindow, ObjC.Selector("makeFirstResponder:"), field);
        Key(window, SDL_EventType.SDL_EVENT_KEY_UP, SDL_Scancode.SDL_SCANCODE_A);
        Type(window, SDL_Scancode.SDL_SCANCODE_B, "b");
        Key(window, SDL_EventType.SDL_EVENT_KEY_UP, SDL_Scancode.SDL_SCANCODE_B);
        check("a key typed into a field of AppKit's is its own from the first one", typed() == "a" && up is [Iodine.CSUI.Key.A] && window.Natives!.HasKeyboard,
            $"the list heard \"{typed()}\" and {string.Join(' ', up)} come up");

        window.StartTextInput(new Bounds(20, 160, 200, 60));
        pump(2);
        check("nothing in the window takes the keyboard from it", !window.IsTextInputActive && window.Natives!.HasKeyboard, "");

        ObjC.Send(window.NativeWindow, ObjC.Selector("makeFirstResponder:"), 0);
        Moves(window);
        check("the list takes text again once the field has let the keyboard go", before && window.IsTextInputActive, $"{before} → {window.IsTextInputActive}");
        Type(window, SDL_Scancode.SDL_SCANCODE_C, "c");
        check("and hears what is typed", typed() == "ac", $"\"{typed()}\"");
    }

    static void Type(PlatformWindow window, SDL_Scancode key, string text)
    {
        Key(window, SDL_EventType.SDL_EVENT_KEY_DOWN, key);
        SDL_Event e = default;
        e.text.type = SDL_EventType.SDL_EVENT_TEXT_INPUT;
        nint utf8 = Marshal.StringToCoTaskMemUTF8(text);
        e.text.text = (byte*)utf8;
        window.Handle(&e);
        Marshal.FreeCoTaskMem(utf8);
    }

    static void Key(PlatformWindow window, SDL_EventType type, SDL_Scancode key)
    {
        SDL_Event e = default;
        e.key.type = type;
        e.key.scancode = key;
        window.Handle(&e);
    }

    static void Moves(PlatformWindow window)
    {
        SDL_Event e = default;
        e.motion.type = SDL_EventType.SDL_EVENT_MOUSE_MOTION;
        (e.motion.x, e.motion.y) = (400, 300);
        window.Handle(&e);
    }

    /// <summary>A window with a map, the system's glass and something drawn over both is closed by its button's way, and disposed after it, as a <c>using</c> does.</summary>
    static void Closes(TextSystem text, Action<int> pump, Action<string, bool, string> check)
    {
        NativeLibrary.Load("/System/Library/Frameworks/MapKit.framework/MapKit");
        for (int i = 0; i < 3; i++)
        {
            var map = New("MKMapView");
            var window = new PlatformWindow(new WindowOptions { Title = "A map", Size = new Size(480, 360), Position = new Point(80, 120) }, text);
            var page = SignalWindow.Mount(window, () => Div().SizeFull().Children(
                NativeView(map).SizeFull(),
                Div().Absolute().Left(20).Top(20).W(200).H(60).Rounded(30).Glass().Child(Text("Over it"))));
            window.Frame += () => page.Draw();
            pump(5);
            var root = ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Send(ObjC.Send(map, "superview"), "superview"), "superview"), "superview"), "retain");
            int layers = window.Natives?.LayerCount ?? -1;
            window.Close();
            pump(2);
            nint left = Retains(root);
            window.Dispose();
            check($"a window with a map in it closes, and is disposed after ({i + 1})", layers == 1 && Retains(root) == left && ObjC.Send(root, "superview") == 0 && ObjC.Send(map, "superview") == 0,
                $"{layers} layers, {left} → {Retains(root)} hold its views");
            page.Dispose();
            ObjC.Release(root);
            ObjC.Release(map);
            pump(1);
        }
    }
}
