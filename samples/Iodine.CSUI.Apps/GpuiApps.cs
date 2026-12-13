using Iodine.CSUI.Apps;
using Iodine.CSUI.Gpui;

using static Iodine.CSUI.Gpui.Ui;

namespace Iodine.CSUI.Gpui.Apps;

public sealed record RowData(int Id, string IdText, string Label);

/// <summary>Stateless element builders shared by the plain and cached table variants.</summary>
static class Parts
{
    public static Div Button(string label, Listener<ClickEvent> onClick) =>
        Div().Flex().ItemsCenter().JustifyCenter().H(30).Px(12).Rounded(6)
            .Bg(AppTheme.Button).HoverBg(AppTheme.ButtonHover).Border(1).BorderColor(AppTheme.Border)
            .OnClick(onClick)
            .Child(label);

    public static Div Row(RowData r, bool selected, Listener<ClickEvent> onSelect, Listener<ClickEvent> onRemove) =>
        Div().Flex().ItemsCenter().H(AppTheme.RowHeight).Px(16).BorderB(1).BorderColor(AppTheme.RowBorder)
            .HoverBg(AppTheme.RowHover).Bg(selected ? AppTheme.Selected : Rgba.Transparent)
            .OnClick(onSelect)
            .Child(Div().W(72).TextColor(AppTheme.Muted).Child(r.IdText))
            .Child(Div().Flex1().Child(r.Label))
            .Child(Div().Flex().ItemsCenter().JustifyCenter().Size(22).Rounded(4)
                .TextColor(AppTheme.Danger).HoverBg(AppTheme.DangerHover).OnClick(onRemove).Child("×"));

    public static Div Counter(int count, Listener<ClickEvent> onIncrement) =>
        Div().Flex().ItemsCenter().JustifyEnd().Gap(10).W(170).H(30)
            .Child(Div().TextColor(AppTheme.Muted).Child($"Clicks: {count}"))
            .Child(Button("+1", onIncrement));
}

/// <summary>Counter as its own entity (used by the cached variant so it can be cached on its own).</summary>
public sealed class CounterView : IRender<CounterView>
{
    public int Count;
    public Element Render(Window window, Context<CounterView> cx) =>
        Parts.Counter(Count, cx.Listener<ClickEvent>((self, _, _, c) => { self.Count++; c.Notify(); }));
}

/// <summary>A row as its own entity (cached variant): re-renders only when it is notified or moves.</summary>
public sealed class RowView(RowData data, Entity<TableView> table) : IRender<RowView>
{
    public RowData Data = data;
    public bool Selected;

    public Element Render(Window window, Context<RowView> cx)
    {
        // Plain listeners that capture the id: they update the table without leasing this row,
        // because the table touches row entities while handling the click.
        int id = Data.Id;
        return Parts.Row(Data, Selected,
            (_, _, app) => table.Update(app, (t, tc) => t.SelectId(id, tc)),
            (_, _, app) => table.Update(app, (t, tc) => t.RemoveId(id, tc)));
    }
}

/// <summary>
/// The table app in GPUI's context model. All state lives in entities; every change goes through
/// an update that ends with <c>cx.Notify()</c>, and the window re-renders the notified views.
/// With <c>cachedRows</c> each row is an entity embedded via <c>Cached(...)</c>.
/// </summary>
public sealed class TableView : IRender<TableView>
{
    readonly DataGen _gen = new();
    readonly bool _cached;
    readonly string _label;
    readonly ScrollHandle _scroll = new();
    readonly Entity<CounterView>? _counterView;
    int _counter;

    // Plain variant: rows are data. Cached variant: rows are entities.
    List<RowData> _rows = new();
    List<Entity<RowView>> _rowViews = new();
    readonly Dictionary<int, Entity<RowView>> _byId = new();
    int _selectedId = -1;

    public TableView(Context<TableView> cx, bool cachedRows)
    {
        _cached = cachedRows;
        _label = cachedRows ? "gpui context · cached row views" : "gpui context";
        if (cachedRows)
        {
            _counterView = cx.New<CounterView>(_ => new CounterView());
        }
    }

    public int RowCount => _cached ? _rowViews.Count : _rows.Count;

    RowData NewRow()
    {
        var (id, label) = _gen.Next();
        return new RowData(id, id.ToString(), label);
    }

    List<RowData> Build(int n)
    {
        var list = new List<RowData>(n);
        for (int i = 0; i < n; i++)
        {
            list.Add(NewRow());
        }

        return list;
    }

    Entity<RowView> NewRowView(RowData d, Context<TableView> cx)
    {
        var table = cx.Entity;
        var e = cx.New<RowView>(_ => new RowView(d, table));
        _byId[d.Id] = e;
        return e;
    }

    void ReleaseRows(App cx)
    {
        foreach (var rv in _rowViews)
        {
            rv.Release(cx);
        }

        _rowViews.Clear();
        _byId.Clear();
    }

    // ---------------------------------------------------------------- operations

    public void Create(int n, Context<TableView> cx)
    {
        if (_cached)
        {
            ReleaseRows(cx);
            _rowViews = Build(n).Select(d => NewRowView(d, cx)).ToList();
        }
        else
        {
            _rows = Build(n);
        }

        _selectedId = -1;
        cx.Notify();
    }

    public void Append(int n, Context<TableView> cx)
    {
        if (_cached)
        {
            foreach (var d in Build(n))
            {
                _rowViews.Add(NewRowView(d, cx));
            }
        }
        else
        {
            _rows.AddRange(Build(n));
        }

        cx.Notify();
    }

    public void UpdateEvery10th(Context<TableView> cx)
    {
        if (_cached)
        {
            for (int i = 0; i < _rowViews.Count; i += 10)
            {
                _rowViews[i].Update(cx, (r, rc) => { r.Data = r.Data with { Label = r.Data.Label + " !!!" }; rc.Notify(); });
            }

            return; // the rows were notified; the table itself did not change
        }
        for (int i = 0; i < _rows.Count; i += 10)
        {
            _rows[i] = _rows[i] with { Label = _rows[i].Label + " !!!" };
        }

        cx.Notify();
    }

    public void SelectId(int id, Context<TableView> cx)
    {
        if (id == _selectedId)
        {
            return;
        }

        if (_cached)
        {
            // Only the previously and newly selected rows are notified.
            if (_byId.TryGetValue(_selectedId, out var prev))
            {
                prev.Update(cx, (r, rc) => { r.Selected = false; rc.Notify(); });
            }

            if (_byId.TryGetValue(id, out var next))
            {
                next.Update(cx, (r, rc) => { r.Selected = true; rc.Notify(); });
            }

            _selectedId = id;
            return;
        }
        _selectedId = id;
        cx.Notify();
    }

    public void SelectIndex(int index, Context<TableView> cx) =>
        SelectId(_cached ? _rowViews[index].Read(cx).Data.Id : _rows[index].Id, cx);

    public void SwapRows(Context<TableView> cx)
    {
        int n = RowCount;
        if (n < 999)
        {
            return;
        }

        if (_cached)
        {
            (_rowViews[1], _rowViews[998]) = (_rowViews[998], _rowViews[1]);
        }
        else
        {
            (_rows[1], _rows[998]) = (_rows[998], _rows[1]);
        }

        cx.Notify();
    }

    public void RemoveAt(int index, Context<TableView> cx)
    {
        if (_cached)
        {
            var rv = _rowViews[index];
            _byId.Remove(rv.Read(cx).Data.Id);
            rv.Release(cx);
            _rowViews.RemoveAt(index);
        }
        else
        {
            _rows.RemoveAt(index);
        }

        cx.Notify();
    }

    public void RemoveId(int id, Context<TableView> cx)
    {
        int idx = _cached ? (_byId.TryGetValue(id, out var e) ? _rowViews.IndexOf(e) : -1) : _rows.FindIndex(r => r.Id == id);
        if (idx >= 0)
        {
            RemoveAt(idx, cx);
        }
    }

    public void Clear(Context<TableView> cx)
    {
        if (_cached)
        {
            ReleaseRows(cx);
        }
        else
        {
            _rows.Clear();
        }

        cx.Notify();
    }

    public void Increment(Context<TableView> cx)
    {
        if (_counterView != null)
        {
            _counterView.Update(cx, (c, cc) => { c.Count++; cc.Notify(); });
        }
        else { _counter++; cx.Notify(); }
    }

    // ---------------------------------------------------------------- render

    public Element Render(Window window, Context<TableView> cx)
    {
        Element counter = _counterView != null
            ? _counterView.Cached(s => s.W(170).H(30))
            : Parts.Counter(_counter, cx.Listener<ClickEvent>((t, _, _, c) => t.Increment(c)));

        var rowsContainer = Div().Flex1().FlexCol().OverflowYScroll().TrackScroll(_scroll);
        if (_cached)
        {
            foreach (var rv in _rowViews)
            {
                rowsContainer.Child(rv.Cached(s => s.WFull().H(AppTheme.RowHeight)));
            }
        }
        else
        {
            foreach (var r in _rows)
            {
                int id = r.Id;
                rowsContainer.Child(Parts.Row(r, r.Id == _selectedId,
                    cx.Listener<ClickEvent>((t, _, _, c) => t.SelectId(id, c)),
                    cx.Listener<ClickEvent>((t, _, _, c) => t.RemoveId(id, c))));
            }
        }

        return Div().SizeFull().FlexCol().Bg(AppTheme.Background).TextColor(AppTheme.Text).TextSize(14)
            .Child(Div().Flex().ItemsCenter().JustifyBetween().H(AppTheme.HeaderHeight).Px(16)
                .Bg(AppTheme.Surface).BorderB(1).BorderColor(AppTheme.Border)
                .Child(Div().Flex().ItemsCenter().Gap(10)
                    .Child(Div().Size(10).RoundedFull().Bg(AppTheme.Accent))
                    .Child(Div().TextLg().Child("Iodine"))
                    .Child(Div().TextColor(AppTheme.Muted).Child(_label)))
                .Child(counter))
            .Child(Div().Flex().ItemsCenter().Gap(8).P(12).H(AppTheme.ToolbarHeight).BorderB(1).BorderColor(AppTheme.Border)
                .Child(Parts.Button("Create 1,000", cx.Listener<ClickEvent>((t, _, _, c) => t.Create(1000, c))))
                .Child(Parts.Button("Create 10,000", cx.Listener<ClickEvent>((t, _, _, c) => t.Create(10000, c))))
                .Child(Parts.Button("Append 1,000", cx.Listener<ClickEvent>((t, _, _, c) => t.Append(1000, c))))
                .Child(Parts.Button("Update every 10th", cx.Listener<ClickEvent>((t, _, _, c) => t.UpdateEvery10th(c))))
                .Child(Parts.Button("Swap rows", cx.Listener<ClickEvent>((t, _, _, c) => t.SwapRows(c))))
                .Child(Parts.Button("Clear", cx.Listener<ClickEvent>((t, _, _, c) => t.Clear(c))))
                .Child(Div().Flex1())
                .Child(Div().TextColor(AppTheme.Muted).Child($"{RowCount:N0} rows")))
            .Child(rowsContainer);
    }
}

/// <summary><see cref="ITableApp"/> adapter: drives the root entity through <c>App.Update</c>.</summary>
public sealed class GpuiTableApp : ITableApp
{
    readonly App _app;
    readonly Window _window;
    readonly Entity<TableView> _table;

    public GpuiTableApp(IRenderHost host, bool cachedRows)
    {
        _app = new App(host.Text);
        Entity<TableView> table = null!;
        _window = _app.OpenWindow(host, app => table = app.New<TableView>(cx => new TableView(cx, cachedRows)));
        _table = table;
        Name = cachedRows ? "gpui-cached" : "gpui";
    }

    public string Name { get; }
    public int RowCount => _table.Read(_app).RowCount;
    public Window Window => _window;

    public void Create(int count) => _table.Update(_app, (t, cx) => t.Create(count, cx));
    public void Append(int count) => _table.Update(_app, (t, cx) => t.Append(count, cx));
    public void UpdateEvery10th() => _table.Update(_app, (t, cx) => t.UpdateEvery10th(cx));
    public void Select(int index) => _table.Update(_app, (t, cx) => t.SelectIndex(index, cx));
    public void SwapRows() => _table.Update(_app, (t, cx) => t.SwapRows(cx));
    public void Remove(int index) => _table.Update(_app, (t, cx) => t.RemoveAt(index, cx));
    public void Clear() => _table.Update(_app, (t, cx) => t.Clear(cx));
    public void IncrementCounter() => _table.Update(_app, (t, cx) => t.Increment(cx));
    public void Dispatch(InputEvent e) => _window.Dispatch(e);
    public bool Draw() => _window.Draw();
    public FrameStats LastStats => _window.LastStats;
    internal Scene Scene => _window.Scene;
    public void Dispose() { }
}

// -------------------------------------------------------------------- grid

public sealed class GridRowView(float[] hues, int offset, int cols) : IRender<GridRowView>
{
    public Element Render(Window window, Context<GridRowView> cx) => GridView.RowElement(hues, offset, cols);
}

public sealed class GridView : IRender<GridView>
{
    public readonly float[] Hues;
    public readonly int Cols, Rows;
    public readonly List<Entity<GridRowView>>? RowViews;

    public GridView(Context<GridView> cx, int cols, int rows, bool cached)
    {
        Cols = cols; Rows = rows;
        Hues = new float[cols * rows];
        for (int i = 0; i < Hues.Length; i++)
        {
            Hues[i] = (i % cols) / (float)cols * 0.6f + (i / cols) / (float)rows * 0.4f;
        }

        if (cached)
        {
            RowViews = new();
            for (int r = 0; r < rows; r++)
            {
                int offset = r * cols;
                RowViews.Add(cx.New<GridRowView>(_ => new GridRowView(Hues, offset, cols)));
            }
        }
    }

    internal static Div RowElement(float[] hues, int offset, int cols)
    {
        var row = Div().Flex().Flex1().Gap(1);
        for (int c = 0; c < cols; c++)
        {
            row.Child(Div().Flex1().Bg(AppTheme.CellColor(hues[offset + c])));
        }

        return row;
    }

    public Element Render(Window window, Context<GridView> cx)
    {
        var grid = Div().SizeFull().FlexCol().Gap(1).P(1).Bg(AppTheme.Background);
        for (int r = 0; r < Rows; r++)
        {
            grid.Child(RowViews != null ? RowViews[r].Cached(s => s.Flex1()) : RowElement(Hues, r * Cols, Cols));
        }

        return grid;
    }
}

public sealed class GpuiGridApp : IGridApp
{
    readonly App _app;
    readonly Window _window;
    readonly Entity<GridView> _grid;
    readonly HashSet<int> _touchedRows = new();

    public GpuiGridApp(IRenderHost host, int cols, int rows, bool cachedRows)
    {
        _app = new App(host.Text);
        Entity<GridView> grid = null!;
        _window = _app.OpenWindow(host, app => grid = app.New<GridView>(cx => new GridView(cx, cols, rows, cachedRows)));
        _grid = grid;
        Name = cachedRows ? "gpui-cached" : "gpui";
    }

    public string Name { get; }

    int[] _cells = Array.Empty<int>();
    int _cellCount;
    float _shift;

    public void Recolor(ReadOnlySpan<int> cells, float hueShift)
    {
        if (_cells.Length < cells.Length)
        {
            _cells = new int[cells.Length];
        }

        cells.CopyTo(_cells);
        _cellCount = cells.Length;
        _shift = hueShift;
        _grid.Update(_app, (g, cx) =>
        {
            for (int k = 0; k < _cellCount; k++)
            {
                g.Hues[_cells[k]] += _shift;
            }

            if (g.RowViews == null) { cx.Notify(); return; }
            // Cached variant: only the rows that contain a changed cell are notified.
            _touchedRows.Clear();
            for (int k = 0; k < _cellCount; k++)
            {
                _touchedRows.Add(_cells[k] / g.Cols);
            }

            foreach (var r in _touchedRows)
            {
                g.RowViews[r].Update(cx, (_, rc) => rc.Notify());
            }
        });
    }

    public bool Draw() => _window.Draw();
    public FrameStats LastStats => _window.LastStats;
    internal Scene Scene => _window.Scene;
    public void Dispose() { }
}
