using System.Runtime.InteropServices;

namespace Iodine.CSUI.Fathom;

/// <summary>Which half of a row a line of the graph crosses.</summary>
enum EdgeKind : byte
{
    /// <summary>Straight through, for a commit further down.</summary>
    Pass,

    /// <summary>From the row above to the commit.</summary>
    In,

    /// <summary>From the commit to the row under it.</summary>
    Out,
}

/// <summary>One line of the graph within a row: from a lane at its top to a lane at its bottom.</summary>
readonly record struct GraphEdge(EdgeKind Kind, int From, int To);

/// <summary>
/// The lines that run down the graph at one row: for each lane, the commit it is on its way to. Walking the rows in git's
/// order, a commit takes the lane that waits for it, and leaves it to its first parent.
/// </summary>
sealed class Lanes
{
    readonly List<int> _waiting = [];

    /// <summary>How many lanes there are, free ones between others counted.</summary>
    public int Count => _waiting.Count;

    public int[] Snapshot() => [.. _waiting];

    public void Restore(int[] lanes)
    {
        _waiting.Clear();
        _waiting.AddRange(lanes);
    }

    /// <summary>Goes past a row, writing its lines to a page when one is given.</summary>
    public void Step(CommitLog log, int row, GraphPage? page)
    {
        int id = log.IdAt(row);
        int lane = _waiting.IndexOf(id);
        bool tip = lane < 0;
        if (tip)
        {
            lane = Free();
        }

        page?.Row(lane);
        for (int i = 0; i < _waiting.Count; i++)
        {
            if (_waiting[i] == id)
            {
                page?.Add(new GraphEdge(EdgeKind.In, i, lane));
                _waiting[i] = -1;
            }
            else if (_waiting[i] >= 0)
            {
                page?.Add(new GraphEdge(EdgeKind.Pass, i, i));
            }
        }

        // hold the commit's own lane, so that a second parent isn't given it
        _waiting[lane] = id;
        bool kept = false;
        for (int p = 0, count = log.ParentCountOf(row); p < count; p++)
        {
            int parent = log.ParentIdAt(row, p);
            int to = _waiting.IndexOf(parent);
            if (to < 0)
            {
                to = p == 0 ? lane : Free();
                kept |= p == 0;
                _waiting[to] = parent;
            }

            page?.Add(new GraphEdge(EdgeKind.Out, lane, to));
        }

        if (!kept)
        {
            _waiting[lane] = -1;
        }

        while (_waiting.Count > 0 && _waiting[^1] < 0)
        {
            _waiting.RemoveAt(_waiting.Count - 1);
        }
    }

    int Free()
    {
        int free = _waiting.IndexOf(-1);
        if (free < 0)
        {
            free = _waiting.Count;
            _waiting.Add(-1);
        }

        return free;
    }
}

/// <summary>The graph of <see cref="CommitLog.PageRows"/> rows, worked out when they show. A page is filled again for others.</summary>
sealed class GraphPage
{
    readonly List<GraphEdge> _edges = [];
    readonly List<(int Lane, int First)> _rows = [];

    internal Lanes Lanes { get; } = new();

    public int Page { get; private set; } = -1;

    /// <summary>How many of its rows were read when it was worked out.</summary>
    public int Rows => _rows.Count;

    internal void Begin(int page)
    {
        Page = page;
        _edges.Clear();
        _rows.Clear();
    }

    internal void Row(int lane) => _rows.Add((lane, _edges.Count));

    internal void Add(GraphEdge edge) => _edges.Add(edge);

    public int LaneOf(int row) => _rows[row].Lane;

    public ReadOnlySpan<GraphEdge> EdgesOf(int row)
    {
        int first = _rows[row].First, end = row + 1 < _rows.Count ? _rows[row + 1].First : _edges.Count;
        return CollectionsMarshal.AsSpan(_edges)[first..end];
    }
}

/// <summary>The graph as it is drawn: the few pages in view, kept and used again.</summary>
sealed class GraphPages(CommitLog log)
{
    readonly GraphPage[] _pages = [new(), new(), new(), new()];

    /// <summary>The page a row is on, and its place there.</summary>
    /// <param name="row">The row.</param>
    /// <param name="rows">How many rows have been read.</param>
    public (GraphPage Page, int Row) At(int row, int rows)
    {
        int number = row / CommitLog.PageRows, at = row % CommitLog.PageRows;
        var page = _pages[number % _pages.Length];
        if (page.Page != number || page.Rows <= at)
        {
            log.ReadGraph(number, rows, page);
        }

        return (page, at);
    }
}
