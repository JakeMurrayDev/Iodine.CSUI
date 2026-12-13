using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Apps.Signals;

/// <summary>A row: immutable id, reactive label. The id is formatted straight into its text node, so it needs no string.</summary>
public sealed class Row(int id, string label)
{
    public readonly int Id = id;
    public readonly Signal<string> Label = new(label);
    string? _marked;

    /// <summary>The label the row was made with.</summary>
    public string Plain { get; } = label;

    /// <summary>The first label with " !!!" after it, made the first time it's asked for.</summary>
    public string Marked => _marked ??= Plain + " !!!";
}

/// <summary>
/// The table app with fine-grained signals. The component function runs once; afterwards each
/// change re-runs only the effects that read the changed signal (a label text, one row's
/// background, the keyed list) and they patch the retained nodes directly.
/// </summary>
public sealed class SignalsTableApp : ITableApp
{
    readonly DataGen _gen = new();
    readonly Signal<IReadOnlyList<Row>> _rows = new(Array.Empty<Row>());
    readonly Signal<int> _selected = new(-1);
    readonly Signal<int> _counter = new(0);
    Selector<int> _isSelected = null!;
    readonly SignalWindow _window;
    readonly string _label;

    public SignalsTableApp(IRenderHost host, string label = "signals · solid-style")
    {
        _label = label;
        _window = SignalWindow.Mount(host, App);
    }

    public string Name => "signals";
    public int RowCount => _rows.Peek().Count;
    public int RowIdAt(int index) => _rows.Peek()[index].Id;
    public Signal<string> LabelAt(int index) => _rows.Peek()[index].Label;
    public int SelectedId => _selected.Peek();
    public SignalWindow Window => _window;

    // ---------------------------------------------------------------- components

    static Node Button(string label, Action onClick) =>
        Div().Flex().ItemsCenter().JustifyCenter().H(30).Px(12).Rounded(6)
            .Bg(AppTheme.Button).HoverBg(AppTheme.ButtonHover).Border(1).BorderColor(AppTheme.Border)
            .OnClick(_ => onClick())
            .Child(Text(label));

    Node RowNode(Row r) =>
        Div().Flex().ItemsCenter().H(AppTheme.RowHeight).Px(16).BorderB(1).BorderColor(AppTheme.RowBorder)
            .HoverBg(AppTheme.RowHover)
            .Bg(() => _isSelected.IsSelected(r.Id) ? AppTheme.Selected : Rgba.Transparent)
            .OnClick(_ => _selected.Value = r.Id)
            .Child(Div().W(72).TextColor(AppTheme.Muted).Child(Text(r.Id)))
            .Child(Div().Flex1().Child(Text(r.Label)))
            .Child(Div().Flex().ItemsCenter().JustifyCenter().Size(22).Rounded(4)
                .TextColor(AppTheme.Danger).HoverBg(AppTheme.DangerHover).OnClick(_ => RemoveId(r.Id)).Child(Text("×")));

    Node App()
    {
        _isSelected = new Selector<int>(_selected);
        return Div().SizeFull().FlexCol().Bg(AppTheme.Background).TextColor(AppTheme.Text).TextSize(14)
            .Child(Div().Flex().ItemsCenter().JustifyBetween().H(AppTheme.HeaderHeight).Px(16)
                .Bg(AppTheme.Surface).BorderB(1).BorderColor(AppTheme.Border)
                .Child(Div().Flex().ItemsCenter().Gap(10)
                    .Child(Div().Size(10).RoundedFull().Bg(AppTheme.Accent))
                    .Child(Div().TextLg().Child(Text("Iodine")))
                    .Child(Div().TextColor(AppTheme.Muted).Child(Text(_label))))
                .Child(Div().Flex().ItemsCenter().JustifyEnd().Gap(10).W(170).H(30)
                    .Child(Div().TextColor(AppTheme.Muted).Child(Text(t => t.Append($"Clicks: {_counter.Value}"))))
                    .Child(Button("+1", () => _counter.Value++))))
            .Child(Div().Flex().ItemsCenter().Gap(8).P(12).H(AppTheme.ToolbarHeight).BorderB(1).BorderColor(AppTheme.Border)
                .Child(Button("Create 1,000", () => Create(1000)))
                .Child(Button("Create 10,000", () => Create(10000)))
                .Child(Button("Append 1,000", () => Append(1000)))
                .Child(Button("Update every 10th", UpdateEvery10th))
                .Child(Button("Swap rows", SwapRows))
                .Child(Button("Clear", Clear))
                .Child(Div().Flex1())
                .Child(Div().TextColor(AppTheme.Muted).Child(Text(t => t.Append($"{_rows.Value.Count:N0} rows")))))
            .Child(Div().Flex1().FlexCol().OverflowYScroll().For(_rows, RowNode));
    }

    // ---------------------------------------------------------------- operations

    List<Row> Build(int n)
    {
        var list = new List<Row>(n);
        for (int i = 0; i < n; i++)
        {
            var (id, label) = _gen.Next();
            list.Add(new Row(id, label));
        }
        return list;
    }

    public void Create(int count)
    {
        using var _ = Reactive.BatchScope();
        _rows.Value = Build(count);
        _selected.Value = -1;
    }

    public void Append(int count)
    {
        var list = new List<Row>(_rows.Peek());
        list.AddRange(Build(count));
        _rows.Value = list;
    }

    public void UpdateEvery10th()
    {
        using var _ = Reactive.BatchScope();
        var rows = _rows.Peek();
        for (int i = 0; i < rows.Count; i += 10)
        {
            rows[i].Label.Value += " !!!";
        }
    }

    /// <summary>
    /// Changes every tenth label as <see cref="UpdateEvery10th"/> does, but back and forth: each one alternates between
    /// the label it was made with and that label with " !!!" after it. Done for minutes, labels keep their length
    /// rather than grow without end, and once both strings exist (one call each way) a change makes no new string.
    /// </summary>
    public void ToggleEvery10th()
    {
        using var _ = Reactive.BatchScope();
        var rows = _rows.Peek();
        for (int i = 0; i < rows.Count; i += 10)
        {
            var row = rows[i];
            row.Label.Value = ReferenceEquals(row.Label.Peek(), row.Marked) ? row.Plain : row.Marked;
        }
    }

    public void Select(int index) => _selected.Value = _rows.Peek()[index].Id;

    public void SwapRows()
    {
        var rows = _rows.Peek();
        if (rows.Count < 999)
        {
            return;
        }

        var list = new List<Row>(rows);
        (list[1], list[998]) = (list[998], list[1]);
        _rows.Value = list;
    }

    public void Remove(int index)
    {
        var list = new List<Row>(_rows.Peek());
        list.RemoveAt(index);
        _rows.Value = list;
    }

    void RemoveId(int id)
    {
        var rows = _rows.Peek();
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Id == id) { Remove(i); return; }
        }
    }

    public void Clear() => _rows.Value = Array.Empty<Row>();
    public void IncrementCounter() => _counter.Value++;
    public void Dispatch(InputEvent e) => _window.Dispatch(e);
    public bool Draw() => _window.Draw();
    public FrameStats LastStats => _window.LastStats;
    internal Scene Scene => _window.Scene;
    public void Dispose() => _window.Dispose();
}

public sealed class SignalsGridApp : IGridApp
{
    readonly Signal<float>[] _hues;
    readonly int _cols, _rows;
    readonly SignalWindow _window;

    public SignalsGridApp(IRenderHost host, int cols, int rows)
    {
        _cols = cols; _rows = rows;
        _hues = new Signal<float>[cols * rows];
        for (int i = 0; i < _hues.Length; i++)
        {
            _hues[i] = new Signal<float>((i % cols) / (float)cols * 0.6f + (i / cols) / (float)rows * 0.4f);
        }

        _window = SignalWindow.Mount(host, App);
    }

    Node App()
    {
        var grid = Div().SizeFull().FlexCol().Gap(1).P(1).Bg(AppTheme.Background);
        for (int r = 0; r < _rows; r++)
        {
            var row = Div().Flex().Flex1().Gap(1);
            for (int c = 0; c < _cols; c++)
            {
                var hue = _hues[r * _cols + c];
                row.Child(Div().Flex1().Bg(() => AppTheme.CellColor(hue.Value)));
            }
            grid.Child(row);
        }
        return grid;
    }

    public string Name => "signals";
    public SignalWindow Window => _window;

    public void Recolor(ReadOnlySpan<int> cells, float hueShift)
    {
        using var _ = Reactive.BatchScope();
        foreach (var i in cells)
        {
            _hues[i].Value += hueShift;
        }
    }

    public bool Draw() => _window.Draw();
    public FrameStats LastStats => _window.LastStats;
    internal Scene Scene => _window.Scene;
    public void Dispose() => _window.Dispose();
}
