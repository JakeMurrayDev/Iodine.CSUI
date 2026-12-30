using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Hears a pointer go down on one of the system's views, which takes it from the window: a popup that closes when something
/// outside it is pressed has to know.
/// </summary>
/// <remarks>
/// It is a gesture recognizer on the view around all of them, which the system tells of a pointer before the view that takes
/// it. It fails at once, so it holds back nothing and no gesture waits for it. That the pointer came up again isn't heard: a
/// control of AppKit's takes every event itself until then.
/// </remarks>
internal static unsafe class NativePresses
{
    static readonly bool s_ui = OperatingSystem.IsIOS();

    static readonly IntPtr s_view = ObjC.Selector("view"), s_place = ObjC.Selector("locationInView:"), s_setState = ObjC.Selector("setState:"),
        s_any = ObjC.Selector("anyObject"), s_type = ObjC.Selector("type");

    /// <summary>Has a view say when a pointer goes down on what is in it.</summary>
    /// <param name="view">The view, which <see cref="NativeStack.Pressed"/> is given.</param>
    public static void Watch(IntPtr view)
    {
        var cls = ObjC.DefineClass(s_ui ? "UIGestureRecognizer" : "NSGestureRecognizer", "IodinePressRecognizer", static c =>
        {
            if (s_ui)
            {
                ObjC.AddMethod(c, "touchesBegan:withEvent:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Touched, "v@:@@");
                return;
            }

            ObjC.AddMethod(c, "mouseDown:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&LeftDown, "v@:@");
            ObjC.AddMethod(c, "rightMouseDown:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&RightDown, "v@:@");
            ObjC.AddMethod(c, "otherMouseDown:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&OtherDown, "v@:@");
        });
        var recognizer = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
        foreach (string holdsBack in s_ui
            ? (ReadOnlySpan<string>)["setCancelsTouchesInView:", "setDelaysTouchesBegan:", "setDelaysTouchesEnded:"]
            : ["setDelaysPrimaryMouseButtonEvents:", "setDelaysSecondaryMouseButtonEvents:", "setDelaysOtherMouseButtonEvents:"])
        {
            ObjC.SendBool(recognizer, ObjC.Selector(holdsBack), 0);
        }

        ObjC.Send(view, ObjC.Selector("addGestureRecognizer:"), recognizer);
        ObjC.Release(recognizer);
    }

    static void Down(IntPtr recognizer, MouseButton button, PointerKind pointer)
    {
        const nint Failed = 5;
        var view = ObjC.Send(recognizer, s_view);
        var at = AppleView.PointFrom(recognizer, s_place, view);
        ObjC.SendInt(recognizer, s_setState, Failed);
        NativeStack.Pressed(view, at, button, pointer);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Touched(IntPtr self, IntPtr cmd, IntPtr touches, IntPtr e)
    {
        const nint Pencil = 2, IndirectPointer = 3;
        try
        {
            Down(self, MouseButton.Left, ObjC.GetInt(ObjC.Send(touches, s_any), s_type) switch
            {
                Pencil => PointerKind.Pen,
                IndirectPointer => PointerKind.Mouse,
                _ => PointerKind.Touch,
            });
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void LeftDown(IntPtr self, IntPtr cmd, IntPtr e)
    {
        try { Down(self, MouseButton.Left, PointerKind.Mouse); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void RightDown(IntPtr self, IntPtr cmd, IntPtr e)
    {
        try { Down(self, MouseButton.Right, PointerKind.Mouse); }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void OtherDown(IntPtr self, IntPtr cmd, IntPtr e)
    {
        try { Down(self, MouseButton.Middle, PointerKind.Mouse); }
        catch (Exception ex) { Platform.Fail(ex); }
    }
}
