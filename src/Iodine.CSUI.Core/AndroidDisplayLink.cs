using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Android's display link: the choreographer, which tells of a refresh once each time it is asked, on a thread that sleeps in
/// a looper. The app's thread sleeps in SDL's wait, which no looper ends, so a thread of its own hears the refreshes and
/// wakes the app's. It sleeps for good while no frames are drawn.
/// </summary>
internal sealed unsafe partial class AndroidDisplayLink : DisplayLink
{
    const string Library = "libandroid.so";

    [LibraryImport(Library)] private static partial IntPtr ALooper_prepare(int options);
    [LibraryImport(Library)] private static partial void ALooper_acquire(IntPtr looper);
    [LibraryImport(Library)] private static partial void ALooper_wake(IntPtr looper);
    [LibraryImport(Library)] private static partial int ALooper_pollOnce(int milliseconds, int* file, int* events, void** data);
    [LibraryImport(Library)] private static partial IntPtr AChoreographer_getInstance();
    [LibraryImport(Library)] private static partial void AChoreographer_postFrameCallback(IntPtr choreographer, delegate* unmanaged[Cdecl]<nint, void*, void> callback, void* data);

    static IntPtr s_looper;
    static volatile bool s_wanted;
    static int s_refreshed;
    static bool s_asked;

    /// <summary>Makes the link of the app's window, stopped. Android has one window an app, so its links share the thread.</summary>
    public AndroidDisplayLink()
    {
        if (s_looper != 0)
        {
            return;
        }

        using var ready = new ManualResetEventSlim();
        new Thread(() => Listen(ready)) { IsBackground = true, Name = "Iodine refreshes" }.Start();
        ready.Wait();
    }

    static void Listen(ManualResetEventSlim ready)
    {
        var looper = ALooper_prepare(0);
        ALooper_acquire(looper);
        var choreographer = AChoreographer_getInstance();
        Volatile.Write(ref s_looper, looper);
        ready.Set();
        while (true)
        {
            if (s_wanted && !s_asked)
            {
                s_asked = true;
                AChoreographer_postFrameCallback(choreographer, &Refreshed, null);
            }

            _ = ALooper_pollOnce(-1, null, null, null);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Refreshed(nint nanoseconds, void* data)
    {
        try
        {
            s_asked = false;
            Volatile.Write(ref s_refreshed, 1);
            if (s_wanted)
            {
                Platform.Wake();
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }

    protected override void Run(bool on)
    {
        s_wanted = on;
        if (on)
        {
            Volatile.Write(ref s_refreshed, 0);
            ALooper_wake(s_looper);
        }
    }

    protected override void Hear()
    {
        if (Volatile.Read(ref s_refreshed) != 0)
        {
            Volatile.Write(ref s_refreshed, 0);
            Refresh();
        }
    }

    public override void Dispose() => Stop();
}
