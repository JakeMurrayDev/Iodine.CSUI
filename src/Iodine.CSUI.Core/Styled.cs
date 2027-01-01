namespace Iodine.CSUI;

/// <summary>Defines an element that has a <see cref="Iodine.CSUI.Style"/>.</summary>
/// <remarks>
/// The fluent methods in <see cref="StyledExtensions"/> update this style and return the element.
/// </remarks>
public interface IStyled
{
    /// <summary>Gets a reference to the element's style.</summary>
    /// <value>The style the element is laid out and painted with.</value>
    ref Style StyleRef { get; }

    /// <summary>
    /// Gets the element's style to declare properties in: what it had for them goes, with the bindings that set them.
    /// </summary>
    internal ref Style Declare(Declared properties) => ref StyleRef;

    /// <summary>Gets whether the element reads from right to left, so that its start is its right edge.</summary>
    internal bool IsRightToLeft => false;

    /// <summary>Makes the element a grid with these column or row tracks, or as many of the one as fit.</summary>
    internal void SetTracks(bool columns, ReadOnlySpan<GridTrack> tracks, bool fill) => GridTracks.Set(ref StyleRef, null, columns, tracks, fill);
}

/// <summary>Provides the fluent methods that set an element's style.</summary>
/// <remarks>
/// Each method sets part of <see cref="IStyled.StyleRef"/> and returns the element, so calls chain:
/// <c>Div().Flex().ItemsCenter().H(28).Px(16)</c>. Where two set the same property, the later one replaces the earlier.
/// </remarks>
public static class StyledExtensions
{
    /// <summary>Lays the element's children out in a row.</summary>
    /// <remarks>It does what <see cref="FlexRow{T}(T)"/> does. A box lays its children out in a column until told otherwise.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Flex<T>(this T e) where T : IStyled { e.StyleRef.Direction = FlexDirection.Row; return e; }

    /// <summary>Lays the element's children out in a row.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexRow<T>(this T e) where T : IStyled { e.StyleRef.Direction = FlexDirection.Row; return e; }

    /// <summary>Lays the element's children out in a column.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexCol<T>(this T e) where T : IStyled { e.StyleRef.Direction = FlexDirection.Column; return e; }

    /// <summary>Sets how much of its container's spare main-axis space the element takes.</summary>
    /// <remarks>
    /// The space is shared again among the others when an element reaches its smallest or largest size. Factors that add up
    /// to less than 1 share out only that part of it: one element with a factor of 0.5 takes half.
    /// </remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="grow">The element's share, in proportion to its siblings' shares.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexGrow<T>(this T e, float grow = 1) where T : IStyled { e.StyleRef.FlexGrow = grow; return e; }

    /// <summary>Sets how much the element shrinks when its container's items overflow it.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="shrink">The element's share of the shrinking, in proportion to its siblings' shares.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexShrink<T>(this T e, float shrink = 1) where T : IStyled { e.StyleRef.FlexShrink = shrink; return e; }

    /// <summary>Keeps the element at its own size along its container's main axis: it neither grows nor shrinks.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexNone<T>(this T e) where T : IStyled { e.StyleRef.FlexGrow = 0; e.StyleRef.FlexShrink = 0; return e; }

    /// <summary>Sets the element's size along its container's main axis before it grows or shrinks.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="basis">The size it starts from.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexBasis<T>(this T e, Length basis) where T : IStyled { e.Declare(Declared.FlexBasis).FlexBasis = basis; return e; }

    /// <summary>Makes the element grow and shrink from a basis of zero, so it shares its container's main-axis space equally with siblings that do the same.</summary>
    /// <remarks>A container as long as its content makes room for the element's content too, and then shares it out equally.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Flex1<T>(this T e) where T : IStyled { e.StyleRef.FlexGrow = 1; e.StyleRef.FlexShrink = 1; e.Declare(Declared.FlexBasis).FlexBasis = 0; return e; }

    /// <summary>Sets the space between items, and between lines or grid tracks, on both axes.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="gap">The space, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Gap<T>(this T e, float gap) where T : IStyled { ref var s = ref e.Declare(Declared.Gap); s.RowGap = gap; s.ColumnGap = gap; return e; }

    /// <summary>Sets the space between columns.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="gap">The space, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GapX<T>(this T e, float gap) where T : IStyled { e.Declare(Declared.ColumnGap).ColumnGap = gap; return e; }

    /// <summary>Sets the space between rows.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="gap">The space, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GapY<T>(this T e, float gap) where T : IStyled { e.Declare(Declared.RowGap).RowGap = gap; return e; }

    /// <summary>Makes the flex container start a new line when the next item doesn't fit.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexWrap<T>(this T e) where T : IStyled { e.StyleRef.Wrap = Iodine.CSUI.FlexWrap.Wrap; return e; }

    /// <summary>Makes the flex container wrap, stacking new lines before the first instead of after it.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexWrapReverse<T>(this T e) where T : IStyled { e.StyleRef.Wrap = Iodine.CSUI.FlexWrap.WrapReverse; return e; }

    /// <summary>Keeps the flex container's items on one line.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FlexNoWrap<T>(this T e) where T : IStyled { e.StyleRef.Wrap = Iodine.CSUI.FlexWrap.NoWrap; return e; }

    /// <summary>Sets how the lines of a wrapping flex container, or the rows of a grid, share spare cross space.</summary>
    /// <remarks>They stretch by default.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="align">How they share it.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Content<T>(this T e, AlignContent align) where T : IStyled { e.StyleRef.AlignContent = align; return e; }

    /// <summary>Packs the lines of a wrapping flex container, or the rows of a grid, at the start of the cross axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ContentStart<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.Start; return e; }

    /// <summary>Packs the lines of a wrapping flex container, or the rows of a grid, in the center of the cross axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ContentCenter<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.Center; return e; }

    /// <summary>Packs the lines of a wrapping flex container, or the rows of a grid, at the end of the cross axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ContentEnd<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.End; return e; }

    /// <summary>Spreads the lines of a wrapping flex container, or the rows of a grid, with equal space between them.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ContentBetween<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.SpaceBetween; return e; }

    /// <summary>Spreads the lines of a wrapping flex container, or the rows of a grid, with equal space around each.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ContentAround<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.SpaceAround; return e; }

    /// <summary>Places the element's children at the start of the cross axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ItemsStart<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.Start; return e; }

    /// <summary>Places the element's children in the center of the cross axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ItemsCenter<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.Center; return e; }

    /// <summary>Places the element's children at the end of the cross axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ItemsEnd<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.End; return e; }

    /// <summary>Places the children of a row with their first lines of text on one baseline, whatever their sizes.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    /// <remarks>See <see cref="Align.Baseline"/> for children with no text, columns and grids.</remarks>
    public static T ItemsBaseline<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.Baseline; return e; }

    /// <summary>Stretches the element's children across the cross axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ItemsStretch<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.Stretch; return e; }

    /// <summary>Places the element at the start of its container's cross axis, whatever the container's own alignment.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T SelfStart<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.Start; return e; }

    /// <summary>Places the element in the center of its container's cross axis, whatever the container's own alignment.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T SelfCenter<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.Center; return e; }

    /// <summary>Places the element at the end of its container's cross axis, whatever the container's own alignment.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T SelfEnd<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.End; return e; }

    /// <summary>Places the element on the baseline of its row, with whatever else is on it, whatever the row's own alignment.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T SelfBaseline<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.Baseline; return e; }

    /// <summary>Stretches the element across its container's cross axis, whatever the container's own alignment.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T SelfStretch<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.Stretch; return e; }

    /// <summary>Packs the flex container's items at the start of its main axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T JustifyStart<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.Start; return e; }

    /// <summary>Packs the flex container's items in the center of its main axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T JustifyCenter<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.Center; return e; }

    /// <summary>Packs the flex container's items at the end of its main axis.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T JustifyEnd<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.End; return e; }

    /// <summary>Spreads the flex container's items along its main axis with equal space between them.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T JustifyBetween<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.SpaceBetween; return e; }

    /// <summary>Spreads the flex container's items along its main axis with equal space around each.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T JustifyAround<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.SpaceAround; return e; }

    /// <summary>Lays the element's children out in a grid.</summary>
    /// <remarks>The grid has one auto-sized column until columns are given.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Grid<T>(this T e) where T : IStyled { e.StyleRef.Display = Display.Grid; return e; }

    /// <summary>Makes the element a grid of equal columns.</summary>
    /// <remarks>Each column is <c>minmax(0, 1fr)</c>, so the columns stay equal however wide their content is.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="count">The number of columns.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridCols<T>(this T e, int count) where T : IStyled { Repeat(e, columns: true, count); return e; }

    /// <summary>Makes the element a grid with the given column tracks.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="columns">The column tracks.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridCols<T>(this T e, GridTracks columns) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Columns = columns; return e; }

    /// <summary>Makes the element a grid with the given column tracks.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="columns">The column tracks, in order.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridCols<T>(this T e, params ReadOnlySpan<GridTrack> columns) where T : IStyled { e.SetTracks(columns: true, columns, fill: false); return e; }

    /// <summary>Makes the element a grid of as many equal columns as fit, each at least a given width.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="minWidth">The narrowest a column may be, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridColsFill<T>(this T e, float minWidth) where T : IStyled { e.SetTracks(columns: true, [GridTrack.MinMax(GridTrack.Px(minWidth), GridTrack.Fr(1))], fill: true); return e; }

    /// <summary>Makes the element a grid of equal rows.</summary>
    /// <remarks>Each row is <c>minmax(0, 1fr)</c>, so the rows stay equal however tall their content is.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="count">The number of rows.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridRows<T>(this T e, int count) where T : IStyled { Repeat(e, columns: false, count); return e; }

    static void Repeat<T>(T e, bool columns, int count) where T : IStyled
    {
        Span<GridTrack> tracks = count <= 64 ? stackalloc GridTrack[count] : new GridTrack[count];
        tracks.Fill(GridTrack.Fr(1));
        e.SetTracks(columns, tracks, fill: false);
    }

    /// <summary>Makes the element a grid with the given row tracks.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="rows">The row tracks.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridRows<T>(this T e, GridTracks rows) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Rows = rows; return e; }

    /// <summary>Makes the element a grid with the given row tracks.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="rows">The row tracks, in order.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridRows<T>(this T e, params ReadOnlySpan<GridTrack> rows) where T : IStyled { e.SetTracks(columns: false, rows, fill: false); return e; }

    /// <summary>Sets the size of the rows a grid adds past those it lists.</summary>
    /// <remarks>They are auto-sized unless set.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="size">The size of each added row.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T AutoRows<T>(this T e, GridTrack size) where T : IStyled { e.StyleRef.AutoRows = size; return e; }

    /// <summary>Places the grid item from a column line.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="line">The column line to start at, counted from 1.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ColStart<T>(this T e, int line) where T : IStyled { e.StyleRef.GridColumn = new((short)line, e.StyleRef.GridColumn.Span); return e; }

    /// <summary>Sets how many columns the grid item spans.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="span">The number of columns.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ColSpan<T>(this T e, int span) where T : IStyled { e.StyleRef.GridColumn = e.StyleRef.GridColumn with { Span = (short)span }; return e; }

    /// <summary>Places the grid item from a row line.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="line">The row line to start at, counted from 1.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T RowStart<T>(this T e, int line) where T : IStyled { e.StyleRef.GridRow = new((short)line, e.StyleRef.GridRow.Span); return e; }

    /// <summary>Sets how many rows the grid item spans.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="span">The number of rows.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T RowSpan<T>(this T e, int span) where T : IStyled { e.StyleRef.GridRow = e.StyleRef.GridRow with { Span = (short)span }; return e; }

    /// <summary>Places the grid item across the columns between two named lines.</summary>
    /// <remarks>Without <paramref name="end"/>, a name such as <c>content</c> spans from <c>content-start</c> to <c>content-end</c>, and a name that ends in <c>-start</c> starts there and keeps the item's span: <c>.GridColumn("content-start", "content-end")</c>, or <c>.GridColumn("content")</c> for both.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="start">The name of the line to start at.</param>
    /// <param name="end">The name of the line to end at, or <see langword="null"/>.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridColumn<T>(this T e, string start, string? end = null) where T : IStyled { e.StyleRef.GridColumn = GridPlacement.Lines(start, end ?? (start.EndsWith("-start", StringComparison.Ordinal) ? null : start), e.StyleRef.GridColumn.Span); return e; }

    /// <summary>Places the grid item across the rows between two named lines.</summary>
    /// <remarks>Without <paramref name="end"/>, a name such as <c>content</c> spans from <c>content-start</c> to <c>content-end</c>, and a name that ends in <c>-start</c> starts there and keeps the item's span.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="start">The name of the line to start at.</param>
    /// <param name="end">The name of the line to end at, or <see langword="null"/>.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridRow<T>(this T e, string start, string? end = null) where T : IStyled { e.StyleRef.GridRow = GridPlacement.Lines(start, end ?? (start.EndsWith("-start", StringComparison.Ordinal) ? null : start), e.StyleRef.GridRow.Span); return e; }

    /// <summary>Places the grid item in a named area.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="name">The name of the area, as the grid's <see cref="Iodine.CSUI.GridAreas"/> draws it.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridArea<T>(this T e, string name) where T : IStyled { e.StyleRef.GridColumn = GridPlacement.Area(name); e.StyleRef.GridRow = GridPlacement.Area(name); return e; }

    /// <summary>Makes the element a grid with named areas, drawn as rows of cells.</summary>
    /// <remarks>For example, <c>.GridAreas("head head", "side main")</c>. Each area must be a rectangle, and each row the same length, or it throws.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="rows">The rows of cells, each a list of area names separated by spaces, with <c>.</c> for an empty cell.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridAreas<T>(this T e, params ReadOnlySpan<string> rows) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Areas = Iodine.CSUI.GridAreas.Of(rows); return e; }

    /// <summary>Places grid items that don't say where they go in the first cells that fit, from the top, filling holes.</summary>
    /// <remarks>CSS calls this <c>dense</c> packing.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="dense"><see langword="true"/> to fill holes; <see langword="false"/> to place each item after the one before.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T GridDense<T>(this T e, bool dense = true) where T : IStyled { e.StyleRef.AutoFlow = dense ? GridAutoFlow.RowDense : GridAutoFlow.Row; return e; }

    /// <summary>Sets where grid items sit across their cells, horizontally.</summary>
    /// <remarks>They stretch by default.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="align">Where they sit.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T JustifyItems<T>(this T e, Align align) where T : IStyled { e.StyleRef.JustifyItems = align; return e; }

    /// <summary>Sets where the grid item sits across its cell, horizontally, in place of its container's choice.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="align">Where it sits.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T JustifySelf<T>(this T e, Align align) where T : IStyled { e.StyleRef.JustifySelf = align; return e; }

    /// <summary>Centers grid items in their cells on both axes.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T PlaceItemsCenter<T>(this T e) where T : IStyled { e.StyleRef.JustifyItems = Align.Center; e.StyleRef.AlignItems = Align.Center; return e; }

    /// <summary>Keeps the element's width over its height at a ratio, working out whichever size isn't given.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="ratio">The width divided by the height.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Aspect<T>(this T e, float ratio) where T : IStyled { e.StyleRef.AspectRatio = ratio; return e; }

    /// <summary>Keeps the element square.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T AspectSquare<T>(this T e) where T : IStyled { e.StyleRef.AspectRatio = 1; return e; }

    /// <summary>Keeps the element's width over its height at 16:9.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T AspectVideo<T>(this T e) where T : IStyled { e.StyleRef.AspectRatio = 16f / 9f; return e; }

    /// <summary>Sets the element's width.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T W<T>(this T e, Length w) where T : IStyled { e.Declare(Declared.Width).Width = w; return e; }

    /// <summary>Sets the element's height.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="h">The height.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T H<T>(this T e, Length h) where T : IStyled { e.Declare(Declared.Height).Height = h; return e; }

    /// <summary>Sets the element's width and height to the same length.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="s">The width and the height.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Size<T>(this T e, Length s) where T : IStyled { ref var style = ref e.Declare(Declared.Size); style.Width = s; style.Height = s; return e; }

    /// <summary>Makes the element as wide as its container's inner width.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T WFull<T>(this T e) where T : IStyled { e.Declare(Declared.Width).Width = Length.Full; return e; }

    /// <summary>Makes the element as tall as its container's inner height.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T HFull<T>(this T e) where T : IStyled { e.Declare(Declared.Height).Height = Length.Full; return e; }

    /// <summary>Makes the element as wide and as tall as its container's inside.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T SizeFull<T>(this T e) where T : IStyled { ref var style = ref e.Declare(Declared.Size); style.Width = Length.Full; style.Height = Length.Full; return e; }

    /// <summary>Sets the element's smallest width.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The smallest width.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T MinW<T>(this T e, Length v) where T : IStyled { e.Declare(Declared.MinWidth).MinWidth = v; return e; }

    /// <summary>Sets the element's smallest height.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The smallest height.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T MinH<T>(this T e, Length v) where T : IStyled { e.Declare(Declared.MinHeight).MinHeight = v; return e; }

    /// <summary>Sets the element's largest width.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The largest width.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T MaxW<T>(this T e, Length v) where T : IStyled { e.Declare(Declared.MaxWidth).MaxWidth = v; return e; }

    /// <summary>Sets the element's largest height.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The largest height.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T MaxH<T>(this T e, Length v) where T : IStyled { e.Declare(Declared.MaxHeight).MaxHeight = v; return e; }

    /// <summary>Sets the same padding on every side.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T P<T>(this T e, float v) where T : IStyled { e.Declare(Declared.Padding).Padding = Edges.All(v); return e; }

    /// <summary>Sets the padding on the left and the right.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Px<T>(this T e, float v) where T : IStyled { ref var p = ref e.Declare(Declared.PaddingX).Padding; p.Left = v; p.Right = v; return e; }

    /// <summary>Sets the padding on the top and the bottom.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Py<T>(this T e, float v) where T : IStyled { ref var p = ref e.Declare(Declared.PaddingY).Padding; p.Top = v; p.Bottom = v; return e; }

    /// <summary>Sets the padding on the top.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Pt<T>(this T e, float v) where T : IStyled { e.Declare(Declared.PaddingTop).Padding.Top = v; return e; }

    /// <summary>Sets the padding on the bottom.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Pb<T>(this T e, float v) where T : IStyled { e.Declare(Declared.PaddingBottom).Padding.Bottom = v; return e; }

    /// <summary>Sets the padding on the left.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Pl<T>(this T e, float v) where T : IStyled { ref var s = ref e.Declare(Declared.PaddingLeft); s.Padding.Left = v; s.Reading &= ~ReadingEdges.Padding; return e; }

    /// <summary>Sets the padding on the right.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Pr<T>(this T e, float v) where T : IStyled { ref var s = ref e.Declare(Declared.PaddingRight); s.Padding.Right = v; s.Reading &= ~ReadingEdges.Padding; return e; }

    /// <summary>Sets the padding where reading starts.</summary>
    /// <remarks>The left, or the right where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Ps<T>(this T e, float v) where T : IStyled { SetPadding(e, true, v); return e; }

    /// <summary>Sets the padding where reading ends.</summary>
    /// <remarks>The right, or the left where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The padding, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Pe<T>(this T e, float v) where T : IStyled { SetPadding(e, false, v); return e; }

    /// <summary>Sets the same margin on every side.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T M<T>(this T e, float v) where T : IStyled { e.Declare(Declared.Margin).Margin = Edges.All(v); return e; }

    /// <summary>Sets the margin on the left and the right.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Mx<T>(this T e, float v) where T : IStyled { ref var m = ref e.Declare(Declared.MarginX).Margin; m.Left = v; m.Right = v; return e; }

    /// <summary>Sets the margin on the top and the bottom.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T My<T>(this T e, float v) where T : IStyled { ref var m = ref e.Declare(Declared.MarginY).Margin; m.Top = v; m.Bottom = v; return e; }

    /// <summary>Sets the margin on the top.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Mt<T>(this T e, float v) where T : IStyled { e.Declare(Declared.MarginTop).Margin.Top = v; return e; }

    /// <summary>Sets the margin on the bottom.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Mb<T>(this T e, float v) where T : IStyled { e.Declare(Declared.MarginBottom).Margin.Bottom = v; return e; }

    /// <summary>Sets the margin on the left.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Ml<T>(this T e, float v) where T : IStyled { ref var s = ref e.Declare(Declared.MarginLeft); s.Margin.Left = v; s.Reading &= ~ReadingEdges.Margin; return e; }

    /// <summary>Sets the margin on the right.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Mr<T>(this T e, float v) where T : IStyled { ref var s = ref e.Declare(Declared.MarginRight); s.Margin.Right = v; s.Reading &= ~ReadingEdges.Margin; return e; }

    /// <summary>Sets the margin where reading starts.</summary>
    /// <remarks>The left, or the right where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Ms<T>(this T e, float v) where T : IStyled { SetMargin(e, true, v); return e; }

    /// <summary>Sets the margin where reading ends.</summary>
    /// <remarks>The right, or the left where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The margin, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Me<T>(this T e, float v) where T : IStyled { SetMargin(e, false, v); return e; }

    /// <summary>Places the element at its insets from its container's padding box, out of its container's layout.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Absolute<T>(this T e) where T : IStyled { e.StyleRef.Position = Position.Absolute; return e; }

    /// <summary>Places the element by its container's layout.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Relative<T>(this T e) where T : IStyled { e.StyleRef.Position = Position.Relative; return e; }

    /// <summary>Places the element at its insets from the window's edges, laid out against the window.</summary>
    /// <remarks>Set the insets with <see cref="Top{T}"/>, <see cref="Left{T}"/>, <see cref="Right{T}"/> and <see cref="Bottom{T}"/>. Neither the boxes around it nor the views scrolling it move it, and it takes no room among its siblings. Where it is in the tree still decides the Tab order, what assistive technology reads it after, and which handlers a press on it reaches. With <c>Overlay</c> it also draws above everything, outside the clips around it.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Fixed<T>(this T e) where T : IStyled { e.StyleRef.Position = Position.Fixed; return e; }

    /// <summary>Sets the element's distance from the top edge of what it is placed against.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The distance, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Top<T>(this T e, float v) where T : IStyled { e.Declare(Declared.InsetTop).Inset.Top = v; return e; }

    /// <summary>Sets the element's distance from the left edge of what it is placed against.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The distance, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Left<T>(this T e, float v) where T : IStyled { ref var s = ref e.Declare(Declared.InsetLeft); s.Inset.Left = v; s.Reading &= ~ReadingEdges.Inset; return e; }

    /// <summary>Sets the element's distance from the right edge of what it is placed against.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The distance, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Right<T>(this T e, float v) where T : IStyled { ref var s = ref e.Declare(Declared.InsetRight); s.Inset.Right = v; s.Reading &= ~ReadingEdges.Inset; return e; }

    /// <summary>Sets the element's distance from the edge where reading starts, of what it is placed against.</summary>
    /// <remarks>The left, or the right where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The distance, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Start<T>(this T e, float v) where T : IStyled { SetInset(e, true, v); return e; }

    /// <summary>Sets the element's distance from the edge where reading ends, of what it is placed against.</summary>
    /// <remarks>The right, or the left where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The distance, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T End<T>(this T e, float v) where T : IStyled { SetInset(e, false, v); return e; }

    /// <summary>Sets the element's distance from the bottom edge of what it is placed against.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="v">The distance, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Bottom<T>(this T e, float v) where T : IStyled { e.Declare(Declared.InsetBottom).Inset.Bottom = v; return e; }

    /// <summary>Lays the element's content out unshrunk, as a scroll container's is, and keeps its extent.</summary>
    /// <remarks>See <see cref="Style.MeasureContent"/>.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T MeasureContent<T>(this T e) where T : IStyled { e.StyleRef.MeasureContent = true; return e; }

    /// <summary>Clips the element's content on both axes.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T OverflowHidden<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Hidden; e.StyleRef.OverflowY = Overflow.Hidden; return e; }

    /// <summary>Scrolls the element's content vertically and clips it horizontally.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T OverflowYScroll<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Hidden; e.StyleRef.OverflowY = Overflow.Scroll; return e; }

    /// <summary>Scrolls the element's content horizontally and clips it vertically.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T OverflowXScroll<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Scroll; e.StyleRef.OverflowY = Overflow.Hidden; return e; }

    /// <summary>Scrolls the element's content both ways.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T OverflowScroll<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Scroll; e.StyleRef.OverflowY = Overflow.Scroll; return e; }

    /// <summary>Hides the element, or shows it again.</summary>
    /// <remarks>A hidden element takes no room and draws nothing.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="hidden"><see langword="true"/> to hide the element; <see langword="false"/> to show it.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Hidden<T>(this T e, bool hidden = true) where T : IStyled { e.Declare(Declared.Hidden).Hidden = hidden; return e; }

    /// <summary>Sets the background color.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    /// <remarks>It replaces the background color declared before it, and a binding that set one never runs again.</remarks>
    public static T Bg<T>(this T e, Rgba c) where T : IStyled { e.Declare(Declared.Background).Background = c; return e; }

    /// <summary>Fills the background with a gradient.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="g">The gradient, such as one from <see cref="Gradient.Linear(float, ReadOnlySpan{Rgba})"/>.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Bg<T>(this T e, Gradient g) where T : IStyled { e.StyleRef.BackgroundGradient = g; return e; }

    /// <summary>Sets the background color while the pointer is over the element.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T HoverBg<T>(this T e, Rgba c) where T : IStyled { e.StyleRef.HoverBackground = c; return e; }

    /// <summary>Sets the pointer's shape while it is over the element.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The shape.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Cursor<T>(this T e, CursorStyle c) where T : IStyled { e.StyleRef.Cursor = c; return e; }

    /// <summary>Sets the border width on every side.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Border<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths = Edges.All(w); return e; }

    /// <summary>Sets the border width on the bottom.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderB<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths.Bottom = w; return e; }

    /// <summary>Sets the border width on the top.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderT<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths.Top = w; return e; }

    /// <summary>Sets the border width on the left.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderL<T>(this T e, float w = 1) where T : IStyled { ref var s = ref e.StyleRef; s.BorderWidths.Left = w; s.Reading &= ~ReadingEdges.Border; return e; }

    /// <summary>Sets the border width on the right.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderR<T>(this T e, float w = 1) where T : IStyled { ref var s = ref e.StyleRef; s.BorderWidths.Right = w; s.Reading &= ~ReadingEdges.Border; return e; }

    /// <summary>Sets the border width where reading starts.</summary>
    /// <remarks>The left, or the right where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderS<T>(this T e, float w = 1) where T : IStyled { SetBorder(e, true, w); return e; }

    /// <summary>Sets the border width where reading ends.</summary>
    /// <remarks>The right, or the left where the tree reads from right to left (<c>ReadingDirection</c>).</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="w">The width, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderE<T>(this T e, float w = 1) where T : IStyled { SetBorder(e, false, w); return e; }

    static void SetSide(ref Edges edges, bool left, float v)
    {
        if (left)
        {
            edges.Left = v;
        }
        else
        {
            edges.Right = v;
        }
    }

    static void SetPadding<T>(T e, bool start, float v) where T : IStyled
    {
        bool left = start != e.IsRightToLeft;
        ref var s = ref e.Declare(left ? Declared.PaddingLeft : Declared.PaddingRight);
        SetSide(ref s.Padding, left, v);
        s.Reading |= ReadingEdges.Padding;
    }

    static void SetMargin<T>(T e, bool start, float v) where T : IStyled
    {
        bool left = start != e.IsRightToLeft;
        ref var s = ref e.Declare(left ? Declared.MarginLeft : Declared.MarginRight);
        SetSide(ref s.Margin, left, v);
        s.Reading |= ReadingEdges.Margin;
    }

    static void SetInset<T>(T e, bool start, float v) where T : IStyled
    {
        bool left = start != e.IsRightToLeft;
        ref var s = ref e.Declare(left ? Declared.InsetLeft : Declared.InsetRight);
        SetSide(ref s.Inset, left, v);
        s.Reading |= ReadingEdges.Inset;
    }

    static void SetBorder<T>(T e, bool start, float w) where T : IStyled
    {
        ref var s = ref e.StyleRef;
        SetSide(ref s.BorderWidths, start != e.IsRightToLeft, w);
        s.Reading |= ReadingEdges.Border;
    }

    static void SetBorderColor<T>(T e, bool start, Rgba c) where T : IStyled
    {
        bool left = start != e.IsRightToLeft;
        ref var s = ref e.Declare(left ? Declared.BorderLeftColor : Declared.BorderRightColor);
        if (left)
        {
            s.BorderLeftColor = c;
        }
        else
        {
            s.BorderRightColor = c;
        }

        s.Reading |= ReadingEdges.BorderColors;
    }

    /// <summary>Sets the border color on every side.</summary>
    /// <remarks>It replaces a color given to one side before it. One given after it, as with <see cref="BorderBColor{T}"/>, replaces it on that side.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderColor<T>(this T e, Rgba c) where T : IStyled
    {
        ref var s = ref e.Declare(Declared.BorderColors);
        s.BorderColor = c;
        s.ClearSideColors(BoxSides.All);
        return e;
    }

    /// <summary>Sets the color of the border's top side.</summary>
    /// <remarks>Two sides of different colors meet along the line from the box's outer corner to its inner one.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderTColor<T>(this T e, Rgba c) where T : IStyled { e.Declare(Declared.BorderTopColor).BorderTopColor = c; return e; }

    /// <summary>Sets the color of the border's right side.</summary>
    /// <remarks>Two sides of different colors meet along the line from the box's outer corner to its inner one.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderRColor<T>(this T e, Rgba c) where T : IStyled { e.Declare(Declared.BorderRightColor).BorderRightColor = c; return e; }

    /// <summary>Sets the color of the border's bottom side.</summary>
    /// <remarks>Two sides of different colors meet along the line from the box's outer corner to its inner one.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderBColor<T>(this T e, Rgba c) where T : IStyled { e.Declare(Declared.BorderBottomColor).BorderBottomColor = c; return e; }

    /// <summary>Sets the color of the border's left side.</summary>
    /// <remarks>Two sides of different colors meet along the line from the box's outer corner to its inner one.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderLColor<T>(this T e, Rgba c) where T : IStyled { e.Declare(Declared.BorderLeftColor).BorderLeftColor = c; return e; }

    /// <summary>Sets the color of the border's side where reading starts: the left, or the right where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderSColor<T>(this T e, Rgba c) where T : IStyled { SetBorderColor(e, true, c); return e; }

    /// <summary>Sets the color of the border's side where reading ends: the right, or the left where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T BorderEColor<T>(this T e, Rgba c) where T : IStyled { SetBorderColor(e, false, c); return e; }

    /// <summary>Rounds every corner by the same radius.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="r">The radius, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Rounded<T>(this T e, float r) where T : IStyled { e.StyleRef.CornerRadii = Corners.All(r); return e; }

    /// <summary>Rounds each corner by a radius of its own.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="r">The radius of each corner, in logical pixels.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Rounded<T>(this T e, Corners r) where T : IStyled { e.StyleRef.CornerRadii = r; return e; }

    /// <summary>Rounds the corners fully, into a pill or a circle.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T RoundedFull<T>(this T e) where T : IStyled { e.StyleRef.CornerRadii = Corners.All(9999); return e; }

    /// <summary>Sets how rounded corners turn, on the element and on everything in it that doesn't say otherwise.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="curve"><see cref="CSUI.CornerCurve.Continuous"/> for the corners of iOS and macOS.</param>
    /// <returns>The same element, for chaining.</returns>
    /// <remarks>
    /// Its borders, shadows, outline, clip, blur and glass follow. <see cref="Rounded{T}(T, float)"/> sets how round the
    /// corners are, and a pill or a circle stays one. A theme sets the curve for a whole window.
    /// </remarks>
    public static T CornerCurve<T>(this T e, CornerCurve curve) where T : IStyled { e.Declare(Declared.CornerCurve).CornerCurve = curve; return e; }

    /// <summary>Draws a shadow under the element, or inside it.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="s">The shadow, in place of any the element had.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Shadow<T>(this T e, BoxShadow s) where T : IStyled { e.StyleRef.Shadow = s; return e; }

    /// <summary>Draws several shadows under the element and inside it, or none.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="shadows">Up to <see cref="BoxShadows.MaxCount"/> shadows, the one drawn on top first, in place of any the element had.</param>
    /// <returns>The same element, for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="shadows"/> holds more than <see cref="BoxShadows.MaxCount"/> shadows.</exception>
    public static T Shadow<T>(this T e, params ReadOnlySpan<BoxShadow> shadows) where T : IStyled { e.StyleRef.Shadows = new(shadows); return e; }

    /// <summary>Draws a set of shadows kept together, such as a design system's elevation, under the element and inside it.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="shadows">The shadows, in place of any the element had.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Shadow<T>(this T e, BoxShadows shadows) where T : IStyled { e.StyleRef.Shadows = shadows; return e; }

    /// <summary>Draws a line around the outside of the element, away from its border.</summary>
    /// <remarks>See <see cref="Iodine.CSUI.Outline"/>.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="width">The line's width, in logical pixels.</param>
    /// <param name="offset">How far the line is from the border, in logical pixels; inside it, if negative.</param>
    /// <param name="color">The line's color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Outline<T>(this T e, float width, float offset, Rgba color) where T : IStyled { e.StyleRef.Outline = new(width, offset, color); return e; }

    /// <summary>Draws a small shadow under the element.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ShadowSm<T>(this T e) where T : IStyled { e.StyleRef.Shadow = new BoxShadow(Rgba.Black.WithAlpha(0.25f), new Point(0, 1), 3, 0); return e; }

    /// <summary>Draws a medium shadow under the element.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ShadowMd<T>(this T e) where T : IStyled { e.StyleRef.Shadow = new BoxShadow(Rgba.Black.WithAlpha(0.35f), new Point(0, 4), 12, 0); return e; }

    /// <summary>Draws a large shadow under the element.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T ShadowLg<T>(this T e) where T : IStyled { e.StyleRef.Shadow = new BoxShadow(Rgba.Black.WithAlpha(0.45f), new Point(0, 10), 30, 0); return e; }

    /// <summary>Sets the color of text in the element.</summary>
    /// <remarks>Text inside the element inherits it unless it sets its own.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="c">The color.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextColor<T>(this T e, Rgba c) where T : IStyled { e.Declare(Declared.TextColor).TextColor = c; return e; }

    /// <summary>Sets the font size of text in the element.</summary>
    /// <remarks>
    /// Text inside the element inherits it unless it sets its own. It is drawn larger for someone who asked for larger
    /// text, unless <see cref="FixedTextSize{T}(T, bool)"/> says otherwise.
    /// </remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="px">The font size, in logical pixels, where text has its usual size.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextSize<T>(this T e, float px) where T : IStyled { e.Declare(Declared.FontSize).FontSize = px; return e; }

    /// <summary>Keeps text in the element at its size, whatever text size the person asks for, or lets it follow again.</summary>
    /// <remarks>
    /// For text that has to fit something that doesn't grow, such as a number in a drawn dial. Text inside the element
    /// inherits it.
    /// </remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="isFixed"><see langword="true"/> to keep the size; <see langword="false"/> to follow the person's.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FixedTextSize<T>(this T e, bool isFixed = true) where T : IStyled { e.StyleRef.FixedTextSize = isFixed; return e; }

    /// <summary>Sets the font size of text in the element to 11 logical pixels.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextXs<T>(this T e) where T : IStyled { e.Declare(Declared.FontSize).FontSize = 11; return e; }

    /// <summary>Sets the font size of text in the element to 13 logical pixels.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextSm<T>(this T e) where T : IStyled { e.Declare(Declared.FontSize).FontSize = 13; return e; }

    /// <summary>Sets the font size of text in the element to 18 logical pixels.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextLg<T>(this T e) where T : IStyled { e.Declare(Declared.FontSize).FontSize = 18; return e; }

    /// <summary>Sets the font size of text in the element to 22 logical pixels.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextXl<T>(this T e) where T : IStyled { e.Declare(Declared.FontSize).FontSize = 22; return e; }

    /// <summary>Sets the font family of text in the element.</summary>
    /// <remarks>Text inside the element inherits it unless it sets its own.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="family">The font family.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Font<T>(this T e, FontFamily family) where T : IStyled { e.StyleRef.FontFamily = family; return e; }

    /// <summary>Sets text in the element in the system's monospace font.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FontMono<T>(this T e) where T : IStyled { e.StyleRef.FontFamily = FontFamily.Monospace; return e; }

    /// <summary>Sets text in the element in the system's serif font.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FontSerif<T>(this T e) where T : IStyled { e.StyleRef.FontFamily = FontFamily.Serif; return e; }

    /// <summary>Sets the font weight of text in the element.</summary>
    /// <remarks>Text inside the element inherits it unless it sets its own.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="weight">The weight.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Weight<T>(this T e, FontWeight weight) where T : IStyled { e.StyleRef.FontWeight = weight; return e; }

    /// <summary>Sets text in the element in the medium weight.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Medium<T>(this T e) where T : IStyled { e.StyleRef.FontWeight = FontWeight.Medium; return e; }

    /// <summary>Sets text in the element in the semibold weight.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T SemiBold<T>(this T e) where T : IStyled { e.StyleRef.FontWeight = FontWeight.SemiBold; return e; }

    /// <summary>Sets text in the element in the bold weight.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Bold<T>(this T e) where T : IStyled { e.StyleRef.FontWeight = FontWeight.Bold; return e; }

    /// <summary>Sets text in the element in italics, or upright again.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="italic"><see langword="true"/> for italics; <see langword="false"/> for upright text.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Italic<T>(this T e, bool italic = true) where T : IStyled { e.StyleRef.Italic = italic; return e; }

    /// <summary>Draws a line under text in the element, or takes it away again.</summary>
    /// <remarks>Text further down inherits it.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="underline"><see langword="true"/> for a line; <see langword="false"/> for none.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Underline<T>(this T e, bool underline = true) where T : IStyled { e.StyleRef.Underline = underline; return e; }

    /// <summary>Draws a line through text in the element, or takes it away again.</summary>
    /// <remarks>Text further down inherits it.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="strikethrough"><see langword="true"/> for a line; <see langword="false"/> for none.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Strikethrough<T>(this T e, bool strikethrough = true) where T : IStyled { e.StyleRef.Strikethrough = strikethrough; return e; }

    /// <summary>Sets the space added after each letter of text in the element, as a multiple of the font size.</summary>
    /// <remarks>
    /// It is 0 unless set: 0.05 suits small capitals, and -0.02 a large heading. Letters that join up, as Arabic's do,
    /// stay as they are, and ligatures such as "fi" come apart.
    /// </remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="letterSpacing">The space, as a multiple of the font size; less than 0 draws letters closer together.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Tracking<T>(this T e, float letterSpacing) where T : IStyled { e.StyleRef.LetterSpacing = letterSpacing; return e; }

    /// <summary>Sets which of the font's alternative shapes text in the element is drawn in.</summary>
    /// <remarks>Text further down inherits them, unless something nearer sets its own, which replaces them all.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="features">The features, or <see cref="Iodine.CSUI.FontFeatures.None"/> for the font's own choice.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T FontFeatures<T>(this T e, FontFeatures features) where T : IStyled { e.StyleRef.FontFeatures = features; return e; }

    /// <summary>Draws the figures of text in the element all equally wide.</summary>
    /// <remarks>
    /// Numbers then line up in columns, and one that changes, such as a clock, keeps its place. It is the same as
    /// <see cref="FontFeatures{T}"/> with <see cref="Iodine.CSUI.FontFeatures.TabularFigures"/>, so it replaces other features.
    /// </remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TabularNums<T>(this T e) where T : IStyled { e.StyleRef.FontFeatures = Iodine.CSUI.FontFeatures.TabularFigures; return e; }

    /// <summary>Sets the line height of text in the element, as a multiple of the font size.</summary>
    /// <remarks>It is 1.3 unless set.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="lineHeight">The line height, as a multiple of the font size.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Leading<T>(this T e, float lineHeight) where T : IStyled { e.StyleRef.LineHeight = lineHeight; return e; }

    /// <summary>Sets where text lines up in its box.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="align">Where text lines up.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextAlign<T>(this T e, TextAlign align) where T : IStyled { e.StyleRef.TextAlign = align; return e; }

    /// <summary>Centers text in its box.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextCenter<T>(this T e) where T : IStyled { e.StyleRef.TextAlign = Iodine.CSUI.TextAlign.Center; return e; }

    /// <summary>Lines text up with the end of its box.</summary>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T TextEnd<T>(this T e) where T : IStyled { e.StyleRef.TextAlign = Iodine.CSUI.TextAlign.End; return e; }

    /// <summary>Keeps text on one line.</summary>
    /// <remarks>Hard line breaks in the text still break it.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T NoWrap<T>(this T e) where T : IStyled { e.StyleRef.TextWrap = TextWrap.NoWrap; return e; }

    /// <summary>Shows at most a number of lines of text, the last ending in "…" if the text goes on.</summary>
    /// <remarks>In a row that is short of room it gives way first, down to nothing unless it has a <c>MinW</c>, where other text keeps its longest line.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <param name="lines">The most lines to show.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T LineClamp<T>(this T e, int lines) where T : IStyled
    {
        e.StyleRef.MaxLines = lines;
        e.StyleRef.TextOverflow = TextOverflow.Ellipsis;
        return e;
    }

    /// <summary>Keeps text on one line, ending in "…" where it doesn't fit its box.</summary>
    /// <remarks>In a row that is short of room it gives way first, down to nothing unless it has a <c>MinW</c>, where other text keeps its longest line.</remarks>
    /// <typeparam name="T">The type of the element to style.</typeparam>
    /// <param name="e">The element to style.</param>
    /// <returns>The same element, for chaining.</returns>
    public static T Truncate<T>(this T e) where T : IStyled
    {
        e.StyleRef.TextWrap = TextWrap.NoWrap;
        e.StyleRef.MaxLines = 1;
        e.StyleRef.TextOverflow = TextOverflow.Ellipsis;
        return e;
    }
}
