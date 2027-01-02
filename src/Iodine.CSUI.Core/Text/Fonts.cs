using System.Runtime.InteropServices;
using System.Text;

namespace Iodine.CSUI.Typography;


/// <summary>
/// A face in a font file, mapped into memory (so a large file, such as a colour emoji font, costs address space rather
/// than memory until its pages are read). Whether it has each code point is cached.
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
    /// <summary>Whether the face's letters lean already: an italic or an oblique.</summary>
    public readonly bool IsItalic;
    /// <summary>Where on its axes it is drawn whatever the text's weight and size: the axes of its <see cref="SystemFontRef"/>.</summary>
    public readonly HB.Variation[] Settled;
    readonly byte[] _coverage = new byte[0x10000 / 4];
    readonly Dictionary<int, bool> _astral = new();

    FontFace(string path, int index, IntPtr blob, IntPtr face, string? axes)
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
        Settled = HB.Variations(axes);
        if (Settled.Length > 0)
        {
            fixed (HB.Variation* p = Settled)
            {
                HB.FontSetVariations(_probe, p, (uint)Settled.Length);
            }
        }

        IsItalic = HB.StyleGetValue(_probe, HB.Tag("ital")) >= 0.5f || Array.Exists(Settled, static v => v.Tag == HB.Tag("slnt") && v.Value != 0);
        uint count = HB.OtVarGetAxisCount(face);
        if (count > 0)
        {
            var found = new HB.AxisInfo[count];
            fixed (HB.AxisInfo* p = found)
            {
                HB.OtVarGetAxisInfos(face, 0, ref count, p);
            }

            foreach (var a in found)
            {
                if (Array.Exists(Settled, v => v.Tag == a.Tag))
                {
                    continue;
                }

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
        return (family, weight is > 0 and <= 1000 ? weight : 400, IsItalic);
    }

    /// <summary>Whether its glyphs can be drawn: by outline or from colour data.</summary>
    public bool Drawable => HasOutlines || IsColor;

    /// <summary>The code points the face maps to glyphs, as ranges in order.</summary>
    public (uint First, uint Last)[] Ranges()
    {
        var found = new List<(uint, uint)>();
        var set = HB.SetCreate();
        HB.FaceCollectUnicodes(Face, set);
        uint first = uint.MaxValue, last = uint.MaxValue;
        while (HB.SetNextRange(set, ref first, ref last) != 0)
        {
            found.Add((first, last));
        }

        HB.SetDestroy(set);
        return found.ToArray();
    }

    static bool HasTable(IntPtr face, string tag)
    {
        var blob = HB.FaceReferenceTable(face, HB.Tag(tag));
        bool has = HB.BlobGetLength(blob) > 0;
        HB.BlobDestroy(blob);
        return has;
    }

    /// <summary>
    /// Open face <paramref name="index"/> of a font file, or the face whose PostScript name is <paramref name="postScriptName"/>,
    /// to be drawn at <paramref name="axes"/> (<c>wdth=75,ital=1</c>).
    /// </summary>
    public static FontFace? Open(string path, int index = 0, string? postScriptName = null, string? axes = null)
    {
        var blob = FontFile.Map(path);
        return blob == IntPtr.Zero ? null : Open(blob, path, index, postScriptName, axes);
    }

    /// <summary>Open face <paramref name="index"/> of a font held in memory, which HarfBuzz copies; <paramref name="name"/> stands for its path.</summary>
    public static FontFace? Open(ReadOnlySpan<byte> data, string name, int index)
    {
        IntPtr blob;
        fixed (byte* p = data)
        {
            blob = HB.BlobCreate(p, (uint)data.Length, 0, null, IntPtr.Zero);
        }

        return blob == IntPtr.Zero ? null : Open(blob, name, index, null, null);
    }

    /// <summary>How many faces a font file or font in memory holds: 0 if it is not a font.</summary>
    public static int CountFaces(string? path, ReadOnlySpan<byte> data)
    {
        IntPtr blob;
        if (path != null)
        {
            blob = FontFile.Map(path);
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

    static FontFace? Open(IntPtr blob, string path, int index, string? postScriptName, string? axes)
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

        return new FontFace(path, index, blob, HB.FaceCreate(blob, (uint)index), axes);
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
        NativeCallback.Rethrow();
    }
}

/// <summary>
/// A face at particular variation settings (weight, optical size), leaned or not: what text is shaped and drawn with.
/// Its HarfBuzz font works in font units, so shaping results do not depend on the size drawn at.
/// </summary>
internal sealed class FontInstance
{
    public readonly FontFace Face;
    public readonly IntPtr Font;
    public readonly float Weight, OpticalSize;
    public readonly int Ascender, Descender, LineGap;
    /// <summary>Whether its letters lean, drawn so by the face or leaned here.</summary>
    public readonly bool IsItalic;

    /// <summary>How far an upright face leans for italic text: 0.2 em across for one up, about 11°, as browsers have it.</summary>
    public const float Slant = 0.2f;

    public unsafe FontInstance(FontFace face, float weight, float opticalSize, bool slanted)
    {
        IsItalic = slanted || face.IsItalic;
        Face = face;
        Weight = weight;
        OpticalSize = opticalSize;
        Font = HB.FontCreate(face.Face);
        HB.FontSetScale(Font, face.UnitsPerEm, face.UnitsPerEm);
        int n = face.Settled.Length;
        Span<HB.Variation> vars = stackalloc HB.Variation[n + 2];
        face.Settled.CopyTo(vars);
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

        if (slanted)
        {
            HB.FontSetSyntheticSlant(Font, Slant);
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
    readonly Dictionary<SystemFontRef, FontFace?> _faces = new();
    readonly Dictionary<(FontFace, int, int, bool), byte> _slots = new();
    readonly Dictionary<(int Family, int Weight, bool Italic), FontFace> _families = new();
    readonly Dictionary<(FontFace Primary, int Cp, bool Emoji, int Weight), FontFace?> _fallbacks = new();
    readonly Dictionary<(FontFace Primary, bool Emoji, int Weight), Dictionary<string, FontFace?>> _clusterFallbacks = new();
    readonly SystemFonts _system;

    /// <summary>Initializes a new instance of the <see cref="FontCollection"/> class.</summary>
    /// <remarks>The collection starts with no fonts loaded; it finds and loads them from the system as text asks for them.</remarks>
    public FontCollection() : this(SystemFonts.Create())
    {
    }

    internal FontCollection(SystemFonts system) => _system = system;

    /// <summary>The platform's font services.</summary>
    internal SystemFonts System => _system;
    FontFace? _emoji;
    bool _emojiLooked;

    /// <summary>The instance to draw <paramref name="family"/> with at a weight and size (its optical size follows the size).</summary>
    internal byte Resolve(FontFamily family, FontWeight weight, bool italic, float size)
    {
        var face = FaceFor(family, weight, italic);
        return SlotFor(face, (int)weight, size, italic);
    }

    internal FontFace FaceFor(FontFamily family, FontWeight weight, bool italic)
    {
        SyncRegistry();
        var key = (family.Id, (int)weight, italic);
        if (_families.TryGetValue(key, out var face))
        {
            return face;
        }

        if (_files.TryGetValue(family.Id, out face))
        {
            return _families[key] = face;
        }

        if (_registered.Count > 0 && Registered(family.Name, (int)weight, italic) is { } registered)
        {
            return _families[key] = registered;
        }

        var found = _system.Find(family.Name, (int)weight, italic);
        face = found is { } f ? OpenFace(f) : null;
        if (face == null && family.Id != 0)
        {
            face = FaceFor(FontFamily.SystemUI, weight, italic);
        }

        face ??= OpenFace(new(SystemFonts.LastResort, 0, null)) ?? throw new FileNotFoundException("Iodine: No usable system font found.");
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
        var face = OpenFace(new(path, 0, null)) ?? throw new FileNotFoundException("Iodine: Not a font file.", path);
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

    /// <summary>
    /// The slot of <paramref name="face"/> at a weight and size. <paramref name="italic"/> text leans the letters of a
    /// face that has outlines and no italic of its own, so italic always shows.
    /// </summary>
    internal byte SlotFor(FontFace face, int weight, float size, bool italic)
    {
        bool slanted = italic && !face.IsItalic && face.HasOutlines && !face.IsColor;
        int w = face.Weight.HasValue ? weight : 0;
        int opsz = face.OpticalSize is { } o ? (int)MathF.Round(Math.Clamp(size, o.Min, o.Max)) : 0;
        if (_slots.TryGetValue((face, w, opsz, slanted), out byte slot))
        {
            return slot;
        }

        if (SlotCount == MaxSlots)
        {
            return 0;
        }

        slot = (byte)SlotCount++;
        Slots[slot] = new FontInstance(face, w, opsz, slanted);
        _slots[(face, w, opsz, slanted)] = slot;
        return slot;
    }

    FontFace? OpenFace(SystemFontRef font)
    {
        if (_faces.TryGetValue(font, out var face))
        {
            return face;
        }

        face = FontFace.Open(font.Path, font.Index, font.PostScriptName, font.Axes);
        _faces[font] = face;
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
                _emoji = OpenFace(f);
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
                face = OpenFace(f);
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
                if (OpenFace(c) is { } next && next.Drawable && next.Covers(cp))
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

/// <summary>
/// A font file and face that the platform's font manager returned, and where on the face's axes to draw it
/// (<c>wdth=75,ital=1</c>). The text's weight and size set the axes for those that are not named.
/// </summary>
internal readonly record struct SystemFontRef(string Path, int Index, string? PostScriptName, string? Axes = null);

/// <summary>The platform's font manager: named families, the interface font, emoji, and fallback.</summary>
internal abstract class SystemFonts : IDisposable
{
    public static string LastResort =>
        OperatingSystem.IsMacOS() ? "/System/Library/Fonts/Supplemental/Arial.ttf"
        : OperatingSystem.IsIOS() ? "/System/Library/Fonts/Core/Helvetica.ttc"
        : OperatingSystem.IsWindows() ? "C:/Windows/Fonts/arial.ttf"
        : OperatingSystem.IsAndroid() ? AndroidFonts.LastFile(FontListing.OfThisSystem())
        : "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";

    public static SystemFonts Create() => OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() ? new CoreTextFonts()
        : OperatingSystem.IsAndroid() ? new AndroidFonts() : new ListedFonts();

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
/// macOS and iOS: CoreText resolves family names and picks fallback fonts (the same cascade native text uses).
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

/// <summary>The files of one family: its regular face, and the others where it has them.</summary>
internal sealed record FamilyFiles(string Regular, string? Bold = null, string? Italic = null, string? BoldItalic = null);

/// <summary>Where a platform keeps its fonts, and which files it draws what with, the first found first.</summary>
internal sealed class FontListing
{
    public required string[] Directories { get; init; }
    public FamilyFiles[] Interface { get; init; } = [];
    public FamilyFiles[] Monospace { get; init; } = [];
    public FamilyFiles[] Serif { get; init; } = [];
    public string[] Emoji { get; init; } = [];
    public FamilyFiles[] Fallback { get; init; } = [];

    /// <summary>
    /// Segoe UI holds Arabic, Hebrew, Armenian and Georgian, which the variable one lacks. Nirmala UI, the scripts of
    /// India, is a collection from Windows 11 24H2 and a plain file before.
    /// </summary>
    static FontListing Windows() => new()
    {
        Directories =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
            "C:/Windows/Fonts",
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft/Windows/Fonts"),
        ],
        Interface =
        [
            new("SegUIVar.ttf", "segoeuib.ttf", "segoeuii.ttf", "segoeuiz.ttf"),
            new("segoeui.ttf", "segoeuib.ttf", "segoeuii.ttf", "segoeuiz.ttf"),
            new("arial.ttf", "arialbd.ttf", "ariali.ttf", "arialbi.ttf"),
        ],
        Monospace =
        [
            new("CascadiaMono.ttf", Italic: "CascadiaMonoItalic.ttf"),
            new("consola.ttf", "consolab.ttf", "consolai.ttf", "consolaz.ttf"),
            new("cour.ttf", "courbd.ttf", "couri.ttf", "courbi.ttf"),
        ],
        Serif =
        [
            new("georgia.ttf", "georgiab.ttf", "georgiai.ttf", "georgiaz.ttf"),
            new("times.ttf", "timesbd.ttf", "timesi.ttf", "timesbi.ttf"),
        ],
        Emoji = ["seguiemj.ttf"],
        Fallback =
        [
            new("segoeui.ttf", "segoeuib.ttf"), new("seguisym.ttf"), new("msyh.ttc", "msyhbd.ttc"), new("YuGothR.ttc", "YuGothB.ttc"),
            new("malgun.ttf", "malgunbd.ttf"), new("Nirmala.ttc"), new("Nirmala.ttf", "NirmalaB.ttf"), new("LeelawUI.ttf", "LeelaUIb.ttf"),
            new("ebrima.ttf", "ebrimabd.ttf"), new("gadugi.ttf", "gadugib.ttf"), new("mmrtext.ttf", "mmrtextb.ttf"), new("himalaya.ttf"),
            new("monbaiti.ttf"), new("seguihis.ttf"), new("mingliub.ttc"), new("arial.ttf", "arialbd.ttf"), new("arialuni.ttf"),
        ],
    };

    static FontListing Linux() => new()
    {
        Directories = LinuxDirectories(),
        Interface =
        [
            new("InterVariable.ttf", Italic: "InterVariable-Italic.ttf"),
            new("AdwaitaSans-Regular.ttf", Italic: "AdwaitaSans-Italic.ttf"),
            new("Cantarell-Regular.otf", "Cantarell-Bold.otf", "Cantarell-Oblique.otf", "Cantarell-BoldOblique.otf"),
            new("Cantarell-VF.otf"),
            new("NotoSans-Regular.ttf", "NotoSans-Bold.ttf", "NotoSans-Italic.ttf", "NotoSans-BoldItalic.ttf"),
            new("NotoSans[wdth,wght].ttf", Italic: "NotoSans-Italic[wdth,wght].ttf"),
            new("Ubuntu-Regular.ttf", "Ubuntu-Bold.ttf", "Ubuntu-Italic.ttf", "Ubuntu-BoldItalic.ttf"),
            new("Ubuntu-R.ttf", "Ubuntu-B.ttf", "Ubuntu-RI.ttf", "Ubuntu-BI.ttf"),
            new("DejaVuSans.ttf", "DejaVuSans-Bold.ttf", "DejaVuSans-Oblique.ttf", "DejaVuSans-BoldOblique.ttf"),
            new("LiberationSans-Regular.ttf", "LiberationSans-Bold.ttf", "LiberationSans-Italic.ttf", "LiberationSans-BoldItalic.ttf"),
            new("FreeSans.ttf", "FreeSansBold.ttf", "FreeSansOblique.ttf", "FreeSansBoldOblique.ttf"),
        ],
        Monospace =
        [
            new("DejaVuSansMono.ttf", "DejaVuSansMono-Bold.ttf", "DejaVuSansMono-Oblique.ttf", "DejaVuSansMono-BoldOblique.ttf"),
            new("NotoSansMono-Regular.ttf", "NotoSansMono-Bold.ttf"),
            new("LiberationMono-Regular.ttf", "LiberationMono-Bold.ttf", "LiberationMono-Italic.ttf", "LiberationMono-BoldItalic.ttf"),
        ],
        Serif =
        [
            new("NotoSerif-Regular.ttf", "NotoSerif-Bold.ttf", "NotoSerif-Italic.ttf", "NotoSerif-BoldItalic.ttf"),
            new("DejaVuSerif.ttf", "DejaVuSerif-Bold.ttf", "DejaVuSerif-Italic.ttf", "DejaVuSerif-BoldItalic.ttf"),
            new("LiberationSerif-Regular.ttf", "LiberationSerif-Bold.ttf", "LiberationSerif-Italic.ttf", "LiberationSerif-BoldItalic.ttf"),
        ],
        Emoji = ["NotoColorEmoji.ttf"],
        Fallback =
        [
            new("NotoSansCJK-Regular.ttc", "NotoSansCJK-Bold.ttc"), new("NotoSansSymbols2-Regular.ttf"),
            new("NotoSansArabic-Regular.ttf", "NotoSansArabic-Bold.ttf"), new("NotoSansHebrew-Regular.ttf", "NotoSansHebrew-Bold.ttf"),
            new("NotoSansDevanagari-Regular.ttf", "NotoSansDevanagari-Bold.ttf"), new("NotoSansThai-Regular.ttf", "NotoSansThai-Bold.ttf"),
            new("DejaVuSans.ttf", "DejaVuSans-Bold.ttf"),
        ],
    };

    static string[] LinuxDirectories()
    {
        var dirs = new List<string>(5) { "/usr/share/fonts", "/usr/local/share/fonts" };
        if (Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } xdg)
        {
            dirs.Add(System.IO.Path.Combine(xdg, "fonts"));
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
        {
            dirs.Add(System.IO.Path.Combine(home, ".local/share/fonts"));
            dirs.Add(System.IO.Path.Combine(home, ".fonts"));
        }

        return [.. dirs];
    }

    static readonly FontListing s_system = OperatingSystem.IsWindows() ? Windows() : OperatingSystem.IsAndroid() ? AndroidFonts.Files() : Linux();

    public static FontListing OfThisSystem() => s_system;
}

/// <summary>
/// Windows and Linux: known font files, with fallback through a list of fonts checked by their character maps, then
/// through every font installed. (DirectWrite and Fontconfig would know more: a family by its name, a language's own
/// choice of font.)
/// </summary>
internal sealed class ListedFonts(FontListing listing) : SystemFonts
{
    static readonly Lock s_systemLock = new();
    static Dictionary<string, string>? s_systemInstalled;
    static (string Path, bool Italic, bool CoversAscii, (uint First, uint Last)[] Covers)[]? s_systemSearched;

    readonly Dictionary<string, FontFace?> _opened = new(StringComparer.Ordinal);
    Dictionary<string, string>? _installed;
    (string Path, bool Italic, bool CoversAscii, (uint First, uint Last)[] Covers)[]? _searched;

    public ListedFonts() : this(FontListing.OfThisSystem()) { }

    bool IsSystemDefault => ReferenceEquals(listing, FontListing.OfThisSystem());

    /// <summary>
    /// Where the font file of a name is. Only a bare name is looked for: a family can come from an SVG someone else wrote,
    /// and a path in it, or a network share, must not be opened.
    /// </summary>
    string? Locate(string? file)
    {
        if (file == null || file.AsSpan().ContainsAny('/', '\\', ':'))
        {
            return null;
        }

        if (_installed == null)
        {
            if (IsSystemDefault && Volatile.Read(ref s_systemInstalled) is { } cached)
            {
                _installed = cached;
                return _installed.GetValueOrDefault(file);
            }

            foreach (var directory in listing.Directories)
            {
                if (string.IsNullOrWhiteSpace(directory))
                {
                    continue;
                }

                var direct = System.IO.Path.Combine(directory, file);
                if (File.Exists(direct))
                {
                    return direct;
                }
            }

            _installed = GetInstalled();
        }

        return _installed.GetValueOrDefault(file);
    }

    Dictionary<string, string> GetInstalled()
    {
        if (!IsSystemDefault)
        {
            return Installed();
        }

        if (Volatile.Read(ref s_systemInstalled) is { } cached)
        {
            return cached;
        }

        lock (s_systemLock)
        {
            return s_systemInstalled ??= Installed();
        }
    }

    /// <summary>Every file under the font directories by its name, the first directory's first.</summary>
    Dictionary<string, string> Installed()
    {
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var everywhere = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var directory in listing.Directories)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                continue;
            }

            foreach (var path in Directory.EnumerateFiles(directory, "*", everywhere))
            {
                files.TryAdd(System.IO.Path.GetFileName(path), path);
            }
        }

        return files;
    }

    /// <summary>The file of a family that best fits a weight and style, its regular one when it has no better.</summary>
    string? Styled(FamilyFiles family, int weight, bool italic)
    {
        var regular = Locate(family.Regular);
        if (regular == null)
        {
            return null;
        }

        bool bold = weight >= 600;
        return (italic ? (bold ? Locate(family.BoldItalic) : null) ?? Locate(family.Italic) : null)
            ?? (bold ? Locate(family.Bold) : null) ?? regular;
    }

    SystemFontRef? First(FamilyFiles[] families, int weight, bool italic)
    {
        foreach (var family in families)
        {
            if (Styled(family, weight, italic) is { } path)
            {
                return new SystemFontRef(path, 0, null);
            }
        }

        return null;
    }

    public override SystemFontRef? Find(string family, int weight, bool italic) => family.ToLowerInvariant() switch
    {
        "system-ui" => First(listing.Interface, weight, italic) ?? AnyInstalled(italic),
        "monospace" => First(listing.Monospace, weight, italic),
        "serif" => First(listing.Serif, weight, italic),
        _ => Named(family, weight, italic) ?? (family.Contains(' ') ? Named(family.Replace(" ", ""), weight, italic) : null),
    };

    /// <summary>
    /// Falls back to the first installed outline font when a minimal system lacks every listed interface family.
    /// </summary>
    SystemFontRef? AnyInstalled(bool italic)
    {
        SystemFontRef? asciiOther = null;
        SystemFontRef? any = null;
        foreach (var (path, leans, coversAscii, covers) in GetSearched())
        {
            if (covers.Length == 0)
            {
                continue;
            }

            if (coversAscii && leans == italic)
            {
                return new SystemFontRef(path, 0, null);
            }

            if (coversAscii)
            {
                asciiOther ??= new SystemFontRef(path, 0, null);
            }

            any ??= new SystemFontRef(path, 0, null);
        }

        return asciiOther ?? any;
    }

    /// <summary>
    /// A family by its file's name, across TrueType, OpenType and collection extensions, in the two ways files are named:
    /// <c>Name-BoldItalic.ttf</c>, and Windows' own <c>name.ttf</c>, <c>nameb.ttf</c> or <c>namebd.ttf</c>, <c>namei.ttf</c>,
    /// and <c>namez.ttf</c> or <c>namebi.ttf</c>.
    /// </summary>
    static readonly string[] s_fontExtensions = [".ttf", ".otf", ".ttc", ".otc"];

    SystemFontRef? Named(string name, int weight, bool italic)
    {
        string? Suffixed(params ReadOnlySpan<string> suffixes)
        {
            foreach (var suffix in suffixes)
            {
                foreach (var ext in s_fontExtensions)
                {
                    var candidate = name + suffix + ext;
                    if (Locate(candidate) is not null)
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        if (Suffixed("", "-Regular") is not { } regular)
        {
            return null;
        }

        var files = weight >= 600 || italic
            ? new FamilyFiles(regular, Suffixed("-Bold", "bd", "b"), Suffixed("-Italic", "-Oblique", "i"), Suffixed("-BoldItalic", "-BoldOblique", "bi", "z"))
            : new FamilyFiles(regular);
        return Styled(files, weight, italic) is { } path ? new SystemFontRef(path, 0, null) : null;
    }

    public override SystemFontRef? EmojiFont()
    {
        foreach (var file in listing.Emoji)
        {
            if (Locate(file) is { } path)
            {
                return new SystemFontRef(path, 0, null);
            }
        }

        return null;
    }

    public override SystemFontRef? Fallback(FontFace primary, ReadOnlySpan<char> text, int weight)
    {
        int cp = TextShaper.FirstMissing(primary, text, UnicodeData.CodePointAt(text, 0, out _));
        string? partly = null;
        foreach (var family in listing.Fallback)
        {
            if (Styled(family, weight, italic: false) is not { } path || Opened(path) is not { Drawable: true } face || !face.Covers(cp))
            {
                continue;
            }

            if (TextShaper.Covers(face, text))
            {
                return new SystemFontRef(path, 0, null);
            }

            partly ??= path;
        }

        return partly is not null ? new SystemFontRef(partly, 0, null) : IsPrivateUse(cp) ? null : Search((uint)cp);
    }

    FontFace? Opened(string path)
    {
        if (!_opened.TryGetValue(path, out var face))
        {
            _opened[path] = face = FontFace.Open(path);
        }

        return face;
    }

    /// <summary>Whether a code point means what its font says: another font's glyph for it would be a wrong one.</summary>
    internal static bool IsPrivateUse(int cp) => cp is >= 0xE000 and <= 0xF8FF or >= 0xF0000;

    /// <summary>
    /// The first installed font, an upright one if there is one, that draws a character no listed font has. Each file is
    /// read once, the first time there is such a character.
    /// </summary>
    SystemFontRef? Search(uint cp)
    {
        SystemFontRef? italic = null;
        foreach (var (path, leans, _, covers) in GetSearched())
        {
            if (!Holds(covers, cp))
            {
                continue;
            }

            if (!leans)
            {
                return new SystemFontRef(path, 0, null);
            }

            italic ??= new SystemFontRef(path, 0, null);
        }

        return italic;
    }

    (string Path, bool Italic, bool CoversAscii, (uint First, uint Last)[] Covers)[] GetSearched()
    {
        if (_searched is not null)
        {
            return _searched;
        }

        if (!IsSystemDefault)
        {
            return _searched = ReadInstalled();
        }

        if (Volatile.Read(ref s_systemSearched) is { } cached)
        {
            return _searched = cached;
        }

        lock (s_systemLock)
        {
            return _searched = s_systemSearched ??= ReadInstalled();
        }
    }

    internal static bool Holds((uint First, uint Last)[] ranges, uint cp)
    {
        int low = 0, high = ranges.Length - 1;
        while (low <= high)
        {
            int middle = (low + high) >>> 1;
            if (cp < ranges[middle].First)
            {
                high = middle - 1;
            }
            else if (cp > ranges[middle].Last)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    static bool CoversPrintableAscii((uint First, uint Last)[] ranges)
    {
        for (int i = 0; i < ranges.Length; i++)
        {
            var (first, last) = ranges[i];
            if (first > 0x20)
            {
                return false;
            }

            if (last >= 0x7E)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What every installed font with outlines covers, the files read side by side, in the order of their paths.</summary>
    (string Path, bool Italic, bool CoversAscii, (uint First, uint Last)[] Covers)[] ReadInstalled()
    {
        _installed ??= GetInstalled();
        string[] paths = _installed.Values
            .Where(static p => System.IO.Path.GetExtension(p).ToLowerInvariant() is ".ttf" or ".ttc" or ".otf" or ".otc")
            .Order(StringComparer.Ordinal).ToArray();
        var fonts = new (string Path, bool Italic, bool CoversAscii, (uint First, uint Last)[] Covers)[paths.Length];
        Parallel.For(0, paths.Length, i =>
        {
            using var face = FontFace.Open(paths[i]);
            bool usable = face is { HasOutlines: true, IsColor: false };
            var ranges = usable ? face!.Ranges() : [];
            fonts[i] = (paths[i], usable && face!.IsItalic, usable && CoversPrintableAscii(ranges), ranges);
        });
        return fonts;
    }

    public override void Dispose()
    {
        foreach (var face in _opened.Values)
        {
            face?.Dispose();
        }

        _opened.Clear();
    }
}
