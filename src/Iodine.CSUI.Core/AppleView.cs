using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// The calls that place a <c>UIView</c> or an <c>NSView</c>, make the system's glass and stack one view over another. Each
/// <c>objc_msgSend</c> import is the method's own C signature, as arm64 requires.
/// </summary>
/// <remarks>
/// UIKit places a view by its middle and turns it about that; AppKit places its frame, and its layer turns about the frame's
/// first corner. Everything here takes a box and a transform, and gives each what it wants.
/// </remarks>
internal static unsafe partial class AppleView
{
    const string Runtime = "/usr/lib/libobjc.A.dylib";

    /// <summary>A rectangle, as Core Graphics has it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Rect(double X, double Y, double Width, double Height);

    [StructLayout(LayoutKind.Sequential)]
    readonly struct Affine(in Matrix3x2 m)
    {
        public readonly double A = m.M11, B = m.M12, C = m.M21, D = m.M22, X = m.M31, Y = m.M32;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SendRect(IntPtr receiver, IntPtr selector, Rect a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr MakeWithRect(IntPtr receiver, IntPtr selector, Rect a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SendPoint(IntPtr receiver, IntPtr selector, ObjC.CGPoint a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SendAffine(IntPtr receiver, IntPtr selector, Affine a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial void SendDouble(IntPtr receiver, IntPtr selector, double a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr GetWithDouble(IntPtr receiver, IntPtr selector, double a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr Color(IntPtr receiver, IntPtr selector, double red, double green, double blue, double alpha);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint SizeThatFits(IntPtr receiver, IntPtr selector, ObjC.CGPoint a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint GetSize(IntPtr receiver, IntPtr selector);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint GetPoint(IntPtr receiver, IntPtr selector, IntPtr a);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr AddPlaced(IntPtr receiver, IntPtr selector, IntPtr view, nint place, IntPtr other);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr AddAt(IntPtr receiver, IntPtr selector, IntPtr view, nint index);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial ObjC.CGPoint ConvertPoint(IntPtr receiver, IntPtr selector, ObjC.CGPoint point, IntPtr to);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr HitTest(IntPtr receiver, IntPtr selector, ObjC.CGPoint point, IntPtr e);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr HitTest(IntPtr receiver, IntPtr selector, ObjC.CGPoint point);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial byte GetBoolWith(IntPtr receiver, IntPtr selector, IntPtr a);
    [LibraryImport(Runtime, EntryPoint = "object_getClass")] private static partial IntPtr ClassOf(IntPtr obj);
    [LibraryImport(Runtime, EntryPoint = "class_getMethodImplementation")] private static partial IntPtr ImplementationOf(IntPtr cls, IntPtr selector);

    static readonly bool s_ui = OperatingSystem.IsIOS();

    static readonly IntPtr s_alloc = ObjC.Selector("alloc"), s_initWithFrame = ObjC.Selector("initWithFrame:"), s_layer = ObjC.Selector("layer"),
        s_setFrame = ObjC.Selector("setFrame:"), s_setBounds = ObjC.Selector("setBounds:"), s_setBoundsOrigin = ObjC.Selector("setBoundsOrigin:"),
        s_setCenter = ObjC.Selector("setCenter:"), s_setTransform = ObjC.Selector("setTransform:"), s_setAffine = ObjC.Selector("setAffineTransform:"),
        s_setAlpha = ObjC.Selector(s_ui ? "setAlpha:" : "setAlphaValue:"), s_setMasks = ObjC.Selector("setMasksToBounds:"),
        s_setRadius = ObjC.Selector("setCornerRadius:"), s_setCorners = ObjC.Selector("setMaskedCorners:"),
        s_setCurve = ObjC.Selector("setCornerCurve:"), s_circular = CurveNamed("kCACornerCurveCircular"), s_continuous = CurveNamed("kCACornerCurveContinuous"),
        s_remove = ObjC.Selector("removeFromSuperview"), s_superview = ObjC.Selector("superview"),
        s_recognizers = ObjC.Selector("gestureRecognizers"), s_count = ObjC.Selector("count"),
        s_down = ObjC.Selector(s_ui ? "touchesBegan:withEvent:" : "mouseDown:"), s_convert = ObjC.Selector("convertPoint:toView:"),
        s_convertFrom = ObjC.Selector("convertPoint:fromView:"), s_hitTest = ObjC.Selector(s_ui ? "hitTest:withEvent:" : "hitTest:");

    static readonly IntPtr s_insert = ObjC.Selector(s_ui ? "insertSubview:atIndex:" : "addSubview:positioned:relativeTo:"),
        s_fits = ObjC.Selector(s_ui ? "sizeThatFits:" : "fittingSize"), s_setScale = ObjC.Selector("setContentsScale:"),
        s_setTint = ObjC.Selector("setTintColor:"), s_setStyle = ObjC.Selector(s_ui ? "setOverrideUserInterfaceStyle:" : "setStyle:"),
        s_setEffect = ObjC.Selector("setEffect:"), s_effect = ObjC.Selector("effectWithStyle:"),
        s_setSpacing = ObjC.Selector("setSpacing:"), s_setConfiguration = ObjC.Selector("setCornerConfiguration:"), s_fixed = ObjC.Selector("fixedRadius:"),
        s_corners = ObjC.Selector("configurationWithTopLeftRadius:topRightRadius:bottomLeftRadius:bottomRightRadius:"),
        s_color = ObjC.Selector(s_ui ? "colorWithRed:green:blue:alpha:" : "colorWithSRGBRed:green:blue:alpha:");

    static readonly IntPtr s_window = ObjC.Selector("window"), s_firstResponder = ObjC.Selector("firstResponder"), s_isFirst = ObjC.Selector("isFirstResponder"),
        s_isInside = ObjC.Selector("isDescendantOf:"), s_responds = ObjC.Selector("respondsToSelector:"), s_subviews = ObjC.Selector("subviews"),
        s_at = ObjC.Selector("objectAtIndex:"), s_setAppearance = ObjC.Selector("setAppearance:");

    static IntPtr s_lightAppearance, s_darkAppearance;

    static readonly IntPtr s_viewClass = ObjC.Class(s_ui ? "UIView" : "NSView"), s_colorClass = ObjC.Class(s_ui ? "UIColor" : "NSColor"),
        s_effectClass = ObjC.Class("UIGlassEffect"), s_radiusClass = ObjC.Class("UICornerRadius"), s_cornersClass = ObjC.Class("UICornerConfiguration");

    /// <summary>A plain view the size of a box, which the caller owns.</summary>
    public static IntPtr New(string cls, in Rect frame)
    {
        var view = MakeWithRect(ObjC.Send(ObjC.Class(cls), s_alloc), s_initWithFrame, frame);
        if (!s_ui)
        {
            ObjC.SendBool(view, ObjC.Selector("setWantsLayer:"), 1);
        }

        return view;
    }

    /// <summary>The class of a view with nothing in it.</summary>
    public static string Plain => s_ui ? "UIView" : "IodineFlippedView";

    /// <summary>Defines the plain view AppKit needs: one whose top is its first row, as UIKit's and the window's own coordinates have it.</summary>
    static void Define()
    {
        if (!s_ui)
        {
            ObjC.DefineClass("NSView", "IodineFlippedView", static c => ObjC.AddMethod(c, "isFlipped", (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte>)&Flipped, "c@:"));
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static byte Flipped(IntPtr self, IntPtr cmd) => 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Keep(IntPtr self, IntPtr cmd, IntPtr touches, IntPtr e)
    {
    }

    /// <summary>
    /// Defines the view that holds everything, which asks <paramref name="hitTest"/> what a pointer meets. A pointer that a
    /// hosted view took ends here, too: what the view leaves of it would else go on to the window's own view, which would
    /// scroll the page until a recognizer of the hosted view's has made up its mind.
    /// </summary>
    public static string DefineStack(IntPtr hitTest)
    {
        const string Name = "IodineNativeStack";
        Define();
        ObjC.DefineClass(Plain, Name, c =>
        {
            ObjC.AddMethod(c, s_ui ? "hitTest:withEvent:" : "hitTest:", hitTest, s_ui ? "@@:{CGPoint=dd}@" : "@@:{CGPoint=dd}");
            var keep = (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, IntPtr, void>)&Keep;
            foreach (string pointer in s_ui
                ? (ReadOnlySpan<string>)["touchesBegan:withEvent:", "touchesMoved:withEvent:", "touchesEnded:withEvent:", "touchesCancelled:withEvent:"]
                : ["mouseDown:", "mouseDragged:", "mouseUp:", "rightMouseDown:", "rightMouseDragged:", "rightMouseUp:"])
            {
                ObjC.AddMethod(c, pointer, keep, s_ui ? "v@:@@" : "v@:@");
            }
        });
        return Name;
    }

    /// <summary>
    /// Whether a view a pointer meets, or one around it, does something with a pointer: it has a recognizer, or a method of
    /// its own for when one goes down. A label, a picture or a plain video layer has neither.
    /// </summary>
    /// <param name="view">The view the pointer meets.</param>
    /// <param name="last">The outermost view to ask.</param>
    public static bool TakesPointers(IntPtr view, IntPtr last)
    {
        var idle = ImplementationOf(s_viewClass, s_down);
        for (; view != 0; view = ObjC.Send(view, s_superview))
        {
            if (ImplementationOf(ClassOf(view), s_down) != idle || ObjC.GetInt(ObjC.Send(view, s_recognizers), s_count) > 0)
            {
                return true;
            }

            if (view == last)
            {
                break;
            }
        }

        return false;
    }

    /// <summary>Puts a view where a transform takes a box.</summary>
    /// <param name="view">The view.</param>
    /// <param name="box">The box, in device pixels.</param>
    /// <param name="m">The transform, in device pixels.</param>
    /// <param name="density">The device pixels to one of the system's points.</param>
    /// <param name="turned">Whether the view had a transform of its own before, which then has to be set even if it has none now.</param>
    /// <returns>Whether the view has a transform of its own now.</returns>
    public static bool Place(IntPtr view, in Bounds box, in Matrix3x2 m, float density, bool turned)
    {
        var own = new Matrix3x2(m.M11, m.M12, m.M21, m.M22, 0, 0);
        double w = box.Width / density, h = box.Height / density;
        if (s_ui)
        {
            var middle = Vector2.Transform(new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2), m) / density;
            if (turned || !own.IsIdentity)
            {
                SendAffine(view, s_setTransform, new Affine(own));
            }

            SendRect(view, s_setBounds, new Rect(0, 0, w, h));
            SendPoint(view, s_setCenter, new ObjC.CGPoint(middle.X, middle.Y));
        }
        else
        {
            var corner = Vector2.Transform(new Vector2(box.X, box.Y), m) / density;
            SendRect(view, s_setFrame, new Rect(corner.X, corner.Y, w, h));
            if (turned || !own.IsIdentity)
            {
                SendAffine(ObjC.Send(view, s_layer), s_setAffine, new Affine(own));
            }
        }

        return !own.IsIdentity;
    }

    /// <summary>Gives a view a box in the view around it, and what it holds the coordinates of that view.</summary>
    public static void Window(IntPtr view, in Bounds box, float density)
    {
        var at = new Rect(box.X / density, box.Y / density, box.Width / density, box.Height / density);
        SendRect(view, s_setFrame, at);
        if (s_ui)
        {
            SendRect(view, s_setBounds, at);
        }
        else
        {
            SendPoint(view, s_setBoundsOrigin, new ObjC.CGPoint(at.X, at.Y));
        }
    }

    public static void Fill(IntPtr view, double width, double height) => SendRect(view, s_setFrame, new Rect(0, 0, width, height));

    public static void Fade(IntPtr view, float opacity) => SendDouble(view, s_setAlpha, opacity);

    /// <summary>
    /// Clips what a view holds to it, rounded at the corners that have a radius: Core Animation has one radius and one curve for
    /// all of them. A radius below 0 is a continuous corner's.
    /// </summary>
    public static void Clip(IntPtr view, bool clips, in Corners radii, float density)
    {
        var layer = ObjC.Send(view, s_layer);
        float radius = Largest(radii);
        ObjC.SendBool(layer, s_setMasks, clips ? (byte)1 : (byte)0);
        SendDouble(layer, s_setRadius, radius / density);
        if (radius > 0)
        {
            ObjC.SendInt(layer, s_setCorners, (radii.TopLeft != 0 ? 1 : 0) | (radii.TopRight != 0 ? 2 : 0) | (radii.BottomLeft != 0 ? 4 : 0) | (radii.BottomRight != 0 ? 8 : 0));
            ObjC.Send(layer, s_setCurve, radii.TopLeft < 0 || radii.TopRight < 0 || radii.BottomLeft < 0 || radii.BottomRight < 0 ? s_continuous : s_circular);
        }
    }

    static float Largest(in Corners radii) => MathF.Max(MathF.Max(MathF.Abs(radii.TopLeft), MathF.Abs(radii.TopRight)), MathF.Max(MathF.Abs(radii.BottomLeft), MathF.Abs(radii.BottomRight)));

    static IntPtr CurveNamed(string name) => *(IntPtr*)NativeLibrary.GetExport(NativeLibrary.Load("/System/Library/Frameworks/QuartzCore.framework/QuartzCore"), name);

    /// <summary>Whether a view, or one in it, has the keyboard.</summary>
    public static bool HasKeyboard(IntPtr view)
    {
        if (!s_ui)
        {
            var first = ObjC.Send(ObjC.Send(view, s_window), s_firstResponder);
            return first != 0 && GetBoolWith(first, s_responds, s_superview) != 0 && GetBoolWith(first, s_isInside, view) != 0;
        }

        if (ObjC.GetBool(view, s_isFirst) != 0)
        {
            return true;
        }

        var views = ObjC.Send(view, s_subviews);
        nint count = ObjC.GetInt(views, s_count);
        for (nint i = 0; i < count; i++)
        {
            if (HasKeyboard(ObjC.SendInt(views, s_at, i)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes the keyboard from a view and all it holds, back to the view around it.</summary>
    public static void TakeKeyboard(IntPtr view)
    {
        if (s_ui)
        {
            ObjC.SendBool(view, ObjC.Selector("endEditing:"), 1);
        }
        else
        {
            ObjC.Send(ObjC.Send(view, s_window), ObjC.Selector("makeFirstResponder:"), ObjC.Send(view, s_superview));
        }
    }

    public static void Remove(IntPtr view) => ObjC.Send(view, s_remove);

    public static void Add(IntPtr parent, IntPtr view) => ObjC.Send(parent, ObjC.Selector("addSubview:"), view);

    /// <summary>Puts a view at a place among a view's own, right above the one before it there, or under all of them.</summary>
    public static void AddAt(IntPtr parent, IntPtr view, int index, IntPtr above)
    {
        const nint Above = 1, Below = -1;
        if (s_ui)
        {
            AddAt(parent, s_insert, view, index);
        }
        else
        {
            AddPlaced(parent, s_insert, view, above != 0 ? Above : Below, above);
        }
    }

    /// <summary>The view inside <paramref name="view"/> that takes a pointer at a point of the view around the two, or 0 if none does.</summary>
    public static IntPtr Hit(IntPtr around, IntPtr view, ObjC.CGPoint at, IntPtr e)
    {
        var met = s_ui
            ? HitTest(view, s_hitTest, ConvertPoint(around, s_convert, at, view), e)
            : HitTest(view, s_hitTest, ConvertPoint(around, s_convert, at, ObjC.Send(view, s_superview)));
        return met != 0 && TakesPointers(met, view) ? met : 0;
    }

    /// <summary>A point of the view around one, in its own coordinates.</summary>
    public static ObjC.CGPoint FromAround(IntPtr view, ObjC.CGPoint at) => ConvertPoint(view, s_convertFrom, at, ObjC.Send(view, s_superview));

    /// <summary>A point that something says when it is asked with a view, in that view's coordinates.</summary>
    public static ObjC.CGPoint PointFrom(IntPtr receiver, IntPtr selector, IntPtr view) => GetPoint(receiver, selector, view);

    /// <summary>The size a view asks for, given a width.</summary>
    public static Size Natural(IntPtr view, float width)
    {
        const double Unbounded = 1e6;
        var size = s_ui
            ? SizeThatFits(view, s_fits, new ObjC.CGPoint(float.IsFinite(width) ? width : Unbounded, Unbounded))
            : GetSize(view, s_fits);
        return new Size(Math.Clamp((float)size.X, 0, 16384), Math.Clamp((float)size.Y, 0, 16384));
    }

    /// <summary>A color of the system's own, autoreleased, or nil for a transparent one.</summary>
    static IntPtr Color(in Rgba c) => c.A <= 0 ? 0 : Color(s_colorClass, s_color, c.R, c.G, c.B, c.A);

    /// <summary>A view of the system's glass, or one that holds a group of it, which the caller owns.</summary>
    public static IntPtr NewGlass(bool group)
    {
        if (s_ui)
        {
            return New("UIVisualEffectView", default);
        }

        var view = New(group ? "NSGlassEffectContainerView" : "NSGlassEffectView", default);
        if (group)
        {
            var content = New(Plain, default);
            ObjC.Send(view, ObjC.Selector("setContentView:"), content);
            ObjC.Release(content);
        }

        return view;
    }

    /// <summary>The view a group's pieces go into.</summary>
    public static IntPtr ContentOf(IntPtr glass) => ObjC.Send(glass, "contentView");

    /// <summary>Has a group's pieces flow together where they are nearer than a distance, in points.</summary>
    public static void Space(IntPtr glass, double spacing)
    {
        if (!s_ui)
        {
            SendDouble(glass, s_setSpacing, spacing);
            return;
        }

        var effect = ObjC.Send(ObjC.Send(ObjC.Class("UIGlassContainerEffect"), s_alloc), "init");
        SendDouble(effect, s_setSpacing, spacing);
        ObjC.Send(glass, s_setEffect, effect);
        ObjC.Release(effect);
    }

    /// <summary>
    /// Gives a view of the system's glass its look. It is never the system's interactive one: the window's own layers lie on
    /// the glass, and nothing says how the system moves it under a finger, so the framework moves both.
    /// </summary>
    public static void Look(IntPtr glass, in NativeGlassLook look)
    {
        Theme(glass, look.Dark);
        nint style = look.Clear ? 1 : 0;
        var tint = Color(look.Tint);
        if (s_ui)
        {
            var effect = ObjC.SendInt(s_effectClass, s_effect, style);
            ObjC.Send(effect, s_setTint, tint);
            ObjC.Send(glass, s_setEffect, effect);
            return;
        }

        ObjC.SendInt(glass, s_setStyle, style);
        ObjC.Send(glass, s_setTint, tint);
    }

    /// <summary>Makes a view of the system's glass light or dark. One that holds a group needs it as well: it draws the pieces.</summary>
    public static void Theme(IntPtr glass, bool dark)
    {
        if (s_ui)
        {
            const nint Light = 1, Dark = 2;
            ObjC.SendInt(glass, s_setStyle, dark ? Dark : Light);
            return;
        }

        SetAppearance(glass, dark ? SystemTheme.Dark : SystemTheme.Light);
    }

    /// <summary>Makes a view or a window of AppKit's light or dark, or, for <see cref="SystemTheme.Unknown"/>, whatever is around it or the system is.</summary>
    public static void SetAppearance(IntPtr of, SystemTheme theme)
    {
        if (theme == SystemTheme.Unknown)
        {
            ObjC.Send(of, s_setAppearance, 0);
            return;
        }

        bool dark = theme == SystemTheme.Dark;
        ref var appearance = ref dark ? ref s_darkAppearance : ref s_lightAppearance;
        if (appearance == 0)
        {
            appearance = ObjC.Send(ObjC.Send(ObjC.Class("NSAppearance"), ObjC.Selector("appearanceNamed:"), ObjC.NSString(dark ? "NSAppearanceNameDarkAqua" : "NSAppearanceNameAqua")), "retain");
        }

        ObjC.Send(of, s_setAppearance, appearance);
    }

    /// <summary>Rounds a view of the system's glass. AppKit's has one radius for every corner. The system's glass has continuous corners alone.</summary>
    public static void Round(IntPtr glass, in Corners radii, float density)
    {
        if (!s_ui)
        {
            SendDouble(glass, s_setRadius, Largest(radii) / density);
            return;
        }

        var corners = ObjC.Send(s_cornersClass, s_corners, Fixed(radii.TopLeft / density), Fixed(radii.TopRight / density), Fixed(radii.BottomLeft / density), Fixed(radii.BottomRight / density));
        ObjC.Send(glass, s_setConfiguration, corners);
    }

    static IntPtr Fixed(float radius) => GetWithDouble(s_radiusClass, s_fixed, MathF.Abs(radius));

    /// <summary>Puts a Metal layer over all of a view, which lets the views under it show through and takes no touches.</summary>
    public static IntPtr NewMetalLayer(IntPtr view, double width, double height, double density)
    {
        var layer = ObjC.Send(ObjC.Send(ObjC.Class("CAMetalLayer"), s_alloc), "init");
        SendRect(layer, s_setFrame, new Rect(0, 0, width, height));
        SendDouble(layer, s_setScale, density);
        ObjC.SendBool(layer, ObjC.Selector("setOpaque:"), 0);
        if (s_ui)
        {
            ObjC.SendBool(view, ObjC.Selector("setUserInteractionEnabled:"), 0);
        }

        ObjC.Send(ObjC.Send(view, s_layer), ObjC.Selector("addSublayer:"), layer);
        return layer;
    }

    public static void Resize(IntPtr view, IntPtr layer, double width, double height, double density)
    {
        Fill(view, width, height);
        SendRect(layer, s_setFrame, new Rect(0, 0, width, height));
        SendDouble(layer, s_setScale, density);
    }
}
