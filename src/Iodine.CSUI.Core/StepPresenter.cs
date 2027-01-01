using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Shows what was drawn into Metal layers in one Core Animation transaction, with whatever else changes in it, so the
/// system's views move in the same frame as the window's own drawing.
/// </summary>
/// <remarks>
/// <para>A layer has <c>presentsWithTransaction</c> for this, and then the app itself must present the drawable, on the main
/// thread, once the GPU's work is scheduled. wgpu knows the setting but offers no way to it, and hands the drawable to a
/// command buffer instead, whose own <c>present</c> comes from another thread and misses the transaction.</para>
/// <para>So the layer becomes one of a class made here, whose <c>nextDrawable</c> notes the drawable, and the drawable one
/// of a class whose <c>present</c> only says that it was asked for: the GPU's work is scheduled then. The <c>present</c> it
/// had is called here. If the system ever presents another way, waiting for it times out, and after a few such frames
/// everything goes on as without this: a hosted view may then be a frame off while it moves.</para>
/// </remarks>
internal static unsafe partial class StepPresenter
{
    const string Runtime = "/usr/lib/libobjc.A.dylib", System = "/usr/lib/libSystem.B.dylib";

    /// <summary>How long a frame waits for the GPU's work to be scheduled, in nanoseconds, and how many frames may miss it.</summary>
    const long Patience = 50_000_000;
    const int MissesAllowed = 3;

    [LibraryImport(Runtime, EntryPoint = "object_setClass")] private static partial IntPtr SetClass(IntPtr obj, IntPtr cls);
    [LibraryImport(Runtime, EntryPoint = "object_getClass")] private static partial IntPtr ClassOf(IntPtr obj);
    [LibraryImport(Runtime, EntryPoint = "class_getName")] private static partial byte* NameOf(IntPtr cls);
    [LibraryImport(Runtime, EntryPoint = "class_getMethodImplementation")] private static partial IntPtr ImplementationOf(IntPtr cls, IntPtr selector);
    [LibraryImport(System)] private static partial IntPtr dispatch_semaphore_create(nint value);
    [LibraryImport(System)] private static partial nint dispatch_semaphore_signal(IntPtr semaphore);
    [LibraryImport(System)] private static partial nint dispatch_semaphore_wait(IntPtr semaphore, ulong timeout);
    [LibraryImport(System)] private static partial ulong dispatch_time(ulong when, long delta);

    static IntPtr s_layerClass, s_drawableClass, s_plainPresent, s_next, s_asked, s_nextDrawable, s_present, s_retain, s_release, s_setInStep, s_inStep;
    static IntPtr s_transaction, s_begin, s_commit, s_setDisableActions;

    /// <summary>The drawables of this frame, and in the same places those of them the GPU's work isn't scheduled for yet. Another thread clears these.</summary>
    static IntPtr[] s_caught = new IntPtr[4], s_waiting = new IntPtr[4];
    static int s_count, s_misses, s_late;
    static bool s_catching;

    /// <summary>Gets a value indicating whether the system presents as this expects, which only trying tells.</summary>
    /// <value><see langword="true"/> until several frames in a row have missed their transaction.</value>
    public static bool Works => s_misses < MissesAllowed;

    /// <summary>Gets how many drawables were presented in step with a transaction, for checks.</summary>
    /// <value>The count since the process began.</value>
    public static long Presented { get; private set; }

    /// <summary>Gets how long the last frame waited for the GPU's work to be scheduled, for measuring.</summary>
    /// <value>The time in milliseconds.</value>
    public static double WaitMs { get; private set; }

    /// <summary>Has a layer present in step with transactions, or by itself again.</summary>
    /// <param name="layer">The <c>CAMetalLayer</c>.</param>
    /// <param name="on"><see langword="true"/> to present it in step. wgpu turns it off whenever the surface is configured.</param>
    public static void Follow(IntPtr layer, bool on)
    {
        Prepare(layer);
        if (on && ClassOf(layer) != s_layerClass)
        {
            SetClass(layer, s_layerClass);
        }

        if (ObjC.GetBool(layer, s_inStep) != 0 != on)
        {
            ObjC.SendBool(layer, s_setInStep, on ? (byte)1 : (byte)0);
        }
    }

    static void Prepare(IntPtr layer)
    {
        if (s_layerClass != 0)
        {
            return;
        }

        s_nextDrawable = ObjC.Selector("nextDrawable");
        s_present = ObjC.Selector("present");
        s_retain = ObjC.Selector("retain");
        s_release = ObjC.Selector("release");
        s_setInStep = ObjC.Selector("setPresentsWithTransaction:");
        s_inStep = ObjC.Selector("presentsWithTransaction");
        s_transaction = ObjC.Class("CATransaction");
        s_begin = ObjC.Selector("begin");
        s_commit = ObjC.Selector("commit");
        s_setDisableActions = ObjC.Selector("setDisableActions:");
        s_asked = dispatch_semaphore_create(0);
        var plain = ClassOf(layer);
        s_next = ImplementationOf(plain, s_nextDrawable);
        s_layerClass = ObjC.DefineClass(Marshal.PtrToStringUTF8((IntPtr)NameOf(plain))!, "IodineMetalLayer", static c =>
            ObjC.AddMethod(c, "nextDrawable", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)&NextDrawable, "@@:"));
    }

    /// <summary>
    /// Starts noting the drawables that layers in step give out. A frame before that was asked for after all, only late, was
    /// slow and not presented another way, so it is no miss.
    /// </summary>
    /// <param name="surfaces">The most drawables the frame can have.</param>
    public static void Begin(int surfaces)
    {
        Forget();
        if (surfaces > s_caught.Length)
        {
            int length = (int)BitOperations.RoundUpToPowerOf2((uint)surfaces);
            s_caught = new IntPtr[length];
            Volatile.Write(ref s_waiting, new IntPtr[length]);
        }

        while (dispatch_semaphore_wait(s_asked, 0) == 0)
        {
        }

        if (Interlocked.Exchange(ref s_late, 0) != 0)
        {
            s_misses = 0;
        }

        s_catching = true;
    }

    /// <summary>
    /// Presents every drawable noted since <see cref="Begin"/> in one transaction, after wgpu was told to present them.
    /// </summary>
    /// <param name="with">Makes the changes that are to show with them.</param>
    /// <param name="scene">What to give it.</param>
    public static void Commit(Action<Scene> with, Scene scene)
    {
        s_catching = false;
        long from = Clock.Now;
        ulong until = dispatch_time(0, Patience);
        while (Waits() && dispatch_semaphore_wait(s_asked, until) == 0)
        {
        }

        bool all = !Waits();
        WaitMs = Clock.Between(from, Clock.Now);
        if (Works)
        {
            s_misses = all ? 0 : s_misses + 1;
        }

        ObjC.Send(s_transaction, s_begin);
        ObjC.SendBool(s_transaction, s_setDisableActions, 1);
        try
        {
            with(scene);
            for (int i = 0; i < s_count; i++)
            {
                ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)s_plainPresent)(s_caught[i], s_present);
                Presented += all ? 1 : 0;
            }
        }
        finally
        {
            ObjC.Send(s_transaction, s_commit);
            if (Forget() && !all)
            {
                s_misses = 0;
            }
        }
    }

    /// <summary>Lets go of the drawables noted, when nothing is drawn after all.</summary>
    public static void Cancel()
    {
        s_catching = false;
        Forget();
    }

    /// <summary>Whether the GPU's work for any drawable of this frame isn't scheduled yet.</summary>
    static bool Waits()
    {
        for (int i = 0; i < s_count; i++)
        {
            if (Volatile.Read(ref s_waiting[i]) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Lets go of this frame's drawables. One asked for before this is told here, and one asked for after it is told as late
    /// (<see cref="Asked"/>), so none that was only slow goes unnoticed and is taken for one presented another way.
    /// </summary>
    /// <returns>Whether all of them had been asked for.</returns>
    static bool Forget()
    {
        bool all = true;
        for (int i = 0; i < s_count; i++)
        {
            all &= Interlocked.Exchange(ref s_waiting[i], 0) == 0;
            ObjC.Send(s_caught[i], s_release);
            s_caught[i] = 0;
        }

        s_count = 0;
        return all;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr NextDrawable(IntPtr self, IntPtr cmd)
    {
        IntPtr drawable = 0;
        try
        {
            drawable = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr>)s_next)(self, cmd);
            if (drawable != 0 && s_catching && Works && s_count < s_caught.Length)
            {
                Note(drawable);
            }
        }
        catch (Exception ex) { Platform.Fail(ex); }

        return drawable;
    }

    static void Note(IntPtr drawable)
    {
        if (s_drawableClass == 0)
        {
            var plain = ClassOf(drawable);
            s_plainPresent = ImplementationOf(plain, s_present);
            s_drawableClass = ObjC.DefineClass(Marshal.PtrToStringUTF8((IntPtr)NameOf(plain))!, "IodineMetalDrawable", static c =>
                ObjC.AddMethod(c, "present", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&Asked, "v@:"));
        }

        ObjC.Send(drawable, s_retain);
        SetClass(drawable, s_drawableClass);
        s_caught[s_count] = drawable;
        Volatile.Write(ref s_waiting[s_count++], drawable);
    }

    /// <summary>
    /// The GPU's work for a drawable is scheduled: said for that one alone, as one of a frame that wasn't waited for any
    /// longer may still come, while the next frame waits for its own.
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Asked(IntPtr self, IntPtr cmd)
    {
        try
        {
            var waiting = Volatile.Read(ref s_waiting);
            for (int i = 0; i < waiting.Length; i++)
            {
                if (Interlocked.CompareExchange(ref waiting[i], 0, self) == self)
                {
                    dispatch_semaphore_signal(s_asked);
                    return;
                }
            }

            Volatile.Write(ref s_late, 1);
        }
        catch (Exception ex) { Platform.Fail(ex); }
    }
}
