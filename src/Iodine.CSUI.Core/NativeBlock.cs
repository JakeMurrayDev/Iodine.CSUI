using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// An Objective-C block around a static function and an object: what Apple's APIs take where C has a function pointer and a
/// context. It lies on the stack for the call it is passed to; whoever keeps it copies it, and the last copy lets the object go.
/// </summary>
/// <remarks>The layout is the one clang's block ABI documents. The function's first argument is the block.</remarks>
internal unsafe ref struct NativeBlock
{
    const int HasCopyDispose = 1 << 25;

    [StructLayout(LayoutKind.Sequential)]
    struct Literal
    {
        public IntPtr Isa;
        public int Flags, Reserved;
        public IntPtr Invoke;
        public Descriptor* Descriptor;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Descriptor
    {
        public nuint Reserved, Size;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> Copy;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Dispose;
    }

    static readonly IntPtr s_system = NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), s_onStack = NativeLibrary.GetExport(s_system, "_NSConcreteStackBlock"),
        s_onHeap = NativeLibrary.GetExport(s_system, "_NSConcreteMallocBlock"), s_holds = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, void>)&Nothing;
    static readonly Descriptor* s_descriptor = Describe();

    static int s_alive;

    Literal _block;

    /// <summary>Makes a block that calls a function with an object to find again with <see cref="Target{T}"/>.</summary>
    /// <param name="invoke">A static unmanaged function whose first argument is the block and whose others are the block's.</param>
    /// <param name="target">The object, kept until the last copy of the block is gone.</param>
    public NativeBlock(IntPtr invoke, object target)
    {
        _block = new Literal
        {
            Isa = s_onStack,
            Flags = HasCopyDispose,
            Invoke = invoke,
            Descriptor = s_descriptor,
            Target = GCHandle.ToIntPtr(GCHandle.Alloc(target)),
        };
    }

    /// <summary>How many copies are held by whoever they were passed to, for checks.</summary>
    internal static int Alive => Volatile.Read(ref s_alive);

    /// <summary>The block to pass. It is good as long as this variable, which can only be on the stack.</summary>
    public IntPtr Pointer => (IntPtr)Unsafe.AsPointer(ref _block);

    /// <summary>The object of the block a function was called with.</summary>
    public static T Target<T>(IntPtr block) where T : class => (T)GCHandle.FromIntPtr(((Literal*)block)->Target).Target!;

    /// <summary>
    /// Makes an Objective-C object that holds one of .NET's for as long as anything there holds it: a block that does nothing.
    /// It is the autorelease pool's.
    /// </summary>
    /// <param name="target">The object, which <see cref="HeldBy{T}"/> finds again.</param>
    public static IntPtr Holding(object target)
    {
        var block = new NativeBlock(s_holds, target);
        var held = ObjC.Send(ObjC.Send(block.Pointer, "copy"), "autorelease");
        block.Dispose();
        return held;
    }

    /// <summary>The object that one made by <see cref="Holding"/> holds, or null for any other Objective-C object.</summary>
    public static T? HeldBy<T>(IntPtr held) where T : class =>
        held != 0 && ObjC.Send(held, "class") == s_onHeap && ((Literal*)held)->Invoke == s_holds ? GCHandle.FromIntPtr(((Literal*)held)->Target).Target as T : null;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Nothing(IntPtr block) { }

    /// <summary>Lets go of the stack's own hold on the object, once the call the block was passed to has returned.</summary>
    public void Dispose()
    {
        GCHandle.FromIntPtr(_block.Target).Free();
        _block.Target = 0;
    }

    static Descriptor* Describe()
    {
        var d = (Descriptor*)NativeMemory.AllocZeroed((nuint)sizeof(Descriptor));
        d->Size = (nuint)sizeof(Literal);
        d->Copy = &Copied;
        d->Dispose = &Disposed;
        return d;
    }

    /// <summary>The runtime copied the block's bytes to the heap: the copy takes a handle of its own.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Copied(IntPtr to, IntPtr from)
    {
        try
        {
            ((Literal*)to)->Target = GCHandle.ToIntPtr(GCHandle.Alloc(GCHandle.FromIntPtr(((Literal*)from)->Target).Target));
            Interlocked.Increment(ref s_alive);
        }
        catch (Exception e) { Platform.Fail(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Disposed(IntPtr block)
    {
        try
        {
            GCHandle.FromIntPtr(((Literal*)block)->Target).Free();
            Interlocked.Decrement(ref s_alive);
        }
        catch (Exception e) { Platform.Fail(e); }
    }
}
