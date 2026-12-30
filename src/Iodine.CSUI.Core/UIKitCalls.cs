using System.Numerics;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The Objective-C calls behind text input, pasting and accessibility on iOS, beyond <see cref="ObjC"/>'s. Each
/// <c>objc_msgSend</c> import is the C signature of the methods it is used for, as arm64 requires.
/// </summary>
internal static unsafe partial class UIKit
{
    const string Runtime = "/usr/lib/libobjc.A.dylib", Library = "/System/Library/Frameworks/UIKit.framework/UIKit";

    /// <summary>What <c>NSNotFound</c> is, for a range that isn't there.</summary>
    public static readonly nint NotFound = nint.MaxValue;

    /// <summary>A <c>CGRect</c>, in points.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect(double x, double y, double width, double height)
    {
        public double X = x, Y = y, Width = width, Height = height;

        /// <summary>A rectangle of the framework's, <paramref name="points"/> points to its pixel.</summary>
        public static Rect Of(in Bounds b, double points) => new(b.X * points, b.Y * points, b.Width * points, b.Height * points);
    }

    /// <summary>A <c>CGAffineTransform</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Affine(double a, double b, double c, double d)
    {
        public double A = a, B = b, C = c, D = d, X, Y;

        /// <summary>How a matrix turns and scales, without where it moves to.</summary>
        public static Affine Of(in Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22);
    }

    /// <summary>An <c>NSRange</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Span
    {
        public nuint Location, Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Super
    {
        public IntPtr Receiver, Class;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial Rect GetRect(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial void SetRect(IntPtr receiver, IntPtr selector, Rect value);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial void SetPoint(IntPtr receiver, IntPtr selector, ObjC.CGPoint value);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial void SetAffine(IntPtr receiver, IntPtr selector, Affine value);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial void SetDouble(IntPtr receiver, IntPtr selector, double value);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial ObjC.CGPoint ConvertPoint(IntPtr receiver, IntPtr selector, ObjC.CGPoint point, IntPtr view);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr Color(IntPtr receiver, IntPtr selector, double red, double green, double blue, double alpha);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr AtPoint(IntPtr receiver, IntPtr selector, IntPtr identifier, ObjC.CGPoint point);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial void InRect(IntPtr receiver, IntPtr selector, IntPtr view, Rect rect);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial IntPtr HitTest(IntPtr receiver, IntPtr selector, ObjC.CGPoint point, IntPtr uiEvent);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] public static partial void InsertAt(IntPtr receiver, IntPtr selector, IntPtr view, nint index);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithCharacters(IntPtr receiver, IntPtr selector, char* characters, nuint length);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void GetCharacters(IntPtr receiver, IntPtr selector, char* buffer, Span range);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithObjects(IntPtr receiver, IntPtr selector, IntPtr* objects, nuint count);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSendSuper")] private static partial IntPtr SendSuper(Super* super, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSendSuper")] private static partial IntPtr SendSuper(Super* super, IntPtr selector, IntPtr a, IntPtr b);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSendSuper")] private static partial IntPtr SendSuper(Super* super, IntPtr selector, IntPtr a, IntPtr b, IntPtr c);
    [LibraryImport(Runtime, EntryPoint = "class_createInstance")] public static partial IntPtr CreateInstance(IntPtr cls, nuint extraBytes);
    [LibraryImport(Runtime, EntryPoint = "object_getIndexedIvars")] public static partial void* ExtraBytes(IntPtr obj);
    [LibraryImport(Runtime, EntryPoint = "objc_autorelease")] public static partial IntPtr Autorelease(IntPtr obj);
    [LibraryImport(Runtime, EntryPoint = "objc_retain")] public static partial IntPtr Retain(IntPtr obj);
    [LibraryImport(Runtime, EntryPoint = "object_getClass")] public static partial IntPtr ClassOf(IntPtr obj);

    static IntPtr s_library;

    /// <summary>One of UIKit's string constants, or 0 on a system older than it.</summary>
    public static IntPtr Constant(string name)
    {
        if (s_library == 0)
        {
            s_library = NativeLibrary.Load(Library);
        }

        return NativeLibrary.TryGetExport(s_library, name, out nint at) ? *(IntPtr*)at : 0;
    }

    /// <summary>What a class above <paramref name="cls"/> does for a method that <paramref name="cls"/> has its own of.</summary>
    public static IntPtr Above(IntPtr self, IntPtr cls, IntPtr selector)
    {
        var super = new Super { Receiver = self, Class = cls };
        return SendSuper(&super, selector);
    }

    /// <inheritdoc cref="Above(IntPtr, IntPtr, IntPtr)"/>
    public static IntPtr Above(IntPtr self, IntPtr cls, IntPtr selector, IntPtr a, IntPtr b)
    {
        var super = new Super { Receiver = self, Class = cls };
        return SendSuper(&super, selector, a, b);
    }

    /// <inheritdoc cref="Above(IntPtr, IntPtr, IntPtr)"/>
    public static IntPtr Above(IntPtr self, IntPtr cls, IntPtr selector, IntPtr a, IntPtr b, IntPtr c)
    {
        var super = new Super { Receiver = self, Class = cls };
        return SendSuper(&super, selector, a, b, c);
    }

    /// <summary>Whether what a method that answers BOOL returned is yes: only the lowest byte of the register is the answer.</summary>
    public static bool Yes(IntPtr answer) => ((long)answer & 0xFF) != 0;

    /// <summary>An autoreleased <c>NSString</c> of the same UTF-16, whole characters or not.</summary>
    public static IntPtr String(ReadOnlySpan<char> text)
    {
        fixed (char* p = text)
        {
            char none = '\0';
            return WithCharacters(s_nsString, s_stringWithCharacters, p == null ? &none : p, (nuint)text.Length);
        }
    }

    /// <summary>An <c>NSString</c>'s UTF-16, whole characters or not. An empty string for nil.</summary>
    public static string Text(IntPtr nsString) =>
        Length(nsString) is var length and not 0 ? string.Create(length, nsString, static (to, from) => Read(from, to)) : "";

    /// <summary>How many UTF-16 code units an <c>NSString</c> holds, 0 for nil.</summary>
    public static int Length(IntPtr nsString) => nsString == 0 ? 0 : (int)ObjC.GetInt(nsString, s_length);

    /// <summary>Fills <paramref name="to"/>, no longer than the <c>NSString</c>, with its first UTF-16 code units.</summary>
    public static void Read(IntPtr nsString, Span<char> to)
    {
        if (to.IsEmpty)
        {
            return;
        }

        fixed (char* p = to)
        {
            GetCharacters(nsString, s_getCharacters, p, new Span { Length = (nuint)to.Length });
        }
    }

    /// <summary>An autoreleased <c>NSArray</c>.</summary>
    public static IntPtr Array(ReadOnlySpan<IntPtr> objects)
    {
        fixed (IntPtr* p = objects)
        {
            IntPtr none = 0;
            return WithObjects(s_nsArray, s_arrayWithObjects, p == null ? &none : p, (nuint)objects.Length);
        }
    }

    /// <summary>An autoreleased <c>UIColor</c>.</summary>
    public static IntPtr Color(Rgba c) => Color(s_uiColor, s_color, c.R, c.G, c.B, c.A);

    /// <summary>A new object of a class of ours or the system's, owned by the caller.</summary>
    public static IntPtr New(IntPtr cls) => ObjC.Send(ObjC.Send(cls, s_alloc), s_init);

    static readonly IntPtr s_nsString = ObjC.Class("NSString"), s_nsArray = ObjC.Class("NSArray"), s_uiColor = ObjC.Class("UIColor");

    static readonly IntPtr s_alloc = ObjC.Selector("alloc"), s_init = ObjC.Selector("init"), s_length = ObjC.Selector("length"),
        s_getCharacters = ObjC.Selector("getCharacters:range:"), s_stringWithCharacters = ObjC.Selector("stringWithCharacters:length:"),
        s_arrayWithObjects = ObjC.Selector("arrayWithObjects:count:"), s_color = ObjC.Selector("colorWithRed:green:blue:alpha:");
}
