using System.Numerics;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Reads pictures with Apple's own decoders, for photos: every format a camera there writes, HEIC among them, turned upright,
/// in sRGB unless more was asked for, and never larger in memory than asked for. The first frame of a video comes the same way.
/// </summary>
internal static unsafe partial class SystemImages
{
    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const string IO = "/System/Library/Frameworks/ImageIO.framework/ImageIO";
    const string AV = "/System/Library/Frameworks/AVFoundation.framework/AVFoundation";
    const uint PremultipliedLast = 1, ByteOrder32Big = 4 << 12;

    const uint HostFloats = 1 << 8 | 2 << 12;

    [StructLayout(LayoutKind.Sequential)]
    struct CGRect(double w, double h, double y = 0) { public double X, Y = y, W = w, H = h; }

    [StructLayout(LayoutKind.Sequential)]
    struct CGSize(double w, double h) { public double W = w, H = h; }

    [StructLayout(LayoutKind.Sequential)]
    struct CMTime { public long Value; public int Scale; public uint Flags; public long Epoch; }

    [LibraryImport(IO)] private static partial IntPtr CGImageSourceCreateWithURL(IntPtr url, IntPtr options);
    [LibraryImport(IO)] private static partial IntPtr CGImageSourceCreateWithData(IntPtr data, IntPtr options);
    [LibraryImport(IO)] private static partial IntPtr CGImageSourceCreateThumbnailAtIndex(IntPtr source, nuint index, IntPtr options);
    [LibraryImport(CG)] private static partial nuint CGImageGetWidth(IntPtr image);
    [LibraryImport(CG)] private static partial nuint CGImageGetHeight(IntPtr image);
    [LibraryImport(CG)] private static partial IntPtr CGColorSpaceCreateWithName(IntPtr name);
    [LibraryImport(CG)] private static partial IntPtr CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, IntPtr space, uint bitmapInfo);
    [LibraryImport(CG)] private static partial void CGContextDrawImage(IntPtr context, CGRect rect, IntPtr image);
    [LibraryImport(CF)] private static partial void CFRelease(IntPtr cf);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static partial void SetSize(IntPtr receiver, IntPtr selector, CGSize size);
    [LibraryImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static partial IntPtr CopyFrame(IntPtr receiver, IntPtr selector, CMTime at, CMTime* actual, IntPtr* error);

    /// <summary>Decodes a picture file, or the first frame of a video, no side longer than asked.</summary>
    /// <param name="url">The file's NSURL.</param>
    /// <param name="maxSide">The longest side to keep, in pixels.</param>
    /// <param name="video">Whether it is a video.</param>
    /// <param name="range">The colors to keep.</param>
    /// <exception cref="InvalidDataException">It can't be read.</exception>
    public static ImageData Decode(IntPtr url, int maxSide, bool video, ColorRange range = ColorRange.Standard)
    {
        var pool = ObjC.PoolPush();
        IntPtr image = 0;
        try
        {
            image = video ? FirstFrame(url, maxSide) : Thumbnail(CGImageSourceCreateWithURL(url, 0), maxSide, range);
            return Kept(image, range) ?? throw new InvalidDataException("Iodine: The picture can't be read: it is damaged, or in a format the system doesn't know.");
        }
        finally
        {
            if (image != 0)
            {
                CFRelease(image);
            }

            ObjC.PoolPop(pool);
        }
    }

    /// <summary>
    /// Decodes a picture's bytes, no side longer than an image's can be, or returns <see langword="null"/> if the system can't
    /// read them.
    /// </summary>
    public static ImageData? TryDecode(ReadOnlySpan<byte> encoded, ColorRange range)
    {
        var pool = ObjC.PoolPush();
        IntPtr image = 0;
        try
        {
            fixed (byte* p = encoded)
            {
                var data = ObjC.Send(ObjC.Class("NSData"), ObjC.Selector("dataWithBytesNoCopy:length:freeWhenDone:"), (IntPtr)p, encoded.Length, 0);
                image = Thumbnail(CGImageSourceCreateWithData(data, 0), ImageData.MaxSide, range);
                return Kept(image, range);
            }
        }
        finally
        {
            if (image != 0)
            {
                CFRelease(image);
            }

            ObjC.PoolPop(pool);
        }
    }

    /// <summary>An image of the system's in the colors asked for: 8 bits a channel if sRGB has all of its own, or <see langword="null"/> if there is no image.</summary>
    static ImageData? Kept(IntPtr image, ColorRange range) =>
        image == 0 ? null : (range != ColorRange.Standard ? WidePixels(image) : null) ?? Pixels(image);

    static IntPtr Thumbnail(IntPtr source, int maxSide, ColorRange range)
    {
        if (source == 0)
        {
            return 0;
        }

        try
        {
            var options = ObjC.Send(ObjC.Class("NSMutableDictionary"), "dictionary");
            var yes = ObjC.SendBool(ObjC.Class("NSNumber"), ObjC.Selector("numberWithBool:"), 1);
            Set(options, "kCGImageSourceCreateThumbnailFromImageAlways", yes);
            Set(options, "kCGImageSourceCreateThumbnailWithTransform", yes);
            if (range == ColorRange.High && DecodeToHdr is var (request, hdr) && request != 0)
            {
                ObjC.Send(options, ObjC.Selector("setObject:forKey:"), hdr, request);
            }

            Set(options, "kCGImageSourceShouldCacheImmediately", yes);
            Set(options, "kCGImageSourceThumbnailMaxPixelSize", ObjC.SendInt(ObjC.Class("NSNumber"), ObjC.Selector("numberWithInteger:"), maxSide));
            return CGImageSourceCreateThumbnailAtIndex(source, 0, options);
        }
        finally { CFRelease(source); }

        static void Set(IntPtr options, string key, IntPtr value) =>
            ObjC.Send(options, ObjC.Selector("setObject:forKey:"), value, Constant(IO, key));
    }

    static IntPtr FirstFrame(IntPtr url, int maxSide)
    {
        if (!NativeLibrary.TryLoad(AV, out _))
        {
            return 0;
        }

        var asset = ObjC.Send(ObjC.Class("AVURLAsset"), ObjC.Selector("URLAssetWithURL:options:"), url, 0);
        var generator = ObjC.Send(ObjC.Class("AVAssetImageGenerator"), ObjC.Selector("assetImageGeneratorWithAsset:"), asset);
        ObjC.SendBool(generator, ObjC.Selector("setAppliesPreferredTrackTransform:"), 1);
        SetSize(generator, ObjC.Selector("setMaximumSize:"), new CGSize(maxSide, maxSide));
        const uint valid = 1;
        IntPtr error = 0;
        CMTime actual;
        return CopyFrame(generator, ObjC.Selector("copyCGImageAtTime:actualTime:error:"), new CMTime { Scale = 600, Flags = valid }, &actual, &error);
    }

    static ImageData Pixels(IntPtr image)
    {
        int width = (int)CGImageGetWidth(image), height = (int)CGImageGetHeight(image);
        var rgba = new byte[width * height * 4];
        var space = CGColorSpaceCreateWithName(Constant(CG, "kCGColorSpaceSRGB"));
        fixed (byte* p = rgba)
        {
            var context = CGBitmapContextCreate(p, (nuint)width, (nuint)height, 8, (nuint)(width * 4), space, PremultipliedLast | ByteOrder32Big);
            CGContextDrawImage(context, new CGRect(width, height), image);
            CFRelease(context);
        }

        CFRelease(space);
        return ImageData.FromRgba(width, height, rgba, premultiplied: true);
    }

    /// <summary>
    /// The option that has a decoder give the light above white, of a photo with a gain map too, and its value: from macOS 14
    /// and iOS 17. Without it a photo in PQ or HLG still has its light, and one with a gain map is as it looks without the map.
    /// </summary>
    static (IntPtr Request, IntPtr Hdr) DecodeToHdr
    {
        get
        {
            var io = NativeLibrary.Load(IO);
            return NativeLibrary.TryGetExport(io, "kCGImageSourceDecodeRequest", out var request) && NativeLibrary.TryGetExport(io, "kCGImageSourceDecodeToHDR", out var hdr)
                ? (*(IntPtr*)request, *(IntPtr*)hdr) : default;
        }
    }

    /// <summary>
    /// The picture in extended sRGB, or <see langword="null"/> if sRGB has all of its colors. It is drawn a strip at a time,
    /// in 32-bit floats: a whole photo of them would take 200 MB.
    /// </summary>
    static ImageData? WidePixels(IntPtr image)
    {
        int width = (int)CGImageGetWidth(image), height = (int)CGImageGetHeight(image);
        var space = CGColorSpaceCreateWithName(Constant(CG, "kCGColorSpaceExtendedSRGB"));
        try
        {
            return ImageData.FromWide(width, height, (y, rows) =>
            {
                int count = rows.Length / width;
                rows.Clear();
                fixed (Vector4* p = rows)
                {
                    var context = CGBitmapContextCreate(p, (nuint)width, (nuint)count, 32, (nuint)(width * sizeof(Vector4)), space, PremultipliedLast | HostFloats);
                    CGContextDrawImage(context, new CGRect(width, height, y + count - height), image);
                    CFRelease(context);
                }
            });
        }
        finally { CFRelease(space); }
    }

    /// <summary>A string constant a framework exports.</summary>
    static IntPtr Constant(string library, string name) => *(IntPtr*)NativeLibrary.GetExport(NativeLibrary.Load(library), name);
}
