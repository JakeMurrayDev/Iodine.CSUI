using System.Runtime.InteropServices;
using System.Text;

namespace Iodine.CSUI.Typography;


/// <summary>
/// A face in a font file, memory-mapped by HarfBuzz (so a large file, such as a colour emoji font, costs
/// address space rather than memory until its pages are read). Whether it has each code point is cached.
/// </summary>
internal sealed unsafe class FontFace : IDisposable
{
    public readonly string Path;
    public readonly int Index;
    public readonly IntPtr Face;
    readonly IntPtr _blob;
    readonly IntPtr _probe;
    public readonly int UnitsPerEm;
    /// <summary>The face's PostScript name (name ID 6), or "" if it has none.</summary>
    public readonly string PostScriptName;
    public readonly bool HasPng, HasLayers, HasPaint;
    /// <summary>
    /// Whether its glyphs have outlines HarfBuzz draws (glyf, CFF or CFF2). Some of Apple's system faces keep theirs
    /// only in hvgl, which it doesn't: PingFang UI, CoreText's first choice for Chinese on macOS 26.
    /// </summary>
    public readonly bool HasOutlines;
    public readonly HB.AxisInfo? Weight, OpticalSize;
    readonly byte[] _coverage = new byte[0x10000 / 4];
    readonly Dictionary<int, bool> _astral = new();

    FontFace(string path, int index, IntPtr blob, IntPtr face)
    {
        Path = path;
        Index = index;
        PostScriptName = HB.Name(face, 6) ?? "";
        _blob = blob;
        Face = face;
        UnitsPerEm = (int)HB.FaceGetUpem(face);
        _probe = HB.FontCreate(face);
        HasPng = HB.OtColorHasPng(face) != 0;
        HasLayers = HB.OtColorHasLayers(face) != 0;
        HasPaint = HB.OtColorHasPaint(face) != 0;
        HasOutlines = HasTable(face, "glyf") || HasTable(face, "CFF ") || HasTable(face, "CFF2");
        uint count = HB.OtVarGetAxisCount(face);
        if (count > 0)
        {
            var axes = new HB.AxisInfo[count];
            fixed (HB.AxisInfo* p = axes)
            {
                HB.OtVarGetAxisInfos(face, 0, ref count, p);
            }

            foreach (var a in axes)
            {
                if (a.Tag == HB.Tag("wght"))
                {
                    Weight = a;
                }
                else if (a.Tag == HB.Tag("opsz"))
                {
                    OpticalSize = a;
                }
            }
        }
    }

    public bool IsColor => HasPng || HasLayers || HasPaint;

    /// <summary>The face's family as its name table gives it (the typographic family, else the family), its weight and whether it is italic.</summary>
    public (string? Family, int Weight, bool Italic) Style()
    {
        var family = HB.Name(Face, 16) ?? HB.Name(Face, 1);
        int weight = (int)MathF.Round(HB.StyleGetValue(_probe, HB.Tag("wght")));
        bool italic = HB.StyleGetValue(_probe, HB.Tag("ital")) >= 0.5f;
        return (family, weight is > 0 and <= 1000 ? weight : 400, italic);
    }

    /// <summary>Whether its glyphs can be drawn: by outline or from colour data.</summary>
    public bool Drawable => HasOutlines || IsColor;

    static bool HasTable(IntPtr face, string tag)
    {
        var blob = HB.FaceReferenceTable(face, HB.Tag(tag));
        bool has = HB.BlobGetLength(blob) > 0;
        HB.BlobDestroy(blob);
        return has;
    }

    /// <summary>Open face <paramref name="index"/> of a font file, or the face whose PostScript name is <paramref name="postScriptName"/>.</summary>
    public static FontFace? Open(string path, int index = 0, string? postScriptName = null)
    {
        var bytes = Encoding.UTF8.GetBytes(path + "\0");
        IntPtr blob;
        fixed (byte* p = bytes)
        {
            blob = HB.BlobCreateFromFileOrFail(p);
        }

        return blob == IntPtr.Zero ? null : Open(blob, path, index, postScriptName);
    }

    /// <summary>Open face <paramref name="index"/> of a font held in memory, which HarfBuzz copies; <paramref name="name"/> stands for its path.</summary>
    public static FontFace? Open(ReadOnlySpan<byte> data, string name, int index)
    {
        IntPtr blob;
        fixed (byte* p = data)
        {
            blob = HB.BlobCreate(p, (uint)data.Length, 0, null, IntPtr.Zero);
        }

        return blob == IntPtr.Zero ? null : Open(blob, name, index, null);
    }

    /// <summary>How many faces a font file or font in memory holds: 0 if it is not a font.</summary>
    public static int CountFaces(string? path, ReadOnlySpan<byte> data)
    {
        IntPtr blob;
        if (path != null)
        {
            var bytes = Encoding.UTF8.GetBytes(path + "\0");
            fixed (byte* p = bytes)
            {
                blob = HB.BlobCreateFromFileOrFail(p);
            }
        }
        else
        {
            fixed (byte* p = data)
            {
                blob = HB.BlobCreate(p, (uint)data.Length, 1, null, IntPtr.Zero);
            }
        }

        if (blob == IntPtr.Zero)
        {
            return 0;
        }

        int count = (int)HB.FaceCount(blob);
        HB.BlobDestroy(blob);
        return count;
    }

    static FontFace? Open(IntPtr blob, string path, int index, string? postScriptName)
    {
        uint faces = HB.FaceCount(blob);
        if (faces == 0) { HB.BlobDestroy(blob); return null; }
        if (postScriptName != null && faces > 1)
        {
            for (uint i = 0; i < faces; i++)
            {
                var f = HB.FaceCreate(blob, i);
                bool match = HB.Name(f, 6) == postScriptName;
                HB.FaceDestroy(f);
                if (match) { index = (int)i; break; }
            }
        }
        if ((uint)index >= faces)
        {
            index = 0;
        }

        return new FontFace(path, index, blob, HB.FaceCreate(blob, (uint)index));
    }

    byte _asciiCovered;

    /// <summary>Whether the face has every printable ASCII character (space to tilde), as text fonts do.</summary>
    public bool CoversPrintableAscii
    {
        get
        {
            if (_asciiCovered == 0)
            {
                bool all = true;
                for (int c = 0x20; c <= 0x7E && all; c++)
                {
                    all = Covers(c);
                }

                _asciiCovered = all ? (byte)2 : (byte)1;
            }
            return _asciiCovered == 2;
        }
    }

    /// <summary>Whether the face maps <paramref name="cp"/> to a glyph.</summary>
    public bool Covers(int cp)
    {
        if (cp < 0x10000)
        {
            int shift = (cp & 3) * 2;
            int v = (_coverage[cp >> 2] >> shift) & 3;
            if (v != 0)
            {
                return v == 2;
            }

            bool has = HB.FontGetNominalGlyph(_probe, (uint)cp, out _) != 0;
            _coverage[cp >> 2] |= (byte)((has ? 2 : 1) << shift);
            return has;
        }
        if (_astral.TryGetValue(cp, out bool hit))
        {
            return hit;
        }

        hit = HB.FontGetNominalGlyph(_probe, (uint)cp, out _) != 0;
        _astral[cp] = hit;
        return hit;
    }

    public void Dispose()
    {
        HB.FontDestroy(_probe);
        HB.FaceDestroy(Face);
        HB.BlobDestroy(_blob);
    }
}

/// <summary>
/// A face at particular variation settings (weight, optical size): what text is shaped and drawn with. Its
/// HarfBuzz font works in font units, so shaping results do not depend on the size drawn at.
/// </summary>
internal sealed class FontInstance
{
    public readonly FontFace Face;
    public readonly IntPtr Font;
    public readonly float Weight, OpticalSize;
    public readonly int Ascender, Descender, LineGap;

    public unsafe FontInstance(FontFace face, float weight, float opticalSize)
    {
        Face = face;
        Weight = weight;
        OpticalSize = opticalSize;
        Font = HB.FontCreate(face.Face);
        HB.FontSetScale(Font, face.UnitsPerEm, face.UnitsPerEm);
        Span<HB.Variation> vars = stackalloc HB.Variation[2];
        int n = 0;
        if (face.Weight is { } w)
        {
            vars[n++] = new HB.Variation { Tag = w.Tag, Value = Math.Clamp(weight, w.Min, w.Max) };
        }

        if (face.OpticalSize is { } o && opticalSize > 0)
        {
            vars[n++] = new HB.Variation { Tag = o.Tag, Value = opticalSize };
        }

        if (n > 0)
        {
            fixed (HB.Variation* p = vars)
            {
                HB.FontSetVariations(Font, p, (uint)n);
            }
        }

        HB.FontGetHExtents(Font, out var e);
        Ascender = e.Ascender;
        Descender = e.Descender;
        LineGap = e.LineGap;
    }

    public float Scale(float px) => px / Face.UnitsPerEm;
}

/// <summary>Represents the fonts text is drawn with.</summary>
/// <remarks>
/// Families are resolved to faces, each face is opened once, and the instances of faces at a weight and size are
/// numbered by a byte: the font slot a shaped glyph records in <see cref="ShapedGlyph.Font"/>. The collection also
/// finds a fallback face for text the face asked for lacks. A collection belongs to one thread.
/// </remarks>
public sealed class FontCollection : IDisposable
{
    internal const int MaxSlots = 255;
    const int MaxClusterLength = 256;
    const int MaxClustersPerStyle = 1024;

    /// <summary>Represents the font slot that draws nothing, which shaping gives control characters.</summary>
    public const byte NoFont = 255;

    internal readonly FontInstance[] Slots = new FontInstance[MaxSlots];
    internal int SlotCount;
    readonly Dictionary<(string, int, string?), FontFace?> _faces = new();
    readonly Dictionary<(FontFace, int, int), byte> _slots = new();
    readonly Dictionary<(int Family, int Weight, bool Italic), FontFace> _families = new();
    readonly Dictionary<(FontFace Primary, int Cp, bool Emoji, int Weight), FontFace?> _fallbacks = new();
    readonly Dictionary<(FontFace Primary, bool Emoji, int Weight), Dictionary<string, FontFace?>> _clusterFallbacks = new();
    readonly SystemFonts _system = SystemFonts.Create();

    /// <summary>Initializes a new instance of the <see cref="FontCollection"/> class.</summary>
    /// <remarks>The collection starts with no fonts loaded; it finds and loads them from the system as text asks for them.</remarks>
    public FontCollection()
    {
    }

    /// <summary>The platform's font services.</summary>
    internal SystemFonts System => _system;
    FontFace? _emoji;
    bool _emojiLooked;

    /// <summary>The instance to draw <paramref name="family"/> with at a weight and size (its optical size follows the size).</summary>
    internal byte Resolve(FontFamily family, FontWeight weight, bool italic, float size)
    {
        var face = FaceFor(family, weight, italic);
        return SlotFor(face, (int)weight, size);
    }

    internal FontFace FaceFor(FontFamily family, FontWeight weight, bool italic)
    {
        var key = (family.Id, (int)weight, italic);
        if (_families.TryGetValue(key, out var face))
        {
            return face;
        }

        if (_files.TryGetValue(family.Id, out face))
        {
            return _families[key] = face;
        }

        SyncRegistry();
        if (_registered.Count > 0 && Registered(family.Name, (int)weight, italic) is { } registered)
        {
            return _families[key] = registered;
        }

        var found = _system.Find(family.Name, (int)weight, italic);
        face = found is { } f ? OpenFace(f.Path, f.Index, f.PostScriptName) : null;
        if (face == null && family.Id != 0)
        {
            face = FaceFor(FontFamily.SystemUI, weight, italic);
        }

        face ??= OpenFace(SystemFonts.LastResort, 0, null) ?? throw new FileNotFoundException("Iodine: No usable system font found.");
        _families[key] = face;
        return face;
    }

    readonly Dictionary<int, FontFace> _files = new();
    readonly List<(FontRegistry.Entry Entry, FontFace Face)> _registered = new();
    int _registryVersion;

    /// <summary>Take up the fonts registered since this collection last looked: open their faces, and forget the families and fallbacks found without them.</summary>
    void SyncRegistry()
    {
        int version = FontRegistry.Version;
        if (version == _registryVersion)
        {
            return;
        }

        _registryVersion = version;
        var entries = FontRegistry.Entries;
        for (int i = _registered.Count; i < entries.Length; i++)
        {
            var e = entries[i];
            var face = e.Data != null ? FontFace.Open(e.Data, "memory:" + e.Order, e.Index) : FontFace.Open(e.Path!, e.Index);
            if (face != null)
            {
                _registered.Add((e, face));
            }
        }

        _families.Clear();
        _fallbacks.Clear();
        _clusterFallbacks.Clear();
    }

    /// <summary>The registered face of <paramref name="family"/> that best fits a weight and style: the right style first, then the nearest weight; a variable face fits every weight on its axis.</summary>
    FontFace? Registered(string family, int weight, bool italic)
    {
        FontFace? best = null;
        int bestScore = int.MaxValue;
        foreach (var (e, face) in _registered)
        {
            if (!string.Equals(e.Family, family, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int distance = face.Weight is { } axis && weight >= axis.Min && weight <= axis.Max ? 0 : Math.Abs(e.Weight - weight);
            int score = (e.Italic == italic ? 0 : 10_000) + distance;
            if (score < bestScore)
            {
                (best, bestScore) = (face, score);
            }
        }

        return best;
    }

    /// <summary>
    /// Make the font in the file at <paramref name="path"/> the family <paramref name="name"/>, for every weight and
    /// style: what the system's font manager has under that name is no longer used. Internal for now (tests use it).
    /// </summary>
    internal FontFamily AddFile(string path, string name)
    {
        var face = OpenFace(path, 0, null) ?? throw new FileNotFoundException("Iodine: Not a font file.", path);
        var family = FontFamily.Named(name);
        _files[family.Id] = face;
        foreach (var key in _families.Keys.ToArray())
        {
            if (key.Family == family.Id)
            {
                _families.Remove(key);
            }
        }

        return family;
    }

    internal byte SlotFor(FontFace face, int weight, float size)
    {
        int w = face.Weight.HasValue ? weight : 0;
        int opsz = face.OpticalSize is { } o ? (int)MathF.Round(Math.Clamp(size, o.Min, o.Max)) : 0;
        if (_slots.TryGetValue((face, w, opsz), out byte slot))
        {
            return slot;
        }

        if (SlotCount == MaxSlots)
        {
            return 0;
        }

        slot = (byte)SlotCount++;
        Slots[slot] = new FontInstance(face, w, opsz);
        _slots[(face, w, opsz)] = slot;
        return slot;
    }

    FontFace? OpenFace(string path, int index, string? postScriptName)
    {
        var key = (path, index, postScriptName);
        if (_faces.TryGetValue(key, out var face))
        {
            return face;
        }

        face = FontFace.Open(path, index, postScriptName);
        _faces[key] = face;
        return face;
    }

    /// <summary>The colour emoji face, if the system has one.</summary>
    internal FontFace? Emoji
    {
        get
        {
            if (_emojiLooked)
            {
                return _emoji;
            }

            _emojiLooked = true;
            if (_system.EmojiFont() is { } f)
            {
                _emoji = OpenFace(f.Path, f.Index, f.PostScriptName);
            }

            return _emoji;
        }
    }

    /// <summary>
    /// The platform chooses a fallback for the whole cluster relative to the primary face. A mark on its own
    /// and the same mark attached to a letter can need different faces, even when both lack only the mark.
    /// </summary>
    internal FontFace? Fallback(FontFace primary, ReadOnlySpan<char> cluster, int cp, bool emoji, int weight, bool privateText)
    {
        SyncRegistry();
        if (privateText || cluster.Length > MaxClusterLength)
        {
            return FindFallback(primary, cluster, cp, emoji, weight);
        }

        if (cluster.Length == (cp > char.MaxValue ? 2 : 1))
        {
            var key = (primary, cp, emoji, weight);
            if (!_fallbacks.TryGetValue(key, out var face))
            {
                face = FindFallback(primary, cluster, cp, emoji, weight);
                _fallbacks[key] = face;
            }

            return face;
        }

        var style = (primary, emoji, weight);
        if (!_clusterFallbacks.TryGetValue(style, out var clusters))
        {
            _clusterFallbacks[style] = clusters = new(StringComparer.Ordinal);
        }

        var lookup = clusters.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!lookup.TryGetValue(cluster, out var fallback))
        {
            if (clusters.Count == MaxClustersPerStyle)
            {
                clusters.Clear();
            }

            fallback = FindFallback(primary, cluster, cp, emoji, weight);
            lookup[cluster] = fallback;
        }

        return fallback;
    }

    FontFace? FindFallback(FontFace primary, ReadOnlySpan<char> cluster, int cp, bool emoji, int weight)
    {
        var face = _registered.Count > 0 ? RegisteredCovering(cp, emoji) : null;
        if (face == null)
        {
            if (emoji && Emoji is { } e && e.Covers(cp))
            {
                face = e;
            }
            else if (_system.Fallback(primary, cluster, weight) is { } f)
            {
                face = OpenFace(f.Path, f.Index, f.PostScriptName);
            }
        }

        if (face != null && (!face.Covers(cp) || !(face.Drawable || _system.CanDraw(face))))
        {
            face = null;
        }

        if (face == null && !emoji)
        {
            _cascade.Clear();
            _system.Cascade(primary, _cascade);
            foreach (var c in _cascade)
            {
                if (OpenFace(c.Path, c.Index, c.PostScriptName) is { } next && next.Drawable && next.Covers(cp))
                {
                    face = next;
                    break;
                }
            }
        }
        return face;
    }

    readonly List<SystemFontRef> _cascade = new();

    /// <summary>The first registered face that draws <paramref name="cp"/>: for an emoji, the first in colour.</summary>
    FontFace? RegisteredCovering(int cp, bool emoji)
    {
        foreach (var (_, face) in _registered)
        {
            if ((!emoji || face.IsColor) && face.Drawable && face.Covers(cp))
            {
                return face;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        for (int i = 0; i < SlotCount; i++)
        {
            HB.FontDestroy(Slots[i].Font);
        }

        foreach (var (_, face) in _registered)
        {
            face.Dispose();
        }

        foreach (var f in _faces.Values)
        {
            f?.Dispose();
        }

        _system.Dispose();
    }
}

/// <summary>A font file and face that the platform's font manager returned.</summary>
internal readonly record struct SystemFontRef(string Path, int Index, string? PostScriptName);

/// <summary>The platform's font manager: named families, the interface font, emoji, and fallback.</summary>
internal abstract class SystemFonts : IDisposable
{
    public static string LastResort =>
        OperatingSystem.IsMacOS() ? "/System/Library/Fonts/Supplemental/Arial.ttf"
        : OperatingSystem.IsWindows() ? "C:/Windows/Fonts/arial.ttf"
        : "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";

    public static SystemFonts Create() => OperatingSystem.IsMacOS() ? new CoreTextFonts() : new ListedFonts();

    public abstract SystemFontRef? Find(string family, int weight, bool italic);
    public abstract SystemFontRef? EmojiFont();
    public abstract SystemFontRef? Fallback(FontFace primary, ReadOnlySpan<char> text, int weight);

    /// <summary>Whether <see cref="RasterizeGlyph"/> can draw <paramref name="face"/>, whose outlines HarfBuzz can't read.</summary>
    public virtual bool CanDraw(FontFace face) => false;

    /// <summary>The faces the platform would try after <paramref name="primary"/>, in order, added to <paramref name="into"/>.</summary>
    public virtual void Cascade(FontFace primary, List<SystemFontRef> into) { }

    /// <summary>
    /// Draw a colour glyph the way the platform does, for colour data HarfBuzz cannot hand over as an image
    /// (mirrored or composite bitmap glyphs). Premultiplied RGBA, rows top down; <paramref name="left"/> and
    /// <paramref name="top"/> place the image's top-left relative to the pen on the baseline (y down).
    /// </summary>
    public virtual byte[]? RasterizeColorGlyph(FontFace face, ushort glyph, float sizePx, out int left, out int top, out int width, out int height)
    {
        left = top = width = height = 0;
        return null;
    }

    /// <summary>
    /// A glyph's coverage drawn the way the platform does, for a face whose outlines HarfBuzz cannot read: a byte a
    /// pixel, rows top down, placed as <see cref="RasterizeColorGlyph"/> places its image, moved right by
    /// <paramref name="shiftX"/> px. Null where the platform can't either.
    /// </summary>
    public virtual byte[]? RasterizeGlyph(FontFace face, ushort glyph, float sizePx, float weight, float shiftX,
        out int left, out int top, out int width, out int height)
    {
        left = top = width = height = 0;
        return null;
    }

    public virtual void Dispose() { }
}

/// <summary>
/// macOS: CoreText resolves family names and picks fallback fonts (the same cascade native text uses).
/// Each answer comes back as a font file and PostScript name, which HarfBuzz then opens.
/// </summary>
internal sealed unsafe partial class CoreTextFonts : SystemFonts
{
    const string CT = "/System/Library/Frameworks/CoreText.framework/CoreText";
    const string CF = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    [StructLayout(LayoutKind.Sequential)] struct CFRange { public nint Location, Length; }

    [LibraryImport(CF)] private static partial IntPtr CFStringCreateWithCharacters(IntPtr alloc, char* chars, nint length);
    [LibraryImport(CF)] private static partial void CFRelease(IntPtr obj);
    [LibraryImport(CF)] private static partial nint CFStringGetLength(IntPtr s);
    [LibraryImport(CF)] private static partial void CFStringGetCharacters(IntPtr s, CFRange range, char* buffer);
    [LibraryImport(CF)] private static partial byte CFURLGetFileSystemRepresentation(IntPtr url, byte resolveAgainstBase, byte* buffer, nint maxLength);
    [LibraryImport(CT)] private static partial IntPtr CTFontCreateWithName(IntPtr name, double size, IntPtr matrix);
    [LibraryImport(CT)] private static partial IntPtr CTFontCreateUIFontForLanguage(uint type, double size, IntPtr language);
    [LibraryImport(CT)] private static partial IntPtr CTFontCreateForString(IntPtr font, IntPtr text, CFRange range);
    [LibraryImport(CT)] private static partial IntPtr CTFontCreateCopyWithSymbolicTraits(IntPtr font, double size, IntPtr matrix, uint value, uint mask);
    [LibraryImport(CT)] private static partial IntPtr CTFontCopyAttribute(IntPtr font, IntPtr attribute);
    [LibraryImport(CT)] private static partial IntPtr CTFontCopyPostScriptName(IntPtr font);
    [LibraryImport(CT)] private static partial IntPtr CTFontCopyFamilyName(IntPtr font);
    [LibraryImport(CT)] private static partial IntPtr CTFontCopyDefaultCascadeListForLanguages(IntPtr font, IntPtr languages);
    [LibraryImport(CT)] private static partial IntPtr CTFontCreateWithFontDescriptor(IntPtr descriptor, double size, IntPtr matrix);
    [LibraryImport(CF)] private static partial nint CFArrayGetCount(IntPtr array);
    [LibraryImport(CF)] private static partial IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
    [LibraryImport(CF)] private static partial IntPtr CFRetain(IntPtr obj);
    [LibraryImport(CT)] private static partial IntPtr CTFontCreateCopyWithAttributes(IntPtr font, double size, IntPtr matrix, IntPtr attributes);

    const uint UIFontSystem = 2, UIFontUserFixedPitch = 1;
    const uint ItalicTrait = 1, BoldTrait = 2;

    const string CG = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    [StructLayout(LayoutKind.Sequential)] struct CGRect { public double X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)] struct CGPoint { public double X, Y; }
    [LibraryImport(CG)] private static partial IntPtr CGColorSpaceCreateDeviceRGB();
    [LibraryImport(CG)] private static partial void CGColorSpaceRelease(IntPtr space);
    [LibraryImport(CG)] private static partial IntPtr CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, IntPtr space, uint bitmapInfo);
    [LibraryImport(CG)] private static partial void CGContextRelease(IntPtr context);
    [LibraryImport(CG)] private static partial void CGContextSetShouldSmoothFonts(IntPtr context, byte value);
    [LibraryImport(CT)] private static partial CGRect CTFontGetBoundingRectsForGlyphs(IntPtr font, uint orientation, ushort* glyphs, CGRect* rects, nint count);
    [LibraryImport(CT)] private static partial void CTFontDrawGlyphs(IntPtr font, ushort* glyphs, CGPoint* positions, nuint count, IntPtr context);
    const uint PremultipliedLast = 1, ByteOrder32Big = 4 << 12;

    public override byte[]? RasterizeColorGlyph(FontFace face, ushort glyph, float sizePx, out int left, out int top, out int width, out int height)
    {
        left = top = width = height = 0;
        if (face.PostScriptName.Length == 0 || face.PostScriptName[0] == '.')
        {
            return null;
        }

        var name = CFString(face.PostScriptName);
        var font = CTFontCreateWithName(name, sizePx, IntPtr.Zero);
        CFRelease(name);
        if (font == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            CGRect r;
            CTFontGetBoundingRectsForGlyphs(font, 0, &glyph, &r, 1);
            if (r.Width <= 0 || r.Height <= 0)
            {
                return null;
            }

            int x0 = (int)Math.Floor(r.X) - 1, y0 = (int)Math.Floor(r.Y) - 1;
            int x1 = (int)Math.Ceiling(r.X + r.Width) + 1, y1 = (int)Math.Ceiling(r.Y + r.Height) + 1;
            width = x1 - x0;
            height = y1 - y0;
            var pixels = new byte[width * height * 4];
            var space = CGColorSpaceCreateDeviceRGB();
            fixed (byte* p = pixels)
            {
                var context = CGBitmapContextCreate(p, (nuint)width, (nuint)height, 8, (nuint)(width * 4), space, PremultipliedLast | ByteOrder32Big);
                CGColorSpaceRelease(space);
                if (context == IntPtr.Zero)
                {
                    return null;
                }

                var at = new CGPoint { X = -x0, Y = -y0 };
                CTFontDrawGlyphs(font, &glyph, &at, 1, context);
                CGContextRelease(context);
            }
            left = x0;
            top = -y1;
            return pixels;
        }
        finally { CFRelease(font); }
    }

    readonly IntPtr _urlAttribute;
    readonly Dictionary<FontFace, IntPtr> _ctFonts = new();
    readonly Dictionary<(string Path, int Index), IntPtr> _picked = new();

    public override bool CanDraw(FontFace face) =>
        _picked.ContainsKey((face.Path, face.Index)) || face.PostScriptName.Length > 0 && face.PostScriptName[0] != '.';

    public override byte[]? RasterizeGlyph(FontFace face, ushort glyph, float sizePx, float weight, float shiftX,
        out int left, out int top, out int width, out int height)
    {
        left = top = width = height = 0;
        IntPtr font;
        if (_picked.TryGetValue((face.Path, face.Index), out var picked))
        {
            font = CTFontCreateCopyWithAttributes(picked, sizePx, IntPtr.Zero, IntPtr.Zero);
        }
        else if (face.PostScriptName.Length > 0 && face.PostScriptName[0] != '.')
        {
            var name = CFString(face.PostScriptName);
            font = CTFontCreateWithName(name, sizePx, IntPtr.Zero);
            CFRelease(name);
        }
        else
        {
            return null;
        }

        if (font == IntPtr.Zero)
        {
            return null;
        }

        if (weight >= 600 && CTFontCreateCopyWithSymbolicTraits(font, sizePx, IntPtr.Zero, BoldTrait, BoldTrait) is var bold && bold != IntPtr.Zero)
        {
            CFRelease(font);
            font = bold;
        }
        try
        {
            CGRect r;
            CTFontGetBoundingRectsForGlyphs(font, 0, &glyph, &r, 1);
            if (r.Width <= 0 || r.Height <= 0)
            {
                return null;
            }

            int x0 = (int)Math.Floor(r.X + shiftX) - 1, y0 = (int)Math.Floor(r.Y) - 1;
            int x1 = (int)Math.Ceiling(r.X + r.Width + shiftX) + 1, y1 = (int)Math.Ceiling(r.Y + r.Height) + 1;
            width = x1 - x0;
            height = y1 - y0;
            var coverage = new byte[width * height];
            fixed (byte* p = coverage)
            {
                var context = CGBitmapContextCreate(p, (nuint)width, (nuint)height, 8, (nuint)width, IntPtr.Zero, AlphaOnly);
                if (context == IntPtr.Zero)
                {
                    return null;
                }
                CGContextSetShouldSmoothFonts(context, 0);
                var at = new CGPoint { X = shiftX - x0, Y = -y0 };
                CTFontDrawGlyphs(font, &glyph, &at, 1, context);
                CGContextRelease(context);
            }
            left = x0;
            top = -y1;
            return coverage;
        }
        finally { CFRelease(font); }
    }

    const uint AlphaOnly = 7;

    public CoreTextFonts()
    {
        var lib = NativeLibrary.Load(CT);
        _urlAttribute = *(IntPtr*)NativeLibrary.GetExport(lib, "kCTFontURLAttribute");
    }

    public override SystemFontRef? Find(string family, int weight, bool italic)
    {
        IntPtr font = family.ToLowerInvariant() switch
        {
            "system-ui" => CTFontCreateUIFontForLanguage(UIFontSystem, 12, IntPtr.Zero),
            "monospace" => CreateNamed("SF Mono") is var m && m != IntPtr.Zero ? m : CTFontCreateUIFontForLanguage(UIFontUserFixedPitch, 12, IntPtr.Zero),
            "serif" => CreateNamed("New York") is var s && s != IntPtr.Zero ? s : CreateNamed("Times New Roman"),
            _ => CreateNamed(family),
        };
        if (font == IntPtr.Zero)
        {
            return null;
        }
        uint traits = (italic ? ItalicTrait : 0) | (weight >= 600 ? BoldTrait : 0);
        if (traits != 0)
        {
            var styled = CTFontCreateCopyWithSymbolicTraits(font, 12, IntPtr.Zero, traits, ItalicTrait | BoldTrait);
            if (styled == IntPtr.Zero && italic)
            {
                styled = CTFontCreateCopyWithSymbolicTraits(font, 12, IntPtr.Zero, ItalicTrait, ItalicTrait);
            }

            if (styled != IntPtr.Zero) { CFRelease(font); font = styled; }
        }
        try { return RefOf(font); }
        finally { CFRelease(font); }
    }

    IntPtr CreateNamed(string name)
    {
        var s = CFString(name);
        try
        {
            var font = CTFontCreateWithName(s, 12, IntPtr.Zero);
            if (font == IntPtr.Zero)
            {
                return IntPtr.Zero;
            }
            var family = CTFontCopyFamilyName(font);
            bool same = family != IntPtr.Zero && string.Equals(ManagedString(family), name, StringComparison.OrdinalIgnoreCase);
            var ps = CTFontCopyPostScriptName(font);
            same |= ps != IntPtr.Zero && string.Equals(ManagedString(ps), name, StringComparison.OrdinalIgnoreCase);
            if (family != IntPtr.Zero)
            {
                CFRelease(family);
            }

            if (ps != IntPtr.Zero)
            {
                CFRelease(ps);
            }

            if (same)
            {
                return font;
            }

            CFRelease(font);
            return IntPtr.Zero;
        }
        finally { CFRelease(s); }
    }

    public override SystemFontRef? EmojiFont()
    {
        var font = CreateNamed("Apple Color Emoji");
        if (font == IntPtr.Zero)
        {
            return null;
        }

        try { return RefOf(font); }
        finally { CFRelease(font); }
    }

    /// <summary>The CoreText font fallback starts from for <paramref name="primary"/>, made once.</summary>
    IntPtr BaseFont(FontFace primary)
    {
        if (_ctFonts.TryGetValue(primary, out var base_))
        {
            return base_;
        }
        var name = primary.PostScriptName;
        base_ = name.Length > 0 && name[0] != '.' ? CreateByPostScriptName(name) : IntPtr.Zero;
        if (base_ == IntPtr.Zero)
        {
            base_ = CTFontCreateUIFontForLanguage(UIFontSystem, 12, IntPtr.Zero);
        }

        _ctFonts[primary] = base_;
        return base_;
    }

    public override SystemFontRef? Fallback(FontFace primary, ReadOnlySpan<char> text, int weight)
    {
        var base_ = BaseFont(primary);
        IntPtr str;
        fixed (char* p = text)
        {
            str = CFStringCreateWithCharacters(IntPtr.Zero, p, text.Length);
        }

        try
        {
            var font = CTFontCreateForString(base_, str, new CFRange { Location = 0, Length = text.Length });
            if (font == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var found = RefOf(font);
                if (found is { } f && !_picked.ContainsKey((f.Path, f.Index)))
                {
                    _picked[(f.Path, f.Index)] = CFRetain(font);
                }

                return found;
            }
            finally { CFRelease(font); }
        }
        finally { CFRelease(str); }
    }

    public override void Cascade(FontFace primary, List<SystemFontRef> into)
    {
        var base_ = BaseFont(primary);
        var list = CTFontCopyDefaultCascadeListForLanguages(base_, IntPtr.Zero);
        if (list == IntPtr.Zero)
        {
            return;
        }

        try
        {
            nint n = CFArrayGetCount(list);
            for (nint i = 0; i < n; i++)
            {
                var font = CTFontCreateWithFontDescriptor(CFArrayGetValueAtIndex(list, i), 12, IntPtr.Zero);
                if (font == IntPtr.Zero)
                {
                    continue;
                }

                try
                {
                    if (RefOf(font) is { } r)
                    {
                        into.Add(r);
                    }
                }
                finally { CFRelease(font); }
            }
        }
        finally { CFRelease(list); }
    }

    IntPtr CreateByPostScriptName(string name)
    {
        var s = CFString(name);
        try { return CTFontCreateWithName(s, 12, IntPtr.Zero); }
        finally { CFRelease(s); }
    }

    SystemFontRef? RefOf(IntPtr font)
    {
        var url = CTFontCopyAttribute(font, _urlAttribute);
        if (url == IntPtr.Zero)
        {
            return null;
        }

        string path;
        try
        {
            var buffer = stackalloc byte[1024];
            if (CFURLGetFileSystemRepresentation(url, 1, buffer, 1024) == 0)
            {
                return null;
            }

            path = Marshal.PtrToStringUTF8((IntPtr)buffer)!;
        }
        finally { CFRelease(url); }
        var ps = CTFontCopyPostScriptName(font);
        string? name = ps != IntPtr.Zero ? ManagedString(ps) : null;
        if (ps != IntPtr.Zero)
        {
            CFRelease(ps);
        }

        return new SystemFontRef(path, 0, name);
    }

    static IntPtr CFString(string s)
    {
        fixed (char* p = s)
        {
            return CFStringCreateWithCharacters(IntPtr.Zero, p, s.Length);
        }
    }

    static string ManagedString(IntPtr cf)
    {
        int n = (int)CFStringGetLength(cf);
        var buffer = new char[n];
        fixed (char* p = buffer)
        {
            CFStringGetCharacters(cf, new CFRange { Location = 0, Length = n }, p);
        }

        return new string(buffer);
    }

    public override void Dispose()
    {
        foreach (var f in _ctFonts.Values)
        {
            if (f != IntPtr.Zero)
            {
                CFRelease(f);
            }
        }

        _ctFonts.Clear();
        foreach (var f in _picked.Values)
        {
            CFRelease(f);
        }

        _picked.Clear();
    }
}

/// <summary>
/// Windows and Linux: known font files, with fallback through a list of broad-coverage fonts checked by
/// their character maps. (Untried so far: only macOS has run. Fontconfig and DirectWrite would be better.)
/// </summary>
internal sealed class ListedFonts : SystemFonts
{
    static readonly string[] s_dirs = OperatingSystem.IsWindows()
        ? [Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "C:/Windows/Fonts"]
        : ["/usr/share/fonts", "/usr/local/share/fonts", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/fonts")];

    static readonly string[] s_ui = OperatingSystem.IsWindows()
        ? ["SegUIVar.ttf", "segoeui.ttf", "arial.ttf"]
        : ["InterVariable.ttf", "NotoSans-Regular.ttf", "NotoSans[wdth,wght].ttf", "DejaVuSans.ttf", "LiberationSans-Regular.ttf"];
    static readonly string[] s_uiBold = OperatingSystem.IsWindows() ? ["segoeuib.ttf", "arialbd.ttf"] : ["NotoSans-Bold.ttf", "DejaVuSans-Bold.ttf", "LiberationSans-Bold.ttf"];
    static readonly string[] s_mono = OperatingSystem.IsWindows() ? ["CascadiaMono.ttf", "consola.ttf", "cour.ttf"] : ["DejaVuSansMono.ttf", "NotoSansMono-Regular.ttf", "LiberationMono-Regular.ttf"];
    static readonly string[] s_serif = OperatingSystem.IsWindows() ? ["georgia.ttf", "times.ttf"] : ["NotoSerif-Regular.ttf", "DejaVuSerif.ttf", "LiberationSerif-Regular.ttf"];
    static readonly string[] s_emoji = OperatingSystem.IsWindows() ? ["seguiemj.ttf"] : ["NotoColorEmoji.ttf"];
    static readonly string[] s_fallback = OperatingSystem.IsWindows()
        ? ["seguisym.ttf", "msyh.ttc", "YuGothR.ttc", "malgun.ttf", "Nirmala.ttf", "LeelawUI.ttf", "ebrima.ttf", "seguihis.ttf", "mingliub.ttc", "arialuni.ttf"]
        : ["NotoSansCJK-Regular.ttc", "NotoSansSymbols2-Regular.ttf", "NotoSansArabic-Regular.ttf", "NotoSansHebrew-Regular.ttf", "NotoSansDevanagari-Regular.ttf", "NotoSansThai-Regular.ttf", "DejaVuSans.ttf"];

    readonly Dictionary<string, string?> _paths = new(StringComparer.OrdinalIgnoreCase);
    readonly List<FontFace> _fallbackFaces = new();
    bool _loaded;

    string? Locate(string file)
    {
        if (_paths.TryGetValue(file, out var path))
        {
            return path;
        }

        path = null;
        foreach (var dir in s_dirs)
        {
            if (!Directory.Exists(dir))
            {
                continue;
            }

            var direct = System.IO.Path.Combine(dir, file);
            if (File.Exists(direct)) { path = direct; break; }
            try { path = Directory.EnumerateFiles(dir, file, SearchOption.AllDirectories).FirstOrDefault(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (path != null)
            {
                break;
            }
        }
        _paths[file] = path;
        return path;
    }

    SystemFontRef? First(string[] files)
    {
        foreach (var f in files)
        {
            if (Locate(f) is { } p)
            {
                return new SystemFontRef(p, 0, null);
            }
        }

        return null;
    }

    public override SystemFontRef? Find(string family, int weight, bool italic) => family.ToLowerInvariant() switch
    {
        "system-ui" => (weight >= 600 ? First(s_uiBold) : null) ?? First(s_ui),
        "monospace" => First(s_mono),
        "serif" => First(s_serif),
        _ => First([family + ".ttf", family + "-Regular.ttf", family.Replace(" ", "") + ".ttf", family.Replace(" ", "") + "-Regular.ttf"]),
    };

    public override SystemFontRef? EmojiFont() => First(s_emoji);

    public override SystemFontRef? Fallback(FontFace primary, ReadOnlySpan<char> text, int weight)
    {
        if (!_loaded)
        {
            _loaded = true;
            foreach (var f in s_fallback)
            {
                if (Locate(f) is { } p && FontFace.Open(p) is { } face)
                {
                    _fallbackFaces.Add(face);
                }
            }
        }
        int cp = UnicodeData.CodePointAt(text, 0, out _);
        foreach (var face in _fallbackFaces)
        {
            if (face.Covers(cp))
            {
                return new SystemFontRef(face.Path, face.Index, null);
            }
        }

        return null;
    }

    public override void Dispose()
    {
        foreach (var f in _fallbackFaces)
        {
            f.Dispose();
        }
    }
}
