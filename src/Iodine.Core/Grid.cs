using System.Buffers;

namespace Iodine;

/// <summary>How one end of a grid track's size is given.</summary>
public enum TrackSizing : byte
{
    /// <summary>From content: as a minimum, the narrowest the items fit; as a maximum, their natural size.</summary>
    Auto,
    Px,
    /// <summary>A fraction of the grid's content box (auto while that is unknown).</summary>
    Percent,
    /// <summary>A share of the space the other tracks leave (as a maximum only).</summary>
    Fr,
}

/// <summary>
/// One grid track's size, as CSS's <c>minmax(min, max)</c>: it is never smaller than its minimum and grows
/// toward its maximum. <see cref="Fr"/> is <c>minmax(0, n fr)</c>, so wide content does not widen a share
/// (as Tailwind's <c>grid-cols-3</c>); use <see cref="MinMax"/> with <see cref="Auto"/> for CSS's plain <c>1fr</c>.
/// </summary>
public readonly record struct GridTrack(TrackSizing MinKind, float Min, TrackSizing MaxKind, float Max)
{
    /// <summary>Sized to its items: at least their narrowest, at most their natural size.</summary>
    public static GridTrack Auto => default;
    public static GridTrack Px(float px) => new(TrackSizing.Px, px, TrackSizing.Px, px);
    /// <summary>A fraction (0 to 1) of the grid's content box.</summary>
    public static GridTrack Percent(float fraction) => new(TrackSizing.Percent, fraction, TrackSizing.Percent, fraction);
    /// <summary>A share of the space left: <c>minmax(0, n fr)</c>.</summary>
    public static GridTrack Fr(float fr = 1) => new(TrackSizing.Px, 0, TrackSizing.Fr, fr);
    /// <summary>The minimum of <paramref name="min"/> and the maximum of <paramref name="max"/>.</summary>
    public static GridTrack MinMax(GridTrack min, GridTrack max) =>
        new(min.MinKind == TrackSizing.Fr ? TrackSizing.Auto : min.MinKind, min.Min, max.MaxKind, max.Max);
    public static implicit operator GridTrack(float px) => Px(px);
}

/// <summary>
/// A grid's list of column or row tracks. Lists are stored once per process and a style holds only a
/// number naming one, so styles stay free of references and equal lists compare equal.
/// </summary>
public readonly struct GridTracks : IEquatable<GridTracks>
{
    readonly int _id;
    GridTracks(int id) => _id = id;

    public bool Equals(GridTracks other) => _id == other._id;
    public override bool Equals(object? obj) => obj is GridTracks o && Equals(o);
    public override int GetHashCode() => _id;
    public static bool operator ==(GridTracks a, GridTracks b) => a._id == b._id;
    public static bool operator !=(GridTracks a, GridTracks b) => a._id != b._id;

    /// <summary>No tracks: a grid with no columns listed has one, sized to its items.</summary>
    public static GridTracks None => default;

    public static GridTracks Of(params ReadOnlySpan<GridTrack> tracks) => Intern(tracks, fill: false);

    /// <summary><paramref name="count"/> tracks of one size (<c>repeat(count, track)</c>).</summary>
    public static GridTracks Repeat(int count, GridTrack track)
    {
        Span<GridTrack> span = count <= 64 ? stackalloc GridTrack[count] : new GridTrack[count];
        span.Fill(track);
        return Intern(span, fill: false);
    }

    /// <summary>
    /// As many tracks of <paramref name="track"/> as fit (<c>repeat(auto-fill, track)</c>), counted from its
    /// minimum (a px or percent minimum, else its maximum), and at least one.
    /// </summary>
    public static GridTracks Fill(GridTrack track) => Intern([track], fill: true);

    /// <summary>As many equal columns at least <paramref name="minPx"/> wide as fit: <c>repeat(auto-fill, minmax(min, 1fr))</c>.</summary>
    public static GridTracks Fill(float minPx) => Fill(GridTrack.MinMax(GridTrack.Px(minPx), GridTrack.Fr(1)));

    public bool IsNone => _id == 0;
    /// <summary>Whether the list repeats its one track as many times as fit.</summary>
    public bool IsFill => s_entries[_id].Fill;
    public ReadOnlySpan<GridTrack> Tracks => s_entries[_id].Tracks;

    readonly record struct Entry(GridTrack[] Tracks, bool Fill);

    // Read without a lock: an entry never changes, and a new one is published by replacing the whole array.
    static volatile Entry[] s_entries = [new Entry([], false)];
    static readonly Dictionary<string, int> s_ids = new();

    static GridTracks Intern(ReadOnlySpan<GridTrack> tracks, bool fill)
    {
        if (tracks.Length == 0 && !fill) return None;
        var key = new System.Text.StringBuilder(tracks.Length * 12).Append(fill ? 'F' : 'L');
        foreach (var t in tracks)
            key.Append((int)t.MinKind).Append(':').Append(BitConverter.SingleToInt32Bits(t.Min)).Append(':')
               .Append((int)t.MaxKind).Append(':').Append(BitConverter.SingleToInt32Bits(t.Max)).Append(';');
        string k = key.ToString();
        lock (s_ids)
        {
            if (s_ids.TryGetValue(k, out int id)) return new GridTracks(id);
            var old = s_entries;
            var grown = new Entry[old.Length + 1];
            old.CopyTo(grown, 0);
            grown[old.Length] = new Entry(tracks.ToArray(), fill);
            s_entries = grown;
            s_ids[k] = old.Length;
            return new GridTracks(old.Length);
        }
    }
}

/// <summary>Where a grid item sits on one axis: its first line (1-based; 0 places it automatically) and how many tracks it spans.</summary>
public readonly record struct GridPlacement(short Start, short Span)
{
    public static GridPlacement Auto => default;
    internal int Tracks => Span < 1 ? 1 : Span;
}

/// <summary>
/// A subset of CSS grid. Tracks are px, percent, fr or auto, or a min-max pair of those, and a column list
/// may repeat to fill the width. Items go where they say or are placed in reading order, row by row, into
/// the first free cells that fit them (CSS's sparse <c>grid-auto-flow: row</c>). Rows past the listed ones
/// take <see cref="Style.AutoRows"/>. Items are stretched to their cells unless they align otherwise.
/// <para>Simplified against CSS: auto tracks grow equally (not by how far each is from its limit); spanning
/// items widen only the auto tracks they cross; extra columns past the list are auto; and only
/// <see cref="Style.AlignContent"/> stretches auto tracks (rows), not <see cref="Style.JustifyContent"/>.</para>
/// </summary>
public static class GridLayout
{
    struct Item
    {
        public int Node;
        public int Col, ColSpan, Row, RowSpan;
        public float MarginL, MarginR, MarginT, MarginB;
        public Align AlignX, AlignY;
    }

    struct Track
    {
        public float Base, Limit, Fr, Pos;
        public bool MinAuto, MaxAuto;
    }

    internal static (float, float) Layout(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform)
    {
        ref readonly var st = ref t.StyleOf(id);
        FlexLayout.OwnSize(st, kw, kh, aw, ah, useRatio: true, out float w, out float h);
        if (st.AspectRatio > 0 && float.IsNaN(w) && float.IsNaN(h))
        {
            // Neither size is known: the content gives the width and the ratio the height.
            (w, _) = Body(t, id, float.NaN, float.NaN, aw, ah, perform: false);
            h = w / st.AspectRatio;
        }
        return Body(t, id, w, h, aw, ah, perform);
    }

    /// <summary>Lay out a grid whose own border-box size is <paramref name="w"/> by <paramref name="h"/>, NaN where it comes from content.</summary>
    static (float, float) Body(LayoutTree t, int id, float w, float h, float aw, float ah, bool perform)
    {
        var nodes = t.Nodes;
        ref readonly var st = ref t.StyleOf(id);
        float minW = FlexLayout.ResolveOr(st.MinWidth, aw, 0), maxW = FlexLayout.ResolveOr(st.MaxWidth, aw, float.PositiveInfinity);
        float minH = FlexLayout.ResolveOr(st.MinHeight, ah, 0), maxH = FlexLayout.ResolveOr(st.MaxHeight, ah, float.PositiveInfinity);
        if (!float.IsNaN(w)) w = FlexLayout.Clamp(w, minW, maxW);
        if (!float.IsNaN(h)) h = FlexLayout.Clamp(h, minH, maxH);

        var pad = st.Padding;
        var bor = st.BorderWidths;
        float pbW = pad.Horizontal + bor.Horizontal, pbH = pad.Vertical + bor.Vertical;
        float innerW = float.IsNaN(w) ? float.NaN : MathF.Max(0, w - pbW);
        float innerH = float.IsNaN(h) ? float.NaN : MathF.Max(0, h - pbH);
        float availW = !float.IsNaN(innerW) ? innerW : aw - pbW;
        float availH = !float.IsNaN(innerH) ? innerH : ah - pbH;
        if (st.OverflowX == Overflow.Scroll) { availW = float.PositiveInfinity; innerW = float.NaN; }
        if (st.OverflowY == Overflow.Scroll) { availH = float.PositiveInfinity; innerH = float.NaN; }
        float colGap = st.ColumnGap, rowGap = st.RowGap;

        // Columns listed, or as many of the fill track as fit.
        var colList = st.Columns.Tracks;
        var rowList = st.Rows.Tracks;
        int listedCols = colList.Length;
        if (st.Columns.IsFill)
        {
            var track = colList[0];
            float space = !float.IsNaN(innerW) ? innerW : MathF.Min(maxW - pbW, availW);
            float size = Fixed(track.MinKind, track.Min, innerW);
            if (float.IsNaN(size) || size <= 0) size = Fixed(track.MaxKind, track.Max, innerW);
            listedCols = float.IsFinite(space) && size > 0 ? Math.Max(1, (int)((space + colGap) / (size + colGap) + 1e-4f)) : 1;
        }

        int count = nodes[id].ChildCount;
        var items = count <= 0 ? Array.Empty<Item>() : ArrayPool<Item>.Shared.Rent(count);
        bool[]? cells = null;
        Track[]? cols = null, rows = null;
        int ni = 0;
        try
        {
            // ---- the items and the columns they need
            int colCount = Math.Max(1, listedCols);
            for (int c = nodes[id].FirstChild; c != 0; c = nodes[c].NextSibling)
            {
                ref readonly var cs = ref t.StyleOf(c);
                if (cs.Hidden || cs.Position == Position.Absolute) continue;
                ref var it = ref items[ni++];
                it.Node = c;
                it.ColSpan = cs.GridColumn.Tracks;
                it.RowSpan = cs.GridRow.Tracks;
                it.Col = cs.GridColumn.Start > 0 ? cs.GridColumn.Start - 1 : -1;
                it.Row = cs.GridRow.Start > 0 ? cs.GridRow.Start - 1 : -1;
                it.MarginL = cs.Margin.Left; it.MarginR = cs.Margin.Right;
                it.MarginT = cs.Margin.Top; it.MarginB = cs.Margin.Bottom;
                it.AlignX = cs.JustifySelf ?? st.JustifyItems;
                it.AlignY = cs.AlignSelf ?? st.AlignItems;
                colCount = Math.Max(colCount, it.Col >= 0 ? it.Col + it.ColSpan : it.ColSpan);
            }

            // ---- placement: items with a row first, then the rest in order from a cursor
            int rowCap = Math.Max(4, rowList.Length + 1), rowCount = rowList.Length;
            cells = ArrayPool<bool>.Shared.Rent(colCount * rowCap);
            Array.Clear(cells, 0, colCount * rowCap);
            for (int pass = 0; pass < 2; pass++)
            {
                int curRow = 0, curCol = 0;
                for (int i = 0; i < ni; i++)
                {
                    ref var it = ref items[i];
                    if ((it.Row >= 0) != (pass == 0)) continue;
                    if (it.Row >= 0)
                    {
                        if (it.Col < 0)
                        {
                            it.Col = 0;
                            while (it.Col + it.ColSpan <= colCount && !Fits(cells, colCount, rowCap, it.Row, it.Col, it.RowSpan, it.ColSpan)) it.Col++;
                            if (it.Col + it.ColSpan > colCount) it.Col = 0;   // no room in its row: overlap rather than grow
                        }
                    }
                    else if (it.Col >= 0)
                    {
                        if (it.Col < curCol) curRow++;
                        int r = curRow;
                        while (!Fits(cells, colCount, rowCap, r, it.Col, it.RowSpan, it.ColSpan)) r++;
                        it.Row = r;
                        curRow = r;
                        curCol = it.Col + it.ColSpan;
                    }
                    else
                    {
                        while (true)
                        {
                            if (curCol + it.ColSpan > colCount) { curRow++; curCol = 0; continue; }
                            if (Fits(cells, colCount, rowCap, curRow, curCol, it.RowSpan, it.ColSpan)) break;
                            curCol++;
                        }
                        it.Row = curRow;
                        it.Col = curCol;
                        curCol += it.ColSpan;
                    }
                    int end = it.Row + it.RowSpan;
                    if (end > rowCap)
                    {
                        int cap = Math.Max(end, rowCap * 2);
                        var grown = ArrayPool<bool>.Shared.Rent(colCount * cap);
                        Array.Copy(cells, grown, colCount * rowCap);
                        Array.Clear(grown, colCount * rowCap, colCount * (cap - rowCap));
                        ArrayPool<bool>.Shared.Return(cells);
                        cells = grown;
                        rowCap = cap;
                    }
                    for (int r = it.Row; r < end; r++)
                        for (int cc = it.Col; cc < it.Col + it.ColSpan && cc < colCount; cc++) cells[r * colCount + cc] = true;
                    rowCount = Math.Max(rowCount, end);
                }
            }
            rowCount = Math.Max(rowCount, 1);

            // ---- columns, then rows from the columns' widths
            cols = ArrayPool<Track>.Shared.Rent(colCount);
            rows = ArrayPool<Track>.Shared.Rent(rowCount);
            for (int c = 0; c < colCount; c++)
                cols[c] = Init(c < listedCols ? (st.Columns.IsFill ? colList[0] : colList[c]) : GridTrack.Auto, innerW);
            for (int r = 0; r < rowCount; r++)
                rows[r] = Init(r < rowList.Length ? rowList[r] : st.AutoRows, innerH);
            SizeTracks(t, items, ni, cols, colCount, colGap, innerW, availH, columns: true, stretch: false);
            SizeTracks(t, items, ni, rows, rowCount, rowGap, innerH, availH, columns: false, cols, colGap, stretch: st.AlignContent == AlignContent.Stretch);

            float sumCols = colGap * (colCount - 1), sumRows = rowGap * (rowCount - 1);
            for (int c = 0; c < colCount; c++) sumCols += cols[c].Base;
            for (int r = 0; r < rowCount; r++) sumRows += rows[r].Base;
            float outW = !float.IsNaN(w) ? w : FlexLayout.Clamp(sumCols, MathF.Max(0, minW - pbW), maxW - pbW) + pbW;
            float outH = !float.IsNaN(h) ? h : FlexLayout.Clamp(sumRows, MathF.Max(0, minH - pbH), maxH - pbH) + pbH;
            if (!perform) return (outW, outH);

            // ---- the tracks' positions, with the spare space shared as the content alignment says
            float spaceW = outW - pbW, spaceH = outH - pbH;
            PlaceTracks(cols, colCount, colGap, spaceW - sumCols, pad.Left + bor.Left, st.JustifyContent switch
            {
                Justify.Center => AlignContent.Center,
                Justify.End => AlignContent.End,
                Justify.SpaceBetween => AlignContent.SpaceBetween,
                Justify.SpaceAround => AlignContent.SpaceAround,
                _ => AlignContent.Start,
            });
            PlaceTracks(rows, rowCount, rowGap, spaceH - sumRows, pad.Top + bor.Top, st.AlignContent);

            // ---- the items in their areas
            var inks = t.Ink;
            bool gather = inks != null && !st.ClipsContent;
            var ink = inks != null ? FlexLayout.OwnInk(st, outW, outH) : default;
            float contentR = 0, contentB = 0;
            for (int i = 0; i < ni; i++)
            {
                ref var it = ref items[i];
                var (ax, aW) = Area(cols, it.Col, it.ColSpan, colCount, colGap);
                var (ay, aH) = Area(rows, it.Row, it.RowSpan, rowCount, rowGap);
                float mx = it.MarginL + it.MarginR, my = it.MarginT + it.MarginB;
                // Stretched to the area where its size is auto, but where it has an aspect ratio, only on the
                // axis that ratio does not derive from the other.
                ref readonly var cs = ref t.StyleOf(it.Node);
                bool ratio = cs.AspectRatio > 0;
                float kw = it.AlignX == Align.Stretch && cs.Width.IsAuto && !(ratio && !cs.Height.IsAuto) ? MathF.Max(0, aW - mx) : float.NaN;
                float kh = it.AlignY == Align.Stretch && cs.Height.IsAuto && !(ratio && !float.IsNaN(kw)) ? MathF.Max(0, aH - my) : float.NaN;
                var (cw, ch) = FlexLayout.Layout(t, it.Node, kw, kh, MathF.Max(0, aW - mx), MathF.Max(0, aH - my), true);
                ref var b = ref nodes[it.Node].Box;
                b.Width = cw; b.Height = ch;
                b.X = ax + it.MarginL + it.AlignX switch { Align.Center => (aW - mx - cw) / 2, Align.End => aW - mx - cw, _ => 0 };
                b.Y = ay + it.MarginT + it.AlignY switch { Align.Center => (aH - my - ch) / 2, Align.End => aH - my - ch, _ => 0 };
                if (gather) ink = ink.Union(inks![it.Node].Offset(new Point(b.X, b.Y)));
                contentR = MathF.Max(contentR, b.X + cw + it.MarginR);
                contentB = MathF.Max(contentB, b.Y + ch + it.MarginB);
            }
            if (ni == 0) { contentR = pad.Left + bor.Left; contentB = pad.Top + bor.Top; }
            if (LayoutTree.IsScrollContainer(st))
                t.SetContentSize(id, new Size(contentR + pad.Right + bor.Right, contentB + pad.Bottom + bor.Bottom));

            FlexLayout.PlaceAbsolute(t, id, st, outW, outH, gather, ref ink);
            if (inks != null) inks[id] = ink;
            return (outW, outH);
        }
        finally
        {
            if (count > 0) ArrayPool<Item>.Shared.Return(items);
            if (cells != null) ArrayPool<bool>.Shared.Return(cells);
            if (cols != null) ArrayPool<Track>.Shared.Return(cols);
            if (rows != null) ArrayPool<Track>.Shared.Return(rows);
        }
    }

    static bool Fits(bool[] cells, int cols, int rowCap, int row, int col, int rowSpan, int colSpan)
    {
        if (col + colSpan > cols) return false;
        for (int r = row; r < row + rowSpan && r < rowCap; r++)
            for (int c = col; c < col + colSpan; c++)
                if (cells[r * cols + c]) return false;
        return true;
    }

    /// <summary>A px or percent size, NaN for anything else or a percent of an unknown size.</summary>
    static float Fixed(TrackSizing kind, float value, float basis) => kind switch
    {
        TrackSizing.Px => value,
        TrackSizing.Percent => float.IsNaN(basis) ? float.NaN : value * basis,
        _ => float.NaN,
    };

    static Track Init(GridTrack g, float basis)
    {
        var tr = new Track();
        float min = Fixed(g.MinKind, g.Min, basis);
        if (float.IsNaN(min)) { tr.Base = 0; tr.MinAuto = true; }
        else tr.Base = min;
        if (g.MaxKind == TrackSizing.Fr) { tr.Fr = MathF.Max(0, g.Max); tr.Limit = float.PositiveInfinity; }
        else
        {
            float max = Fixed(g.MaxKind, g.Max, basis);
            if (float.IsNaN(max)) { tr.Limit = float.PositiveInfinity; tr.MaxAuto = true; }
            else tr.Limit = MathF.Max(max, tr.Base);
        }
        return tr;
    }

    /// <summary>
    /// Size one axis's tracks (CSS's track sizing, simplified): content sets intrinsic minimums and maximums,
    /// tracks grow toward their maximums while there is room, fr tracks share what is left, and with
    /// <paramref name="stretch"/> auto tracks share anything still spare. Results are in each track's Base.
    /// </summary>
    static void SizeTracks(LayoutTree t, Item[] items, int ni, Track[] tracks, int n, float gap, float space, float availOther,
        bool columns, Track[]? colTracks = null, float colGap = 0, bool stretch = false)
    {
        bool intrinsic = false, anyFr = false;
        for (int k = 0; k < n; k++)
        {
            intrinsic |= tracks[k].MinAuto || tracks[k].MaxAuto;
            anyFr |= tracks[k].Fr > 0;
        }
        bool indefinite = float.IsNaN(space);
        // Track maximums from content: what the items in them need at their natural size.
        float[]? rentedContent = n > 128 ? ArrayPool<float>.Shared.Rent(n) : null;
        bool[]? rentedFixed = null;
        Span<float> content = rentedContent != null ? rentedContent.AsSpan(0, n) : stackalloc float[n];
        content.Clear();
        try
        {
        if (intrinsic || (anyFr && indefinite))
        {
            for (int pass = 0; pass < 2; pass++)   // single-track items, then those spanning several
            {
                for (int i = 0; i < ni; i++)
                {
                    ref var it = ref items[i];
                    int start = columns ? it.Col : it.Row, span = columns ? it.ColSpan : it.RowSpan;
                    if ((span == 1) != (pass == 0) || start >= n) continue;
                    span = Math.Min(span, n - start);
                    bool needed = false;
                    for (int k = start; k < start + span; k++)
                        needed |= tracks[k].MinAuto || tracks[k].MaxAuto || (tracks[k].Fr > 0 && indefinite);
                    if (!needed) continue;
                    Contributions(t, ref it, columns, colTracks, colGap, availOther, out float minC, out float maxC);
                    if (span == 1)
                    {
                        ref var tr = ref tracks[start];
                        if (tr.MinAuto) tr.Base = MathF.Max(tr.Base, minC);
                        content[start] = MathF.Max(content[start], maxC);
                        continue;
                    }
                    // Spanning: what the spanned tracks lack goes equally to those sized by content.
                    float have = gap * (span - 1), haveMax = gap * (span - 1);
                    int autos = 0;
                    for (int k = start; k < start + span; k++)
                    {
                        have += tracks[k].Base;
                        haveMax += MathF.Max(tracks[k].Base, tracks[k].MaxAuto ? content[k] : float.IsFinite(tracks[k].Limit) ? tracks[k].Limit : 0);
                        if (tracks[k].MinAuto || tracks[k].MaxAuto) autos++;
                    }
                    if (autos == 0) continue;
                    float addMin = MathF.Max(0, minC - have) / autos, addMax = MathF.Max(0, maxC - haveMax) / autos;
                    for (int k = start; k < start + span; k++)
                    {
                        ref var tr = ref tracks[k];
                        if (!tr.MinAuto && !tr.MaxAuto) continue;
                        if (tr.MinAuto) tr.Base += addMin;
                        content[k] = MathF.Max(content[k], MathF.Max(tr.Base, content[k] + addMax));
                    }
                }
            }
        }
        for (int k = 0; k < n; k++)
        {
            ref var tr = ref tracks[k];
            if (tr.MaxAuto) tr.Limit = MathF.Max(tr.Base, content[k]);
        }

        // Grow non-flexible tracks toward their maximums: all the way when the space is unknown (they take
        // their natural sizes), else equally while there is room.
        float used = gap * (n - 1);
        for (int k = 0; k < n; k++) used += tracks[k].Base;
        if (indefinite)
        {
            for (int k = 0; k < n; k++)
                if (tracks[k].Fr == 0 && float.IsFinite(tracks[k].Limit)) tracks[k].Base = tracks[k].Limit;
        }
        else
        {
            float free = space - used;
            for (int round = 0; round < n && free > 0.001f; round++)
            {
                int growing = 0;
                for (int k = 0; k < n; k++) if (tracks[k].Fr == 0 && tracks[k].Limit > tracks[k].Base) growing++;
                if (growing == 0) break;
                float share = free / growing;
                for (int k = 0; k < n; k++)
                {
                    ref var tr = ref tracks[k];
                    if (tr.Fr != 0 || tr.Limit <= tr.Base) continue;
                    float add = MathF.Min(share, tr.Limit - tr.Base);
                    tr.Base += add;
                    free -= add;
                }
            }
        }

        // Fr tracks share what is left, each never below its minimum; with no space given, each takes the
        // size that fits its content at the largest share any of them needs.
        if (anyFr)
        {
            float frSize;
            if (indefinite)
            {
                frSize = 0;
                for (int k = 0; k < n; k++)
                    if (tracks[k].Fr > 0) frSize = MathF.Max(frSize, MathF.Max(tracks[k].Base, content[k]) / MathF.Max(tracks[k].Fr, 1));
            }
            else
            {
                float left = space - gap * (n - 1), sumFr = 0;
                for (int k = 0; k < n; k++)
                {
                    if (tracks[k].Fr > 0) sumFr += tracks[k].Fr;
                    else left -= tracks[k].Base;
                }
                // A track whose minimum exceeds its share keeps its minimum and drops out of the sharing.
                if (n > 128) rentedFixed = ArrayPool<bool>.Shared.Rent(n);
                Span<bool> fixedFr = rentedFixed != null ? rentedFixed.AsSpan(0, n) : stackalloc bool[n];
                fixedFr.Clear();
                frSize = 0;
                for (int round = 0; round <= n; round++)
                {
                    frSize = sumFr > 0 ? MathF.Max(0, left) / MathF.Max(sumFr, 1) : 0;
                    bool changed = false;
                    for (int k = 0; k < n; k++)
                    {
                        if (tracks[k].Fr == 0 || fixedFr[k] || tracks[k].Base <= tracks[k].Fr * frSize) continue;
                        fixedFr[k] = true;
                        sumFr -= tracks[k].Fr;
                        left -= tracks[k].Base;
                        changed = true;
                    }
                    if (!changed) break;
                }
            }
            for (int k = 0; k < n; k++)
                if (tracks[k].Fr > 0) tracks[k].Base = MathF.Max(tracks[k].Base, tracks[k].Fr * frSize);
        }

        // Stretch auto tracks into what is still spare.
        if (stretch && !indefinite)
        {
            float total = gap * (n - 1);
            int autos = 0;
            for (int k = 0; k < n; k++)
            {
                total += tracks[k].Base;
                if (tracks[k].MaxAuto) autos++;
            }
            if (autos > 0 && space > total)
                for (int k = 0; k < n; k++)
                    if (tracks[k].MaxAuto) tracks[k].Base += (space - total) / autos;
        }
        }
        finally
        {
            if (rentedContent != null) ArrayPool<float>.Shared.Return(rentedContent);
            if (rentedFixed != null) ArrayPool<bool>.Shared.Return(rentedFixed);
        }
    }

    /// <summary>
    /// An item's smallest and natural size on one axis, margins included. Across columns: laid out with no
    /// room (so text wraps at every chance) and with unlimited room. Down rows: its height at the width of the
    /// columns it spans (both the same).
    /// </summary>
    static void Contributions(LayoutTree t, ref Item it, bool columns, Track[]? cols, float colGap, float availH, out float min, out float max)
    {
        ref readonly var cs = ref t.StyleOf(it.Node);
        if (columns)
        {
            float mx = it.MarginL + it.MarginR;
            float fixedW = cs.Width.Kind == LengthKind.Px ? cs.Width.Value : float.NaN;
            if (!float.IsNaN(fixedW)) { min = max = fixedW + mx; return; }
            min = FlexLayout.Layout(t, it.Node, float.NaN, float.NaN, 0, availH, false).Item1 + mx;
            max = FlexLayout.Layout(t, it.Node, float.NaN, float.NaN, float.PositiveInfinity, availH, false).Item1 + mx;
            if (max < min) max = min;
            return;
        }
        float my = it.MarginT + it.MarginB;
        float width = it.ColSpan > 1 ? colGap * (it.ColSpan - 1) : 0;
        for (int c = it.Col; c < it.Col + it.ColSpan; c++) width += cols![c].Base;
        width = MathF.Max(0, width - it.MarginL - it.MarginR);
        float kw = it.AlignX == Align.Stretch && cs.Width.IsAuto ? width : float.NaN;
        min = max = FlexLayout.Layout(t, it.Node, kw, float.NaN, width, float.PositiveInfinity, false).Item2 + my;
    }

    /// <summary>Lay tracks out from <paramref name="start"/>, sharing <paramref name="free"/> space as <paramref name="align"/> says.</summary>
    static void PlaceTracks(Track[] tracks, int n, float gap, float free, float start, AlignContent align)
    {
        float at = start, extra = 0;
        switch (align)
        {
            case AlignContent.Center: at += free / 2; break;
            case AlignContent.End: at += free; break;
            case AlignContent.SpaceBetween: if (free > 0 && n > 1) extra = free / (n - 1); break;
            case AlignContent.SpaceAround: if (free > 0) { extra = free / n; at += extra / 2; } break;
        }
        for (int k = 0; k < n; k++)
        {
            tracks[k].Pos = at;
            at += tracks[k].Base + gap + extra;
        }
    }

    /// <summary>The start and size of the area <paramref name="span"/> tracks from <paramref name="start"/> cover.</summary>
    static (float, float) Area(Track[] tracks, int start, int span, int n, float gap)
    {
        if (start >= n) return (tracks[n - 1].Pos + tracks[n - 1].Base, 0);
        int last = Math.Min(n, start + span) - 1;
        return (tracks[start].Pos, tracks[last].Pos + tracks[last].Base - tracks[start].Pos);
    }
}
