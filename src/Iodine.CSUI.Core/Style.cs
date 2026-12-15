using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Iodine.CSUI.Typography;

namespace Iodine.CSUI;

/// <summary>Specifies the direction of a flex container's main axis.</summary>
public enum FlexDirection : byte
{
    /// <summary>Specifies a column: items go from top to bottom.</summary>
    Column,

    /// <summary>Specifies a row: items go side by side.</summary>
    Row,
}

/// <summary>Specifies where items sit across an axis.</summary>
public enum Align : byte
{
    /// <summary>Specifies that items stretch to fill the space.</summary>
    Stretch,

    /// <summary>Specifies that items sit at the start.</summary>
    Start,

    /// <summary>Specifies that items sit in the center.</summary>
    Center,

    /// <summary>Specifies that items sit at the end.</summary>
    End,

    /// <summary>
    /// Specifies that the items of a flex row sit with their first lines of text on one baseline, whatever their sizes. An item
    /// with no text, such as an image, sits with its bottom edge there. In a column or a grid it is <see cref="Start"/>.
    /// </summary>
    Baseline,
}

/// <summary>Specifies how a flex container places its items along its main axis when they don't fill it.</summary>
public enum Justify : byte
{
    /// <summary>Specifies that the items are packed at the start.</summary>
    Start,

    /// <summary>Specifies that the items are packed in the center.</summary>
    Center,

    /// <summary>Specifies that the items are packed at the end.</summary>
    End,

    /// <summary>Specifies equal space between the items, and none before the first or after the last.</summary>
    SpaceBetween,

    /// <summary>Specifies equal space around each item, so the space between two items is twice that at the ends.</summary>
    SpaceAround,
}

/// <summary>Specifies where a box is placed.</summary>
public enum Position : byte
{
    /// <summary>Specifies that the box is placed by its container's layout.</summary>
    Relative,

    /// <summary>Specifies that the box is placed at its insets from its container's padding box.</summary>
    Absolute,

    /// <summary>
    /// Specifies that the box is placed at its insets from the window's edges, laid out against the window and not moved
    /// by the boxes or scroll views around it, as a popup placed beside its trigger is.
    /// </summary>
    Fixed,
}

/// <summary>Specifies what a box does with content that doesn't fit it.</summary>
public enum Overflow : byte
{
    /// <summary>Specifies that the content shows past the box's edges.</summary>
    Visible,

    /// <summary>Specifies that the box clips its content.</summary>
    Hidden,

    /// <summary>Specifies that the box clips its content and scrolls it.</summary>
    Scroll,
}

/// <summary>Specifies how a box lays out its children.</summary>
public enum Display : byte
{
    /// <summary>Specifies flex lines.</summary>
    Flex,

    /// <summary>Specifies the cells of a grid.</summary>
    Grid,
}

/// <summary>Specifies whether a flex container keeps its items on one line or starts new lines when they don't fit.</summary>
public enum FlexWrap : byte
{
    /// <summary>Specifies that the items stay on one line.</summary>
    NoWrap,

    /// <summary>Specifies that a new line starts when the next item doesn't fit, after the line before.</summary>
    Wrap,

    /// <summary>Specifies that a new line starts when the next item doesn't fit, stacked before the first line.</summary>
    WrapReverse,
}

/// <summary>Specifies how the lines of a wrapping flex container, or the rows of a grid, share the container's spare cross space.</summary>
/// <remarks>
/// <see cref="Stretch"/>, the default, grows them equally. It has no effect on a single-line flex container, whose one
/// line always fills it.
/// </remarks>
public enum AlignContent : byte
{
    /// <summary>Specifies that the lines grow equally to fill the space.</summary>
    Stretch,

    /// <summary>Specifies that the lines are packed at the start.</summary>
    Start,

    /// <summary>Specifies that the lines are packed in the center.</summary>
    Center,

    /// <summary>Specifies that the lines are packed at the end.</summary>
    End,

    /// <summary>Specifies equal space between the lines, and none before the first or after the last.</summary>
    SpaceBetween,

    /// <summary>Specifies equal space around each line.</summary>
    SpaceAround,
}

/// <summary>Represents a dimension: auto, logical pixels, or a fraction of the parent's inner size.</summary>
/// <param name="Kind">The kind of length.</param>
/// <param name="Value">The number of logical pixels, or the fraction of the parent's inner size; unused for auto.</param>
public readonly record struct Length(LengthKind Kind, float Value)
{
    /// <summary>Represents an automatic length, which layout works out.</summary>
    public static readonly Length Auto = new(LengthKind.Auto, 0);

    /// <summary>Creates a length in logical pixels.</summary>
    /// <param name="v">The number of logical pixels.</param>
    /// <returns>The length.</returns>
    public static Length Px(float v) => new(LengthKind.Px, v);

    /// <summary>Creates a length that is a fraction of the parent's inner size.</summary>
    /// <param name="fraction">The fraction: 1 is the whole size.</param>
    /// <returns>The length.</returns>
    public static Length Percent(float fraction) => new(LengthKind.Percent, fraction);

    /// <summary>Represents the whole of the parent's inner size.</summary>
    public static readonly Length Full = Percent(1f);

    /// <summary>Converts a number of logical pixels to a length.</summary>
    /// <param name="px">The number of logical pixels.</param>
    /// <returns>The length.</returns>
    public static implicit operator Length(float px) => Px(px);

    /// <summary>Gets a value indicating whether the length is automatic.</summary>
    /// <value><see langword="true"/> if <see cref="Kind"/> is <see cref="LengthKind.Auto"/>; otherwise, <see langword="false"/>.</value>
    public bool IsAuto => Kind == LengthKind.Auto;

    /// <summary>Resolves the length against a parent's size.</summary>
    /// <param name="parent">The parent's inner size, in logical pixels.</param>
    /// <returns>The length in logical pixels, or NaN when it isn't definite: auto, or a fraction of a size that isn't finite.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public float Resolve(float parent) => Kind switch
    {
        LengthKind.Px => Value,
        LengthKind.Percent => float.IsFinite(parent) ? parent * Value : float.NaN,
        _ => float.NaN,
    };
}

/// <summary>Specifies the kind of a <see cref="Length"/>.</summary>
public enum LengthKind : byte
{
    /// <summary>Specifies a length that layout works out.</summary>
    Auto,

    /// <summary>Specifies a length in logical pixels.</summary>
    Px,

    /// <summary>Specifies a fraction of the parent's inner size.</summary>
    Percent,
}

/// <summary>Represents a shadow drawn under a box.</summary>
/// <param name="Color">The shadow's color.</param>
/// <param name="Offset">How far the shadow is moved from the box, in logical pixels.</param>
/// <param name="Blur">How far the shadow's edge blurs, in logical pixels.</param>
/// <param name="Spread">How far the shadow grows past the box on every side, in logical pixels.</param>
public readonly record struct BoxShadow(Rgba Color, Point Offset, float Blur, float Spread);

/// <summary>Represents a line drawn around the outside of a box, following its rounded corners.</summary>
/// <remarks>
/// It takes no room in layout and is drawn over what the box holds, clipped only by what clips the box. A focus ring
/// is one.
/// </remarks>
/// <param name="Width">The line's width, in logical pixels; 0 or less for no outline.</param>
/// <param name="Offset">How far the line is from the box's border, in logical pixels; inside the border, if negative.</param>
/// <param name="Color">The line's color.</param>
public readonly record struct Outline(float Width, float Offset, Rgba Color)
{
    /// <summary>Gets a value indicating whether there is no outline.</summary>
    /// <value><see langword="true"/> if the width is 0 or less; otherwise, <see langword="false"/>.</value>
    public bool IsNone => Width <= 0;
}

/// <summary>The pairs of a style's edges that follow the reading direction.</summary>
[Flags]
internal enum ReadingEdges : byte
{
    None = 0,
    Padding = 1,
    Margin = 2,
    Inset = 4,
    Border = 8,
}

/// <summary>Represents everything a box can say about how it is laid out and painted.</summary>
/// <remarks>
/// Layout follows a subset of flexbox and grid, with border-box sizing. A box is a column that stretches its children,
/// as a block is, until <see cref="StyledExtensions.Flex{T}(T)"/> makes it a row. Text properties left
/// <see langword="null"/> are inherited from the box's parent. Equal settings are equal bytes, so styles are shared
/// by their bytes.
/// </remarks>
public record struct Style
{
    /// <summary>Represents a value indicating whether the box is hidden: it takes no room and draws nothing.</summary>
    public bool Hidden;

    /// <summary>Represents the direction of the box's main axis, when it is a flex container.</summary>
    public FlexDirection Direction;

    /// <summary>Represents how the box is placed.</summary>
    public Position Position;

    /// <summary>Represents how the box lays out its children.</summary>
    public Display Display;

    /// <summary>Represents whether the box, as a flex container, starts new lines when its items don't fit.</summary>
    public FlexWrap Wrap;

    /// <summary>Represents where the box's children sit across the cross axis, or down their cells in a grid.</summary>
    public Align AlignItems;

    /// <summary>Gets or sets where the box sits across its container's cross axis, in place of the container's <see cref="AlignItems"/>.</summary>
    /// <value>Where the box sits, or <see langword="null"/> to follow the container.</value>
    public Align? AlignSelf { readonly get => Opt.Get<Align>(_alignSelf); set => _alignSelf = Opt.Set(value); }

    /// <summary>Represents how the box, as a flex container, places its items along its main axis, or as a grid, its columns in spare width.</summary>
    public Justify JustifyContent;

    /// <summary>Represents how the lines of the box, as a wrapping flex container, or its rows, as a grid, share spare cross space.</summary>
    public AlignContent AlignContent;

    /// <summary>Represents where the box, as a grid, places its items across their cells, horizontally.</summary>
    /// <remarks><see cref="JustifySelf"/> overrides it for one item.</remarks>
    public Align JustifyItems;

    /// <summary>Gets or sets where the box sits across its grid cell, horizontally, in place of its container's <see cref="JustifyItems"/>.</summary>
    /// <value>Where the box sits, or <see langword="null"/> to follow the container.</value>
    public Align? JustifySelf { readonly get => Opt.Get<Align>(_justifySelf); set => _justifySelf = Opt.Set(value); }

    /// <summary>Represents what the box does with content that doesn't fit it horizontally.</summary>
    public Overflow OverflowX;

    /// <summary>Represents what the box does with content that doesn't fit it vertically.</summary>
    public Overflow OverflowY;

    /// <summary>
    /// Represents a value indicating whether the box lays out its content at the size the content asks for, never shrunk
    /// to fit, and keeps its extent.
    /// </summary>
    /// <remarks>
    /// The content is laid out as a scroll container's is along the main axis, and overflows: clip it with
    /// <see cref="Overflow.Hidden"/>. Its extent is kept for <see cref="LayoutTree.ContentSize"/>. A panel that slides
    /// open from 0 is this: its content keeps its layout as it moves, and gives the height it opens to.
    /// </remarks>
    public bool MeasureContent;

    /// <summary>Represents the box's width.</summary>
    public Length Width;

    /// <summary>Represents the box's height.</summary>
    public Length Height;

    /// <summary>Represents the box's smallest width.</summary>
    public Length MinWidth;

    /// <summary>Represents the box's smallest height.</summary>
    public Length MinHeight;

    /// <summary>Represents the box's largest width.</summary>
    public Length MaxWidth;

    /// <summary>Represents the box's largest height.</summary>
    public Length MaxHeight;

    /// <summary>Represents the box's size along its container's main axis before it grows or shrinks.</summary>
    public Length FlexBasis;

    /// <summary>Represents the width of the border box over its height, used to work out one size from the other; 0 for none.</summary>
    public float AspectRatio;

    /// <summary>Represents the space between the box's border and its content.</summary>
    public Edges Padding;

    /// <summary>Represents the space around the box's border.</summary>
    public Edges Margin;

    /// <summary>Represents the box's distances from the edges of what it is placed against, when it is placed absolutely or fixed.</summary>
    /// <remarks>NaN on a side means auto. A new style has NaN on every side.</remarks>
    public Edges Inset;

    /// <summary>Represents the space between rows: flex lines in a row container, items in a column one, and grid rows.</summary>
    public float RowGap;

    /// <summary>Represents the space between columns: items in a row container, flex lines in a column one, and grid columns.</summary>
    public float ColumnGap;

    /// <summary>Represents how much of its container's spare main-axis space the box takes, in proportion to its siblings.</summary>
    public float FlexGrow;

    /// <summary>Represents how much the box shrinks when its container's items overflow it, in proportion to its siblings.</summary>
    /// <remarks>A new style has 1.</remarks>
    public float FlexShrink;

    /// <summary>Represents the column tracks of the box, as a grid.</summary>
    public GridTracks Columns;

    /// <summary>Represents the row tracks of the box, as a grid.</summary>
    /// <remarks>Rows past those listed are <see cref="AutoRows"/>.</remarks>
    public GridTracks Rows;

    /// <summary>Represents the size of the rows the box, as a grid, adds beyond its <see cref="Rows"/>; auto by default.</summary>
    public GridTrack AutoRows;

    /// <summary>
    /// Represents where the box goes across a grid's columns: its first column line, counted from 1 (0 to place it
    /// automatically), and how many columns it spans, or the lines it spans by name.
    /// </summary>
    public GridPlacement GridColumn;

    /// <summary>
    /// Represents where the box goes down a grid's rows: its first row line, counted from 1 (0 to place it
    /// automatically), and how many rows it spans, or the lines it spans by name.
    /// </summary>
    public GridPlacement GridRow;

    /// <summary>Represents the named areas of the box, as a grid (CSS's <c>grid-template-areas</c>); none by default.</summary>
    public GridAreas Areas;

    /// <summary>Represents how the box, as a grid, places items that don't say where they go.</summary>
    public GridAutoFlow AutoFlow;

    /// <summary>
    /// The pairs of edges declared from where reading starts and ends. They are kept as left and right, as everything
    /// that reads them needs, and swap when the node turns out to read the other way.
    /// </summary>
    internal ReadingEdges Reading;

    /// <summary>Represents the background color.</summary>
    public Rgba Background;

    /// <summary>
    /// Represents a gradient that fills the background in place of <see cref="Background"/>, which a hover color still
    /// replaces; none by default.
    /// </summary>
    public Gradient BackgroundGradient;

    /// <summary>Gets or sets the background color while the pointer is over the box.</summary>
    /// <value>The color, or <see langword="null"/> for none.</value>
    public Rgba? HoverBackground { readonly get => _hover.Value; set => _hover.Value = value; }

    /// <summary>Represents the border color.</summary>
    public Rgba BorderColor;

    /// <summary>Represents the border's width on each side.</summary>
    public Edges BorderWidths;

    /// <summary>Represents the radius of each corner.</summary>
    public Corners CornerRadii;

    /// <summary>Gets or sets the shadow drawn under the box.</summary>
    /// <value>The shadow, or <see langword="null"/> for none.</value>
    public BoxShadow? Shadow { readonly get => _shadow.Value; set => _shadow.Value = value; }

    /// <summary>Represents a line around the outside of the box; none by default.</summary>
    /// <remarks>On a focusable node, it replaces the focus ring.</remarks>
    public Outline Outline;

    /// <summary>
    /// Represents the pointer's shape over the box and what it holds, unless something inside sets its own or is a text
    /// field.
    /// </summary>
    public CursorStyle Cursor;

    /// <summary>Gets or sets the color of text in the box.</summary>
    /// <value>The color, or <see langword="null"/> to inherit the parent's.</value>
    public Rgba? TextColor { readonly get => _textColor.Value; set => _textColor.Value = value; }

    /// <summary>Gets or sets the font size of text in the box, in logical pixels.</summary>
    /// <value>The font size, or <see langword="null"/> to inherit the parent's.</value>
    public float? FontSize { readonly get => Opt.Get(_fontSize); set => _fontSize = Opt.Set(value); }

    /// <summary>Gets or sets the font family of text in the box.</summary>
    /// <value>The font family, or <see langword="null"/> to inherit the parent's.</value>
    public FontFamily? FontFamily { readonly get => _family == 0 ? null : new FontFamily(_family - 1); set => _family = value is { } f ? f.Id + 1 : 0; }

    /// <summary>Gets or sets the font weight of text in the box.</summary>
    /// <value>The font weight, or <see langword="null"/> to inherit the parent's.</value>
    public FontWeight? FontWeight { readonly get => _weight == 0 ? null : (FontWeight)_weight; set => _weight = value is { } w ? (ushort)w : (ushort)0; }

    /// <summary>Gets or sets a value indicating whether text in the box is italic.</summary>
    /// <value><see langword="true"/> for italics, <see langword="false"/> for upright text, or <see langword="null"/> to inherit the parent's.</value>
    public bool? Italic { readonly get => _italic == 0 ? null : _italic == 2; set => _italic = value is { } i ? (byte)(i ? 2 : 1) : (byte)0; }

    /// <summary>Gets or sets the line height of text in the box, as a multiple of the font size.</summary>
    /// <value>The line height, or <see langword="null"/> to inherit the parent's.</value>
    public float? LineHeight { readonly get => Opt.Get(_lineHeight); set => _lineHeight = Opt.Set(value); }

    /// <summary>Gets or sets where text in the box lines up.</summary>
    /// <value>The alignment, or <see langword="null"/> to inherit the parent's.</value>
    public TextAlign? TextAlign { readonly get => Opt.Get<TextAlign>(_textAlign); set => _textAlign = Opt.Set(value); }

    /// <summary>Gets or sets whether text in the box breaks into lines to fit it.</summary>
    /// <value>The wrapping, or <see langword="null"/> to inherit the parent's.</value>
    public TextWrap? TextWrap { readonly get => Opt.Get<TextWrap>(_textWrap); set => _textWrap = Opt.Set(value); }

    /// <summary>Gets or sets the most lines a paragraph in the box shows.</summary>
    /// <value>The most lines, 0 for no limit, or <see langword="null"/> to inherit the parent's.</value>
    public int? MaxLines { readonly get => _maxLines == 0 ? null : _maxLines ^ int.MinValue; set => _maxLines = value is { } m ? m ^ int.MinValue : 0; }

    /// <summary>Gets or sets what the last line of text in the box shows where it is cut off.</summary>
    /// <value>The overflow, or <see langword="null"/> to inherit the parent's.</value>
    public TextOverflow? TextOverflow { readonly get => Opt.Get<TextOverflow>(_textOverflow); set => _textOverflow = Opt.Set(value); }

    OptionalRgba _hover, _textColor;
    OptionalShadow _shadow;
    int _fontSize, _lineHeight, _family, _maxLines;
    ushort _weight;
    byte _alignSelf, _justifySelf, _italic, _textAlign, _textWrap, _textOverflow;

    /// <summary>Follow a node that now reads the other way: the pairs declared by start and end change sides.</summary>
    internal void Turn()
    {
        Swap(ref Padding, ReadingEdges.Padding);
        Swap(ref Margin, ReadingEdges.Margin);
        Swap(ref Inset, ReadingEdges.Inset);
        Swap(ref BorderWidths, ReadingEdges.Border);
    }

    readonly void Swap(ref Edges edges, ReadingEdges pair)
    {
        if ((Reading & pair) != 0)
        {
            (edges.Left, edges.Right) = (edges.Right, edges.Left);
        }
    }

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
        ? inherited with { Color = _textColor.Raw }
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

    /// <summary>Initializes a new instance of the <see cref="Style"/> record.</summary>
    /// <remarks>The new style lets the box shrink, with a <see cref="FlexShrink"/> of 1, and leaves every inset auto.</remarks>
    public Style()
    {
        FlexShrink = 1;
        Inset = new Edges(float.NaN, float.NaN, float.NaN, float.NaN);
    }

    /// <summary>Gets a new style with every setting at its default.</summary>
    /// <value>A new <see cref="Style"/>.</value>
    public static Style Default => new();

    /// <summary>
    /// Whether two styles hold the same bytes: how the style table tells styles apart, and much quicker than
    /// comparing field by field. (Equal values in other bytes, 0 and -0 say, count as different.)
    /// </summary>
    internal static bool SameBytes(in Style a, in Style b) =>
        MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in a), 1))
            .SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in b), 1)));

    /// <summary>Gets a value indicating whether the box clips its content.</summary>
    /// <value><see langword="true"/> if either axis's overflow is not <see cref="Overflow.Visible"/>; otherwise, <see langword="false"/>.</value>
    public readonly bool ClipsContent => OverflowX != Overflow.Visible || OverflowY != Overflow.Visible;

    /// <summary>Gets a value indicating whether the node scrolls on either axis.</summary>
    /// <value><see langword="true"/> if either overflow is <see cref="Overflow.Scroll"/>; otherwise, <see langword="false"/>.</value>
    public readonly bool Scrolls => OverflowX == Overflow.Scroll || OverflowY == Overflow.Scroll;

    /// <summary>Gets a value indicating whether the box draws anything of its own.</summary>
    /// <value>
    /// <see langword="true"/> if it has a background color, a gradient, a hover color, a visible border or a shadow;
    /// otherwise, <see langword="false"/>.
    /// </value>
    public readonly bool HasPaint => !Background.IsTransparent || !BackgroundGradient.IsNone || HoverBackground.HasValue || (!BorderWidths.IsZero && !BorderColor.IsTransparent) || Shadow.HasValue;
}

/// <summary>Optional values stored in their own bits, all zero meaning "not set" (see <see cref="Style"/>).</summary>
static class Opt
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static float? Get(int bits) => bits == 0 ? null : BitConverter.Int32BitsToSingle(~bits);
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static int Set(float? v) => v is { } f ? ~BitConverter.SingleToInt32Bits(float.IsNaN(f) ? float.NaN : f) : 0;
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

/// <summary>Represents the text properties a node inherits, resolved while walking the tree.</summary>
/// <param name="Color">The text color.</param>
/// <param name="FontSize">The font size, in logical pixels.</param>
/// <param name="Family">The font family.</param>
/// <param name="Weight">The font weight.</param>
/// <param name="Italic"><see langword="true"/> for italics; <see langword="false"/> for upright text.</param>
/// <param name="LineHeight">The line height, as a multiple of the font size.</param>
/// <param name="Align">Where lines line up in their box.</param>
/// <param name="Wrap">Whether lines break to fit their box.</param>
/// <param name="MaxLines">The most lines a paragraph shows; 0 for no limit.</param>
/// <param name="Overflow">What the last line shows where it is cut off.</param>
public readonly record struct TextStyle(
    Rgba Color, float FontSize,
    FontFamily Family = default, FontWeight Weight = FontWeight.Normal, bool Italic = false,
    float LineHeight = TextStyle.DefaultLineHeight, TextAlign Align = TextAlign.Start, TextWrap Wrap = TextWrap.Wrap,
    int MaxLines = 0, TextOverflow Overflow = TextOverflow.Clip)
{
    /// <summary>Represents the line height text has unless a style sets one, as a multiple of the font size.</summary>
    public const float DefaultLineHeight = 1.3f;

    /// <summary>Represents the text style where nothing sets one: 14-pixel text in light gray.</summary>
    /// <remarks>A window replaces the color with its theme's text color.</remarks>
    public static readonly TextStyle Default = new(Rgba.Hex(0xE6E6E6), 14f);

    /// <summary>Returns this text style with what a node's style sets in its place.</summary>
    /// <param name="s">The node's style.</param>
    /// <returns>The refined text style, or this one if <paramref name="s"/> sets no text property.</returns>
    public TextStyle Refine(in Style s) => s.SetsText ? s.RefineText(in this) : this;

    /// <summary>Determines whether this text style and another shape and break text the same way.</summary>
    /// <remarks>They may differ in color and alignment, which paint applies.</remarks>
    /// <param name="other">The other text style.</param>
    /// <returns><see langword="true"/> if text laid out in either is laid out the same; otherwise, <see langword="false"/>.</returns>
    public bool SameLayout(in TextStyle other) =>
        FontSize == other.FontSize && Family == other.Family && Weight == other.Weight && Italic == other.Italic
        && LineHeight == other.LineHeight && Wrap == other.Wrap && MaxLines == other.MaxLines && Overflow == other.Overflow;

    /// <summary>Gets the font the text is shaped in.</summary>
    /// <value>The family, weight and italics, together.</value>
    public TextFont Font => new(Family, Weight, Italic);

    /// <summary>Gets the height of a line box, in logical pixels, rounded to whole pixels.</summary>
    /// <value>The font size times the line height, rounded.</value>
    public float LineBoxHeight => MathF.Round(FontSize * LineHeight);
}

/// <summary>A style's own settings for what shaping and line breaking read, as stored (see <see cref="Style.ShapeKey"/>).</summary>
internal readonly record struct TextShapeKey(int Size, int LineHeight, int Family, int MaxLines, ushort Weight, byte Italic, byte Wrap);
