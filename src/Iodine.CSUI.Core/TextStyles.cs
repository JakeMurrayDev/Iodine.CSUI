namespace Iodine.CSUI;

/// <summary>
/// A font family by name, or one of the generic families the platform maps to its own fonts.
/// </summary>
/// <remarks>
/// A family is cheap to copy and compare: its name is registered once, and the family is its number.
/// </remarks>
/// <param name="Id">The number the family's name is registered under.</param>
public readonly record struct FontFamily(int Id)
{
    static readonly List<string> s_names = ["system-ui", "monospace", "serif"];
    static readonly Dictionary<string, int> s_ids = new(StringComparer.OrdinalIgnoreCase) { ["system-ui"] = 0, ["monospace"] = 1, ["serif"] = 2 };

    /// <summary>Gets the platform's interface font: San Francisco on macOS, Segoe UI on Windows, Roboto on Android, or a sans-serif on Linux.</summary>
    /// <value>The generic <c>system-ui</c> family.</value>
    public static FontFamily SystemUI => new(0);

    /// <summary>Gets the platform's monospace font.</summary>
    /// <value>The generic <c>monospace</c> family.</value>
    public static FontFamily Monospace => new(1);

    /// <summary>Gets the platform's serif font.</summary>
    /// <value>The generic <c>serif</c> family.</value>
    public static FontFamily Serif => new(2);

    /// <summary>Returns the family with a given name, as the system's font manager knows it.</summary>
    /// <remarks>Names are compared ignoring case, and a name seen for the first time is registered under a new number. It is safe to call from any thread.</remarks>
    /// <param name="name">The family's name.</param>
    /// <returns>The family called <paramref name="name"/>.</returns>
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

    /// <summary>Gets the family's name.</summary>
    /// <value>The name the family was registered with: <c>system-ui</c>, <c>monospace</c> or <c>serif</c> for a generic family.</value>
    public string Name { get { lock (s_names) { return s_names[Id]; } } }

    /// <inheritdoc />
    /// <remarks>Returns the family's <see cref="Name"/>.</remarks>
    public override string ToString() => Name;
}

/// <summary>Specifies a font's weight, from 1 to 1000.</summary>
/// <remarks>The named values are the usual CSS ones.</remarks>
public enum FontWeight : ushort
{
    /// <summary>Specifies the thin weight, 100.</summary>
    Thin = 100,

    /// <summary>Specifies the extra-light weight, 200.</summary>
    ExtraLight = 200,

    /// <summary>Specifies the light weight, 300.</summary>
    Light = 300,

    /// <summary>Specifies the normal weight, 400.</summary>
    Normal = 400,

    /// <summary>Specifies the medium weight, 500.</summary>
    Medium = 500,

    /// <summary>Specifies the semibold weight, 600.</summary>
    SemiBold = 600,

    /// <summary>Specifies the bold weight, 700.</summary>
    Bold = 700,

    /// <summary>Specifies the extra-bold weight, 800.</summary>
    ExtraBold = 800,

    /// <summary>Specifies the black weight, 900.</summary>
    Black = 900,
}

/// <summary>Specifies which of a font's alternative shapes text is drawn in.</summary>
/// <remarks>
/// These are features of OpenType fonts. A font that lacks one draws the text as it would without it, so ask only for what
/// the text still reads well without.
/// </remarks>
[Flags]
public enum FontFeatures : byte
{
    /// <summary>Specifies the shapes a font uses unless it is asked for others.</summary>
    None = 0,

    /// <summary>Specifies figures that are all equally wide, so that numbers line up in columns and one that changes does not move.</summary>
    TabularFigures = 1,

    /// <summary>Specifies figures that are each as wide as their shape, for a font whose figures are all equally wide otherwise.</summary>
    ProportionalFigures = 2,

    /// <summary>Specifies figures as tall as capital letters, for a font whose figures rise and fall otherwise.</summary>
    LiningFigures = 4,

    /// <summary>Specifies figures that rise and fall as small letters do, to sit quietly in a sentence.</summary>
    OldStyleFigures = 8,

    /// <summary>Specifies a zero with a stroke or a dot in it, to tell it from the letter O.</summary>
    SlashedZero = 16,

    /// <summary>Specifies small letters drawn as small capitals.</summary>
    SmallCapitals = 32,

    /// <summary>Specifies letters that stay apart where the font would join them into one shape, as it may "fi".</summary>
    NoLigatures = 64,
}

/// <summary>Specifies how lines sit in their box.</summary>
/// <remarks>A line too wide for its box starts at the paragraph's start edge and overflows its end, whatever the alignment.</remarks>
public enum TextAlign : byte
{
    /// <summary>Specifies that lines sit at the paragraph's start edge: the left for left-to-right text, the right for right-to-left text.</summary>
    Start,

    /// <summary>Specifies that lines sit at the paragraph's end edge: the right for left-to-right text, the left for right-to-left text.</summary>
    End,

    /// <summary>Specifies that lines sit at the box's left edge, whatever the paragraph's direction.</summary>
    Left,

    /// <summary>Specifies that lines sit at the box's right edge, whatever the paragraph's direction.</summary>
    Right,

    /// <summary>Specifies that lines are centered in the box.</summary>
    Center,
}

/// <summary>Specifies whether a paragraph's lines break to fit its box.</summary>
/// <remarks>Hard line breaks in the text break it either way.</remarks>
public enum TextWrap : byte
{
    /// <summary>Specifies that lines break where they would pass the box's edge.</summary>
    Wrap,

    /// <summary>Specifies that lines break only at hard line breaks.</summary>
    NoWrap,
}

/// <summary>Specifies what the last line shows when the text does not fit its box or its line limit.</summary>
public enum TextOverflow : byte
{
    /// <summary>Specifies that the text is cut at the box's edge, or at the line limit.</summary>
    Clip,

    /// <summary>Specifies that the last line ends in "…" where it would be cut.</summary>
    Ellipsis,
}

/// <summary>Specifies a paragraph's base direction: given, or taken from its first strong character.</summary>
public enum TextDirection : byte
{
    /// <summary>Specifies that the direction comes from the paragraph's first strong character, as the Unicode bidirectional algorithm's rules P2 and P3 find it, and is left to right if there is none.</summary>
    Auto,

    /// <summary>Specifies left-to-right text.</summary>
    LeftToRight,

    /// <summary>Specifies right-to-left text.</summary>
    RightToLeft,
}
