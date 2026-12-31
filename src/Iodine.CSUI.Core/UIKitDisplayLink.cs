using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>iOS's display link: a <c>CADisplayLink</c> on the main run loop.</summary>
internal sealed unsafe partial class UIKitDisplayLink : DisplayLink
{
    [StructLayout(LayoutKind.Sequential)]
    readonly struct FrameRates(float least, float most, float preferred)
    {
        public readonly float Least = least, Most = most, Preferred = preferred;
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial void SendRates(IntPtr receiver, IntPtr selector, FrameRates rates);

    static readonly List<UIKitDisplayLink> s_links = [];
    static readonly IntPtr s_setPaused = ObjC.Selector("setPaused:"), s_setRates = ObjC.Selector("setPreferredFrameRateRange:");

    readonly IntPtr _link, _target;

    /// <summary>Makes the link of a window, stopped.</summary>
    /// <param name="uiWindow">The <c>UIWindow</c>.</param>
    public UIKitDisplayLink(IntPtr uiWindow)
    {
        var pool = ObjC.PoolPush();
        try
        {
            var cls = ObjC.DefineClass("NSObject", "IodineRefresh",
                static c => ObjC.AddMethod(c, "refreshed:", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Refreshed, "v@:@"));
            _target = ObjC.Send(ObjC.Send(cls, "alloc"), "init");
            var refreshed = ObjC.Selector("refreshed:");
            var scene = ObjC.Send(uiWindow, "windowScene");
            var ofScene = ObjC.Selector("displayLinkWithTarget:selector:");
            _link = scene != 0 && ObjC.Responds(scene, ofScene) ? ObjC.Send(scene, ofScene, _target, refreshed) : 0;
            if (_link == 0)
            {
                _link = ObjC.Send(ObjC.Class("CADisplayLink"), ofScene, _target, refreshed);
            }

            ObjC.Send(_link, "retain");
            ObjC.SendBool(_link, s_setPaused, 1);
            ObjC.Send(_link, ObjC.Selector("addToRunLoop:forMode:"), ObjC.Send(ObjC.Class("NSRunLoop"), "mainRunLoop"), MainRunLoop.Mode);
        }
        finally { ObjC.PoolPop(pool); }

        s_links.Add(this);
    }

    protected override void Run(bool on) => ObjC.SendBool(_link, s_setPaused, on ? (byte)0 : (byte)1);

    protected override void Hurry(bool fast) => SendRates(_link, s_setRates, fast ? new(80, 120, 120) : default);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Refreshed(IntPtr self, IntPtr cmd, IntPtr link)
    {
        try
        {
            foreach (var l in s_links)
            {
                if (l._target == self)
                {
                    l.Refresh();
                    break;
                }
            }

            MainRunLoop.Wake();
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    public override void Dispose()
    {
        if (s_links.Remove(this))
        {
            ObjC.Send(_link, "invalidate");
            ObjC.Release(_link);
            ObjC.Release(_target);
        }
    }
}
