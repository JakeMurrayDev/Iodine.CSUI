using System.Buffers;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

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

/// <summary>How a grid places the items that do not say where they go.</summary>
public enum GridAutoFlow : byte
{
    /// <summary>Row by row, each from where the last went: an item never goes before the one placed ahead of it (CSS's <c>row</c>).</summary>
    Row,
    /// <summary>Row by row, each in the first cells that fit it from the top, filling holes left by larger items (CSS's <c>row dense</c>).</summary>
    RowDense,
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
/// An entry of a track list that names its lines (<see cref="GridTracks.Named"/>): a track, or the names of
/// the line where it stands, between the tracks before and after it.
/// </summary>
public readonly record struct GridListItem
{
    internal GridTrack Track { get; }
    /// <summary>One or more names, separated by spaces; null for a track.</summary>
    internal string? Names { get; }

    GridListItem(GridTrack track, string? names) => (Track, Names) = (track, names);

    public static implicit operator GridListItem(GridTrack track) => new(track, null);
    public static implicit operator GridListItem(float px) => new(GridTrack.Px(px), null);
    /// <summary>Names for the line here: <c>"content-start"</c>, or several separated by spaces.</summary>
    public static implicit operator GridListItem(string names) => new(default, names ?? throw new ArgumentNullException(nameof(names)));
}

/// <summary>A named line: its index (0 before the first track) and its interned name.</summary>
internal readonly record struct GridLineName(int Line, ushort Name);

/// <summary>
/// The names of grid lines and areas, interned once per process: styles hold numbers, and layout compares
/// numbers, never strings.
/// </summary>
internal static class GridNames
{
    // Start and End: the ids of "name-start" and "name-end", which a reference to the name looks for first
    // (0 until a reference has needed them).
    readonly record struct Name(string Text, ushort Start, ushort End);

    static volatile Name[] s_names = [new Name("", 0, 0)];
    static readonly Dictionary<string, ushort> s_ids = new();

    /// <summary>
    /// The id of <paramref name="name"/>. With <paramref name="edges"/> (a reference to a line, or an area's
    /// name), "name-start" and "name-end" are interned too.
    /// </summary>
    public static ushort Intern(string name, bool edges)
    {
        if (string.IsNullOrWhiteSpace(name) || name.AsSpan().IndexOfAny(" \t\r\n") >= 0)
        {
            throw new ArgumentException($"Iodine: A grid line or area name is one word, not \"{name}\".", nameof(name));
        }

        lock (s_ids)
        {
            ushort id = GetOrAdd(name);
            if (edges && s_names[id].Start == 0)
            {
                ushort start = GetOrAdd(name + "-start"), end = GetOrAdd(name + "-end");
                var names = (Name[])s_names.Clone();
                names[id] = names[id] with { Start = start, End = end };
                s_names = names;
            }
            return id;
        }
    }

    static ushort GetOrAdd(string name)
    {
        if (s_ids.TryGetValue(name, out ushort id))
        {
            return id;
        }

        var old = s_names;
        if (old.Length > ushort.MaxValue)
        {
            throw new InvalidOperationException("Iodine: More than 65,535 grid line and area names.");
        }

        var grown = new Name[old.Length + 1];
        old.CopyTo(grown, 0);
        grown[old.Length] = new Name(name, 0, 0);
        s_names = grown;
        return s_ids[name] = (ushort)old.Length;
    }

    public static ushort StartOf(ushort id) => s_names[id].Start;
    public static ushort EndOf(ushort id) => s_names[id].End;
    public static string Text(ushort id) => s_names[id].Text;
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

    public static GridTracks Of(params ReadOnlySpan<GridTrack> tracks) => Intern(tracks, [], fill: false, subgrid: false);

    /// <summary>
    /// Tracks with names for the lines between them, as CSS's <c>[full-start] 16px [content-start] 1fr [content-end] 16px [full-end]</c>:
    /// <code>GridTracks.Named("full-start", 16, "content-start", GridTrack.Fr(1), "content-end", 16, "full-end")</code>
    /// An item then names the lines it spans (<c>.GridColumn("content-start", "content-end")</c>), and a name
    /// <c>x</c> also stands for the lines <c>x-start</c> and <c>x-end</c>, so <c>.GridColumn("content")</c> does too.
    /// </summary>
    public static GridTracks Named(params ReadOnlySpan<GridListItem> items)
    {
        var tracks = new List<GridTrack>(items.Length);
        var names = new List<GridLineName>();
        foreach (var item in items)
        {
            if (item.Names is null) { tracks.Add(item.Track); continue; }
            foreach (var name in item.Names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                names.Add(new GridLineName(tracks.Count, GridNames.Intern(name, edges: false)));
            }
        }
        return Intern(tracks.ToArray(), names.ToArray(), fill: false, subgrid: false);
    }

    /// <summary><paramref name="count"/> tracks of one size (<c>repeat(count, track)</c>).</summary>
    public static GridTracks Repeat(int count, GridTrack track)
    {
        Span<GridTrack> span = count <= 64 ? stackalloc GridTrack[count] : new GridTrack[count];
        span.Fill(track);
        return Intern(span, [], fill: false, subgrid: false);
    }

    /// <summary>
    /// As many tracks of <paramref name="track"/> as fit (<c>repeat(auto-fill, track)</c>), counted from its
    /// minimum (a px or percent minimum, else its maximum), and at least one.
    /// </summary>
    public static GridTracks Fill(GridTrack track) => Intern([track], [], fill: true, subgrid: false);

    /// <summary>As many equal columns at least <paramref name="minPx"/> wide as fit: <c>repeat(auto-fill, minmax(min, 1fr))</c>.</summary>
    public static GridTracks Fill(float minPx) => Fill(GridTrack.MinMax(GridTrack.Px(minPx), GridTrack.Fr(1)));

    /// <summary>
    /// The tracks of the grid around, for a grid item that is a grid itself (CSS's <c>subgrid</c>): its own
    /// items line up with its parent's, and size the parent's tracks they sit in.
    /// </summary>
    public static GridTracks Subgrid => s_subgrid;

    public bool IsNone => _id == 0;
    /// <summary>Whether the list repeats its one track as many times as fit.</summary>
    public bool IsFill => s_entries[_id].Fill;
    /// <summary>Whether this axis takes its tracks from the grid around (<see cref="Subgrid"/>).</summary>
    public bool IsSubgrid => s_entries[_id].Subgrid;
    public ReadOnlySpan<GridTrack> Tracks => s_entries[_id].Tracks;
    internal ReadOnlySpan<GridLineName> Names => s_entries[_id].Names;

    readonly record struct Entry(GridTrack[] Tracks, GridLineName[] Names, bool Fill, bool Subgrid);

    // Read without a lock: an entry never changes, and a new one is published by replacing the whole array.
    static volatile Entry[] s_entries = [new Entry([], [], false, false)];
    static readonly Dictionary<string, int> s_ids = new();
    static readonly GridTracks s_subgrid = Intern([], [], fill: false, subgrid: true);   // after the tables it goes in

    static GridTracks Intern(ReadOnlySpan<GridTrack> tracks, ReadOnlySpan<GridLineName> names, bool fill, bool subgrid)
    {
        if (tracks.Length == 0 && names.Length == 0 && !fill && !subgrid)
        {
            return None;
        }

        var key = new System.Text.StringBuilder(tracks.Length * 12).Append(subgrid ? 'S' : fill ? 'F' : 'L');
        foreach (var t in tracks)
        {
            key.Append((int)t.MinKind).Append(':').Append(BitConverter.SingleToInt32Bits(t.Min)).Append(':')
               .Append((int)t.MaxKind).Append(':').Append(BitConverter.SingleToInt32Bits(t.Max)).Append(';');
        }

        foreach (var n in names)
        {
            key.Append('[').Append(n.Line).Append(':').Append(n.Name);
        }

        string k = key.ToString();
        lock (s_ids)
        {
            if (s_ids.TryGetValue(k, out int id))
            {
                return new GridTracks(id);
            }

            var old = s_entries;
            var grown = new Entry[old.Length + 1];
            old.CopyTo(grown, 0);
            grown[old.Length] = new Entry(tracks.ToArray(), names.ToArray(), fill, subgrid);
            s_entries = grown;
            s_ids[k] = old.Length;
            return new GridTracks(old.Length);
        }
    }
}

/// <summary>
/// A grid's named areas, drawn as rows of cells (CSS's <c>grid-template-areas</c>):
/// <code>GridAreas.Of("head head", "side main", "foot foot")</code>
/// Each word names the cell it stands in, and <c>.</c> leaves one empty. An area's cells must form a
/// rectangle. An item goes in one with <c>.GridArea("main")</c>, and the area's edges are lines named
/// <c>main-start</c> and <c>main-end</c>. The areas also make the grid at least as many columns and rows
/// as they draw. Stored once per process, like <see cref="GridTracks"/>.
/// </summary>
public readonly struct GridAreas : IEquatable<GridAreas>
{
    readonly int _id;
    GridAreas(int id) => _id = id;

    public bool Equals(GridAreas other) => _id == other._id;
    public override bool Equals(object? obj) => obj is GridAreas o && Equals(o);
    public override int GetHashCode() => _id;
    public static bool operator ==(GridAreas a, GridAreas b) => a._id == b._id;
    public static bool operator !=(GridAreas a, GridAreas b) => a._id != b._id;

    public static GridAreas None => default;
    public bool IsNone => _id == 0;
    /// <summary>How many columns the rows of cells have.</summary>
    public int Columns => s_entries[_id].Columns;
    /// <summary>How many rows of cells there are.</summary>
    public int Rows => s_entries[_id].Rows;
    /// <summary>The rows of cells as given, spaced evenly.</summary>
    public ReadOnlySpan<string> Template => s_entries[_id].Template;
    internal ReadOnlySpan<GridLineName> ColumnLines => s_entries[_id].ColumnLines;
    internal ReadOnlySpan<GridLineName> RowLines => s_entries[_id].RowLines;

    /// <summary>The areas drawn by <paramref name="rows"/>, one string a row: <c>"head head"</c>, <c>"side main"</c>.</summary>
    /// <exception cref="ArgumentException">Rows of different lengths, or an area whose cells are not a rectangle.</exception>
    public static GridAreas Of(params ReadOnlySpan<string> rows)
    {
        if (rows.Length == 0)
        {
            return None;
        }

        var cells = new string[rows.Length][];
        for (int r = 0; r < rows.Length; r++)
        {
            cells[r] = rows[r].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (cells[r].Length != cells[0].Length)
            {
                throw new ArgumentException($"Iodine: Every row of grid areas needs the same number of cells: row 1 has {cells[0].Length}, row {r + 1} has {cells[r].Length}.", nameof(rows));
            }
        }
        int cols = cells[0].Length;
        if (cols == 0)
        {
            throw new ArgumentException("Iodine: Grid areas need at least one cell.", nameof(rows));
        }

        var found = new Dictionary<string, (int C0, int C1, int R0, int R1, int Count)>();
        for (int r = 0; r < rows.Length; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                string name = cells[r][c];
                if (name.AsSpan().Trim('.').IsEmpty) { cells[r][c] = "."; continue; }   // ".", "...": an empty cell
                found[name] = found.TryGetValue(name, out var a)
                    ? (Math.Min(a.C0, c), Math.Max(a.C1, c + 1), Math.Min(a.R0, r), Math.Max(a.R1, r + 1), a.Count + 1)
                    : (c, c + 1, r, r + 1, 1);
            }
        }

        var colLines = new List<GridLineName>(found.Count * 2);
        var rowLines = new List<GridLineName>(found.Count * 2);
        foreach (var (name, a) in found)
        {
            if (a.Count != (a.C1 - a.C0) * (a.R1 - a.R0))
            {
                throw new ArgumentException($"Iodine: Grid area \"{name}\" is not a rectangle.", nameof(rows));
            }

            ushort id = GridNames.Intern(name, edges: true);
            ushort start = GridNames.StartOf(id), end = GridNames.EndOf(id);
            colLines.Add(new(a.C0, start)); colLines.Add(new(a.C1, end));
            rowLines.Add(new(a.R0, start)); rowLines.Add(new(a.R1, end));
        }
        var template = new string[rows.Length];
        for (int r = 0; r < rows.Length; r++)
        {
            template[r] = string.Join(' ', cells[r]);
        }

        string key = string.Join('\n', template);
        lock (s_ids)
        {
            if (s_ids.TryGetValue(key, out int id))
            {
                return new GridAreas(id);
            }

            var old = s_entries;
            var grown = new Entry[old.Length + 1];
            old.CopyTo(grown, 0);
            grown[old.Length] = new Entry(template, cols, rows.Length, colLines.ToArray(), rowLines.ToArray());
            s_entries = grown;
            s_ids[key] = old.Length;
            return new GridAreas(old.Length);
        }
    }

    readonly record struct Entry(string[] Template, int Columns, int Rows, GridLineName[] ColumnLines, GridLineName[] RowLines);

    static volatile Entry[] s_entries = [new Entry([], 0, 0, [], [])];
    static readonly Dictionary<string, int> s_ids = new();
}

/// <summary>
/// Where a grid item sits on one axis: its first line (1-based; 0 places it automatically) and how many
/// tracks it spans; or the lines it starts and ends at, by name (<see cref="Lines"/>, <see cref="Area"/>).
/// </summary>
public readonly record struct GridPlacement(short Start, short Span)
{
    public static GridPlacement Auto => default;

    /// <summary>
    /// From the line named <paramref name="start"/> to the one named <paramref name="end"/>, or
    /// <paramref name="span"/> tracks on. A name <c>x</c> finds a line named <c>x-start</c> (for the start)
    /// or <c>x-end</c> (for the end) first, as an area or a list names them, then one named <c>x</c>. A name
    /// the grid has no line for leaves that end to automatic placement.
    /// </summary>
    public static GridPlacement Lines(string start, string? end = null, int span = 0) =>
        new(0, (short)span) { StartName = GridNames.Intern(start, edges: true), EndName = end is null ? (ushort)0 : GridNames.Intern(end, edges: true) };

    /// <summary>The area named <paramref name="name"/> (<see cref="GridAreas"/>), or the lines <c>name-start</c> and <c>name-end</c>.</summary>
    public static GridPlacement Area(string name) => Lines(name, name);

    internal ushort StartName { get; init; }
    internal ushort EndName { get; init; }
    /// <summary>The name of the line it starts at, if it starts at a named line.</summary>
    public string? StartLine => StartName == 0 ? null : GridNames.Text(StartName);
    /// <summary>The name of the line it ends at, if it ends at a named line.</summary>
    public string? EndLine => EndName == 0 ? null : GridNames.Text(EndName);
    internal int Tracks => Span < 1 ? 1 : Span;
}

/// <summary>
/// A subset of CSS grid. Tracks are px, percent, fr or auto, or a min-max pair of those, and a column list
/// may repeat to fill the width. Lines and areas may be named. Items go where they say or are placed in
/// reading order, row by row, into the first free cells that fit them after the last one placed (CSS's
/// <c>grid-auto-flow: row</c>), or from the top (<see cref="GridAutoFlow.RowDense"/>). Rows past the listed
/// ones take <see cref="Style.AutoRows"/>. Items are stretched to their cells unless they align otherwise.
/// A grid item that is a grid with <see cref="GridTracks.Subgrid"/> tracks lays its items out in its parent's
/// tracks, and they size those tracks.
/// <para>Simplified against CSS: auto tracks grow equally (not by how far each is from its limit); spanning
/// items widen only the auto tracks they cross; extra columns past the list are auto; only
/// <see cref="Style.AlignContent"/> stretches auto tracks (rows), not <see cref="Style.JustifyContent"/>;
/// negative line numbers, <c>span name</c>, and <c>name n</c> are not read; and a subgrid uses its parent's
/// gaps and does not see its parent's line names.</para>
/// </summary>
public static class GridLayout
{
    const byte ColAxis = 1, RowAxis = 2, BothAxes = 3;

    internal struct Item
    {
        public int Node;
        public int Col, ColSpan, Row, RowSpan;
        public int Owner;        // the subgrid item it is inside, by index; -1 for the grid's own children
        public int OwnCols;      // a subgrid's own column count, when its columns are its own
        public float MarginL, MarginR, MarginT, MarginB;
        public float KnownW;     // the width of its cells, where its columns are a subgrid's own (NaN otherwise)
        public Align AlignX, AlignY;
        public byte Through;     // the axes on which it sits in the grid's tracks (its own children: both)
        public byte Subgrid;     // the axes on which it is a subgrid
        public readonly byte Sizes => (byte)(Through & ~Subgrid);   // the axes it sizes
    }

    internal struct Track
    {
        public float Base, Limit, Fr, Pos;
        public bool MinAuto, MaxAuto;
    }

    /// <summary>
    /// What a grid hands a subgrid item before laying it out: per axis it spans as a subgrid, how many tracks,
    /// their sizes and positions (NaN where not yet known; positions from the subgrid's border box), the gap,
    /// and how far the items at each edge are pushed in by the subgrid's margin, border and padding.
    /// </summary>
    internal sealed class SubgridFrame
    {
        public int Node;
        public int Cols, Rows;
        public float ColGap, RowGap, ColLead, ColTrail, RowLead, RowTrail;
        public float[] ColSize = new float[8], ColPos = new float[8], RowSize = new float[8], RowPos = new float[8];
    }

    /// <summary>One axis's tracks as far as the grid has worked them out.</summary>
    readonly ref struct Axis(Span<Track> tracks, float gap, bool sized, bool placed)
    {
        public readonly Span<Track> Tracks = tracks;
        public readonly float Gap = gap;
        public readonly bool Sized = sized, Placed = placed;
    }

    internal static (float, float) Layout(LayoutTree t, int id, float kw, float kh, float aw, float ah, bool perform)
    {
        ref readonly var st = ref t.StyleOf(id);
        // A subgrid laid out by its grid finds what that grid handed it on top of the stack.
        int frame = t.SubgridDepth > 0 && t.SubgridFrames[t.SubgridDepth - 1].Node == id && (st.Columns.IsSubgrid || st.Rows.IsSubgrid)
            ? t.SubgridDepth - 1 : -1;
        FlexLayout.OwnSize(st, kw, kh, aw, ah, useRatio: true, out float w, out float h);
        if (st.AspectRatio > 0 && float.IsNaN(w) && float.IsNaN(h))
        {
            // Neither size is known: the content gives the width and the ratio the height.
            (w, _) = Body(t, id, float.NaN, float.NaN, aw, ah, perform: false, frame);
            h = w / st.AspectRatio;
        }
        return Body(t, id, w, h, aw, ah, perform, frame);
    }

    /// <summary>Lay out a grid whose own border-box size is <paramref name="w"/> by <paramref name="h"/>, NaN where it comes from content.</summary>
    static (float, float) Body(LayoutTree t, int id, float w, float h, float aw, float ah, bool perform, int frame)
    {
        var nodes = t.Nodes;
        ref readonly var st = ref t.StyleOf(id);
        var from = frame >= 0 ? t.SubgridFrames[frame] : null;
        bool subCols = from is { Cols: > 0 } && st.Columns.IsSubgrid, subRows = from is { Rows: > 0 } && st.Rows.IsSubgrid;
        float minW = FlexLayout.ResolveOr(st.MinWidth, aw, 0), maxW = FlexLayout.ResolveOr(st.MaxWidth, aw, float.PositiveInfinity);
        float minH = FlexLayout.ResolveOr(st.MinHeight, ah, 0), maxH = FlexLayout.ResolveOr(st.MaxHeight, ah, float.PositiveInfinity);
        if (!float.IsNaN(w))
        {
            w = FlexLayout.Clamp(w, minW, maxW);
        }

        if (!float.IsNaN(h))
        {
            h = FlexLayout.Clamp(h, minH, maxH);
        }

        var pad = st.Padding;
        var bor = st.BorderWidths;
        // On an axis whose tracks are its parent's, a subgrid's padding and border push its edge items in instead.
        float pbW = subCols ? 0 : pad.Horizontal + bor.Horizontal, pbH = subRows ? 0 : pad.Vertical + bor.Vertical;
        float innerW = float.IsNaN(w) ? float.NaN : MathF.Max(0, w - pbW);
        float innerH = float.IsNaN(h) ? float.NaN : MathF.Max(0, h - pbH);
        float availW = !float.IsNaN(innerW) ? innerW : aw - pbW;
        float availH = !float.IsNaN(innerH) ? innerH : ah - pbH;
        if (st.OverflowX == Overflow.Scroll) { availW = float.PositiveInfinity; innerW = float.NaN; }
        if (st.OverflowY == Overflow.Scroll) { availH = float.PositiveInfinity; innerH = float.NaN; }
        float colGap = subCols ? from!.ColGap : st.ColumnGap, rowGap = subRows ? from!.RowGap : st.RowGap;

        int listedCols = subCols ? from!.Cols : ExplicitColumns(st, !float.IsNaN(innerW) ? innerW : MathF.Min(maxW - pbW, availW), innerW, colGap);
        int explicitRows = subRows ? from!.Rows : ExplicitRows(st);
        int itemTop = t.GridItemTop, trackTop = t.GridTrackTop;
        int count = nodes[id].ChildCount;
        var items = Take(ref t.GridItems, ref t.GridItemTop, count);
        try
        {
            // ---- the grid's own items, placed; then the items of subgrids among them, in their cells
            int colCount = Math.Max(1, listedCols);
            int ni = Collect(t, id, st, items, 0, -1, ref colCount, subCols ? listedCols : 0, subRows ? explicitRows : 0, out int subgrids);
            int real = ni;
            if (subgrids > 0)
            {
                // Room for the items of the subgrids among them: the stack's top is still this grid's, so its
                // span just grows.
                int more = 0;
                for (int i = 0; i < real; i++)
                {
                    if (items[i].Subgrid != 0)
                    {
                        more += CountItems(t, items[i].Node);
                    }
                }

                Take(ref t.GridItems, ref t.GridItemTop, more);
                items = t.GridItems.AsSpan(itemTop, count + more);
            }
            int rowCount = Place(t, items, 0, real, colCount, explicitRows, subRows ? explicitRows : 0, st.AutoFlow == GridAutoFlow.RowDense);
            if (subCols)
            {
                colCount = listedCols;
            }

            if (subCols || subRows)
            {
                for (int i = 0; i < real; i++)
                {
                    // A subgrid's edge items are pushed in by its margin, border and padding, as its grid sized them.
                    ref var it = ref items[i];
                    if (subCols)
                    {
                        Inset(ref it.MarginL, ref it.MarginR, it.Col, it.ColSpan, colCount, from!.ColLead, from.ColTrail);
                    }

                    if (subRows)
                    {
                        Inset(ref it.MarginT, ref it.MarginB, it.Row, it.RowSpan, rowCount, from!.RowLead, from.RowTrail);
                    }
                }
            }

            if (subgrids > 0)
            {
                for (int i = 0; i < ni; i++)
                {
                    if ((items[i].Through & items[i].Subgrid) != 0)
                    {
                        ni = AddSubgrid(t, items, i, ni);
                    }
                }
            }

            // ---- columns, then rows from the columns' widths
            var cols = Take(ref t.GridTrackStack, ref t.GridTrackTop, colCount);
            var rows = Take(ref t.GridTrackStack, ref t.GridTrackTop, rowCount);
            var colList = st.Columns.Tracks;
            var rowList = st.Rows.Tracks;
            for (int c = 0; c < colCount; c++)
            {
                cols[c] = subCols ? Given(from!.ColSize[c]) : Init(c < listedCols && colList.Length > 0 ? (st.Columns.IsFill ? colList[0] : c < colList.Length ? colList[c] : GridTrack.Auto) : GridTrack.Auto, innerW);
            }

            for (int r = 0; r < rowCount; r++)
            {
                rows[r] = subRows ? Given(from!.RowSize[r]) : Init(r < rowList.Length ? rowList[r] : st.AutoRows, innerH);
            }

            SizeTracks(t, items, ni, -1, cols, colCount, colGap, innerW, availH, columns: true, default, new Axis(rows, rowGap, false, false), stretch: false);
            // A subgrid whose columns are its own but whose rows are the grid's: its items' widths come from its columns.
            if (subgrids > 0)
            {
                for (int i = 0; i < ni; i++)
                {
                    if ((items[i].Through & items[i].Subgrid & RowAxis) != 0 && ((items[i].Through & items[i].Subgrid & ColAxis) == 0))
                    {
                        OwnColumns(t, items, ni, i, cols, colGap, availH);
                    }
                }
            }

            SizeTracks(t, items, ni, -1, rows, rowCount, rowGap, innerH, availH, columns: false, new Axis(cols, colGap, true, false), new Axis(rows, rowGap, false, false),
                stretch: st.AlignContent == AlignContent.Stretch && !subRows);

            float sumCols = colGap * (colCount - 1), sumRows = rowGap * (rowCount - 1);
            for (int c = 0; c < colCount; c++)
            {
                sumCols += cols[c].Base;
            }

            for (int r = 0; r < rowCount; r++)
            {
                sumRows += rows[r].Base;
            }

            float outW = !float.IsNaN(w) ? w : FlexLayout.Clamp(sumCols, MathF.Max(0, minW - pbW), maxW - pbW) + pbW;
            float outH = !float.IsNaN(h) ? h : FlexLayout.Clamp(sumRows, MathF.Max(0, minH - pbH), maxH - pbH) + pbH;
            if (!perform)
            {
                return (outW, outH);
            }

            // ---- the tracks' positions, with the spare space shared as the content alignment says; a
            // subgrid's are its parent's
            if (subCols)
            {
                for (int c = 0; c < colCount; c++)
                {
                    cols[c].Pos = from!.ColPos[c];
                }
            }
            else
            {
                PlaceTracks(cols, colCount, colGap, outW - pbW - sumCols, pad.Left + bor.Left, st.JustifyContent switch
                {
                    Justify.Center => AlignContent.Center,
                    Justify.End => AlignContent.End,
                    Justify.SpaceBetween => AlignContent.SpaceBetween,
                    Justify.SpaceAround => AlignContent.SpaceAround,
                    _ => AlignContent.Start,
                });
            }

            if (subRows)
            {
                for (int r = 0; r < rowCount; r++)
                {
                    rows[r].Pos = from!.RowPos[r];
                }
            }
            else
            {
                PlaceTracks(rows, rowCount, rowGap, outH - pbH - sumRows, pad.Top + bor.Top, st.AlignContent);
            }

            var colAxis = new Axis(cols, colGap, true, true);
            var rowAxis = new Axis(rows, rowGap, true, true);

            // ---- the items in their areas (a subgrid lays out its own)
            var inks = t.Ink;
            bool gather = inks != null && !st.ClipsContent;
            var ink = inks != null ? FlexLayout.OwnInk(st, outW, outH) : default;
            float contentR = 0, contentB = 0;
            for (int i = 0; i < real; i++)
            {
                ref var it = ref items[i];
                var (ax, aW) = Area(cols, it.Col, it.ColSpan, colCount, colGap);
                var (ay, aH) = Area(rows, it.Row, it.RowSpan, rowCount, rowGap);
                float mx = it.MarginL + it.MarginR, my = it.MarginT + it.MarginB;
                // Stretched to the area where its size is auto, but where it has an aspect ratio, only on the
                // axis that ratio does not derive from the other; a subgrid always, on the axes it shares.
                ref readonly var cs = ref t.StyleOf(it.Node);
                bool ratio = cs.AspectRatio > 0;
                bool fillX = (it.Subgrid & ColAxis) != 0 || it.AlignX == Align.Stretch && cs.Width.IsAuto && !(ratio && !cs.Height.IsAuto);
                float kw = fillX ? MathF.Max(0, aW - mx) : float.NaN;
                bool fillY = (it.Subgrid & RowAxis) != 0 || it.AlignY == Align.Stretch && cs.Height.IsAuto && !(ratio && !float.IsNaN(kw));
                float kh = fillY ? MathF.Max(0, aH - my) : float.NaN;
                var (cw, ch) = LayoutItem(t, ref it, kw, kh, MathF.Max(0, aW - mx), MathF.Max(0, aH - my), true, colAxis, rowAxis, ax + it.MarginL, ay + it.MarginT);
                float bx = ax + it.MarginL + (fillX ? 0 : it.AlignX switch { Align.Center => (aW - mx - cw) / 2, Align.End => aW - mx - cw, _ => 0 });
                float by = ay + it.MarginT + (fillY ? 0 : it.AlignY switch { Align.Center => (aH - my - ch) / 2, Align.End => aH - my - ch, _ => 0 });
                FlexLayout.Place(t, nodes, it.Node, bx, by, cw, ch);
                if (gather)
                {
                    ink = ink.Union(inks![it.Node].Offset(new Point(bx, by)));
                }

                contentR = MathF.Max(contentR, bx + cw + it.MarginR);
                contentB = MathF.Max(contentB, by + ch + it.MarginB);
            }
            if (real == 0) { contentR = pad.Left + bor.Left; contentB = pad.Top + bor.Top; }
            if (LayoutTree.KeepsContent(st))
            {
                t.SetContentSize(id, new Size(contentR + pad.Right + bor.Right, contentB + pad.Bottom + bor.Bottom));
            }

            FlexLayout.PlaceAbsolute(t, id, st, outW, outH, gather, ref ink);
            if (inks != null)
            {
                inks[id] = ink;
            }

            return (outW, outH);
        }
        finally
        {
            t.GridItemTop = itemTop;
            t.GridTrackTop = trackTop;
        }
    }

    // -------------------------------------------------------------------------------- items and placement

    /// <summary>The columns a grid lists: its tracks, as many of its fill track as fit, or its areas' width.</summary>
    static int ExplicitColumns(in Style st, float space, float innerW, float colGap)
    {
        if (st.Columns.IsSubgrid)
        {
            return st.Areas.Columns;
        }

        var list = st.Columns.Tracks;
        int listed = list.Length;
        if (st.Columns.IsFill)
        {
            var track = list[0];
            float size = Fixed(track.MinKind, track.Min, innerW);
            if (float.IsNaN(size) || size <= 0)
            {
                size = Fixed(track.MaxKind, track.Max, innerW);
            }

            listed = float.IsFinite(space) && size > 0 ? Math.Max(1, (int)((space + colGap) / (size + colGap) + 1e-4f)) : 1;
        }
        return Math.Max(listed, st.Areas.Columns);
    }

    static int ExplicitRows(in Style st) => Math.Max(st.Rows.IsSubgrid ? 0 : st.Rows.Tracks.Length, st.Areas.Rows);

    /// <summary>A grid's items, and its subgrids' (and theirs), to size an array for.</summary>
    static int CountItems(LayoutTree t, int id)
    {
        var nodes = t.Nodes;
        int n = 0;
        for (int c = nodes[id].FirstChild; c != 0; c = nodes[c].NextSibling)
        {
            ref readonly var cs = ref t.StyleOf(c);
            if (cs.Hidden || cs.Position != Position.Relative)
            {
                continue;
            }

            n++;
            if (IsSubgrid(t, c, cs) != 0)
            {
                n += CountItems(t, c);
            }
        }
        return n;
    }

    static byte IsSubgrid(LayoutTree t, int node, in Style s) =>
        s.Display != Display.Grid || (t.Nodes[node].Flags & LayoutTree.RecordFlags.Leaf) != 0 ? (byte)0
            : (byte)((s.Columns.IsSubgrid ? ColAxis : 0) | (s.Rows.IsSubgrid ? RowAxis : 0));

    /// <summary>
    /// Add <paramref name="container"/>'s children from <paramref name="ni"/> on, their lines found by number or
    /// name. Where its tracks are fixed in number (a subgrid's), items are kept inside them.
    /// </summary>
    static int Collect(LayoutTree t, int container, in Style st, Span<Item> items, int ni, int owner, ref int colCount, int colLimit, int rowLimit, out int subgrids)
    {
        subgrids = 0;
        var nodes = t.Nodes;
        var colNames = st.Columns.Names;
        var rowNames = st.Rows.Names;
        var areas = st.Areas;
        for (int c = nodes[container].FirstChild; c != 0; c = nodes[c].NextSibling)
        {
            ref readonly var cs = ref t.StyleOf(c);
            if (cs.Hidden || cs.Position != Position.Relative)
            {
                continue;
            }

            ref var it = ref items[ni++];
            it.Node = c;
            Resolve(cs.GridColumn, colNames, areas.ColumnLines, out it.Col, out it.ColSpan);
            Resolve(cs.GridRow, rowNames, areas.RowLines, out it.Row, out it.RowSpan);
            if (colLimit > 0)
            {
                it.ColSpan = Math.Min(it.ColSpan, colLimit);
                if (it.Col >= 0)
                {
                    it.Col = Math.Min(it.Col, colLimit - it.ColSpan);
                }
            }
            if (rowLimit > 0)
            {
                it.RowSpan = Math.Min(it.RowSpan, rowLimit);
                if (it.Row >= 0)
                {
                    it.Row = Math.Min(it.Row, rowLimit - it.RowSpan);
                }
            }
            it.MarginL = cs.Margin.Left; it.MarginR = cs.Margin.Right;
            it.MarginT = cs.Margin.Top; it.MarginB = cs.Margin.Bottom;
            it.AlignX = cs.JustifySelf ?? st.JustifyItems;
            it.AlignY = cs.AlignSelf ?? st.AlignItems;
            it.Owner = owner;
            it.Through = BothAxes;
            it.Subgrid = IsSubgrid(t, c, cs);
            if (it.Subgrid != 0)
            {
                subgrids++;
            }

            it.OwnCols = 0;
            it.KnownW = float.NaN;
            if (colLimit == 0)
            {
                colCount = Math.Max(colCount, it.Col >= 0 ? it.Col + it.ColSpan : it.ColSpan);
            }
        }
        return ni;
    }

    /// <summary>An item's start (0-based, -1 for automatic) and span on one axis, its named lines found.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void Resolve(in GridPlacement p, ReadOnlySpan<GridLineName> listed, ReadOnlySpan<GridLineName> fromAreas, out int start, out int span)
    {
        span = p.Tracks;
        start = p.Start > 0 ? p.Start - 1 : -1;
        if ((p.StartName | p.EndName) != 0)
        {
            ResolveNames(p, listed, fromAreas, ref start, ref span);
        }
    }

    static void ResolveNames(in GridPlacement p, ReadOnlySpan<GridLineName> listed, ReadOnlySpan<GridLineName> fromAreas, ref int start, ref int span)
    {
        int s = p.StartName != 0 ? FindLine(p.StartName, GridNames.StartOf(p.StartName), listed, fromAreas) : -1;
        int e = p.EndName != 0 ? FindLine(p.EndName, GridNames.EndOf(p.EndName), listed, fromAreas) : -1;
        if (s >= 0)
        {
            start = s;
        }

        if (e < 0)
        {
            return;
        }

        if (start < 0)
        {
            start = Math.Max(0, e - span);
        }
        else if (e > start)
        {
            span = e - start;
        }
        else if (e < start) { span = start - e; start = e; }   // given the wrong way round: as CSS, swapped
    }

    /// <summary>The line an edge named <paramref name="name"/> stands on: one named for that edge of it first (<c>name-start</c>), then one named <c>name</c>.</summary>
    static int FindLine(ushort name, ushort edgeName, ReadOnlySpan<GridLineName> a, ReadOnlySpan<GridLineName> b)
    {
        if (edgeName != 0)
        {
            int line = First(edgeName, a, b);
            if (line >= 0)
            {
                return line;
            }
        }
        return First(name, a, b);

        static int First(ushort name, ReadOnlySpan<GridLineName> a, ReadOnlySpan<GridLineName> b)
        {
            int best = -1;
            foreach (var l in a)
            {
                if (l.Name == name && (best < 0 || l.Line < best))
                {
                    best = l.Line;
                }
            }

            foreach (var l in b)
            {
                if (l.Name == name && (best < 0 || l.Line < best))
                {
                    best = l.Line;
                }
            }

            return best;
        }
    }

    /// <summary>
    /// Place items [<paramref name="from"/>, <paramref name="to"/>) in a grid <paramref name="colCount"/> wide:
    /// those with a row first, then the rest in order. Returns the rows used. With <paramref name="rowLimit"/>,
    /// items are kept within that many rows.
    /// </summary>
    static int Place(LayoutTree t, Span<Item> items, int from, int to, int colCount, int explicitRows, int rowLimit, bool dense)
    {
        int rowCap = Math.Max(4, explicitRows + 1), rowCount = explicitRows;
        if (t.GridCells.Length < colCount * rowCap)
        {
            t.GridCells = new bool[Math.Max(colCount * rowCap, t.GridCells.Length * 2)];
        }

        var cells = t.GridCells;
        Array.Clear(cells, 0, colCount * rowCap);
        // Dense: per width, the first row that may still have a free run that wide. Cells only fill, so a row
        // with no free run of a width never gains one: each search for a width starts where the last ended.
        if (dense && t.GridFit.Length <= colCount)
        {
            t.GridFit = new int[Math.Max(colCount + 1, t.GridFit.Length * 2)];
        }

        var firstFree = dense ? t.GridFit.AsSpan(0, colCount + 1) : default;
        firstFree.Clear();
        {
            for (int pass = 0; pass < 2; pass++)
            {
                int curRow = 0, curCol = 0;
                for (int i = from; i < to; i++)
                {
                    ref var it = ref items[i];
                    if ((it.Row >= 0) != (pass == 0))
                    {
                        continue;
                    }

                    if (it.Row >= 0)
                    {
                        if (it.Col < 0)
                        {
                            it.Col = 0;
                            while (it.Col + it.ColSpan <= colCount && !Fits(cells, colCount, rowCap, it.Row, it.Col, it.RowSpan, it.ColSpan))
                            {
                                it.Col++;
                            }

                            if (it.Col + it.ColSpan > colCount)
                            {
                                it.Col = 0;   // no room in its row: overlap rather than grow
                            }
                        }
                    }
                    else if (it.Col >= 0)
                    {
                        // Its column given: the first row from the cursor (or, dense, from the top) where it fits.
                        int r = dense ? firstFree[it.ColSpan] : it.Col < curCol ? curRow + 1 : curRow;
                        while (!Fits(cells, colCount, rowCap, r, it.Col, it.RowSpan, it.ColSpan))
                        {
                            r++;
                        }

                        it.Row = r;
                        if (!dense) { curRow = r; curCol = it.Col + it.ColSpan; }
                    }
                    else
                    {
                        if (dense) { curRow = firstFree[it.ColSpan]; curCol = 0; }
                        while (true)
                        {
                            if (curCol + it.ColSpan > colCount) { curRow++; curCol = 0; continue; }
                            if (Fits(cells, colCount, rowCap, curRow, curCol, it.RowSpan, it.ColSpan))
                            {
                                break;
                            }

                            curCol++;
                        }
                        // Only a one-row item's search shows the rows before have no run of its width free.
                        if (dense && it.RowSpan == 1)
                        {
                            firstFree[it.ColSpan] = curRow;
                        }

                        it.Row = curRow;
                        it.Col = curCol;
                        curCol += it.ColSpan;
                    }
                    int end = it.Row + it.RowSpan;
                    if (end > rowCap)
                    {
                        int cap = Math.Max(end, rowCap * 2);
                        if (t.GridCells.Length < colCount * cap)
                        {
                            Array.Resize(ref t.GridCells, Math.Max(colCount * cap, t.GridCells.Length * 2));
                        }

                        cells = t.GridCells;
                        Array.Clear(cells, colCount * rowCap, colCount * (cap - rowCap));
                        rowCap = cap;
                    }
                    for (int r = it.Row; r < end; r++)
                    {
                        for (int cc = it.Col; cc < it.Col + it.ColSpan && cc < colCount; cc++)
                        {
                            cells[r * colCount + cc] = true;
                        }
                    }

                    rowCount = Math.Max(rowCount, end);
                }
            }
        }
        if (rowLimit > 0)
        {
            // A subgrid makes no rows of its own on an axis it shares: what would go past the last stays in it.
            for (int i = from; i < to; i++)
            {
                ref var it = ref items[i];
                it.RowSpan = Math.Min(it.RowSpan, rowLimit);
                it.Row = Math.Min(it.Row, rowLimit - it.RowSpan);
            }
            return rowLimit;
        }
        return Math.Max(rowCount, 1);
    }

    /// <summary>
    /// Add the items of the subgrid at <paramref name="oi"/>, placed in its cells, then moved into the grid's
    /// tracks on the axes it shares, the items at its edges pushed in by its margin, border and padding.
    /// </summary>
    static int AddSubgrid(LayoutTree t, Span<Item> items, int oi, int ni)
    {
        ref readonly var ss = ref t.StyleOf(items[oi].Node);
        byte via = (byte)(items[oi].Through & items[oi].Subgrid);
        bool shareCols = (via & ColAxis) != 0, shareRows = (via & RowAxis) != 0;
        int lCols = shareCols ? items[oi].ColSpan : Math.Max(1, ExplicitColumns(ss, float.NaN, float.NaN, ss.ColumnGap));
        int lRows = shareRows ? items[oi].RowSpan : ExplicitRows(ss);
        int first = ni;
        ni = Collect(t, items[oi].Node, ss, items, ni, oi, ref lCols, shareCols ? lCols : 0, shareRows ? lRows : 0, out _);
        Place(t, items, first, ni, lCols, lRows, shareRows ? lRows : 0, ss.AutoFlow == GridAutoFlow.RowDense);
        ref var o = ref items[oi];
        o.OwnCols = lCols;
        var pad = ss.Padding;
        var bor = ss.BorderWidths;
        for (int k = first; k < ni; k++)
        {
            ref var v = ref items[k];
            v.Through = via;
            if (shareCols)
            {
                Inset(ref v.MarginL, ref v.MarginR, v.Col, v.ColSpan, lCols, o.MarginL + pad.Left + bor.Left, o.MarginR + pad.Right + bor.Right);
                v.Col += o.Col;
            }
            if (shareRows)
            {
                Inset(ref v.MarginT, ref v.MarginB, v.Row, v.RowSpan, lRows, o.MarginT + pad.Top + bor.Top, o.MarginB + pad.Bottom + bor.Bottom);
                v.Row += o.Row;
            }
        }
        return ni;
    }

    /// <summary>Push an item at the first or last of <paramref name="n"/> tracks in by a subgrid's edge.</summary>
    static void Inset(ref float start, ref float end, int at, int span, int n, float lead, float trail)
    {
        if (at == 0)
        {
            start += lead;
        }

        if (at + span >= n)
        {
            end += trail;
        }
    }

    /// <summary>
    /// Size the own columns of the subgrid at <paramref name="oi"/>, which shares the grid's rows, at the width
    /// the grid gives it, so its items' heights can size those rows.
    /// </summary>
    static void OwnColumns(LayoutTree t, Span<Item> items, int ni, int oi, Span<Track> gridCols, float gridGap, float availH)
    {
        ref readonly var ss = ref t.StyleOf(items[oi].Node);
        ref var o = ref items[oi];
        float area = (o.Through & ColAxis) != 0 ? Area(gridCols, o.Col, o.ColSpan, gridGap) : o.KnownW;
        float inner = MathF.Max(0, area - o.MarginL - o.MarginR - ss.Padding.Horizontal - ss.BorderWidths.Horizontal);
        int n = Math.Max(1, o.OwnCols);
        int trackTop = t.GridTrackTop;
        var own = Take(ref t.GridTrackStack, ref t.GridTrackTop, n);
        try
        {
            var list = ss.Columns.Tracks;
            for (int c = 0; c < n; c++)
            {
                own[c] = Init(list.Length == 0 ? GridTrack.Auto : ss.Columns.IsFill ? list[0] : c < list.Length ? list[c] : GridTrack.Auto, inner);
            }

            SizeTracks(t, items, ni, oi, own, n, ss.ColumnGap, inner, availH, columns: true, default, default, stretch: false);
            for (int k = oi + 1; k < ni; k++)
            {
                if (items[k].Owner == oi)
                {
                    items[k].KnownW = Area(own, items[k].Col, items[k].ColSpan, ss.ColumnGap);
                }
            }
        }
        finally { t.GridTrackTop = trackTop; }
    }

    // -------------------------------------------------------------------------------- tracks

    static bool Fits(bool[] cells, int cols, int rowCap, int row, int col, int rowSpan, int colSpan)
    {
        if (col + colSpan > cols)
        {
            return false;
        }

        for (int r = row; r < row + rowSpan && r < rowCap; r++)
        {
            for (int c = col; c < col + colSpan; c++)
            {
                if (cells[r * cols + c])
                {
                    return false;
                }
            }
        }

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
        else
        {
            tr.Base = min;
        }

        if (g.MaxKind == TrackSizing.Fr) { tr.Fr = MathF.Max(0, g.Max); tr.Limit = float.PositiveInfinity; }
        else
        {
            float max = Fixed(g.MaxKind, g.Max, basis);
            if (float.IsNaN(max)) { tr.Limit = float.PositiveInfinity; tr.MaxAuto = true; }
            else
            {
                tr.Limit = MathF.Max(max, tr.Base);
            }
        }
        return tr;
    }

    /// <summary>A track a parent grid has sized for a subgrid; one it has not yet sized is auto.</summary>
    static Track Given(float size) => float.IsNaN(size) ? Init(GridTrack.Auto, float.NaN) : new Track { Base = size, Limit = size };

    /// <summary>Whether an item counts in sizing one axis's tracks: the grid's own pass, or a subgrid's own columns.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static bool Counts(in Item it, int owner, byte axis) => owner < 0 ? (it.Sizes & axis) != 0 : it.Owner == owner;

    /// <summary>
    /// Size one axis's tracks (CSS's track sizing, simplified): content sets intrinsic minimums and maximums,
    /// tracks grow toward their maximums while there is room, fr tracks share what is left, and with
    /// <paramref name="stretch"/> auto tracks share anything still spare. Results are in each track's Base.
    /// The items counted are those that size these tracks (see <see cref="Counts"/>).
    /// </summary>
    static void SizeTracks(LayoutTree t, Span<Item> items, int ni, int owner, Span<Track> tracks, int n, float gap, float space, float availOther,
        bool columns, in Axis colAxis, in Axis rowAxis, bool stretch)
    {
        byte axis = columns ? ColAxis : RowAxis;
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
                        if (!Counts(it, owner, axis))
                        {
                            continue;
                        }

                        int start = columns ? it.Col : it.Row, span = columns ? it.ColSpan : it.RowSpan;
                        if ((span == 1) != (pass == 0) || start >= n)
                        {
                            continue;
                        }

                        span = Math.Min(span, n - start);
                        bool needed = false;
                        for (int k = start; k < start + span; k++)
                        {
                            needed |= tracks[k].MinAuto || tracks[k].MaxAuto || (tracks[k].Fr > 0 && indefinite);
                        }

                        if (!needed)
                        {
                            continue;
                        }

                        Contributions(t, ref it, columns, colAxis, rowAxis, availOther, out float minC, out float maxC);
                        if (span == 1)
                        {
                            ref var tr = ref tracks[start];
                            if (tr.MinAuto)
                            {
                                tr.Base = MathF.Max(tr.Base, minC);
                            }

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
                            if (tracks[k].MinAuto || tracks[k].MaxAuto)
                            {
                                autos++;
                            }
                        }
                        if (autos == 0)
                        {
                            continue;
                        }

                        float addMin = MathF.Max(0, minC - have) / autos, addMax = MathF.Max(0, maxC - haveMax) / autos;
                        for (int k = start; k < start + span; k++)
                        {
                            ref var tr = ref tracks[k];
                            if (!tr.MinAuto && !tr.MaxAuto)
                            {
                                continue;
                            }

                            if (tr.MinAuto)
                            {
                                tr.Base += addMin;
                            }

                            content[k] = MathF.Max(content[k], MathF.Max(tr.Base, content[k] + addMax));
                        }
                    }
                }
            }
            for (int k = 0; k < n; k++)
            {
                ref var tr = ref tracks[k];
                if (tr.MaxAuto)
                {
                    tr.Limit = MathF.Max(tr.Base, content[k]);
                }
            }

            // Grow non-flexible tracks toward their maximums: all the way when the space is unknown (they take
            // their natural sizes), else equally while there is room.
            float used = gap * (n - 1);
            for (int k = 0; k < n; k++)
            {
                used += tracks[k].Base;
            }

            if (indefinite)
            {
                for (int k = 0; k < n; k++)
                {
                    if (tracks[k].Fr == 0 && float.IsFinite(tracks[k].Limit))
                    {
                        tracks[k].Base = tracks[k].Limit;
                    }
                }
            }
            else
            {
                float free = space - used;
                for (int round = 0; round < n && free > 0.001f; round++)
                {
                    int growing = 0;
                    for (int k = 0; k < n; k++)
                    {
                        if (tracks[k].Fr == 0 && tracks[k].Limit > tracks[k].Base)
                        {
                            growing++;
                        }
                    }

                    if (growing == 0)
                    {
                        break;
                    }

                    float share = free / growing;
                    for (int k = 0; k < n; k++)
                    {
                        ref var tr = ref tracks[k];
                        if (tr.Fr != 0 || tr.Limit <= tr.Base)
                        {
                            continue;
                        }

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
                    {
                        if (tracks[k].Fr > 0)
                        {
                            frSize = MathF.Max(frSize, MathF.Max(tracks[k].Base, content[k]) / MathF.Max(tracks[k].Fr, 1));
                        }
                    }
                }
                else
                {
                    float left = space - gap * (n - 1), sumFr = 0;
                    for (int k = 0; k < n; k++)
                    {
                        if (tracks[k].Fr > 0)
                        {
                            sumFr += tracks[k].Fr;
                        }
                        else
                        {
                            left -= tracks[k].Base;
                        }
                    }
                    // A track whose minimum exceeds its share keeps its minimum and drops out of the sharing.
                    if (n > 128)
                    {
                        rentedFixed = ArrayPool<bool>.Shared.Rent(n);
                    }

                    Span<bool> fixedFr = rentedFixed != null ? rentedFixed.AsSpan(0, n) : stackalloc bool[n];
                    fixedFr.Clear();
                    frSize = 0;
                    for (int round = 0; round <= n; round++)
                    {
                        frSize = sumFr > 0 ? MathF.Max(0, left) / MathF.Max(sumFr, 1) : 0;
                        bool changed = false;
                        for (int k = 0; k < n; k++)
                        {
                            if (tracks[k].Fr == 0 || fixedFr[k] || tracks[k].Base <= tracks[k].Fr * frSize)
                            {
                                continue;
                            }

                            fixedFr[k] = true;
                            sumFr -= tracks[k].Fr;
                            left -= tracks[k].Base;
                            changed = true;
                        }
                        if (!changed)
                        {
                            break;
                        }
                    }
                }
                for (int k = 0; k < n; k++)
                {
                    if (tracks[k].Fr > 0)
                    {
                        tracks[k].Base = MathF.Max(tracks[k].Base, tracks[k].Fr * frSize);
                    }
                }
            }

            // Stretch auto tracks into what is still spare.
            if (stretch && !indefinite)
            {
                float total = gap * (n - 1);
                int autos = 0;
                for (int k = 0; k < n; k++)
                {
                    total += tracks[k].Base;
                    if (tracks[k].MaxAuto)
                    {
                        autos++;
                    }
                }
                if (autos > 0 && space > total)
                {
                    for (int k = 0; k < n; k++)
                    {
                        if (tracks[k].MaxAuto)
                        {
                            tracks[k].Base += (space - total) / autos;
                        }
                    }
                }
            }
        }
        finally
        {
            if (rentedContent != null)
            {
                ArrayPool<float>.Shared.Return(rentedContent);
            }

            if (rentedFixed != null)
            {
                ArrayPool<bool>.Shared.Return(rentedFixed);
            }
        }
    }

    /// <summary>
    /// An item's smallest and natural size on one axis, margins included. Across columns: laid out with no
    /// room (so text wraps at every chance) and with unlimited room. Down rows: its height at the width of the
    /// columns it spans (both the same), or of a subgrid's own columns it sits in.
    /// </summary>
    static void Contributions(LayoutTree t, ref Item it, bool columns, in Axis colAxis, in Axis rowAxis, float availH, out float min, out float max)
    {
        ref readonly var cs = ref t.StyleOf(it.Node);
        if (columns)
        {
            float mx = it.MarginL + it.MarginR;
            float fixedW = cs.Width.Kind == LengthKind.Px ? cs.Width.Value : float.NaN;
            if (!float.IsNaN(fixedW)) { min = max = fixedW + mx; return; }
            min = LayoutItem(t, ref it, float.NaN, float.NaN, 0, availH, false, colAxis, rowAxis, 0, 0).Item1 + mx;
            max = LayoutItem(t, ref it, float.NaN, float.NaN, float.PositiveInfinity, availH, false, colAxis, rowAxis, 0, 0).Item1 + mx;
            if (max < min)
            {
                max = min;
            }

            return;
        }
        float my = it.MarginT + it.MarginB;
        float width = (it.Through & ColAxis) != 0 ? Area(colAxis.Tracks, it.Col, it.ColSpan, colAxis.Gap) : it.KnownW;
        width = MathF.Max(0, width - it.MarginL - it.MarginR);
        float kw = (it.Subgrid & ColAxis) != 0 || it.AlignX == Align.Stretch && cs.Width.IsAuto ? width : float.NaN;
        min = max = LayoutItem(t, ref it, kw, float.NaN, width, float.PositiveInfinity, false, colAxis, rowAxis, 0, 0).Item2 + my;
    }

    /// <summary>
    /// Lay out or measure an item. A subgrid first gets the tracks it spans on the axes it shares, as far as
    /// they are known, and its cached layout is dropped: it depends on them, and the cache keys only its own
    /// constraints. <paramref name="x"/> and <paramref name="y"/> are where its border box goes, for positions.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static (float, float) LayoutItem(LayoutTree t, ref Item it, float kw, float kh, float aw, float ah, bool perform, in Axis cols, in Axis rows, float x, float y) =>
        it.Subgrid == 0 ? FlexLayout.Layout(t, it.Node, kw, kh, aw, ah, perform) : LayoutSubgrid(t, ref it, kw, kh, aw, ah, perform, cols, rows, x, y);

    static (float, float) LayoutSubgrid(LayoutTree t, ref Item it, float kw, float kh, float aw, float ah, bool perform, in Axis cols, in Axis rows, float x, float y)
    {
        ref readonly var ss = ref t.StyleOf(it.Node);
        var f = PushFrame(t, it.Node);
        f.Cols = (it.Subgrid & ColAxis) != 0 ? it.ColSpan : 0;
        f.Rows = (it.Subgrid & RowAxis) != 0 ? it.RowSpan : 0;
        Hand(ref f.ColSize, ref f.ColPos, f.Cols, it.Col, (it.Through & ColAxis) != 0 ? cols : default, perform ? x : float.NaN);
        Hand(ref f.RowSize, ref f.RowPos, f.Rows, it.Row, (it.Through & RowAxis) != 0 ? rows : default, perform ? y : float.NaN);
        f.ColGap = !cols.Tracks.IsEmpty ? cols.Gap : ss.ColumnGap;
        f.RowGap = !rows.Tracks.IsEmpty ? rows.Gap : ss.RowGap;
        f.ColLead = it.MarginL + ss.Padding.Left + ss.BorderWidths.Left;
        f.ColTrail = it.MarginR + ss.Padding.Right + ss.BorderWidths.Right;
        f.RowLead = it.MarginT + ss.Padding.Top + ss.BorderWidths.Top;
        f.RowTrail = it.MarginB + ss.Padding.Bottom + ss.BorderWidths.Bottom;
        t.Nodes[it.Node].Flags &= ~(LayoutTree.RecordFlags.SizeValid | LayoutTree.RecordFlags.LayoutValid);
        try { return FlexLayout.Layout(t, it.Node, kw, kh, aw, ah, perform); }
        finally { t.SubgridDepth--; }

        static void Hand(ref float[] size, ref float[] pos, int n, int start, in Axis axis, float origin)
        {
            if (size.Length < n) { size = new float[Math.Max(n, size.Length * 2)]; pos = new float[size.Length]; }
            for (int k = 0; k < n; k++)
            {
                size[k] = axis.Sized && start + k < axis.Tracks.Length ? axis.Tracks[start + k].Base : float.NaN;
                pos[k] = axis.Placed && !float.IsNaN(origin) ? axis.Tracks[start + k].Pos - origin : float.NaN;
            }
        }
    }

    /// <summary>
    /// <paramref name="n"/> entries from a scratch stack the tree keeps, above those its callers hold. A grid
    /// inside a grid takes more on top, and grows the stack into a new array if need be: the callers' spans
    /// keep the old one.
    /// </summary>
    static Span<T> Take<T>(ref T[] stack, ref int top, int n)
    {
        if (top + n > stack.Length)
        {
            Array.Resize(ref stack, Math.Max(top + n, stack.Length * 2));
        }

        var span = stack.AsSpan(top, n);
        top += n;
        return span;
    }

    static SubgridFrame PushFrame(LayoutTree t, int node)
    {
        if (t.SubgridDepth == t.SubgridFrames.Length)
        {
            var grown = new SubgridFrame[Math.Max(4, t.SubgridFrames.Length * 2)];
            t.SubgridFrames.CopyTo(grown, 0);
            t.SubgridFrames = grown;
        }
        var f = t.SubgridFrames[t.SubgridDepth] ??= new SubgridFrame();
        t.SubgridDepth++;
        f.Node = node;
        return f;
    }

    /// <summary>Lay tracks out from <paramref name="start"/>, sharing <paramref name="free"/> space as <paramref name="align"/> says.</summary>
    static void PlaceTracks(Span<Track> tracks, int n, float gap, float free, float start, AlignContent align)
    {
        float at = start, extra = 0;
        switch (align)
        {
            case AlignContent.Center: at += free / 2; break;
            case AlignContent.End: at += free; break;
            case AlignContent.SpaceBetween: if (free > 0 && n > 1) { extra = free / (n - 1); } break;
            case AlignContent.SpaceAround: if (free > 0) { extra = free / n; at += extra / 2; } break;
        }
        for (int k = 0; k < n; k++)
        {
            tracks[k].Pos = at;
            at += tracks[k].Base + gap + extra;
        }
    }

    /// <summary>The start and size of the area <paramref name="span"/> tracks from <paramref name="start"/> cover.</summary>
    static (float, float) Area(Span<Track> tracks, int start, int span, int n, float gap)
    {
        if (start >= n)
        {
            return (tracks[n - 1].Pos + tracks[n - 1].Base, 0);
        }

        int last = Math.Min(n, start + span) - 1;
        return (tracks[start].Pos, tracks[last].Pos + tracks[last].Base - tracks[start].Pos);
    }

    /// <summary>The size of the area <paramref name="span"/> tracks from <paramref name="start"/> cover, from sizes alone.</summary>
    static float Area(Span<Track> tracks, int start, int span, float gap)
    {
        float size = gap * (span - 1);
        for (int c = start; c < start + span; c++)
        {
            size += tracks[c].Base;
        }

        return size;
    }
}
