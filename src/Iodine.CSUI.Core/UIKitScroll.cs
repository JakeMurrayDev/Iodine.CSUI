using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// A window's scrolling with a trackpad or a mouse on iOS. UIKit gives it to pan gesture recognizers that ask for it: one here
/// hears trackpads, which say when the fingers lift and how fast they went, and another the notches of wheels. SDL reads
/// a mouse's wheel from the game controller framework instead, with neither, and hears no trackpad at all.
/// </summary>
internal sealed unsafe partial class UIKitScroll : IDisposable
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint PointIn(IntPtr receiver, IntPtr selector, IntPtr view);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SetPoint(IntPtr receiver, IntPtr selector, ObjC.CGPoint point, IntPtr view);

    const nint Discrete = 1, Continuous = 2, ScrollEvent = 10;

    static readonly List<UIKitScroll> s_all = [];
    static readonly IntPtr s_state = ObjC.Selector("state"), s_location = ObjC.Selector("locationInView:"), s_type = ObjC.Selector("type"),
        s_translation = ObjC.Selector("translationInView:"), s_setTranslation = ObjC.Selector("setTranslation:inView:"), s_velocity = ObjC.Selector("velocityInView:");

    readonly PlatformWindow _window;
    readonly IntPtr _view, _target, _trackpad, _wheel;

    /// <summary>How far each recognizer's pointer seems to have gone since its scroll began: UIKit moves the place it gives with the content.</summary>
    ObjC.CGPoint _gone;

    /// <summary>Hears the scrolls over a view.</summary>
    /// <param name="window">The window they are for.</param>
    /// <param name="view">The view its touches go to.</param>
    public UIKitScroll(PlatformWindow window, IntPtr view)
    {
        _window = window;
        _view = view;
        var pool = ObjC.PoolPush();
        try
        {
            var cls = ObjC.DefineClass("NSObject", "IodineScroll", static c =>
            {
                ObjC.AddMethod(c, "scrolled:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Scrolled, "v@:@");
                ObjC.AddMethod(c, "gestureRecognizer:shouldReceiveEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, byte>)&Receives, "B@:@@");
                ObjC.AddProtocol(c, ObjC.Protocol("UIGestureRecognizerDelegate"));
            });
            _target = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
            _trackpad = Recognizer(Continuous);
            _wheel = Recognizer(Discrete);
        }
        finally { ObjC.PoolPop(pool); }

        s_all.Add(this);
    }

    IntPtr Recognizer(nint scrolls)
    {
        var pan = ObjC.Send(ObjC.Send(ObjC.Class("UIPanGestureRecognizer"), "alloc"), ObjC.Selector("initWithTarget:action:"), _target, ObjC.Selector("scrolled:"));
        ObjC.Send(pan, ObjC.Selector("setAllowedTouchTypes:"), ObjC.Send(ObjC.Class("NSArray"), "array"));
        ObjC.SendInt(pan, ObjC.Selector("setAllowedScrollTypesMask:"), scrolls);
        ObjC.Send(pan, ObjC.Selector("setDelegate:"), _target);
        ObjC.Send(_view, ObjC.Selector("addGestureRecognizer:"), pan);
        return pan;
    }

    static UIKitScroll? Of(IntPtr target)
    {
        foreach (var s in s_all)
        {
            if (s._target == target)
            {
                return s;
            }
        }

        return null;
    }

    /// <summary>
    /// UIKit asks this as fingers are laid on the trackpad, before they move: a view that coasts under the pointer stops, as
    /// the system's lists do.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte Receives(IntPtr self, IntPtr cmd, IntPtr recognizer, IntPtr uiEvent)
    {
        try
        {
            if (Of(self) is { } s && recognizer == s._trackpad && ObjC.GetInt(uiEvent, s_type) == ScrollEvent && ObjC.GetInt(recognizer, s_state) == 0)
            {
                s._window.Scrolled(null, default, default, ScrollPhase.Began, precise: true);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return 1;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Scrolled(IntPtr self, IntPtr cmd, IntPtr recognizer)
    {
        const nint Began = 1, Changed = 2, Ended = 3;
        try
        {
            if (Of(self) is not { } s)
            {
                return;
            }

            nint state = ObjC.GetInt(recognizer, s_state);
            var by = PointIn(recognizer, s_translation, s._view);
            SetPoint(recognizer, s_setTranslation, default, s._view);
            s._gone = state == Began ? by : new(s._gone.X + by.X, s._gone.Y + by.Y);
            s.Tell(recognizer, by, state switch
            {
                Began => ScrollPhase.Began,
                Changed => ScrollPhase.Changed,
                _ => ScrollPhase.Ended,
            }, state == Ended);
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    void Tell(IntPtr recognizer, ObjC.CGPoint by, ScrollPhase phase, bool letGo = false)
    {
        var at = PointIn(recognizer, s_location, _view);
        at = new(at.X - _gone.X, at.Y - _gone.Y);
        bool precise = recognizer == _trackpad;
        var speed = letGo && precise ? PointIn(recognizer, s_velocity, _view) : default;
        _window.Scrolled(at, by, speed, phase, precise);
    }

    public void Dispose()
    {
        if (s_all.Remove(this))
        {
            foreach (var pan in (ReadOnlySpan<IntPtr>)[_trackpad, _wheel])
            {
                ObjC.Send(pan, ObjC.Selector("setDelegate:"), 0);
                ObjC.Send(_view, ObjC.Selector("removeGestureRecognizer:"), pan);
                ObjC.Release(pan);
            }

            ObjC.Release(_target);
        }
    }
}
