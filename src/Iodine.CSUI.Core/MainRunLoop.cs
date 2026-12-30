using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Sleeping in the main thread's run loop on iOS. SDL's own wait there asks for events a thousand times a second, which
/// kept a processor core 8 % busy in an app that did nothing. The system's run loop sleeps until something happens: a
/// touch, a timer of the system's, the display link, or <see cref="Wake"/> from any thread.
/// </summary>
internal static unsafe partial class MainRunLoop
{
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [StructLayout(LayoutKind.Sequential)]
    struct SourceContext
    {
        public nint Version;
        public IntPtr Info, Retain, Release, CopyDescription, Equal, Hash, Schedule, Cancel;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Perform;
    }

    [LibraryImport(CF)] private static partial IntPtr CFRunLoopGetMain();
    [LibraryImport(CF)] private static partial IntPtr CFRunLoopSourceCreate(IntPtr allocator, nint order, SourceContext* context);
    [LibraryImport(CF)] private static partial void CFRunLoopAddSource(IntPtr loop, IntPtr source, IntPtr mode);
    [LibraryImport(CF)] private static partial void CFRunLoopSourceSignal(IntPtr source);
    [LibraryImport(CF)] private static partial void CFRunLoopWakeUp(IntPtr loop);
    [LibraryImport(CF)] private static partial int CFRunLoopRunInMode(IntPtr mode, double seconds, byte returnAfterSourceHandled);

    static IntPtr s_loop, s_source, s_mode;
    static volatile bool s_sleeping;
    static long s_queuesElsewhere;

    /// <summary>For how long after another thread said it queues an event the loop looks for it, and how long it sleeps between.</summary>
    static readonly long s_soon = System.Diagnostics.Stopwatch.Frequency / 50;
    const int Nap = 2;

    static int s_thread;

    /// <summary>Gets the mode the loop sleeps in.</summary>
    /// <value>The default mode's name, a string the system owns.</value>
    public static IntPtr Mode => s_mode;

    /// <summary>Makes the source that wakes the loop. The main thread calls it once, before it first sleeps.</summary>
    public static void Start()
    {
        if (s_source != 0)
        {
            return;
        }

        var library = NativeLibrary.Load(CF);
        s_mode = *(IntPtr*)NativeLibrary.GetExport(library, "kCFRunLoopDefaultMode");
        var common = *(IntPtr*)NativeLibrary.GetExport(library, "kCFRunLoopCommonModes");
        var context = new SourceContext { Perform = &Woken };
        s_thread = Environment.CurrentManagedThreadId;
        s_loop = CFRunLoopGetMain();
        s_source = CFRunLoopSourceCreate(0, 0, &context);
        CFRunLoopAddSource(s_loop, s_source, common);
    }

    /// <summary>
    /// Sleeps until something happens or the time is up. A wake that came since the loop last slept ends it at once, so
    /// one between looking for work and sleeping isn't missed. While another thread may still be queuing an event, it only naps.
    /// </summary>
    /// <param name="milliseconds">How long at most, or -1 for good.</param>
    public static void Sleep(int milliseconds)
    {
        if (Clock.Now - Volatile.Read(ref s_queuesElsewhere) < s_soon)
        {
            milliseconds = milliseconds < 0 ? Nap : Math.Min(milliseconds, Nap);
        }

        s_sleeping = true;
        try { _ = CFRunLoopRunInMode(s_mode, milliseconds < 0 ? 1e9 : milliseconds / 1000.0, 1); }
        finally { s_sleeping = false; }
    }

    /// <summary>Ends the loop's sleep, now or the next time it would sleep. Any thread may call it.</summary>
    public static void Wake()
    {
        if (s_source != 0)
        {
            CFRunLoopSourceSignal(s_source);
            CFRunLoopWakeUp(s_loop);
        }
    }

    /// <summary>
    /// SDL queued an event. One queued while the loop sleeps, by a system callback that isn't an input source, or on another
    /// thread, as a hardware keyboard's are, must end the sleep; one queued while events are being taken needs nothing. SDL says
    /// so just before the event is in its queue, so what another thread queues may not be there yet when the loop looks.
    /// </summary>
    public static void Queued()
    {
        bool elsewhere = Environment.CurrentManagedThreadId != s_thread;
        if (elsewhere)
        {
            Volatile.Write(ref s_queuesElsewhere, Clock.Now);
        }

        if (elsewhere || s_sleeping)
        {
            Wake();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Woken(IntPtr info)
    {
    }
}
