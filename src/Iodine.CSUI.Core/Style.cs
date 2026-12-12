using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

public enum FlexDirection : byte { Column, Row }
public enum Align : byte { Stretch, Start, Center, End }
public enum Justify : byte { Start, Center, End, SpaceBetween, SpaceAround }
/// <summary>
/// Where a box is placed: by its container's layout (<see cref="Relative"/>), at its insets from its container's padding
/// box (<see cref="Absolute"/>), or at its insets from the window's edges, laid out against the window and not moved by
/// the boxes or scroll views around it (<see cref="Fixed"/>), as a popup placed beside its trigger is.
/// </summary>
public enum Position : byte { Relative, Absolute, Fixed }
// Scroll must stay the only value with bit 2 set: layout tests scroll containers as ((X | Y) & 2) != 0.
public enum Overflow : byte { Visible, Hidden, Scroll }
/// <summary>How a box lays out its children: in flex lines, or in the cells of a grid.</summary>
public enum Display : byte { Flex, Grid }
/// <summary>Whether a flex container keeps its items on one line or starts new lines when they do not fit.</summary>
public enum FlexWrap : byte { NoWrap, Wrap, WrapReverse }
/// <summary>
/// How the lines of a wrapping flex container, or the rows of a grid, share the container's spare cross space.
/// <see cref="Stretch"/> (the default) grows them equally; it has no effect on a single-line flex container,
/// whose one line always fills it.
/// </summary>
public enum AlignContent : byte { Stretch, Start, Center, End, SpaceBetween, SpaceAround }

/// <summary>A dimension: auto, absolute logical pixels, or a fraction of the parent's inner size.</summary>
public readonly record struct Length(LengthKind Kind, float Value)
{
    public static readonly Length Auto = new(LengthKind.Auto, 0);
    public static Length Px(float v) => new(LengthKind.Px, v);
    public static Length Percent(float fraction) => new(LengthKind.Percent, fraction);
    public static readonly Length Full = Percent(1f);
    public static implicit operator Length(float px) => Px(px);
    public bool IsAuto => Kind == LengthKind.Auto;

    /// <summary>Resolve against a parent size; returns NaN when the length is not definite.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public float Resolve(float parent) => Kind switch
    {
        LengthKind.Px => Value,
        LengthKind.Percent => float.IsFinite(parent) ? parent * Value : float.NaN,
        _ => float.NaN,
    };
}

public enum LengthKind : byte { Auto, Px, Percent }

public readonly record struct BoxShadow(Rgba Color, Point Offset, float Blur, float Spread);

/// <summary>
/// A line drawn around the outside of a box, <paramref name="Offset"/> away from its border (inside it, if
/// negative), following its rounded corners. It takes no room in layout and is drawn over what the box holds,
/// clipped only by what clips the box. A focus ring is one.
/// </summary>
public readonly record struct Outline(float Width, float Offset, Rgba Color)
{
    /// <summary>Whether there is no outline: a width of 0 or less.</summary>
    public bool IsNone => Width <= 0;
}

/// <summary>
/// Everything an element can say about how it is laid out and painted. One flat struct shared
/// by both prototypes so the layout engine and painter are identical between them.
/// Layout follows a flexbox subset with border-box sizing; the default container is a
/// column that stretches its children (block-like), <c>Flex()</c> switches to a row.
/// </summary>
public record struct Style
{
    // ---- layout ----
    public bool Hidden;
    public FlexDirection Direction;
    public Position Position;
    public Display Display;
    public FlexWrap Wrap;
    public Align AlignItems;
    public Align? AlignSelf { readonly get => Opt.Get<Align>(_alignSelf); set => _alignSelf = Opt.Set(value); }
    public Justify JustifyContent;
    public AlignContent AlignContent;
    /// <summary>Where a grid places items across their cells (horizontally); <see cref="JustifySelf"/> overrides it per item.</summary>
    public Align JustifyItems;
    public Align? JustifySelf { readonly get => Opt.Get<Align>(_justifySelf); set => _justifySelf = Opt.Set(value); }
    public Overflow OverflowX, OverflowY;
    /// <summary>
    /// Lay the content out as a scroll container's is along the main axis, at the size it asks for and never shrunk
    /// to fit (it overflows: clip it with <see cref="Overflow.Hidden"/>), and keep its extent for
    /// <see cref="LayoutTree.ContentSize"/>. A panel that slides open from 0 is this: its content keeps its layout as
    /// it moves, and gives the height it opens to.
    /// </summary>
    public bool MeasureContent;
    public Length Width, Height, MinWidth, MinHeight, MaxWidth, MaxHeight, FlexBasis;
    /// <summary>Width over height of the border box, used to work out one size from the other; 0 for none.</summary>
    public float AspectRatio;
    public Edges Padding, Margin;
    public Edges Inset; // for absolute positioning; NaN = auto
    /// <summary>Space between rows (flex lines in a row container, items in a column one, and grid rows).</summary>
    public float RowGap;
    /// <summary>Space between columns (items in a row container, flex lines in a column one, and grid columns).</summary>
    public float ColumnGap;
    public float FlexGrow;
    public float FlexShrink;
    /// <summary>A grid's column and row tracks; rows past those listed are <see cref="AutoRows"/>.</summary>
    public GridTracks Columns, Rows;
    /// <summary>The size of rows a grid adds beyond its <see cref="Rows"/> (auto by default).</summary>
    public GridTrack AutoRows;
    /// <summary>Where a grid item goes: its first column and row line (1-based, 0 to place it automatically) and how many it spans, or the lines it spans by name.</summary>
    public GridPlacement GridColumn, GridRow;
    /// <summary>A grid's named areas (CSS's <c>grid-template-areas</c>); none by default.</summary>
    public GridAreas Areas;
    /// <summary>How a grid places items that do not say where they go.</summary>
    public GridAutoFlow AutoFlow;

    // ---- paint ----
    public Rgba Background;
    /// <summary>A gradient that fills the background in place of <see cref="Background"/> (which a hover colour still replaces); none by default.</summary>
    public Gradient BackgroundGradient;
    public Rgba? HoverBackground { readonly get => _hover.Value; set => _hover.Value = value; }
    public Rgba BorderColor;
    public Edges BorderWidths;
    public Corners CornerRadii;
    public BoxShadow? Shadow { readonly get => _shadow.Value; set => _shadow.Value = value; }
    /// <summary>A line around the outside of the box (none by default); on a focusable node, it replaces the focus ring.</summary>
    public Outline Outline;
    /// <summary>The pointer's shape over the box and what it holds, unless something inside sets its own (or is a text field).</summary>
    public CursorStyle Cursor;

    // ---- text (inherited when null) ----
    public Rgba? TextColor { readonly get => _textColor.Value; set => _textColor.Value = value; }
    public float? FontSize { readonly get => Opt.Get(_fontSize); set => _fontSize = Opt.Set(value); }
    public FontFamily? FontFamily { readonly get => _family == 0 ? null : new FontFamily(_family - 1); set => _family = value is { } f ? f.Id + 1 : 0; }
    public FontWeight? FontWeight { readonly get => _weight == 0 ? null : (FontWeight)_weight; set => _weight = value is { } w ? (ushort)w : (ushort)0; }
    public bool? Italic { readonly get => _italic == 0 ? null : _italic == 2; set => _italic = value is { } i ? (byte)(i ? 2 : 1) : (byte)0; }
    /// <summary>Line height as a multiple of the font size.</summary>
    public float? LineHeight { readonly get => Opt.Get(_lineHeight); set => _lineHeight = Opt.Set(value); }
    public TextAlign? TextAlign { readonly get => Opt.Get<TextAlign>(_textAlign); set => _textAlign = Opt.Set(value); }
    public TextWrap? TextWrap { readonly get => Opt.Get<TextWrap>(_textWrap); set => _textWrap = Opt.Set(value); }
    /// <summary>The most lines a paragraph shows; 0 for no limit.</summary>
    public int? MaxLines { readonly get => _maxLines == 0 ? null : _maxLines ^ int.MinValue; set => _maxLines = value is { } m ? m ^ int.MinValue : 0; }
    public TextOverflow? TextOverflow { readonly get => Opt.Get<TextOverflow>(_textOverflow); set => _textOverflow = Opt.Set(value); }

    // Optional properties are stored without a HasValue flag beside each: all-zero bits mean "not set", so a
    // default style sets nothing, and equal settings are equal bytes (styles are shared by their bytes).
    OptionalRgba _hover, _textColor;
    OptionalShadow _shadow;
    int _fontSize, _lineHeight, _family, _maxLines;
    ushort _weight;
    byte _alignSelf, _justifySelf, _italic, _textAlign, _textWrap, _textOverflow;

    /// <summary>Whether the style sets any text property: most do not, and text styles pass through them unchanged.</summary>
    internal readonly bool SetsText =>
        _textColor.HasValue || (_fontSize | _lineHeight | _family | _maxLines | _weight | _italic | _textAlign | _textWrap | _textOverflow) != 0;

    /// <summary>
    /// The text properties shaping and line breaking read: all but colour, alignment and overflow, which paint applies.
    /// Text below a node whose key changes must be shaped and measured again.
    /// </summary>
    internal readonly TextShapeKey ShapeKey => new(_fontSize, _lineHeight, _family, _maxLines, _weight, _italic, _textWrap);

    /// <summary><paramref name="inherited"/> with what this style sets in its place (see <see cref="TextStyle.Refine"/>).</summary>
    internal readonly TextStyle RefineText(in TextStyle inherited) =>
        (_fontSize | _lineHeight | _family | _maxLines | _weight | _italic | _textAlign | _textWrap | _textOverflow) == 0
        ? inherited with { Color = _textColor.Raw }   // the usual case: a colour and nothing else
        : new(
        _textColor.HasValue ? _textColor.Raw : inherited.Color,
        _fontSize != 0 ? BitConverter.Int32BitsToSingle(~_fontSize) : inherited.FontSize,
        _family != 0 ? new FontFamily(_family - 1) : inherited.Family,
        _weight != 0 ? (FontWeight)_weight : inherited.Weight,
        _italic != 0 ? _italic == 2 : inherited.Italic,
        _lineHeight != 0 ? BitConverter.Int32BitsToSingle(~_lineHeight) : inherited.LineHeight,
        _textAlign != 0 ? (TextAlign)(_textAlign - 1) : inherited.Align,
        _textWrap != 0 ? (TextWrap)(_textWrap - 1) : inherited.Wrap,
        _maxLines != 0 ? _maxLines ^ int.MinValue : inherited.MaxLines,
        _textOverflow != 0 ? (TextOverflow)(_textOverflow - 1) : inherited.Overflow);

    public Style()
    {
        FlexShrink = 1;
        Inset = new Edges(float.NaN, float.NaN, float.NaN, float.NaN);
    }

    public static Style Default => new();

    /// <summary>
    /// Whether two styles hold the same bytes: how the style table tells styles apart, and much quicker than
    /// comparing field by field. (Equal values in other bytes, 0 and -0 say, count as different.)
    /// </summary>
    internal static bool SameBytes(in Style a, in Style b) =>
        MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in a), 1))
            .SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in b), 1)));

    public readonly bool ClipsContent => OverflowX != Overflow.Visible || OverflowY != Overflow.Visible;
    public readonly bool HasPaint => !Background.IsTransparent || !BackgroundGradient.IsNone || HoverBackground.HasValue || (!BorderWidths.IsZero && !BorderColor.IsTransparent) || Shadow.HasValue;
}

/// <summary>Optional values stored in their own bits, all zero meaning "not set" (see <see cref="Style"/>).</summary>
static class Opt
{
    // A float is stored with its bits inverted: zero is then the all-ones NaN, which a value never takes (NaN is stored canonical).
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static float? Get(int bits) => bits == 0 ? null : BitConverter.Int32BitsToSingle(~bits);
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static int Set(float? v) => v is { } f ? ~BitConverter.SingleToInt32Bits(float.IsNaN(f) ? float.NaN : f) : 0;
    // A byte-sized enum is stored plus one.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static T? Get<T>(byte b) where T : unmanaged, Enum
    {
        if (b == 0)
        {
            return null;
        }

        byte v = (byte)(b - 1);
        return System.Runtime.CompilerServices.Unsafe.As<byte, T>(ref v);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static byte Set<T>(T? v) where T : unmanaged, Enum =>
            v is { } e ? (byte)(System.Runtime.CompilerServices.Unsafe.As<T, byte>(ref e) + 1) : (byte)0;
}

/// <summary>An optional colour in 16 bytes: alpha's bits are stored inverted, so all zero is "none".</summary>
record struct OptionalRgba
{
    float _r, _g, _b;
    int _a;
    public readonly bool HasValue => _a != 0;
    /// <summary>The colour, when <see cref="HasValue"/>.</summary>
    public readonly Rgba Raw => new(_r, _g, _b, BitConverter.Int32BitsToSingle(~_a));
    public Rgba? Value
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        readonly get => _a == 0 ? null : new Rgba(_r, _g, _b, BitConverter.Int32BitsToSingle(~_a));
        set
        {
            if (value is { } c) { _r = c.R; _g = c.G; _b = c.B; _a = Opt.Set(c.A); }
            else
            {
                this = default;
            }
        }
    }
}

/// <summary>An optional shadow in 32 bytes, its colour stored as in <see cref="OptionalRgba"/>.</summary>
record struct OptionalShadow
{
    OptionalRgba _color;
    Point _offset;
    float _blur, _spread;
    public BoxShadow? Value
    {
        readonly get => _color.Value is { } c ? new BoxShadow(c, _offset, _blur, _spread) : null;
        set
        {
            if (value is { } v) { _color.Value = v.Color; _offset = v.Offset; _blur = v.Blur; _spread = v.Spread; }
            else
            {
                this = default;
            }
        }
    }
}

/// <summary>Inherited text properties resolved while walking the tree.</summary>
/// <param name="LineHeight">Line height as a multiple of the font size.</param>
/// <param name="MaxLines">The most lines a paragraph shows; 0 for no limit.</param>
public readonly record struct TextStyle(
    Rgba Color, float FontSize,
    FontFamily Family = default, FontWeight Weight = FontWeight.Normal, bool Italic = false,
    float LineHeight = TextStyle.DefaultLineHeight, TextAlign Align = TextAlign.Start, TextWrap Wrap = TextWrap.Wrap,
    int MaxLines = 0, TextOverflow Overflow = TextOverflow.Clip)
{
    public const float DefaultLineHeight = 1.3f;
    public static readonly TextStyle Default = new(Rgba.Hex(0xE6E6E6), 14f);

    public TextStyle Refine(in Style s) => s.SetsText ? s.RefineText(in this) : this;

    /// <summary>Whether this and <paramref name="other"/> shape and break text the same way (they may differ in colour).</summary>
    public bool SameLayout(in TextStyle other) =>
        FontSize == other.FontSize && Family == other.Family && Weight == other.Weight && Italic == other.Italic
        && LineHeight == other.LineHeight && Wrap == other.Wrap && MaxLines == other.MaxLines && Overflow == other.Overflow;

    public TextFont Font => new(Family, Weight, Italic);

    /// <summary>The line box's height in logical px, rounded to whole px.</summary>
    public float LineBoxHeight => MathF.Round(FontSize * LineHeight);
}

/// <summary>A style's own settings for what shaping and line breaking read, as stored (see <see cref="Style.ShapeKey"/>).</summary>
internal readonly record struct TextShapeKey(int Size, int LineHeight, int Family, int MaxLines, ushort Weight, byte Italic, byte Wrap);
