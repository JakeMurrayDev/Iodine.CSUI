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

    static bool? s_appKit;
    static IntPtr s_responds;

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
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b, IntPtr c, IntPtr d);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr SendInt(IntPtr receiver, IntPtr selector, nint a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr SendBool(IntPtr receiver, IntPtr selector, byte a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr SendUtf8(IntPtr receiver, IntPtr selector, byte* a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial nint GetInt(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial nint GetInt(IntPtr receiver, IntPtr selector, nint a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial byte GetBool(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial double GetDouble(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial nint SendIntInt(IntPtr receiver, IntPtr selector, nint a, nint b);

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")]
    public static partial IntPtr KeyEvent(IntPtr cls, IntPtr selector, nuint type, CGPoint location, nuint flags, double timestamp,
        nint windowNumber, IntPtr context, IntPtr characters, IntPtr charactersIgnoringModifiers, byte isARepeat, ushort keyCode);

    [StructLayout(LayoutKind.Sequential)]
    public struct CGPoint(double x, double y) { public double X = x, Y = y; }

    /// <summary>Room for a name on the stack: the runtime is asked for names as things move, and nothing is allocated then.</summary>
    const int NameBytes = 256;

    /// <summary>A name as C has it, in <paramref name="buffer"/> unless it is longer.</summary>
    static ReadOnlySpan<byte> Utf8(string name, Span<byte> buffer)
    {
        int length = Encoding.UTF8.GetByteCount(name);
        if (length >= buffer.Length)
        {
            buffer = new byte[length + 1];
        }

        Encoding.UTF8.GetBytes(name, buffer);
        buffer[length] = 0;
        return buffer[..(length + 1)];
    }

    public static IntPtr Class(string name)
    {
        fixed (byte* n = Utf8(name, stackalloc byte[NameBytes]))
        {
            return GetClass(n);
        }
    }

    public static IntPtr Protocol(string name)
    {
        fixed (byte* n = Utf8(name, stackalloc byte[NameBytes]))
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

    /// <summary>Add a method to a class there already. False, changing nothing, if the class has its own by that name.</summary>
    public static bool TryAddMethod(IntPtr cls, string selector, IntPtr imp, string types)
    {
        var utf8 = Encoding.UTF8.GetBytes(types + "\0");
        fixed (byte* t = utf8)
        {
            return AddMethod(cls, Selector(selector), imp, t);
        }
    }

    /// <summary>Whether an object has a method by a name, which one new in a later system may not. It allocates nothing, so a frame can ask.</summary>
    public static bool Responds(IntPtr obj, IntPtr selector)
    {
        if (s_responds == 0)
        {
            s_responds = Selector("respondsToSelector:");
        }

        return ((long)Send(obj, s_responds, selector) & 0xFF) != 0;
    }

    /// <summary>Whether the objects of a class have a method by a name, to ask once and not of each. False without the class.</summary>
    public static bool ObjectsRespond(string cls, IntPtr selector) =>
        Class(cls) is var found and not 0 && ((long)Send(found, Selector("instancesRespondToSelector:"), selector) & 0xFF) != 0;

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

    /// <summary>AppKit, which a process that opens no window hasn't loaded.</summary>
    public static bool LoadAppKit() => s_appKit ??= NativeLibrary.TryLoad("/System/Library/Frameworks/AppKit.framework/AppKit", out _);

    /// <summary>
    /// Has <paramref name="heard"/> (a method taking the notification) called for a notification, for the life of the
    /// process, by one object of a class made for it.
    /// </summary>
    public static void Observe(IntPtr center, string notification, string className, IntPtr heard)
    {
        var name = NewString(notification);
        Observe(center, name, className, heard);
        Release(name);
    }

    /// <summary>The same, for a notification named by an NSString.</summary>
    public static void Observe(IntPtr center, IntPtr notification, string className, IntPtr heard)
    {
        var cls = DefineClass("NSObject", className, c => AddMethod(c, "heard:", heard, "v@:@"));
        var observer = Send(Send(cls, Selector("alloc")), Selector("init"));
        Send(center, Selector("addObserver:selector:name:object:"), observer, Selector("heard:"), notification, 0);
    }

    public static void Post(IntPtr center, string notification)
    {
        var name = NewString(notification);
        Send(center, Selector("postNotificationName:object:"), name, 0);
        Release(name);
    }

    public static void Release(IntPtr obj)
    {
        if (obj != 0)
        {
            Send(obj, Selector("release"));
        }
    }
}
