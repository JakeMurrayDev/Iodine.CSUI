using System.Collections.Immutable;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>
/// Fonts an app brings with it, from a file or from memory, for every text system in the process: each face is
/// found by its family's name, and tried before the system's fonts when text falls back.
/// </summary>
/// <remarks>
/// Register fonts as the app starts, before text that uses them is shaped: text already shaped keeps the fonts it was
/// shaped with until its text or style changes. Colour fonts work as the system's do. It is safe to call from any thread.
/// </remarks>
public static class Fonts
{
    /// <summary>Registers every face in a font file (TrueType, OpenType or a collection of them).</summary>
    /// <param name="path">The font file's path.</param>
    /// <returns>The families the file's faces belong to, each once, in the order the file holds them.</returns>
    /// <exception cref="FileNotFoundException">The file does not exist or is not a font.</exception>
    public static ImmutableArray<FontFamily> Register(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int faces = FontFace.CountFaces(path, default);
        if (faces == 0)
        {
            throw new FileNotFoundException("Iodine: The file does not exist or is not a font.", path);
        }

        return FontRegistry.Add(path, null, faces);
    }

    /// <summary>Registers every face in a font held in memory, such as one embedded in the app's assembly.</summary>
    /// <param name="data">The font's bytes, which are copied.</param>
    /// <returns>The families the font's faces belong to, each once, in the order the font holds them.</returns>
    /// <exception cref="ArgumentException"><paramref name="data"/> is not a font.</exception>
    public static ImmutableArray<FontFamily> Register(ReadOnlyMemory<byte> data)
    {
        int faces = FontFace.CountFaces(null, data.Span);
        if (faces == 0)
        {
            throw new ArgumentException("Iodine: The data is not a font.", nameof(data));
        }

        return FontRegistry.Add(null, data.ToArray(), faces);
    }
}

/// <summary>The fonts registered with <see cref="Fonts"/>: each face's family, weight and style, and where its bytes are.</summary>
internal static class FontRegistry
{
    internal sealed record Entry(string Family, int Weight, bool Italic, string? Path, byte[]? Data, int Index, int Order);

    static readonly object s_lock = new();
    static ImmutableArray<Entry> s_entries = [];
    static int s_version;

    /// <summary>Changes each time a font is registered, so a collection knows to look again.</summary>
    public static int Version => Volatile.Read(ref s_version);

    public static ImmutableArray<Entry> Entries
    {
        get
        {
            lock (s_lock)
            {
                return s_entries;
            }
        }
    }

    public static ImmutableArray<FontFamily> Add(string? path, byte[]? data, int faces)
    {
        var families = ImmutableArray.CreateBuilder<FontFamily>();
        var added = ImmutableArray.CreateBuilder<Entry>();
        lock (s_lock)
        {
            for (int i = 0; i < faces; i++)
            {
                using var face = data != null ? FontFace.Open(data, "memory", i) : FontFace.Open(path!, i);
                if (face == null)
                {
                    continue;
                }

                var (family, weight, italic) = face.Style();
                if (string.IsNullOrEmpty(family))
                {
                    continue;
                }

                added.Add(new Entry(family, weight, italic, path, data, i, s_entries.Length + added.Count));
                var named = FontFamily.Named(family);
                if (!families.Contains(named))
                {
                    families.Add(named);
                }
            }

            s_entries = s_entries.AddRange(added);
            Interlocked.Increment(ref s_version);
        }

        return families.ToImmutable();
    }
}
