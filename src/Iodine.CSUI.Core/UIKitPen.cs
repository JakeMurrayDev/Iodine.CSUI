using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// A window's Apple Pencil on iOS: a gesture recognizer that recognizes nothing hears its touches, with the samples between
/// frames and the ones UIKit predicts, another hears it hover, and an interaction the double taps and squeezes of its side.
/// SDL passes on one sample a frame, and none of the rest.
/// </summary>
/// <remarks>
/// The touches go to SDL's view as well, where SDL's own events for them are left alone. When the system takes a touch
/// for a gesture of its own, it fails the recognizer, which gives the press up. What an older iOS can't tell stays at a
/// sample's defaults: how a Pencil that hovers leans before iOS 16.4, how far off it is before 16.1, its roll and its
/// squeeze before 17.5.
/// </remarks>
internal sealed unsafe partial class UIKitPen : IDisposable
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint PointIn(IntPtr receiver, IntPtr selector, IntPtr view);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint GetPoint(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial double DoubleIn(IntPtr receiver, IntPtr selector, IntPtr view);

    const nint Pencil = 2, Failed = 5, Began = 1, Changed = 2;

    static readonly List<UIKitPen> s_all = [];
    static readonly IntPtr s_place = ObjC.Selector("preciseLocationInView:"), s_location = ObjC.Selector("locationInView:"), s_force = ObjC.Selector("force"),
        s_most = ObjC.Selector("maximumPossibleForce"), s_altitude = ObjC.Selector("altitudeAngle"), s_azimuth = ObjC.Selector("azimuthAngleInView:"),
        s_roll = ObjC.Selector("rollAngle"), s_distance = ObjC.Selector("zOffset"), s_time = ObjC.Selector("timestamp"),
        s_coalesced = ObjC.Selector("coalescedTouchesForTouch:"), s_predicted = ObjC.Selector("predictedTouchesForTouch:"), s_count = ObjC.Selector("count"),
        s_at = ObjC.Selector("objectAtIndex:"), s_any = ObjC.Selector("anyObject"), s_contains = ObjC.Selector("containsObject:"), s_state = ObjC.Selector("state"),
        s_setState = ObjC.Selector("setState:"), s_info = ObjC.Selector("processInfo"), s_uptime = ObjC.Selector("systemUptime"),
        s_infoClass = ObjC.Class("NSProcessInfo"), s_interaction = ObjC.Class("UIPencilInteraction"), s_pose = ObjC.Selector("hoverPose"),
        s_poseAt = ObjC.Selector("location"), s_poseAzimuth = ObjC.Selector("azimuthAngle"), s_phase = ObjC.Selector("phase"),
        s_tapDoes = ObjC.Selector("preferredTapAction"), s_squeezeDoes = ObjC.Selector("preferredSqueezeAction"),
        s_onlyPencil = ObjC.Selector("prefersPencilOnlyDrawing"), s_showsTool = ObjC.Selector("prefersHoverToolPreview");

    static readonly bool s_touchRolls = ObjC.ObjectsRespond("UITouch", s_roll), s_hoverRolls = ObjC.ObjectsRespond("UIHoverGestureRecognizer", s_roll),
        s_hoverLeans = ObjC.ObjectsRespond("UIHoverGestureRecognizer", s_altitude) && ObjC.ObjectsRespond("UIHoverGestureRecognizer", s_azimuth),
        s_hoverLifts = ObjC.ObjectsRespond("UIHoverGestureRecognizer", s_distance), s_toldPreview = ObjC.Responds(s_interaction, s_showsTool);

    /// <summary>The person's setting that a Pencil draws, and fingers don't.</summary>
    public static bool OnlyPencilDraws => ObjC.GetBool(s_interaction, s_onlyPencil) != 0;

    /// <summary>The person's setting that a Pencil shows what its tool would do as it hovers, which is on where it isn't told.</summary>
    public static bool HoverShowsTool => !s_toldPreview || ObjC.GetBool(s_interaction, s_showsTool) != 0;

    readonly PlatformWindow _window;
    readonly IntPtr _view, _target, _touches, _hover, _side;
    readonly PenInput _input = new(), _pose = new();

    /// <summary>The touch being followed, while the Pencil is down, and where it was last.</summary>
    IntPtr _touch;
    Point _last;

    /// <summary>Hears a Pencil over a view.</summary>
    /// <param name="window">The window it is for.</param>
    /// <param name="view">The view its touches go to.</param>
    public UIKitPen(PlatformWindow window, IntPtr view)
    {
        _window = window;
        _view = view;
        var pool = ObjC.PoolPush();
        try
        {
            var recognizer = ObjC.DefineClass("UIGestureRecognizer", "IodinePenTouches", static c =>
            {
                ObjC.AddMethod(c, "touchesBegan:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&TouchesBegan, "v@:@@");
                ObjC.AddMethod(c, "touchesMoved:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&TouchesMoved, "v@:@@");
                ObjC.AddMethod(c, "touchesEnded:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&TouchesEnded, "v@:@@");
                ObjC.AddMethod(c, "touchesCancelled:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&TouchesCanceled, "v@:@@");
                ObjC.AddMethod(c, "reset", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Reset, "v@:");
            });
            var target = ObjC.DefineClass("NSObject", "IodinePen", static c =>
            {
                ObjC.AddMethod(c, "hovered:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Hovered, "v@:@");
                ObjC.AddMethod(c, "pencilInteraction:didReceiveTap:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Tapped, "v@:@@");
                ObjC.AddMethod(c, "pencilInteractionDidTap:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&TappedBefore, "v@:@");
                ObjC.AddMethod(c, "pencilInteraction:didReceiveSqueeze:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Squeezed, "v@:@@");
                ObjC.AddProtocol(c, ObjC.Protocol("UIPencilInteractionDelegate"));
            });
            _target = ObjC.Send(ObjC.Send(target, "alloc"), "init");
            _touches = Add(ObjC.Send(ObjC.Send(recognizer, "alloc"), ObjC.Selector("initWithTarget:action:"), 0, 0));
            ObjC.SendBool(_touches, ObjC.Selector("setCancelsTouchesInView:"), 0);
            ObjC.SendBool(_touches, ObjC.Selector("setDelaysTouchesEnded:"), 0);
            _hover = Add(ObjC.Send(ObjC.Send(ObjC.Class("UIHoverGestureRecognizer"), "alloc"), ObjC.Selector("initWithTarget:action:"), _target, ObjC.Selector("hovered:")));
            _side = ObjC.Send(ObjC.Send(s_interaction, "alloc"), "init");
            ObjC.Send(_side, ObjC.Selector("setDelegate:"), _target);
            ObjC.Send(view, ObjC.Selector("addInteraction:"), _side);
        }
        finally { ObjC.PoolPop(pool); }

        s_all.Add(this);
    }

    IntPtr Add(IntPtr recognizer)
    {
        var pencil = ObjC.SendInt(ObjC.Class("NSNumber"), ObjC.Selector("numberWithInteger:"), Pencil);
        ObjC.Send(recognizer, ObjC.Selector("setAllowedTouchTypes:"), ObjC.Send(ObjC.Class("NSArray"), ObjC.Selector("arrayWithObject:"), pencil));
        ObjC.Send(_view, ObjC.Selector("addGestureRecognizer:"), recognizer);
        return recognizer;
    }

    static UIKitPen? Of(IntPtr self)
    {
        foreach (var p in s_all)
        {
            if (p._touches == self || p._target == self)
            {
                return p;
            }
        }

        return null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void TouchesBegan(IntPtr self, IntPtr cmd, IntPtr touches, IntPtr uiEvent)
    {
        try
        {
            if (Of(self) is { _touch: 0 } p)
            {
                p._touch = ObjC.Send(touches, s_any);
                long when = p.Read(uiEvent, predicts: false);
                p._window.PenCame(new MouseDownEvent(p._last, MouseButton.Left, PlatformWindow.ModifiersNow, 1, PointerKind.Pen) { Pen = p._input }, when);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void TouchesMoved(IntPtr self, IntPtr cmd, IntPtr touches, IntPtr uiEvent)
    {
        try
        {
            if (Of(self) is { } p && p.Follows(touches))
            {
                long when = p.Read(uiEvent, predicts: true);
                p._window.PenCame(new MouseMoveEvent(p._last, PlatformWindow.ModifiersNow, PointerKind.Pen) { Pen = p._input }, when);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void TouchesEnded(IntPtr self, IntPtr cmd, IntPtr touches, IntPtr uiEvent)
    {
        try { Of(self)?.End(touches, uiEvent, canceled: false); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void TouchesCanceled(IntPtr self, IntPtr cmd, IntPtr touches, IntPtr uiEvent)
    {
        try { Of(self)?.End(touches, uiEvent, canceled: true); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    void End(IntPtr touches, IntPtr uiEvent, bool canceled)
    {
        if (Follows(touches))
        {
            long when = Read(uiEvent, predicts: false);
            _touch = 0;
            ObjC.SendInt(_touches, s_setState, Failed);
            _window.PenCame(new MouseUpEvent(_last, MouseButton.Left, PlatformWindow.ModifiersNow, PointerKind.Pen) { Pen = _input, IsCanceled = canceled }, when);
        }
    }

    /// <summary>UIKit is done with the recognizer's touches: if one is still down, something else has it now.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Reset(IntPtr self, IntPtr cmd)
    {
        try
        {
            if (Of(self) is { } p && p._touch != 0)
            {
                p._touch = 0;
                p._window.PenCame(new MouseUpEvent(p._last, MouseButton.Left, Modifiers.None, PointerKind.Pen) { IsCanceled = true }, Clock.Now);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    bool Follows(IntPtr touches) => _touch != 0 && ((long)ObjC.Send(touches, s_contains, _touch) & 0xFF) != 0;

    /// <summary>Reads the samples an event has for the touch, and where UIKit expects it next.</summary>
    /// <returns>When the last sample was, in stopwatch ticks.</returns>
    long Read(IntPtr uiEvent, bool predicts)
    {
        _input.Clear();
        double age = ObjC.GetDouble(ObjC.Send(s_infoClass, s_info), s_uptime);
        long now = Clock.Now;
        var all = ObjC.Send(uiEvent, s_coalesced, _touch);
        nint count = all == 0 ? 0 : ObjC.GetInt(all, s_count);
        for (nint i = 0; i < count; i++)
        {
            _input.Add(SampleOf(ObjC.SendInt(all, s_at, i), age, now));
        }

        if (count == 0)
        {
            _input.Add(SampleOf(_touch, age, now));
        }

        var next = predicts ? ObjC.Send(uiEvent, s_predicted, _touch) : 0;
        nint guesses = next == 0 ? 0 : ObjC.GetInt(next, s_count);
        for (nint i = 0; i < guesses; i++)
        {
            _input.Predict(SampleOf(ObjC.SendInt(next, s_at, i), age, now));
        }

        _last = _input.Latest.Position;
        return Math.Min(_input.Latest.Timestamp, now);
    }

    PenSample SampleOf(IntPtr touch, double uptime, long now)
    {
        double most = ObjC.GetDouble(touch, s_most);
        return new PenSample(_window.ToLogical(PointIn(touch, s_place, _view)), most > 0 ? (float)Math.Clamp(ObjC.GetDouble(touch, s_force) / most, 0, 1) : 0.5f)
        {
            Altitude = (float)(ObjC.GetDouble(touch, s_altitude) * (180 / Math.PI)),
            Azimuth = PenAngles.Turn(DoubleIn(touch, s_azimuth, _view)),
            Roll = s_touchRolls ? PenAngles.HalfTurn(ObjC.GetDouble(touch, s_roll)) : 0,
            Timestamp = now + (long)((ObjC.GetDouble(touch, s_time) - uptime) * System.Diagnostics.Stopwatch.Frequency),
        };
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Hovered(IntPtr self, IntPtr cmd, IntPtr recognizer)
    {
        try
        {
            if (Of(self) is not { _touch: 0 } p)
            {
                return;
            }

            long now = Clock.Now;
            if (ObjC.GetInt(recognizer, s_state) is not (Began or Changed))
            {
                p._window.PenCame(new PointerLeaveEvent(), now);
                return;
            }

            p.Pose(p._input, PointIn(recognizer, s_location, p._view), s_hoverLeans ? DoubleIn(recognizer, s_azimuth, p._view) : 0, recognizer,
                s_hoverLeans, s_hoverRolls, s_hoverLifts, now);
            p._window.PenCame(new MouseMoveEvent(p._input.Latest.Position, PlatformWindow.ModifiersNow, PointerKind.Pen) { Pen = p._input }, now);
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>
    /// Notes how a Pencil that hovers is held, which a recognizer and a gesture's pose say with the same names: how it leans,
    /// rolls and lifts, where this version of iOS says each.
    /// </summary>
    void Pose(PenInput input, ObjC.CGPoint at, double azimuth, IntPtr pose, bool leans, bool rolls, bool lifts, long now)
    {
        input.Clear();
        input.Add(new PenSample(_window.ToLogical(at), 0)
        {
            Altitude = leans ? (float)(ObjC.GetDouble(pose, s_altitude) * (180 / Math.PI)) : 90,
            Azimuth = PenAngles.Turn(azimuth),
            Roll = rolls ? PenAngles.HalfTurn(ObjC.GetDouble(pose, s_roll)) : 0,
            Distance = lifts ? (float)Math.Clamp(ObjC.GetDouble(pose, s_distance), 0, 1) : 0,
            Timestamp = now,
        });
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Tapped(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr tap)
    {
        try { Of(self)?.Gestured(PenGesture.DoubleTap, PenGesturePhase.Ended, tap); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    /// <summary>A double tap before iOS 17.5, which tells nothing of the Pencil. A later one calls the method above alone.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void TappedBefore(IntPtr self, IntPtr cmd, IntPtr interaction)
    {
        try { Of(self)?.Gestured(PenGesture.DoubleTap, PenGesturePhase.Ended, 0); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Squeezed(IntPtr self, IntPtr cmd, IntPtr interaction, IntPtr squeeze)
    {
        try { Of(self)?.Gestured(PenGesture.Squeeze, PhaseOf(ObjC.GetInt(squeeze, s_phase)), squeeze); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    void Gestured(PenGesture gesture, PenGesturePhase phase, IntPtr told)
    {
        var chosen = ObjC.GetInt(s_interaction, gesture == PenGesture.Squeeze ? s_squeezeDoes : s_tapDoes);
        var pose = told == 0 ? 0 : ObjC.Send(told, s_pose);
        long now = Clock.Now;
        if (pose != 0)
        {
            Pose(_pose, GetPoint(pose, s_poseAt), ObjC.GetDouble(pose, s_poseAzimuth), pose, leans: true, rolls: true, lifts: true, now);
        }

        _window.PenCame(new PenGestureEvent(gesture, ActionOf(chosen), phase) { Pen = pose != 0 ? _pose : null }, now);
    }

    /// <summary>UIKit's <c>UIPencilPreferredAction</c>, by its number. One it has gained since asks for nothing the app knows.</summary>
    internal static PenAction ActionOf(nint chosen) => chosen switch
    {
        1 => PenAction.SwitchEraser,
        2 => PenAction.SwitchPrevious,
        3 => PenAction.ShowColors,
        4 => PenAction.ShowInkAttributes,
        5 => PenAction.ShowToolsAtPen,
        6 => PenAction.RunShortcut,
        _ => PenAction.None,
    };

    internal static PenGesturePhase PhaseOf(nint phase) => phase switch
    {
        0 => PenGesturePhase.Began,
        1 => PenGesturePhase.Changed,
        2 => PenGesturePhase.Ended,
        _ => PenGesturePhase.Canceled,
    };

    public void Dispose()
    {
        if (!s_all.Remove(this))
        {
            return;
        }

        foreach (var recognizer in (ReadOnlySpan<IntPtr>)[_touches, _hover])
        {
            ObjC.Send(_view, ObjC.Selector("removeGestureRecognizer:"), recognizer);
            ObjC.Release(recognizer);
        }

        ObjC.Send(_view, ObjC.Selector("removeInteraction:"), _side);
        ObjC.Release(_side);
        ObjC.Release(_target);
    }
}
