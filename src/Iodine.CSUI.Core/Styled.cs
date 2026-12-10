namespace Iodine.CSUI;

/// <summary>
/// Anything with a <see cref="Iodine.CSUI.Style"/>. Both prototypes' elements implement this so they share
/// one styling vocabulary (names follow GPUI's Tailwind-ish methods, in C# casing).
/// </summary>
public interface IStyled
{
    ref Style StyleRef { get; }
}

public static class StyledExtensions
{
    // ---------- flex ----------
    public static T Flex<T>(this T e) where T : IStyled { e.StyleRef.Direction = FlexDirection.Row; return e; }
    public static T FlexRow<T>(this T e) where T : IStyled { e.StyleRef.Direction = FlexDirection.Row; return e; }
    public static T FlexCol<T>(this T e) where T : IStyled { e.StyleRef.Direction = FlexDirection.Column; return e; }
    public static T FlexGrow<T>(this T e, float grow = 1) where T : IStyled { e.StyleRef.FlexGrow = grow; return e; }
    public static T FlexShrink<T>(this T e, float shrink = 1) where T : IStyled { e.StyleRef.FlexShrink = shrink; return e; }
    public static T FlexNone<T>(this T e) where T : IStyled { e.StyleRef.FlexGrow = 0; e.StyleRef.FlexShrink = 0; return e; }
    public static T FlexBasis<T>(this T e, Length basis) where T : IStyled { e.StyleRef.FlexBasis = basis; return e; }
    public static T Flex1<T>(this T e) where T : IStyled { e.StyleRef.FlexGrow = 1; e.StyleRef.FlexShrink = 1; e.StyleRef.FlexBasis = 0; return e; }
    /// <summary>Space between items, and between lines or grid tracks, on both axes.</summary>
    public static T Gap<T>(this T e, float gap) where T : IStyled { e.StyleRef.RowGap = gap; e.StyleRef.ColumnGap = gap; return e; }
    /// <summary>Space between columns.</summary>
    public static T GapX<T>(this T e, float gap) where T : IStyled { e.StyleRef.ColumnGap = gap; return e; }
    /// <summary>Space between rows.</summary>
    public static T GapY<T>(this T e, float gap) where T : IStyled { e.StyleRef.RowGap = gap; return e; }
    /// <summary>Start a new line when the next item does not fit.</summary>
    public static T FlexWrap<T>(this T e) where T : IStyled { e.StyleRef.Wrap = Iodine.CSUI.FlexWrap.Wrap; return e; }
    /// <summary>Wrap, stacking new lines before the first instead of after it.</summary>
    public static T FlexWrapReverse<T>(this T e) where T : IStyled { e.StyleRef.Wrap = Iodine.CSUI.FlexWrap.WrapReverse; return e; }
    public static T FlexNoWrap<T>(this T e) where T : IStyled { e.StyleRef.Wrap = Iodine.CSUI.FlexWrap.NoWrap; return e; }
    /// <summary>How wrapped lines, or grid rows, share spare cross space (stretched by default).</summary>
    public static T Content<T>(this T e, AlignContent align) where T : IStyled { e.StyleRef.AlignContent = align; return e; }
    public static T ContentStart<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.Start; return e; }
    public static T ContentCenter<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.Center; return e; }
    public static T ContentEnd<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.End; return e; }
    public static T ContentBetween<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.SpaceBetween; return e; }
    public static T ContentAround<T>(this T e) where T : IStyled { e.StyleRef.AlignContent = AlignContent.SpaceAround; return e; }
    public static T ItemsStart<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.Start; return e; }
    public static T ItemsCenter<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.Center; return e; }
    public static T ItemsEnd<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.End; return e; }
    public static T ItemsStretch<T>(this T e) where T : IStyled { e.StyleRef.AlignItems = Align.Stretch; return e; }
    public static T SelfStart<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.Start; return e; }
    public static T SelfCenter<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.Center; return e; }
    public static T SelfEnd<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.End; return e; }
    public static T SelfStretch<T>(this T e) where T : IStyled { e.StyleRef.AlignSelf = Align.Stretch; return e; }
    public static T JustifyStart<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.Start; return e; }
    public static T JustifyCenter<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.Center; return e; }
    public static T JustifyEnd<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.End; return e; }
    public static T JustifyBetween<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.SpaceBetween; return e; }
    public static T JustifyAround<T>(this T e) where T : IStyled { e.StyleRef.JustifyContent = Justify.SpaceAround; return e; }

    // ---------- grid ----------
    /// <summary>Lay children out in a grid (one auto-sized column until columns are given).</summary>
    public static T Grid<T>(this T e) where T : IStyled { e.StyleRef.Display = Display.Grid; return e; }
    /// <summary>A grid of <paramref name="count"/> equal columns (<c>repeat(count, minmax(0, 1fr))</c>).</summary>
    public static T GridCols<T>(this T e, int count) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Columns = GridTracks.Repeat(count, GridTrack.Fr(1)); return e; }
    public static T GridCols<T>(this T e, GridTracks columns) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Columns = columns; return e; }
    public static T GridCols<T>(this T e, params ReadOnlySpan<GridTrack> columns) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Columns = GridTracks.Of(columns); return e; }
    /// <summary>As many equal columns at least <paramref name="minWidth"/> wide as fit.</summary>
    public static T GridColsFill<T>(this T e, float minWidth) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Columns = GridTracks.Fill(minWidth); return e; }
    public static T GridRows<T>(this T e, int count) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Rows = GridTracks.Repeat(count, GridTrack.Fr(1)); return e; }
    public static T GridRows<T>(this T e, GridTracks rows) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Rows = rows; return e; }
    public static T GridRows<T>(this T e, params ReadOnlySpan<GridTrack> rows) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Rows = GridTracks.Of(rows); return e; }
    /// <summary>The size of rows past those listed (auto unless set).</summary>
    public static T AutoRows<T>(this T e, GridTrack size) where T : IStyled { e.StyleRef.AutoRows = size; return e; }
    /// <summary>Start in column line <paramref name="line"/> (1-based).</summary>
    public static T ColStart<T>(this T e, int line) where T : IStyled { e.StyleRef.GridColumn = new((short)line, e.StyleRef.GridColumn.Span); return e; }
    public static T ColSpan<T>(this T e, int span) where T : IStyled { e.StyleRef.GridColumn = e.StyleRef.GridColumn with { Span = (short)span }; return e; }
    /// <summary>Start in row line <paramref name="line"/> (1-based).</summary>
    public static T RowStart<T>(this T e, int line) where T : IStyled { e.StyleRef.GridRow = new((short)line, e.StyleRef.GridRow.Span); return e; }
    public static T RowSpan<T>(this T e, int span) where T : IStyled { e.StyleRef.GridRow = e.StyleRef.GridRow with { Span = (short)span }; return e; }
    /// <summary>Span the columns from the line named <paramref name="start"/> to the one named <paramref name="end"/> (or its span on): <c>.GridColumn("content-start", "content-end")</c>, or <c>.GridColumn("content")</c> for both.</summary>
    public static T GridColumn<T>(this T e, string start, string? end = null) where T : IStyled { e.StyleRef.GridColumn = GridPlacement.Lines(start, end ?? (start.EndsWith("-start", StringComparison.Ordinal) ? null : start), e.StyleRef.GridColumn.Span); return e; }
    /// <summary>Span the rows from the line named <paramref name="start"/> to the one named <paramref name="end"/> (or its span on).</summary>
    public static T GridRow<T>(this T e, string start, string? end = null) where T : IStyled { e.StyleRef.GridRow = GridPlacement.Lines(start, end ?? (start.EndsWith("-start", StringComparison.Ordinal) ? null : start), e.StyleRef.GridRow.Span); return e; }
    /// <summary>Go in the grid area named <paramref name="name"/> (<see cref="GridAreas"/>).</summary>
    public static T GridArea<T>(this T e, string name) where T : IStyled { e.StyleRef.GridColumn = GridPlacement.Area(name); e.StyleRef.GridRow = GridPlacement.Area(name); return e; }
    /// <summary>Make this a grid with named areas drawn as rows of cells: <c>.GridAreas("head head", "side main")</c>.</summary>
    public static T GridAreas<T>(this T e, params ReadOnlySpan<string> rows) where T : IStyled { e.StyleRef.Display = Display.Grid; e.StyleRef.Areas = Iodine.CSUI.GridAreas.Of(rows); return e; }
    /// <summary>Place items that do not say where they go in the first cells that fit, from the top, filling holes (CSS's <c>dense</c>).</summary>
    public static T GridDense<T>(this T e, bool dense = true) where T : IStyled { e.StyleRef.AutoFlow = dense ? GridAutoFlow.RowDense : GridAutoFlow.Row; return e; }
    /// <summary>Where grid items sit across their cells (stretched by default).</summary>
    public static T JustifyItems<T>(this T e, Align align) where T : IStyled { e.StyleRef.JustifyItems = align; return e; }
    public static T JustifySelf<T>(this T e, Align align) where T : IStyled { e.StyleRef.JustifySelf = align; return e; }
    /// <summary>Centre grid items in their cells on both axes.</summary>
    public static T PlaceItemsCenter<T>(this T e) where T : IStyled { e.StyleRef.JustifyItems = Align.Center; e.StyleRef.AlignItems = Align.Center; return e; }

    // ---------- size ----------
    /// <summary>Keep width over height at <paramref name="ratio"/>, working out whichever size is not given.</summary>
    public static T Aspect<T>(this T e, float ratio) where T : IStyled { e.StyleRef.AspectRatio = ratio; return e; }
    public static T AspectSquare<T>(this T e) where T : IStyled { e.StyleRef.AspectRatio = 1; return e; }
    public static T AspectVideo<T>(this T e) where T : IStyled { e.StyleRef.AspectRatio = 16f / 9f; return e; }
    public static T W<T>(this T e, Length w) where T : IStyled { e.StyleRef.Width = w; return e; }
    public static T H<T>(this T e, Length h) where T : IStyled { e.StyleRef.Height = h; return e; }
    public static T Size<T>(this T e, Length s) where T : IStyled { e.StyleRef.Width = s; e.StyleRef.Height = s; return e; }
    public static T WFull<T>(this T e) where T : IStyled { e.StyleRef.Width = Length.Full; return e; }
    public static T HFull<T>(this T e) where T : IStyled { e.StyleRef.Height = Length.Full; return e; }
    public static T SizeFull<T>(this T e) where T : IStyled { e.StyleRef.Width = Length.Full; e.StyleRef.Height = Length.Full; return e; }
    public static T MinW<T>(this T e, Length v) where T : IStyled { e.StyleRef.MinWidth = v; return e; }
    public static T MinH<T>(this T e, Length v) where T : IStyled { e.StyleRef.MinHeight = v; return e; }
    public static T MaxW<T>(this T e, Length v) where T : IStyled { e.StyleRef.MaxWidth = v; return e; }
    public static T MaxH<T>(this T e, Length v) where T : IStyled { e.StyleRef.MaxHeight = v; return e; }

    // ---------- spacing ----------
    public static T P<T>(this T e, float v) where T : IStyled { e.StyleRef.Padding = Edges.All(v); return e; }
    public static T Px<T>(this T e, float v) where T : IStyled { ref var p = ref e.StyleRef.Padding; p.Left = v; p.Right = v; return e; }
    public static T Py<T>(this T e, float v) where T : IStyled { ref var p = ref e.StyleRef.Padding; p.Top = v; p.Bottom = v; return e; }
    public static T Pt<T>(this T e, float v) where T : IStyled { e.StyleRef.Padding.Top = v; return e; }
    public static T Pb<T>(this T e, float v) where T : IStyled { e.StyleRef.Padding.Bottom = v; return e; }
    public static T Pl<T>(this T e, float v) where T : IStyled { e.StyleRef.Padding.Left = v; return e; }
    public static T Pr<T>(this T e, float v) where T : IStyled { e.StyleRef.Padding.Right = v; return e; }
    public static T M<T>(this T e, float v) where T : IStyled { e.StyleRef.Margin = Edges.All(v); return e; }
    public static T Mx<T>(this T e, float v) where T : IStyled { ref var m = ref e.StyleRef.Margin; m.Left = v; m.Right = v; return e; }
    public static T My<T>(this T e, float v) where T : IStyled { ref var m = ref e.StyleRef.Margin; m.Top = v; m.Bottom = v; return e; }

    // ---------- position / overflow ----------
    public static T Absolute<T>(this T e) where T : IStyled { e.StyleRef.Position = Position.Absolute; return e; }
    public static T Relative<T>(this T e) where T : IStyled { e.StyleRef.Position = Position.Relative; return e; }
    /// <summary>
    /// Place the box at its insets from the window's edges (<see cref="Top{T}"/>, <see cref="Left{T}"/>…), laid out against
    /// the window: neither the boxes around it nor the views scrolling it move it, and it takes no room among its siblings.
    /// Where it is in the tree still decides the Tab order, what assistive technology reads it after and which handlers a
    /// press on it reaches. With <c>Overlay</c> it also draws above everything, outside the clips around it.
    /// </summary>
    public static T Fixed<T>(this T e) where T : IStyled { e.StyleRef.Position = Position.Fixed; return e; }
    public static T Top<T>(this T e, float v) where T : IStyled { e.StyleRef.Inset.Top = v; return e; }
    public static T Left<T>(this T e, float v) where T : IStyled { e.StyleRef.Inset.Left = v; return e; }
    public static T Right<T>(this T e, float v) where T : IStyled { e.StyleRef.Inset.Right = v; return e; }
    public static T Bottom<T>(this T e, float v) where T : IStyled { e.StyleRef.Inset.Bottom = v; return e; }
    /// <summary>Lay the content out unshrunk, as a scroll container's is, and keep its extent: see <see cref="Style.MeasureContent"/>.</summary>
    public static T MeasureContent<T>(this T e) where T : IStyled { e.StyleRef.MeasureContent = true; return e; }
    public static T OverflowHidden<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Hidden; e.StyleRef.OverflowY = Overflow.Hidden; return e; }
    public static T OverflowYScroll<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Hidden; e.StyleRef.OverflowY = Overflow.Scroll; return e; }
    public static T OverflowXScroll<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Scroll; e.StyleRef.OverflowY = Overflow.Hidden; return e; }
    public static T OverflowScroll<T>(this T e) where T : IStyled { e.StyleRef.OverflowX = Overflow.Scroll; e.StyleRef.OverflowY = Overflow.Scroll; return e; }
    public static T Hidden<T>(this T e, bool hidden = true) where T : IStyled { e.StyleRef.Hidden = hidden; return e; }

    // ---------- paint ----------
    public static T Bg<T>(this T e, Rgba c) where T : IStyled { e.StyleRef.Background = c; return e; }
    /// <summary>Fill the background with a gradient (see <see cref="Gradient.Linear(float, ReadOnlySpan{Rgba})"/>).</summary>
    public static T Bg<T>(this T e, Gradient g) where T : IStyled { e.StyleRef.BackgroundGradient = g; return e; }
    public static T HoverBg<T>(this T e, Rgba c) where T : IStyled { e.StyleRef.HoverBackground = c; return e; }
    /// <summary>The pointer's shape while over the box.</summary>
    public static T Cursor<T>(this T e, CursorStyle c) where T : IStyled { e.StyleRef.Cursor = c; return e; }
    public static T Border<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths = Edges.All(w); return e; }
    public static T BorderB<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths.Bottom = w; return e; }
    public static T BorderT<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths.Top = w; return e; }
    public static T BorderL<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths.Left = w; return e; }
    public static T BorderR<T>(this T e, float w = 1) where T : IStyled { e.StyleRef.BorderWidths.Right = w; return e; }
    public static T BorderColor<T>(this T e, Rgba c) where T : IStyled { e.StyleRef.BorderColor = c; return e; }
    public static T Rounded<T>(this T e, float r) where T : IStyled { e.StyleRef.CornerRadii = Corners.All(r); return e; }
    public static T RoundedFull<T>(this T e) where T : IStyled { e.StyleRef.CornerRadii = Corners.All(9999); return e; }
    public static T Shadow<T>(this T e, BoxShadow s) where T : IStyled { e.StyleRef.Shadow = s; return e; }
    /// <summary>A line <paramref name="width"/> wide around the outside of the box, <paramref name="offset"/> away from its border.</summary>
    public static T Outline<T>(this T e, float width, float offset, Rgba color) where T : IStyled { e.StyleRef.Outline = new(width, offset, color); return e; }
    public static T ShadowSm<T>(this T e) where T : IStyled { e.StyleRef.Shadow = new BoxShadow(Rgba.Black.WithAlpha(0.25f), new Point(0, 1), 3, 0); return e; }
    public static T ShadowMd<T>(this T e) where T : IStyled { e.StyleRef.Shadow = new BoxShadow(Rgba.Black.WithAlpha(0.35f), new Point(0, 4), 12, 0); return e; }
    public static T ShadowLg<T>(this T e) where T : IStyled { e.StyleRef.Shadow = new BoxShadow(Rgba.Black.WithAlpha(0.45f), new Point(0, 10), 30, 0); return e; }

    // ---------- text (inherited) ----------
    public static T TextColor<T>(this T e, Rgba c) where T : IStyled { e.StyleRef.TextColor = c; return e; }
    public static T TextSize<T>(this T e, float px) where T : IStyled { e.StyleRef.FontSize = px; return e; }
    public static T TextXs<T>(this T e) where T : IStyled { e.StyleRef.FontSize = 11; return e; }
    public static T TextSm<T>(this T e) where T : IStyled { e.StyleRef.FontSize = 13; return e; }
    public static T TextLg<T>(this T e) where T : IStyled { e.StyleRef.FontSize = 18; return e; }
    public static T TextXl<T>(this T e) where T : IStyled { e.StyleRef.FontSize = 22; return e; }

    public static T Font<T>(this T e, FontFamily family) where T : IStyled { e.StyleRef.FontFamily = family; return e; }
    public static T FontMono<T>(this T e) where T : IStyled { e.StyleRef.FontFamily = FontFamily.Monospace; return e; }
    public static T FontSerif<T>(this T e) where T : IStyled { e.StyleRef.FontFamily = FontFamily.Serif; return e; }
    public static T Weight<T>(this T e, FontWeight weight) where T : IStyled { e.StyleRef.FontWeight = weight; return e; }
    public static T Medium<T>(this T e) where T : IStyled { e.StyleRef.FontWeight = FontWeight.Medium; return e; }
    public static T SemiBold<T>(this T e) where T : IStyled { e.StyleRef.FontWeight = FontWeight.SemiBold; return e; }
    public static T Bold<T>(this T e) where T : IStyled { e.StyleRef.FontWeight = FontWeight.Bold; return e; }
    public static T Italic<T>(this T e, bool italic = true) where T : IStyled { e.StyleRef.Italic = italic; return e; }
    /// <summary>Line height as a multiple of the font size (1.3 unless set).</summary>
    public static T Leading<T>(this T e, float lineHeight) where T : IStyled { e.StyleRef.LineHeight = lineHeight; return e; }
    public static T TextAlign<T>(this T e, TextAlign align) where T : IStyled { e.StyleRef.TextAlign = align; return e; }
    public static T TextCenter<T>(this T e) where T : IStyled { e.StyleRef.TextAlign = Iodine.CSUI.TextAlign.Center; return e; }
    public static T TextEnd<T>(this T e) where T : IStyled { e.StyleRef.TextAlign = Iodine.CSUI.TextAlign.End; return e; }
    /// <summary>Keep text on one line (hard line breaks in it still break it).</summary>
    public static T NoWrap<T>(this T e) where T : IStyled { e.StyleRef.TextWrap = TextWrap.NoWrap; return e; }
    /// <summary>Show at most <paramref name="lines"/> lines, the last ending in "…" if the text goes on.</summary>
    public static T LineClamp<T>(this T e, int lines) where T : IStyled
    {
        e.StyleRef.MaxLines = lines;
        e.StyleRef.TextOverflow = TextOverflow.Ellipsis;
        return e;
    }
    /// <summary>One line, ending in "…" where it does not fit its box.</summary>
    public static T Truncate<T>(this T e) where T : IStyled
    {
        e.StyleRef.TextWrap = TextWrap.NoWrap;
        e.StyleRef.MaxLines = 1;
        e.StyleRef.TextOverflow = TextOverflow.Ellipsis;
        return e;
    }
}
