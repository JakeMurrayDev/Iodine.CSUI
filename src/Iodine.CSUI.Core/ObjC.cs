using System.Runtime.InteropServices;
using System.Text;

namespace Iodine.CSUI;

/// <summary>
/// The Objective-C runtime calls the macOS shell needs beyond <see cref="ObjC"/>'s basics: classes of our own (a
/// menu's target, a drag's source), and message sends with the argument shapes AppKit's methods take. Each
/// <c>objc_msgSend</c> import is the method's own C signature, as arm64 requires.
/// </summary>
internal static unsafe partial class ObjC
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Runtime, EntryPoint = "objc_getClass")] private static partial IntPtr GetClass(byte* name);
    [LibraryImport(Runtime, EntryPoint = "objc_allocateClassPair")] private static partial IntPtr AllocateClassPair(IntPtr superclass, byte* name, nuint extraBytes);
    [LibraryImport(Runtime, EntryPoint = "objc_registerClassPair")] public static partial void RegisterClassPair(IntPtr cls);
    [LibraryImport(Runtime, EntryPoint = "class_addMethod")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool AddMethod(IntPtr cls, IntPtr selector, IntPtr imp, byte* types);
    [LibraryImport(Runtime, EntryPoint = "class_addProtocol")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool AddProtocol(IntPtr cls, IntPtr protocol);
    [LibraryImport(Runtime, EntryPoint = "objc_getProtocol")] private static partial IntPtr GetProtocol(byte* name);

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b, IntPtr c);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr SendInt(IntPtr receiver, IntPtr selector, nint a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr SendBool(IntPtr receiver, IntPtr selector, byte a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr SendUtf8(IntPtr receiver, IntPtr selector, byte* a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial nint GetInt(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial nint GetInt(IntPtr receiver, IntPtr selector, nint a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial byte GetBool(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial nint SendIntInt(IntPtr receiver, IntPtr selector, nint a, nint b);

    // [NSEvent keyEventWithType:location:modifierFlags:timestamp:windowNumber:context:characters:
    //  charactersIgnoringModifiers:isARepeat:keyCode:], for the shell's checks to post a key press as the OS would.
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")]
    public static partial IntPtr KeyEvent(IntPtr cls, IntPtr selector, nuint type, CGPoint location, nuint flags, double timestamp,
        nint windowNumber, IntPtr context, IntPtr characters, IntPtr charactersIgnoringModifiers, byte isARepeat, ushort keyCode);

    [StructLayout(LayoutKind.Sequential)]
    public struct CGPoint(double x, double y) { public double X = x, Y = y; }

    public static IntPtr Class(string name)
    {
        var utf8 = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* n = utf8)
        {
            return GetClass(n);
        }
    }

    public static IntPtr Protocol(string name)
    {
        var utf8 = Encoding.UTF8.GetBytes(name + "\0");
        fixed (byte* n = utf8)
        {
            return GetProtocol(n);
        }
    }

    /// <summary>A new class under <paramref name="superclass"/>, or the one registered by that name already.</summary>
    public static IntPtr DefineClass(string superclass, string name, Action<IntPtr> addMethods)
    {
        var existing = Class(name);
        if (existing != 0)
        {
            return existing;
        }

        var utf8 = Encoding.UTF8.GetBytes(name + "\0");
        IntPtr cls;
        fixed (byte* n = utf8)
        {
            cls = AllocateClassPair(Class(superclass), n, 0);
        }

        if (cls == 0)
        {
            throw new InvalidOperationException("Iodine: objc_allocateClassPair failed for " + name);
        }

        addMethods(cls);
        RegisterClassPair(cls);
        return cls;
    }

    /// <summary>Add a method to a class being defined: <paramref name="types"/> is its type encoding, such as <c>v@:@</c>.</summary>
    public static void AddMethod(IntPtr cls, string selector, IntPtr imp, string types)
    {
        var utf8 = Encoding.UTF8.GetBytes(types + "\0");
        fixed (byte* t = utf8)
        {
            if (!AddMethod(cls, Selector(selector), imp, t))
            {
                throw new InvalidOperationException("Iodine: class_addMethod failed for " + selector);
            }
        }
    }

    /// <summary>A new NSString holding <paramref name="s"/>, owned by the caller (release it).</summary>
    public static IntPtr NewString(string s)
    {
        int max = Encoding.UTF8.GetMaxByteCount(s.Length) + 1;
        Span<byte> buffer = max <= 1024 ? stackalloc byte[max] : new byte[max];
        int n = Encoding.UTF8.GetBytes(s, buffer);
        buffer[n] = 0;
        fixed (byte* p = buffer)
        {
            return SendUtf8(Send(Class("NSString"), Selector("alloc")), Selector("initWithUTF8String:"), p);
        }
    }

    public static void Release(IntPtr obj)
    {
        if (obj != 0)
        {
            Send(obj, Selector("release"));
        }
    }
}
