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

/// <summary>Represents a dimension: auto, logical pixels, logical pixels that grow with the person's text, characters of the node's font, or a fraction of the parent's inner size.</summary>
/// <param name="Kind">The kind of length.</param>
/// <param name="Value">The number of logical pixels or of characters, or the fraction of the parent's inner size; unused for auto.</param>
public readonly record struct Length(LengthKind Kind, float Value)
{
    /// <summary>Gets the kind of length.</summary>
    public LengthKind Kind { get; init => field = Noted(value); } = Noted(Kind);

    /// <summary>Whether any length was ever counted in characters. Until one is, layout asks no node for its font.</summary>
    internal static bool CountsCharacters;

    static LengthKind Noted(LengthKind kind)
    {
        if (kind == LengthKind.Characters)
        {
            CountsCharacters = true;
        }

        return kind;
    }

    /// <summary>Represents an automatic length, which layout works out.</summary>
    public static readonly Length Auto = new(LengthKind.Auto, 0);

    /// <summary>Creates a length in logical pixels.</summary>
    /// <param name="v">The number of logical pixels.</param>
    /// <returns>The length.</returns>
    public static Length Px(float v) => new(LengthKind.Px, v);

    /// <summary>Creates a length that is a fraction of the parent's inner size.</summary>
    /// <param name="fraction">The fraction: 1 is the whole size.</param>
    /// <returns>The length.</returns>
    public static Length Fraction(float fraction) => new(LengthKind.Fraction, fraction);

    /// <summary>Creates a length in logical pixels that grows with the text size the person asks for, as text does.</summary>
    /// <remarks>
    /// It is for a box that holds text of a known length: a column of dates, a label beside a field. Where the person asks for
    /// text 1.5 times its usual size, <c>Text(104)</c> is 156 pixels, as long as the same words need then. Layout works it
    /// out, so nothing has to follow the setting.
    /// </remarks>
    /// <param name="px">The number of logical pixels where text has its usual size.</param>
    /// <returns>The length.</returns>
    public static Length Text(float px) => new(LengthKind.Text, px);

    /// <summary>Creates a length that is as long as a number of characters are wide in the font of the node that has it, as CSS's <c>ch</c>.</summary>
    /// <remarks>
    /// <para>A character is as wide as the node would draw a "0": in its family, weight and size, at the text size the person
    /// asks for, and with its letter spacing. In a monospace font that is every letter, so <c>MinW(Length.Characters(1000))</c>
    /// holds a line of 1,000 exactly. In another font it is a fair width for figures, and a rough one for words. Letters that
    /// take two columns, as Chinese ones do, count as two.</para>
    /// <para>Layout works it out, so nothing has to follow the font. As with any size, padding and border are inside it.</para>
    /// </remarks>
    /// <param name="count">The number of characters.</param>
    /// <returns>The length.</returns>
    public static Length Characters(float count) => new(LengthKind.Characters, count);

    /// <summary>Represents the whole of the parent's inner size.</summary>
    public static readonly Length Full = Fraction(1f);

    /// <summary>Converts a number of logical pixels to a length.</summary>
    /// <param name="px">The number of logical pixels.</param>
    /// <returns>The length.</returns>
    public static implicit operator Length(float px) => Px(px);

    /// <summary>Gets a value indicating whether the length is automatic.</summary>
    /// <value><see langword="true"/> if <see cref="Kind"/> is <see cref="LengthKind.Auto"/>; otherwise, <see langword="false"/>.</value>
    public bool IsAuto => Kind == LengthKind.Auto;

    /// <summary>Resolves the length against a parent's size.</summary>
    /// <param name="parent">The parent's inner size, in logical pixels.</param>
    /// <param name="textScale">How large text is beside its usual size, which a length made with <see cref="Text"/> grows by.</param>
    /// <returns>
    /// The length in logical pixels, or NaN when it isn't definite: auto, a fraction of a size that isn't finite, or a number
    /// of characters, which are as wide as the node's font makes them.
    /// </returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Resolve(float parent, float textScale = 1) => Kind switch
    {
        LengthKind.Px => Value,
        LengthKind.Fraction => float.IsFinite(parent) ? parent * Value : float.NaN,
        LengthKind.Text => Value * textScale,
        _ => float.NaN,
    };

    /// <summary>
    /// Resolves the length of a node as its tree lays out. The tree's text scale is read only by a length that grows with
    /// text, and how wide a character is for the node only by one in characters.
    /// </summary>
    internal float Resolve(LayoutTree tree, float parent) => Resolve(tree, 0, parent);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float Resolve(LayoutTree tree, int node, float parent) =>
        Kind == LengthKind.Auto ? float.NaN
        : Kind == LengthKind.Px ? Value
        : Kind == LengthKind.Fraction ? float.IsFinite(parent) ? parent * Value : float.NaN
        : Value * (Kind == LengthKind.Text ? tree.TextScale : tree.CharacterOf(node));
}

/// <summary>Specifies the kind of a <see cref="Length"/>.</summary>
public enum LengthKind : byte
{
    /// <summary>Specifies a length that layout works out.</summary>
    Auto,

    /// <summary>Specifies a length in logical pixels.</summary>
    Px,

    /// <summary>Specifies a fraction of the parent's inner size.</summary>
    Fraction,

    /// <summary>Specifies a length in logical pixels at the usual text size, which grows with the text size the person asks for.</summary>
    Text,

    /// <summary>Specifies a number of characters, each as wide as a "0" in the node's own font.</summary>
    Characters,
}

/// <summary>Represents a shadow drawn under a box, or inside it.</summary>
/// <param name="Color">The shadow's color.</param>
/// <param name="Offset">How far the shadow is moved from the box, in logical pixels.</param>
/// <param name="Blur">How far the shadow's edge blurs, in logical pixels.</param>
/// <param name="Spread">How far the shadow grows past the box on every side, or into it for an inset one, in logical pixels.</param>
/// <param name="Inset">
/// <see langword="true"/> to draw the shadow inside the box's border, over its background and under what it holds, as if
/// the box were cut into the page; <see langword="false"/> to draw it under the box.
/// </param>
public readonly record struct BoxShadow(Rgba Color, Point Offset, float Blur, float Spread, bool Inset = false);

/// <summary>Represents the shadows of one box, the first drawn over those after it.</summary>
/// <remarks>
/// A color is kept at 8 bits a channel, in Display P3 if sRGB doesn't have it, and an offset, blur and spread at the precision of a <see cref="Half"/>, so a
/// list of them stays small enough to be held in every <see cref="Style"/>.
/// </remarks>
public readonly record struct BoxShadows
{
    /// <summary>Represents the most shadows a box can have: 4.</summary>
    public const int MaxCount = 4;

    /// <summary>The number of shadows in the low bits, then a bit for each that is inset, and one for each whose color sRGB doesn't have.</summary>
    readonly uint _flags;
    readonly PackedShadow _0, _1, _2, _3;
    const int InsetShift = 4, WideShift = 8;

    /// <summary>Initializes a new instance of the <see cref="BoxShadows"/> record.</summary>
    /// <param name="shadows">Up to <see cref="MaxCount"/> shadows, the one drawn on top first.</param>
    /// <exception cref="ArgumentException"><paramref name="shadows"/> holds more than <see cref="MaxCount"/> shadows.</exception>
    public BoxShadows(params ReadOnlySpan<BoxShadow> shadows)
    {
        if (shadows.Length > MaxCount)
        {
            throw new ArgumentException($"Iodine: A box takes up to {MaxCount} shadows.", nameof(shadows));
        }

        _flags = (uint)shadows.Length;
        for (int i = 0; i < shadows.Length; i++)
        {
            if (shadows[i].Inset)
            {
                _flags |= 1u << (InsetShift + i);
            }
        }

        _0 = Packed(shadows, 0, ref _flags);
        _1 = Packed(shadows, 1, ref _flags);
        _2 = Packed(shadows, 2, ref _flags);
        _3 = Packed(shadows, 3, ref _flags);

        static PackedShadow Packed(ReadOnlySpan<BoxShadow> shadows, int i, ref uint flags)
        {
            if (i >= shadows.Length)
            {
                return default;
            }

            var packed = new PackedShadow(shadows[i], out bool wide);
            flags |= wide ? 1u << (WideShift + i) : 0;
            return packed;
        }
    }

    /// <summary>Gets a value indicating whether there is no shadow.</summary>
    /// <value><see langword="true"/> if <see cref="Count"/> is 0; otherwise, <see langword="false"/>.</value>
    public bool IsNone => _flags == 0;

    /// <summary>Gets the number of shadows.</summary>
    /// <value>The number of shadows, from 0 to <see cref="MaxCount"/>.</value>
    public int Count => (int)(_flags & 7);

    /// <summary>Gets one of the shadows.</summary>
    /// <param name="i">The index of the shadow, from 0, the one drawn on top, to <see cref="Count"/> − 1.</param>
    /// <value>The shadow.</value>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="i"/> is negative, or not less than <see cref="Count"/>.</exception>
    public BoxShadow this[int i]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)i, (uint)Count, nameof(i));
            bool inset = (_flags & 1u << (InsetShift + i)) != 0;
            bool wide = (_flags & 1u << (WideShift + i)) != 0;
            return i switch { 0 => _0.Value(inset, wide), 1 => _1.Value(inset, wide), 2 => _2.Value(inset, wide), _ => _3.Value(inset, wide) };
        }
    }

    /// <summary>These shadows with the one at <paramref name="i"/> in place of what was there. Those before it must be set.</summary>
    internal BoxShadows With(int i, in BoxShadow shadow)
    {
        Span<BoxShadow> all = stackalloc BoxShadow[MaxCount];
        int count = Math.Max(Count, i + 1);
        for (int j = 0; j < Count; j++)
        {
            all[j] = this[j];
        }

        all[i] = shadow;
        return new(all[..count]);
    }

    /// <summary>The first <paramref name="count"/> of these shadows.</summary>
    internal BoxShadows First(int count)
    {
        Span<BoxShadow> all = stackalloc BoxShadow[MaxCount];
        count = Math.Min(count, Count);
        for (int j = 0; j < count; j++)
        {
            all[j] = this[j];
        }

        return new(all[..count]);
    }
}

/// <summary>A shadow in 12 bytes, but for whether it is inset and whether its color is packed as a wide one.</summary>
readonly record struct PackedShadow
{
    readonly uint _color;
    readonly Half _x, _y, _blur, _spread;

    public PackedShadow(in BoxShadow s, out bool wide)
    {
        _color = s.Color.Pack(out wide);
        (_x, _y, _blur, _spread) = ((Half)s.Offset.X, (Half)s.Offset.Y, (Half)s.Blur, (Half)s.Spread);
    }

    public BoxShadow Value(bool inset, bool wide) => new(Rgba.Unpack(_color, wide), new Point((float)_x, (float)_y), (float)_blur, (float)_spread, inset);
}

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
    BorderColors = 16,
}

/// <summary>The sides of a box, in the order <see cref="Edges"/> lists them.</summary>
[Flags]
internal enum BoxSides : byte
{
    None = 0,
    Top = 1,
    Right = 2,
    Bottom = 4,
    Left = 8,
    All = Top | Right | Bottom | Left,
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
    const byte HiddenByApp = 1, HiddenByPart = 2;
    byte _hidden;

    /// <summary>Gets or sets a value indicating whether the box is hidden: it takes no room and draws nothing.</summary>
    /// <value><see langword="true"/> if the box is hidden, by this or by the control the box is a part of; otherwise,
    /// <see langword="false"/>. Setting it leaves the control's own hiding as it is.</value>
    public bool Hidden
    {
        readonly get => _hidden != 0;
        set => _hidden = (byte)(value ? _hidden | HiddenByApp : _hidden & ~HiddenByApp);
    }

    /// <summary>What <see cref="Hidden"/> was last set to, whatever the control the box is a part of says.</summary>
    internal readonly bool OwnHidden => (_hidden & HiddenByApp) != 0;

    /// <summary>Whether the control the box is a part of hides it, whatever <see cref="Hidden"/> was set to.</summary>
    internal bool PartHidden
    {
        readonly get => (_hidden & HiddenByPart) != 0;
        set => _hidden = (byte)(value ? _hidden | HiddenByPart : _hidden & ~HiddenByPart);
    }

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
    public Align? JustifySelf { readonly get => Opt.Get<Align>((byte)(_justifyAndCurve & 0x0F)); set => _justifyAndCurve = (byte)(_justifyAndCurve & 0xF0 | Opt.Set(value)); }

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

    /// <summary>Whether one of the box's sizes is in characters, so that it depends on the font the box has or inherits.</summary>
    internal readonly bool InCharacters =>
        ((Width.Kind | Height.Kind | MinWidth.Kind | MinHeight.Kind | MaxWidth.Kind | MaxHeight.Kind | FlexBasis.Kind) & LengthKind.Characters) != 0;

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

    /// <summary>
    /// The sides whose border has a color of its own, in <see cref="_borderTop"/> to <see cref="_borderLeft"/>, and in the
    /// next four bits those whose color sRGB doesn't have.
    /// </summary>
    BoxSides _borderSides;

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

    /// <summary>Represents the border color, on every side that doesn't set one of its own.</summary>
    public Rgba BorderColor;

    /// <summary>Gets or sets the color of the border's top side.</summary>
    /// <value>The color, kept at 8 bits a channel in sRGB, or in Display P3 if sRGB doesn't have it, or <see langword="null"/> to use <see cref="BorderColor"/>.</value>
    public Rgba? BorderTopColor { readonly get => SideColor(BoxSides.Top, _borderTop); set => SetSideColor(BoxSides.Top, ref _borderTop, value); }

    /// <summary>Gets or sets the color of the border's right side.</summary>
    /// <value>The color, kept at 8 bits a channel in sRGB, or in Display P3 if sRGB doesn't have it, or <see langword="null"/> to use <see cref="BorderColor"/>.</value>
    public Rgba? BorderRightColor { readonly get => SideColor(BoxSides.Right, _borderRight); set => SetSideColor(BoxSides.Right, ref _borderRight, value); }

    /// <summary>Gets or sets the color of the border's bottom side.</summary>
    /// <value>The color, kept at 8 bits a channel in sRGB, or in Display P3 if sRGB doesn't have it, or <see langword="null"/> to use <see cref="BorderColor"/>.</value>
    public Rgba? BorderBottomColor { readonly get => SideColor(BoxSides.Bottom, _borderBottom); set => SetSideColor(BoxSides.Bottom, ref _borderBottom, value); }

    /// <summary>Gets or sets the color of the border's left side.</summary>
    /// <value>The color, kept at 8 bits a channel in sRGB, or in Display P3 if sRGB doesn't have it, or <see langword="null"/> to use <see cref="BorderColor"/>.</value>
    public Rgba? BorderLeftColor { readonly get => SideColor(BoxSides.Left, _borderLeft); set => SetSideColor(BoxSides.Left, ref _borderLeft, value); }

    /// <summary>Represents the border's width on each side.</summary>
    public Edges BorderWidths;

    /// <summary>Represents the radius of each corner.</summary>
    public Corners CornerRadii;

    /// <summary>Gets or sets how the rounded corners turn, of the box and of what is in it.</summary>
    /// <value>The curve, or <see langword="null"/> to inherit the parent's.</value>
    /// <remarks>
    /// Everything that follows the corners has the curve: the background and the border, the shadows, the outline, what the
    /// box clips, and a blur or glass. A corner whose radius is half of the box's shorter side or more is part of a circle
    /// with either curve, so a pill stays one.
    /// </remarks>
    public CornerCurve? CornerCurve { readonly get => Opt.Get<CornerCurve>((byte)(_justifyAndCurve >> 4)); set => _justifyAndCurve = (byte)(_justifyAndCurve & 0x0F | Opt.Set(value) << 4); }

    /// <summary>Whether the box says how corners turn, rather than its parent.</summary>
    internal readonly bool SetsCurve => _justifyAndCurve > 0x0F;

    /// <summary>Represents the shadows drawn under the box and inside it; none by default.</summary>
    public BoxShadows Shadows;

    /// <summary>Gets or sets the box's one shadow.</summary>
    /// <value>The first of the box's <see cref="Shadows"/>, or <see langword="null"/> for none. Setting it replaces them all.</value>
    public BoxShadow? Shadow { readonly get => Shadows.IsNone ? null : Shadows[0]; set => Shadows = value is { } s ? new(s) : default; }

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
    public bool? Italic { readonly get => Mark(ItalicMark); set => SetMark(ItalicMark, value); }

    /// <summary>Gets or sets a value indicating whether text in the box has a line under it.</summary>
    /// <value><see langword="true"/> for a line, <see langword="false"/> for none, or <see langword="null"/> to inherit the parent's.</value>
    public bool? Underline { readonly get => Mark(UnderlineMark); set => SetMark(UnderlineMark, value); }

    /// <summary>Gets or sets a value indicating whether text in the box has a line through it.</summary>
    /// <value><see langword="true"/> for a line, <see langword="false"/> for none, or <see langword="null"/> to inherit the parent's.</value>
    public bool? Strikethrough { readonly get => Mark(StrikethroughMark); set => SetMark(StrikethroughMark, value); }

    /// <summary>Gets or sets a value indicating whether text in the box keeps its size whatever text size the person asks for.</summary>
    /// <value><see langword="true"/> to keep it, <see langword="false"/> to follow the person's text size, or <see langword="null"/> to inherit the parent's.</value>
    public bool? FixedTextSize { readonly get => Mark(FixedSizeMark); set => SetMark(FixedSizeMark, value); }

    /// <summary>Gets or sets the line height of text in the box, as a multiple of the font size.</summary>
    /// <value>The line height, or <see langword="null"/> to inherit the parent's.</value>
    public float? LineHeight { readonly get => Opt.Get(_lineHeight); set => _lineHeight = Opt.Set(value); }

    /// <summary>Gets or sets the space added after each letter of text in the box, as a multiple of the font size.</summary>
    /// <value>The space, less than 0 to draw letters closer together, or <see langword="null"/> to inherit the parent's.</value>
    public float? LetterSpacing { readonly get => Opt.Get(_letterSpacing); set => _letterSpacing = Opt.Set(value); }

    /// <summary>Gets or sets which of the font's alternative shapes text in the box is drawn in, such as figures of one width.</summary>
    /// <value>The features, <see cref="Iodine.CSUI.FontFeatures.None"/> for the font's own choice, or <see langword="null"/> to inherit the parent's.</value>
    public FontFeatures? FontFeatures { readonly get => Opt.Get<FontFeatures>(_features); set => _features = Opt.Set(value & AllFeatures); }

    /// <summary>Gets or sets where text in the box lines up.</summary>
    /// <value>The alignment, or <see langword="null"/> to inherit the parent's.</value>
    public TextAlign? TextAlign { readonly get => Opt.Get<TextAlign>(_textAlign); set => _textAlign = Opt.Set(value); }

    /// <summary>Gets or sets whether text in the box breaks into lines to fit it.</summary>
    /// <value>The wrapping, or <see langword="null"/> to inherit the parent's.</value>
    public TextWrap? TextWrap { readonly get => Opt.Get<TextWrap>(WrapBits); set => _breaking = (byte)(_breaking & 0xF0 | Opt.Set(value)); }

    /// <summary>Gets or sets the most lines a paragraph in the box shows.</summary>
    /// <value>The most lines, 0 for no limit, or <see langword="null"/> to inherit the parent's.</value>
    public int? MaxLines { readonly get => _maxLines == 0 ? null : _maxLines ^ int.MinValue; set => _maxLines = value is { } m ? m ^ int.MinValue : 0; }

    /// <summary>Gets or sets what the last line of text in the box shows where it is cut off.</summary>
    /// <value>The overflow, or <see langword="null"/> to inherit the parent's.</value>
    public TextOverflow? TextOverflow { readonly get => Opt.Get<TextOverflow>(OverflowBits); set => _breaking = (byte)(_breaking & 0x0F | Opt.Set(value) << 4); }

    OptionalRgba _hover, _textColor;
    uint _borderTop, _borderRight, _borderBottom, _borderLeft;
    int _fontSize, _lineHeight, _family, _maxLines, _letterSpacing;
    ushort _weight;
    byte _alignSelf, _justifyAndCurve, _marks, _textAlign, _breaking, _features;

    const FontFeatures AllFeatures = (FontFeatures)127;

    /// <summary>How text wraps: the low half of <see cref="_breaking"/>. How it overflows is the high half.</summary>
    readonly byte WrapBits => (byte)(_breaking & 0x0F);
    readonly byte OverflowBits => (byte)(_breaking >> 4);

    const int ItalicMark = 0, UnderlineMark = 2, StrikethroughMark = 4, FixedSizeMark = 6;
    const byte ShapingMarks = 3 << ItalicMark | 3 << FixedSizeMark;

    /// <summary>Each mark takes two bits of <see cref="_marks"/>: 0 to inherit it, 1 for off, 2 for on.</summary>
    readonly bool? Mark(int at) => (_marks >> at & 3) is var m && m == 0 ? null : m == 2;

    void SetMark(int at, bool? on) => _marks = (byte)(_marks & ~(3 << at) | (on is { } v ? v ? 2 : 1 : 0) << at);

    readonly bool Marked(int at, bool inherited) => (_marks >> at & 3) is var m && m == 0 ? inherited : m == 2;

    /// <summary>Follow a node that now reads the other way: the pairs declared by start and end change sides.</summary>
    internal void Turn()
    {
        Swap(ref Padding, ReadingEdges.Padding);
        Swap(ref Margin, ReadingEdges.Margin);
        Swap(ref Inset, ReadingEdges.Inset);
        Swap(ref BorderWidths, ReadingEdges.Border);
        if ((Reading & ReadingEdges.BorderColors) != 0)
        {
            (BorderLeftColor, BorderRightColor) = (BorderRightColor, BorderLeftColor);
        }
    }

    readonly Rgba? SideColor(BoxSides side, uint packed) =>
        (_borderSides & side) != 0 ? Rgba.Unpack(packed, (_borderSides & Wide(side)) != 0) : null;

    /// <summary>The bit that says a side's color is packed as one sRGB doesn't have.</summary>
    static BoxSides Wide(BoxSides side) => (BoxSides)((int)side << 4);

    void SetSideColor(BoxSides side, ref uint packed, Rgba? color)
    {
        bool wide = false;
        packed = color is { } c ? c.Pack(out wide) : 0;
        _borderSides = _borderSides & ~(side | Wide(side)) | (color.HasValue ? side : 0) | (wide ? Wide(side) : 0);
    }

    /// <summary>Whether any of <paramref name="sides"/> has a border color of its own.</summary>
    internal readonly bool HasSideColors(BoxSides sides = BoxSides.All) => (_borderSides & sides) != 0;

    /// <summary>Let go of the colors of their own that <paramref name="sides"/> have.</summary>
    internal void ClearSideColors(BoxSides sides)
    {
        if ((_borderSides & sides) == 0)
        {
            return;
        }

        if ((sides & BoxSides.Top) != 0)
        {
            BorderTopColor = null;
        }

        if ((sides & BoxSides.Right) != 0)
        {
            BorderRightColor = null;
        }

        if ((sides & BoxSides.Bottom) != 0)
        {
            BorderBottomColor = null;
        }

        if ((sides & BoxSides.Left) != 0)
        {
            BorderLeftColor = null;
        }
    }

    /// <summary>Take every border color from <paramref name="other"/>.</summary>
    internal void SetBorderColors(in Style other)
    {
        BorderColor = other.BorderColor;
        _borderSides = other._borderSides;
        (_borderTop, _borderRight, _borderBottom, _borderLeft) = (other._borderTop, other._borderRight, other._borderBottom, other._borderLeft);
    }

    /// <summary>
    /// What the border draws: nothing, one color on every side that has a width, or a color a side, which
    /// <paramref name="color"/> then doesn't say.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly BorderPaint BorderPaint(out Rgba color)
    {
        color = BorderColor;
        return BorderWidths.IsZero ? CSUI.BorderPaint.None
            : _borderSides == 0 ? color.IsTransparent ? CSUI.BorderPaint.None : CSUI.BorderPaint.One
            : SidesPaint(out color);
    }

    readonly BorderPaint SidesPaint(out Rgba color)
    {
        color = default;
        bool any = false, mixed = false;
        Add(BorderWidths.Top, BorderTopColor, in this, ref color);
        Add(BorderWidths.Right, BorderRightColor, in this, ref color);
        Add(BorderWidths.Bottom, BorderBottomColor, in this, ref color);
        Add(BorderWidths.Left, BorderLeftColor, in this, ref color);
        return mixed ? CSUI.BorderPaint.Sides : color.IsTransparent ? CSUI.BorderPaint.None : CSUI.BorderPaint.One;

        void Add(float width, Rgba? own, in Style style, ref Rgba one)
        {
            if (width <= 0)
            {
                return;
            }

            var c = own ?? style.BorderColor;
            mixed |= any && c != one;
            (one, any) = (c, true);
        }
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
        _textColor.HasValue || (_fontSize | _lineHeight | _family | _maxLines | _letterSpacing | _weight | _marks | _textAlign | _breaking | _features) != 0;

    /// <summary>
    /// The text properties shaping and line breaking read: all but color, the lines under and through text, alignment
    /// and overflow, which paint applies.
    /// Text below a node whose key changes must be shaped and measured again.
    /// </summary>
    internal readonly TextShapeKey ShapeKey => new(_fontSize, _lineHeight, _family, _maxLines, _letterSpacing, _weight, (byte)(_marks & ShapingMarks), WrapBits, _features);

    /// <summary><paramref name="inherited"/> with what this style sets in its place (see <see cref="TextStyle.Refine"/>).</summary>
    internal readonly TextStyle RefineText(in TextStyle inherited) =>
        (_fontSize | _lineHeight | _family | _maxLines | _letterSpacing | _weight | _marks | _textAlign | _breaking | _features) == 0
        ? inherited with { Color = _textColor.Raw }
        : new(
        _textColor.HasValue ? _textColor.Raw : inherited.Color,
        _fontSize != 0 ? BitConverter.Int32BitsToSingle(~_fontSize) : inherited.FontSize,
        _family != 0 ? new FontFamily(_family - 1) : inherited.Family,
        _weight != 0 ? (FontWeight)_weight : inherited.Weight,
        Marked(ItalicMark, inherited.Italic),
        _lineHeight != 0 ? BitConverter.Int32BitsToSingle(~_lineHeight) : inherited.LineHeight,
        _textAlign != 0 ? (TextAlign)(_textAlign - 1) : inherited.Align,
        WrapBits != 0 ? (TextWrap)(WrapBits - 1) : inherited.Wrap,
        _maxLines != 0 ? _maxLines ^ int.MinValue : inherited.MaxLines,
        OverflowBits != 0 ? (TextOverflow)(OverflowBits - 1) : inherited.Overflow,
        _letterSpacing != 0 ? BitConverter.Int32BitsToSingle(~_letterSpacing) : inherited.LetterSpacing,
        Marked(UnderlineMark, inherited.Underline),
        Marked(StrikethroughMark, inherited.Strikethrough),
        _features != 0 ? (FontFeatures)(_features - 1) : inherited.Features)
        {
            Larger = inherited.Larger,
            FixedSize = Marked(FixedSizeMark, inherited.FixedSize),
        };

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
    public readonly bool HasPaint => !Background.IsTransparent || !BackgroundGradient.IsNone || HoverBackground.HasValue || BorderPaint(out _) != CSUI.BorderPaint.None || !Shadows.IsNone;
}

/// <summary>What a box's border draws (see <see cref="Style.BorderPaint"/>).</summary>
internal enum BorderPaint : byte { None, One, Sides }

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

/// <summary>Represents the text properties a node inherits, resolved while walking the tree.</summary>
/// <param name="Color">The text color.</param>
/// <param name="FontSize">The font size, in logical pixels, before the person's text size.</param>
/// <param name="Family">The font family.</param>
/// <param name="Weight">The font weight.</param>
/// <param name="Italic"><see langword="true"/> for italics; <see langword="false"/> for upright text.</param>
/// <param name="LineHeight">The line height, as a multiple of the font size.</param>
/// <param name="Align">Where lines line up in their box.</param>
/// <param name="Wrap">Whether lines break to fit their box.</param>
/// <param name="MaxLines">The most lines a paragraph shows; 0 for no limit.</param>
/// <param name="Overflow">What the last line shows where it is cut off.</param>
/// <param name="LetterSpacing">The space added after each letter, as a multiple of the font size.</param>
/// <param name="Underline"><see langword="true"/> for a line under the text; otherwise, <see langword="false"/>.</param>
/// <param name="Strikethrough"><see langword="true"/> for a line through the text; otherwise, <see langword="false"/>.</param>
/// <param name="Features">Which of the font's alternative shapes the text is drawn in.</param>
public readonly record struct TextStyle(
    Rgba Color, float FontSize,
    FontFamily Family = default, FontWeight Weight = FontWeight.Normal, bool Italic = false,
    float LineHeight = TextStyle.DefaultLineHeight, TextAlign Align = TextAlign.Start, TextWrap Wrap = TextWrap.Wrap,
    int MaxLines = 0, TextOverflow Overflow = TextOverflow.Clip,
    float LetterSpacing = 0, bool Underline = false, bool Strikethrough = false, FontFeatures Features = FontFeatures.None)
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
    /// <remarks>They may differ in color, alignment and the lines under and through the text, which paint applies.</remarks>
    /// <param name="other">The other text style.</param>
    /// <returns><see langword="true"/> if text laid out in either is laid out the same; otherwise, <see langword="false"/>.</returns>
    public bool SameLayout(in TextStyle other) =>
        FontSize == other.FontSize && Family == other.Family && Weight == other.Weight && Italic == other.Italic && Features == other.Features
        && LineHeight == other.LineHeight && LetterSpacing == other.LetterSpacing && Wrap == other.Wrap && MaxLines == other.MaxLines && Overflow == other.Overflow
        && Larger == other.Larger && FixedSize == other.FixedSize;

    /// <summary>Gets the font the text is shaped in.</summary>
    /// <value>The family, weight, italics and features, together.</value>
    public TextFont Font => new(Family, Weight, Italic, Features);

    /// <summary>The space added after each letter, in logical pixels.</summary>
    internal float SpacingPx => LetterSpacing * ShownSize;

    /// <summary>How much larger than usual the person asks for text, as a share of its size: 0 for the usual size.</summary>
    internal float Larger { get; init; }

    /// <summary>Whether text keeps its size whatever the person asks for.</summary>
    internal bool FixedSize { get; init; }

    /// <summary>The font size text is drawn at: <see cref="FontSize"/> at the person's text size.</summary>
    internal float ShownSize => FixedSize ? FontSize : Scaled(FontSize, Larger);

    /// <summary>How much of a font size grows with the person's text size, in logical pixels.</summary>
    const float Growing = 20;

    /// <summary>
    /// A font size where text is <paramref name="larger"/> than usual. The first 20 pixels of it grow and the rest stays, so
    /// small text grows in full, a heading by less, and no size overtakes another.
    /// </summary>
    internal static float Scaled(float size, float larger) => size + MathF.Min(size, Growing) * larger;

    /// <summary>Gets the height of a line box, in logical pixels, rounded to whole pixels.</summary>
    /// <value>The font size, at the person's text size, times the line height, rounded.</value>
    public float LineBoxHeight => MathF.Round(ShownSize * LineHeight);
}

/// <summary>A style's own settings for what shaping and line breaking read, as stored (see <see cref="Style.ShapeKey"/>).</summary>
internal readonly record struct TextShapeKey(int Size, int LineHeight, int Family, int MaxLines, int Spacing, ushort Weight, byte Marks, byte Wrap, byte Features);
