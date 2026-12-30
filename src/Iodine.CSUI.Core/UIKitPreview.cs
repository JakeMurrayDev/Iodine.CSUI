using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// What UIKit moves about in place of a node: it lifts, grows and drags views, and a node has none. A view of the node's
/// size stands where the node is, with a picture of it, cut to its rounded corners.
/// </summary>
internal static unsafe partial class UIKitPreview
{
    const string Runtime = "/usr/lib/libobjc.A.dylib", CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics",
        CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [StructLayout(LayoutKind.Sequential)]
    struct Rect(double x, double y, double width, double height)
    {
        public double X = x, Y = y, Width = width, Height = height;
    }

    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithRect(IntPtr receiver, IntPtr selector, Rect rect);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithRect(IntPtr receiver, IntPtr selector, Rect rect, double radius);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithPoint(IntPtr receiver, IntPtr selector, IntPtr a, ObjC.CGPoint point);
    [LibraryImport(Runtime, EntryPoint = "objc_msgSend")] private static partial IntPtr WithImage(IntPtr receiver, IntPtr selector, IntPtr image, double scale, nint orientation);
    [LibraryImport(CoreFoundation)] private static partial IntPtr CFDataCreateMutable(IntPtr allocator, nint capacity);
    [LibraryImport(CoreFoundation)] private static partial void CFDataSetLength(IntPtr data, nint length);
    [LibraryImport(CoreFoundation)] private static partial byte* CFDataGetMutableBytePtr(IntPtr data);
    [LibraryImport(CoreFoundation)] private static partial void CFRelease(IntPtr obj);
    [LibraryImport(CoreGraphics)] private static partial IntPtr CGDataProviderCreateWithCFData(IntPtr data);
    [LibraryImport(CoreGraphics)] private static partial IntPtr CGColorSpaceCreateDeviceRGB();
    [LibraryImport(CoreGraphics)]
    private static partial IntPtr CGImageCreate(nuint width, nuint height, nuint bitsPerComponent, nuint bitsPerPixel, nuint bytesPerRow,
        IntPtr space, uint bitmapInfo, IntPtr provider, IntPtr decode, byte interpolate, nint intent);

    /// <summary>A preview of a part of a window, which UIKit places over it. It is the autorelease pool's.</summary>
    /// <param name="window">The window.</param>
    /// <param name="view">Its view.</param>
    /// <param name="region">The part, in logical pixels.</param>
    /// <param name="radius">How round its corners are, in logical pixels.</param>
    /// <param name="shown">The view that UIKit moves, from <see cref="View"/>.</param>
    /// <param name="kind">The class of the preview: a <c>UITargetedPreview</c> or one under it.</param>
    /// <returns>The preview.</returns>
    public static IntPtr Of(PlatformWindow window, IntPtr view, Bounds region, float radius, IntPtr shown, string kind = "UITargetedPreview")
    {
        float k = window.PointsPerPixel;
        var size = new Rect(0, 0, region.Width * k, region.Height * k);
        var parameters = Parameters(kind, size, radius * k);
        var target = Auto(WithPoint(ObjC.Send(ObjC.Class(kind == "UITargetedDragPreview" ? "UIDragPreviewTarget" : "UIPreviewTarget"), "alloc"),
            ObjC.Selector("initWithContainer:center:"), view, new((region.X * k) + (size.Width / 2), (region.Y * k) + (size.Height / 2))));
        return Auto(ObjC.Send(ObjC.Send(ObjC.Class(kind), "alloc"), ObjC.Selector("initWithView:parameters:target:"), shown, parameters, target));
    }

    static IntPtr Parameters(string kind, Rect size, double radius)
    {
        var parameters = Auto(ObjC.Send(ObjC.Send(ObjC.Class(kind == "UITargetedDragPreview" ? "UIDragPreviewParameters" : "UIPreviewParameters"), "alloc"), "init"));
        ObjC.Send(parameters, ObjC.Selector("setBackgroundColor:"), ObjC.Send(ObjC.Class("UIColor"), "clearColor"));
        ObjC.Send(parameters, ObjC.Selector("setVisiblePath:"), WithRect(ObjC.Class("UIBezierPath"), ObjC.Selector("bezierPathWithRoundedRect:cornerRadius:"), size, radius));
        return parameters;
    }

    /// <summary>A view of a part of a window's size, clear or with a picture of it. It is the autorelease pool's.</summary>
    /// <param name="window">The window.</param>
    /// <param name="region">The part, in logical pixels.</param>
    /// <param name="picture"><see langword="true"/> to show what the window shows there.</param>
    /// <returns>The view.</returns>
    public static IntPtr View(PlatformWindow window, Bounds region, bool picture)
    {
        float k = window.PointsPerPixel;
        var shown = Auto(WithRect(ObjC.Send(ObjC.Class(picture ? "UIImageView" : "UIView"), "alloc"), ObjC.Selector("initWithFrame:"), new Rect(0, 0, region.Width * k, region.Height * k)));
        if (picture)
        {
            Show(window, region, shown);
        }

        return shown;
    }

    /// <summary>A view of another size with the picture that one made by <see cref="View"/> shows, stretched to it. It is the autorelease pool's.</summary>
    /// <param name="window">The window.</param>
    /// <param name="region">The part of the window the view is for, in logical pixels.</param>
    /// <param name="from">The view that has the picture.</param>
    /// <returns>The view.</returns>
    public static IntPtr Resized(PlatformWindow window, Bounds region, IntPtr from)
    {
        float k = window.PointsPerPixel;
        var view = Auto(WithRect(ObjC.Send(ObjC.Class("UIImageView"), "alloc"), ObjC.Selector("initWithFrame:"), new Rect(0, 0, region.Width * k, region.Height * k)));
        ObjC.Send(view, s_setImage, ObjC.Send(from, "image"));
        return view;
    }

    /// <summary>Has a view made by <see cref="View"/> show what the window shows of a part now.</summary>
    /// <param name="window">The window.</param>
    /// <param name="region">The part, in logical pixels.</param>
    /// <param name="view">The view.</param>
    public static void Show(PlatformWindow window, Bounds region, IntPtr view)
    {
        if (Picture(window, region) is var image and not 0)
        {
            ObjC.Send(view, s_setImage, image);
        }
    }

    static readonly IntPtr s_setImage = ObjC.Selector("setImage:"), s_withImage = ObjC.Selector("imageWithCGImage:scale:orientation:");

    static IntPtr Picture(PlatformWindow window, Bounds region)
    {
        if (!window.PartOf(region, out int x, out int y, out int width, out int height))
        {
            return 0;
        }

        const uint LittleEndian = 2 << 12, SkipFirst = 6, SkipLast = 5;
        int bytes = width * height * 4;
        var data = CFDataCreateMutable(0, bytes);
        CFDataSetLength(data, bytes);
        window.ReadPart(x, y, width, height, new Span<byte>(CFDataGetMutableBytePtr(data), bytes));
        var provider = CGDataProviderCreateWithCFData(data);
        var space = CGColorSpaceCreateDeviceRGB();
        var image = CGImageCreate((nuint)width, (nuint)height, 8, 32, (nuint)width * 4, space, window.IsBgra ? LittleEndian | SkipFirst : SkipLast, provider, 0, 1, 0);
        var picture = WithImage(ObjC.Class("UIImage"), s_withImage, image, window.ScaleFactor / window.PointsPerPixel, 0);
        CFRelease(image);
        CFRelease(space);
        CFRelease(provider);
        CFRelease(data);
        return picture;
    }

    static IntPtr Auto(IntPtr obj) => ObjC.Send(obj, "autorelease");
}
