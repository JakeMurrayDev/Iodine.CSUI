namespace Iodine.CSUI;

// Values a style gives text. The machinery that uses them (fonts, shaping, line breaking) is in Iodine.CSUI.Typography.

/// <summary>
/// A font family by name, or one of the generic families the platform maps to its own fonts. Cheap to copy
/// and compare: the name is registered once and the family is its number.
/// </summary>
public readonly record struct FontFamily(int Id)
{
    static readonly List<string> s_names = ["system-ui", "monospace", "serif"];
    static readonly Dictionary<string, int> s_ids = new(StringComparer.OrdinalIgnoreCase) { ["system-ui"] = 0, ["monospace"] = 1, ["serif"] = 2 };

    /// <summary>The platform's interface font (San Francisco, Segoe UI, or a sans-serif on Linux).</summary>
    public static FontFamily SystemUI => new(0);
    public static FontFamily Monospace => new(1);
    public static FontFamily Serif => new(2);

    /// <summary>The family called <paramref name="name"/>, as the system's font manager knows it.</summary>
    public static FontFamily Named(string name)
    {
        lock (s_names)
        {
            if (s_ids.TryGetValue(name, out int id))
            {
                return new(id);
            }

            id = s_names.Count;
            s_names.Add(name);
            s_ids[name] = id;
            return new(id);
        }
    }

    public string Name { get { lock (s_names) { return s_names[Id]; } } }
    public override string ToString() => Name;
}

/// <summary>Font weight, 1 to 1000; the named values are the usual CSS ones.</summary>
public enum FontWeight : ushort
{
    Thin = 100, ExtraLight = 200, Light = 300, Normal = 400, Medium = 500, SemiBold = 600, Bold = 700, ExtraBold = 800, Black = 900,
}

/// <summary>How lines sit in their box. Start and End follow the paragraph's direction.</summary>
public enum TextAlign : byte { Start, End, Left, Right, Center }

/// <summary>Whether a paragraph's lines break to fit its box. Hard line breaks in the text break it either way.</summary>
public enum TextWrap : byte { Wrap, NoWrap }

/// <summary>What the last line shows when the text does not fit its box or its line limit.</summary>
public enum TextOverflow : byte
{
    /// <summary>Cut at the box's edge (or the line limit).</summary>
    Clip,
    /// <summary>The last line ends in "…" where it would be cut.</summary>
    Ellipsis,
}

/// <summary>A paragraph's base direction: given, or taken from its first strong character.</summary>
public enum TextDirection : byte
{
    /// <summary>From the first strong character (rules P2, P3); left to right if there is none.</summary>
    Auto,
    LeftToRight,
    RightToLeft,
}
