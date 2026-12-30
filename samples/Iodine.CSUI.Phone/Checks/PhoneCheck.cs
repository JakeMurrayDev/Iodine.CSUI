using System.Runtime.InteropServices;

using CoreGraphics;

using Foundation;

using ObjCRuntime;

using UIKit;

namespace Iodine.CSUI.Phone;

/// <summary>
/// Checks run inside the app on a phone or a simulator, as what UIKit and VoiceOver ask of a window can only be asked there. The
/// arguments "check-text", "check-voiceover", "check-native-views", "check-colour", "check-screens", "check-skin" and "check-post"
/// run one: it says a line for each thing it looked at, then ends the app. "tap=" and a name taps that, "post=" and a state shows
/// that, and leaves the app running.
/// </summary>
static partial class PhoneCheck
{
    static int s_passed, s_failed;
    static SignalWindow? s_window;
    static PlatformWindow? s_host;

    /// <summary>The check an argument names, or null.</summary>
    public static Func<Task>? Named(IEnumerable<string> args) =>
        args.Contains("check-text") ? TextCheck.Run
        : args.Contains("check-voiceover") ? VoiceOverCheck.Run
        : args.Contains("check-native-views") ? NativeViewsCheck.Run
        : args.Contains("check-colour") ? ColourCheck.Run
        : args.Contains("check-screens") ? ScreensCheck.Run
        : args.Contains("check-skin") ? SkinCheck.Run
        : args.Contains("check-post") ? PostCheck.Run
        : args.FirstOrDefault(IsPose) is { } pose ? () => PostCheck.Show(pose["post=".Length..])
        : args.Any(IsTap) ? () => SkinCheck.Taps(args.Where(IsTap).Select(static a => a["tap=".Length..]))
        : !args.Contains("show") ? null
        : args.Contains("Screens") ? () => ScreensCheck.Show(args.Last()) : () => TextCheck.Show(args.Last());

    static bool IsTap(string argument) => argument.StartsWith("tap=", StringComparison.Ordinal);

    static bool IsPose(string argument) => argument.StartsWith("post=", StringComparison.Ordinal);

    /// <summary>
    /// Runs a check and ends the app: with 0 if everything was as it should be. The app stays a second after it has said so,
    /// which would otherwise have to reach the log while the app is ending.
    /// </summary>
    public static async void Run(Func<Task> check, PlatformWindow window)
    {
        (s_host, s_window) = (window, WindowsPage.ContentOf(window));
        try
        {
            for (int waits = 0; window.State == WindowState.Minimized && waits < 100; waits++)
            {
                await Task.Delay(100);
            }

            await Task.Delay(1000);
            await check();
        }
        catch (Exception e)
        {
            That("the check ran to its end", false, e.ToString());
        }

        Console.WriteLine($"Iodine check: {s_passed} passed, {s_failed} failed");
        if (!NSProcessInfo.ProcessInfo.Arguments.Any(static a => a == "show" || IsTap(a) || IsPose(a)))
        {
            await Task.Delay(1000);
            Environment.Exit(s_failed == 0 ? 0 : 1);
        }
    }

    /// <summary>Says whether something is as it should be.</summary>
    public static void That(string what, bool so, object? found = null)
    {
        (s_passed, s_failed) = so ? (s_passed + 1, s_failed) : (s_passed, s_failed + 1);
        Console.WriteLine($"Iodine check: {(so ? "ok  " : "FAIL")} {what}{(so && found is null ? "" : $" [{found}]")}");
    }

    /// <summary>Says whether two things are the same.</summary>
    public static void Same<T>(string what, T should, T found) => That(what, EqualityComparer<T>.Default.Equals(should, found), $"{found}");

    /// <summary>
    /// Gives the window time to hear what was done and to draw it: 150 ms, and then as long as two more passes of its loop take,
    /// which on a busy machine is longer. A window nobody sees may have none, so it waits for a second at most.
    /// </summary>
    public static async Task Frames()
    {
        await Task.Delay(150);
        int passes = 0;
        void Pass()
        {
            passes++;
            s_host!.RequestFrame();
        }

        s_host!.Frame += Pass;
        s_host.RequestFrame();
        for (int i = 0; i < 20 && passes < 2; i++)
        {
            await Task.Delay(50);
        }

        s_host.Frame -= Pass;
    }

    /// <summary>Waits until something is so, for five seconds at most: how long a dialog takes to come and go depends on how busy the machine is.</summary>
    public static async Task Until(Func<bool> so)
    {
        for (int i = 0; i < 100 && !so(); i++)
        {
            await Task.Delay(50);
        }
    }

    /// <summary>The window the check looks at.</summary>
    public static SignalWindow Window => s_window!;

    /// <summary>What has the focus in the framework.</summary>
    public static Node Focused => s_window!.Focused;

    /// <summary>Types as a hardware keyboard on a desktop does: a change UIKit has no part in.</summary>
    public static void TypeInFramework(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            s_window!.Dispatch(new TextInputEvent(rune));
        }
    }

    /// <summary>
    /// Says that doing something many times over leaves nothing for the garbage collector on this thread. It is done as often
    /// before anything is counted, so that what grows once has grown. It counts in a Release build alone: in a Debug one the
    /// compiler puts on the heap what it otherwise keeps on the stack.
    /// </summary>
    public static void Free(string what, Action<int> act, int times = 60)
    {
        Repeat(act, times);
#if DEBUG
        Console.WriteLine($"Iodine check: --   {what} is measured in a Release build");
#else
        long before = GC.GetAllocatedBytesForCurrentThread();
        Repeat(act, times);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        That($"{what} allocates nothing", bytes == 0, $"{bytes / (double)times:0.#} bytes each");
#endif
    }

    static void Repeat(Action<int> act, int times)
    {
        for (int i = 0; i < times; i++)
        {
            var pool = PoolPush();
            act(i);
            PoolPop(pool);
        }
    }

    /// <summary>A key goes down on a hardware keyboard, or comes up, as a responder hears of it.</summary>
    /// <param name="to">The responder.</param>
    /// <param name="key">The key.</param>
    /// <param name="with">What is held with it.</param>
    /// <param name="how">The part of the method's name that says what happened: Began, Ended or Cancelled.</param>
    public static void Press(UIView to, UIKeyboardHidUsage key, UIKeyModifierFlags with = 0, string how = "Began")
    {
        using var press = new KeyPress(new PressedKey(key, with));
        using var all = new NSSet<UIPress>(press);
        Call(to.Handle, Selector.GetHandle($"presses{how}:withEvent:"), all.Handle, 0);
    }

    sealed class KeyPress(UIKey key) : UIPress
    {
        public override UIKey Key => key;
    }

    sealed class PressedKey(UIKeyboardHidUsage key, UIKeyModifierFlags with) : UIKey(NSObjectFlag.Empty)
    {
        public override UIKeyboardHidUsage KeyCode => key;
        public override UIKeyModifierFlags ModifierFlags => with;
        public override string Characters => "";
        public override string CharactersIgnoringModifiers => "";
    }

    /// <summary>The window the check looks at, as the platform has it.</summary>
    public static PlatformWindow Host => s_host!;

    /// <summary>The view the framework draws in.</summary>
    public static UIView Root => RootOf(s_host!);

    /// <summary>
    /// The view the framework draws a window in. The system lists the window's scene by the window's title, and may have windows
    /// of its own in the scene, before the framework's once that has left the scene and come back.
    /// </summary>
    public static UIView RootOf(PlatformWindow window) =>
        UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().Where(s => s.Title == window.Title).SelectMany(static s => s.Windows)
            .Select(static w => w.RootViewController?.View).First(static v => v != null && Views("SDL_uikitmetalview", v).Count > 0)!;

    /// <summary>Every view of a class in the window, those in others too.</summary>
    public static List<UIView> Views(string className) => Views(className, Root);

    /// <summary>Every view of a class under a view.</summary>
    public static List<UIView> Views(string className, UIView root)
    {
        var found = new List<UIView>();
        void Under(UIView at)
        {
            if (at.Class.Name == className)
            {
                found.Add(at);
            }

            foreach (var v in at.Subviews)
            {
                Under(v);
            }
        }

        Under(root);
        return found;
    }

    /// <summary>The view that edits text for UIKit, or null.</summary>
    public static UIView? TextView => Root.Subviews.FirstOrDefault(static v => v.Class.Name == "IodineTextInputView");

    /// <summary>Holds a finger on the window for a while, as the framework hears of one. UIKit's own gestures don't.</summary>
    public static async Task Hold(CGPoint at, int milliseconds)
    {
        var point = new Point((float)at.X, (float)at.Y);
        s_window!.Dispatch(new MouseDownEvent(point, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        await Task.Delay(milliseconds);
        s_window.Dispatch(new MouseUpEvent(point, MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
    }

    /// <summary>Drags a finger sideways over the window, as the framework hears of one.</summary>
    public static async Task Drag(CGPoint from, float by)
    {
        var at = new Point((float)from.X, (float)from.Y);
        s_window!.Dispatch(new MouseDownEvent(at, MouseButton.Left, Modifiers.None, 1, PointerKind.Touch) { PointerId = 1 });
        for (int i = 1; i <= 10; i++)
        {
            at = new Point((float)from.X + by * i / 10, at.Y);
            s_window.Dispatch(new MouseMoveEvent(at, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
            await Task.Delay(16);
        }

        s_window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Modifiers.None, PointerKind.Touch) { PointerId = 1 });
    }

    /// <summary>Has VoiceOver's cursor come to an element, which brings it into view.</summary>
    public static async Task Visit(NSObject element)
    {
        NSNotificationCenter.DefaultCenter.PostNotificationName("UIAccessibilityElementFocusedNotification", null,
            NSDictionary.FromObjectAndKey(element, new NSString("UIAccessibilityFocusedElementKey")));
        await Task.Delay(500);
    }

    /// <summary>Where an element is in the window.</summary>
    public static CGRect Frame(NSObject? e) => e?.ValueForKey(new NSString("accessibilityFrame")) is NSValue v ? v.CGRectValue : CGRect.Empty;

    /// <summary>Everything assistive technology finds in the window, in its order.</summary>
    public static List<NSObject> Elements()
    {
        var found = new List<NSObject>();
        void Under(NSObject at)
        {
            if (at is UIView { Hidden: false } view && view != Root)
            {
                foreach (var v in view.Subviews)
                {
                    if (Is(v, "isAccessibilityElement"))
                    {
                        found.Add(v);
                    }
                    else
                    {
                        Under(v);
                    }
                }
            }
            else if (at.ValueForKey(new NSString("accessibilityElements")) is NSArray inside)
            {
                for (nuint i = 0; i < inside.Count; i++)
                {
                    var o = inside.GetItem<NSObject>(i)!;
                    if (Is(o, "isAccessibilityElement"))
                    {
                        found.Add(o);
                    }
                    else
                    {
                        Under(o);
                    }
                }
            }
        }

        Under(Root);
        return found;
    }

    /// <summary>An element by what VoiceOver calls it.</summary>
    public static NSObject? Element(string label) => Elements().FirstOrDefault(e => Said(e, "accessibilityLabel") == label);

    /// <summary>A string an element answers with.</summary>
    public static string? Said(NSObject o, string getter) => o.ValueForKey(new NSString(getter))?.ToString();

    /// <summary>A method with no arguments that answers yes or no.</summary>
    public static bool Is(NSObject o, string getter) => Yes(o.Handle, Selector.GetHandle(getter)) != 0;

    /// <summary>A method with one object that answers yes or no.</summary>
    public static bool Is(NSObject o, string method, NSObject argument) => Yes(o.Handle, Selector.GetHandle(method), argument.Handle) != 0;

    /// <summary>A method with one whole number that answers yes or no.</summary>
    public static bool Is(NSObject o, string method, nint argument) => Yes(o.Handle, Selector.GetHandle(method), argument) != 0;

    /// <summary>Whether a responder offers one of the edit menu's actions now.</summary>
    public static bool Offers(NSObject o, string action) => Yes(o.Handle, Selector.GetHandle("canPerformAction:withSender:"), Selector.GetHandle(action), 0) != 0;

    /// <summary>Does something with no arguments and no answer, or one of the edit menu's actions.</summary>
    public static void Do(NSObject o, string method) => Call(o.Handle, Selector.GetHandle(method), 0);

    /// <summary>The traits VoiceOver goes by.</summary>
    public static UIAccessibilityTrait Traits(NSObject o) => (UIAccessibilityTrait)Bits(o.Handle, Selector.GetHandle("accessibilityTraits"));

    /// <summary>A <c>CGPoint</c>, as a source-generated import takes one.</summary>
    public readonly record struct Spot(double X, double Y);

    /// <summary>What a finger finds at a place in the window, for VoiceOver.</summary>
    public static NSObject? Under(CGPoint at) =>
        Runtime.GetNSObject(Get(Root.Handle, Selector.GetHandle("accessibilityHitTest:withEvent:"), new Spot(at.X, at.Y), 0));

    const string Library = "/usr/lib/libobjc.dylib";

    [LibraryImport(Library, EntryPoint = "objc_msgSend")] private static partial byte Yes(IntPtr receiver, IntPtr selector);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] private static partial byte Yes(IntPtr receiver, IntPtr selector, nint a);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] private static partial byte Yes(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] public static partial void Call(IntPtr receiver, IntPtr selector, IntPtr a);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] public static partial void Call(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] public static partial void Call(IntPtr receiver, IntPtr selector, Spot a);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] public static partial IntPtr Get(IntPtr receiver, IntPtr selector, IntPtr a);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] private static partial IntPtr Get(IntPtr receiver, IntPtr selector, Spot a, IntPtr b);
    [LibraryImport(Library, EntryPoint = "objc_autoreleasePoolPush")] private static partial IntPtr PoolPush();
    [LibraryImport(Library, EntryPoint = "objc_autoreleasePoolPop")] private static partial void PoolPop(IntPtr pool);
    [LibraryImport(Library, EntryPoint = "objc_msgSend")] private static partial ulong Bits(IntPtr receiver, IntPtr selector);
}
