using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Starts a window's frames on iOS with the display's refreshes. A frame asked for while nothing moves is drawn at once.
/// After it, the next waits for the display to say it is ready, so input is read as late as it can be and no frame waits
/// for a surface on the main thread. The link stops soon after the last frame, and an app that does nothing costs nothing.
/// </summary>
internal sealed unsafe partial class DisplayLink : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    readonly struct FrameRates(float least, float most, float preferred)
    {
        public readonly float Least = least, Most = most, Preferred = preferred;
    }

    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static partial void SendRates(IntPtr receiver, IntPtr selector, FrameRates rates);

    static readonly List<DisplayLink> s_links = [];
    static readonly IntPtr s_setPaused = ObjC.Selector("setPaused:"), s_setRates = ObjC.Selector("setPreferredFrameRateRange:");

    readonly IntPtr _link, _target;
    RefreshPacer _pacer;
    bool _running, _fast;

    /// <summary>Makes the link of a window, stopped.</summary>
    /// <param name="uiWindow">The <c>UIWindow</c>.</param>
    public DisplayLink(IntPtr uiWindow)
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

    /// <summary>Determines whether the next frame should wait for the display.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    /// <returns><see langword="true"/> from a frame until the refresh after it.</returns>
    public bool Holds(long now) => _pacer.Holds(now);

    /// <summary>Gets when the next frame may begin if no refresh comes before.</summary>
    /// <value>A <see cref="Clock.Now"/> value: 0 when it may begin at once.</value>
    public long Due => _pacer.Due;

    /// <summary>Notes that a frame was presented: the next waits for a refresh.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    public void Presented(long now)
    {
        _pacer.Presented(now);
        Hurry(_pacer.IsLively(now, SystemPower.Now.IsScarce));
        if (!_running)
        {
            _running = true;
            ObjC.SendBool(_link, s_setPaused, 0);
        }
    }

    /// <summary>Notes that a finger touched or moved: what follows it should be as smooth as the display can be.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    public void Touched(long now) => _pacer.Touched(now);

    /// <summary>Asks a 120 Hz display for its full rate, or leaves the rate to the system, as while power is scarce.</summary>
    void Hurry(bool fast)
    {
        if (fast != _fast)
        {
            _fast = fast;
            SendRates(_link, s_setRates, fast ? new(80, 120, 120) : default);
        }
    }

    void Refresh()
    {
        if (!_pacer.Refreshed())
        {
            Stop();
        }
    }

    /// <summary>Stops the link until the next frame, as when the app goes to the background.</summary>
    public void Stop()
    {
        _pacer.Rest();
        if (_running)
        {
            _running = false;
            ObjC.SendBool(_link, s_setPaused, 1);
        }
    }

    /// <summary>Gets a value indicating whether the link is telling of refreshes, for checks.</summary>
    /// <value><see langword="true"/> while frames are being drawn; otherwise, <see langword="false"/>.</value>
    internal bool IsRunning => _running;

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

    public void Dispose()
    {
        if (s_links.Remove(this))
        {
            ObjC.Send(_link, "invalidate");
            ObjC.Release(_link);
            ObjC.Release(_target);
        }
    }
}
