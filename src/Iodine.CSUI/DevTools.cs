using System.Text;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// DevTools: a second window onto a running one, built from the framework's own nodes in the same store and on the
/// same thread. On the left, the window's tree of nodes; pick one in the window (the inspector's shortcut, or Pick),
/// or walk the tree with the arrow keys. On the right, under Elements, where the node sits, what it answers to and
/// its style, every property editable on the live node: type a value, step it with ↑ ↓ (Shift ×10, Alt ×0.1), or
/// drag the property's name. Edited properties are marked, and Copy as code puts the builder calls that make them on
/// the clipboard. Under Graph, the reactive computations that write to the node, what they read, back to the
/// signals at the start, with each one's value, where it was made and how often it ran; one that runs again flashes.
/// <para>While a DevTools window is open, the graph keeps where each signal, memo and effect was made and how often each
/// runs; with <c>IODINE_DEVTOOLS=1</c> set, from the start. Otherwise it keeps neither, and pays only a test of a flag.</para>
/// </summary>
public sealed class DevTools : IDisposable
{
    // A fixed dark look, whatever the app's theme.
    static readonly Rgba Back = Rgba.Hex(0x17181B), Panel = Rgba.Hex(0x1E1F23), Raised = Rgba.Hex(0x26282D),
        Line = Rgba.Hex(0x33363C), Ink = Rgba.Hex(0xDCDDE2), Dim = Rgba.Hex(0x8F96A3), Tag = Rgba.Hex(0x9CC2FF),
        Accent = Rgba.Hex(0x4C8DFF), Edited = Rgba.Hex(0xF5A623), SelectedBack = Rgba.Hex(0x264B85),
        HoverBack = Rgba.Hex(0x2A2C31), ValueInk = Rgba.Hex(0xB5E3A1), Danger = Rgba.Hex(0xF06A6A);

    static readonly TextFieldColors FieldColors = new(Background: Panel, Border: Line, FocusBorder: Accent,
        Selection: Rgba.Hex(0x3A5A8C), Caret: Ink, Placeholder: Dim);

    const float RowHeight = 20, BoxWidth = 210, BoxHeight = 64, ColumnGap = 56, BoxGap = 12, GraphPad = 16;
    const int MaxLayers = 6, MaxBoxes = 60;

    readonly SignalWindow _target;
    readonly UiStore _store;
    readonly Graph _graph;
    readonly PlatformWindow? _ownHost, _targetHost;
    readonly SignalWindow _window;

    // What the window shows, as signals: bumped when the target draws, and on DevTools' own changes.
    readonly Signal<int> _tick = new(0), _expandVersion = new(0), _editVersion = new(0), _tab = new(0);
    readonly Signal<Node> _selected = new(default);
    readonly Signal<bool> _picking = new(false);
    readonly Signal<string> _status = new("");
    readonly HashSet<(int Id, int Gen)> _expanded = new();
    readonly Dictionary<(int Id, int Gen), Dictionary<StyleField, string>> _edits = new();
    readonly Dictionary<(int Id, int Gen), (int Runs, long Until)> _runsSeen = new();
    List<TreeRow> _rows = new();
    VirtualList<TreeRow> _list = null!;
    Memo<GraphModel> _model;
    TimerHandle _refreshTimer, _flashTimer;
    bool _refreshQueued, _disposed;

    // A property's name being dragged: the field it edits, where the press began, the value then.
    (Node Label, StyleField Field, Node Input, float X, string From)? _drag;

    internal DevTools(SignalWindow target, IRenderHost host, PlatformWindow? ownHost)
    {
        _target = target;
        _store = target.Store;
        _graph = Graph.Current;
        _ownHost = ownHost;
        _targetHost = ownHost != null ? target.Host as PlatformWindow : null;
        target._devtools = this;
        GraphNotes.Opened(_graph);
        var root = target.Root;
        if (root.IsAlive)
        {
            _expanded.Add((root.Id, root.Gen));
            _selected.Value = root;
        }
        _window = SignalWindow.Mount(host, Build);
        _window.InspectorShortcut = null;   // the shortcut picks in the target, not in here
    }

    /// <summary>DevTools in a platform window of its own, closed with the target's.</summary>
    internal static DevTools InPlatformWindow(SignalWindow target, PlatformWindow targetHost)
    {
        var host = new PlatformWindow("Iodine DevTools", 1080, 720, targetHost.Text, targetHost.Gpu);
        var dev = new DevTools(target, host, host);
        host.Input += e => dev._window.Dispatch(e);
        host.Frame += () => dev._window.Draw();
        host.CloseRequested += dev.Dispose;
        targetHost.Closed += dev.Dispose;
        return dev;
    }

    /// <summary>The DevTools window.</summary>
    public SignalWindow Window => _window;

    /// <summary>The window it looks at.</summary>
    public SignalWindow Target => _target;

    /// <summary>The node shown, or the default node for none.</summary>
    public Node Selected => _selected.Peek() is { IsAlive: true } n ? n : default;

    /// <summary>
    /// How long after the target draws DevTools catches up with it: often enough to follow, seldom enough not to
    /// slow an animation. Zero catches up as the target draws.
    /// </summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>Show <paramref name="node"/>: its row opens and scrolls into view.</summary>
    public void Select(Node node)
    {
        if (_disposed || !node.IsAlive)
        {
            return;
        }

        var tree = _store.Tree;
        for (int p = tree.Parent(node.Id); p != 0; p = tree.Parent(p))
        {
            _expanded.Add((p, tree.Generation(p)));
        }

        Reactive.Batch(() =>
        {
            _selected.Value = node;
            _expandVersion.Value++;
            _status.Value = "";
        });
        int index = Flatten().FindIndex(r => r.Id == node.Id && r.Gen == node.Gen);
        if (index >= 0)
        {
            _list.ScrollToIndex(index);
        }

        _window.RequestFrame();
    }

    /// <summary>Pick a node in the target window: the one under the pointer is outlined, and a click shows it here.</summary>
    public void Pick()
    {
        if (!_disposed)
        {
            _target.StartPicking();
        }
    }

    /// <summary>Show Elements (0) or Graph (1).</summary>
    internal void ShowTab(int tab) => _tab.Value = tab;

    /// <summary>Catch up with the target now.</summary>
    public void Refresh()
    {
        if (_disposed)
        {
            return;
        }

        _refreshQueued = false;
        _refreshTimer.Cancel();
        if (_selected.Peek() is { IsAlive: false } && _target.Root.IsAlive)
        {
            _selected.Value = _target.Root;
        }

        _tick.Value++;
        _window.RequestFrame();
    }

    internal void TargetDrew()
    {
        if (_refreshQueued || _disposed)
        {
            return;
        }

        if (RefreshInterval <= TimeSpan.Zero)
        {
            Refresh();
            return;
        }
        _refreshQueued = true;
        _refreshTimer = Dispatcher.Current.After(RefreshInterval, Refresh);
    }

    internal void PickingChanged(bool picking)
    {
        if (!_disposed)
        {
            _picking.Value = picking;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _refreshTimer.Cancel();
        _flashTimer.Cancel();
        if (_target._devtools == this)
        {
            _target._devtools = null;
            if (_target.Picking)
            {
                _target.StopPicking();
            }
            else
            {
                _target.Highlight(default);
            }
        }
        GraphNotes.Closed(_graph);
        if (_targetHost != null)
        {
            _targetHost.Closed -= Dispose;
        }

        _window.Dispose();
        if (_ownHost is { } host)
        {
            // Closed at the end of this pass of the loop; its GPU resources go at the next.
            host.Close();
            Platform.Post(host.Dispose);
        }
    }

    // ---------------------------------------------------------------- the window

    Node Build()
    {
        _model = Memo(BuildGraph);
        return Div().SizeFull().FlexCol().Bg(Back).TextColor(Ink).TextSize(12)
            .Children(Toolbar(), Div().FlexRow().FlexGrow().MinH(0).Children(TreePane(), DetailsPane()));
    }

    Node Toolbar() =>
        Div().FlexRow().ItemsCenter().H(36).Px(8).Gap(6).Bg(Panel).BorderB().BorderColor(Line).Role(Role.Toolbar).Children(
            Button(() => _picking.Value ? "Picking…" : "Pick", () =>
            {
                if (_target.Picking)
                {
                    _target.StopPicking();
                }
                else
                {
                    Pick();
                }
            }, () => _picking.Value),
            Tab("Elements", 0),
            Tab("Graph", 1),
            Div().FlexGrow(),
            Text(() =>
            {
                _ = _tick.Value;
                var f = _target.LastStats;
                return $"{_target.NodeCount():N0} nodes · {SignalWindow.Num(f.CpuMs, 2)} ms · {f.Quads:N0} quads · {f.Sprites:N0} glyphs";
            }).TextColor(Dim).NoWrap());

    Node Tab(string name, int index) =>
        Button(() => name, () => _tab.Value = index, () => _tab.Value == index).Role(Role.Tab).Selected(() => _tab.Value == index);

    static Node Button(Func<string> label, Action click, Func<bool>? on = null)
    {
        var b = Div().Px(10).Py(4).Rounded(4).Cursor(CursorStyle.Pointer).Child(Text(label).NoWrap())
            .OnClick(_ => click())
            .Hover(s => s.Bg(HoverBack));
        if (on != null)
        {
            b.Bg(() => on() ? SelectedBack : Raised);
        }
        else
        {
            b.Bg(Raised);
        }

        return b;
    }

    // ---------------------------------------------------------------- the tree

    internal readonly record struct TreeRow(int Id, int Gen, int Depth, bool HasChildren, bool Expanded);

    List<TreeRow> Flatten()
    {
        var rows = new List<TreeRow>();
        var root = _target.Root;
        if (root.IsAlive)
        {
            Walk(root.Id, 0);
        }

        return rows;

        void Walk(int id, int depth)
        {
            var tree = _store.Tree;
            int gen = tree.Generation(id);
            bool has = tree.FirstChild(id) != 0, open = has && _expanded.Contains((id, gen));
            rows.Add(new TreeRow(id, gen, depth, has, open));
            if (open)
            {
                for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
                {
                    Walk(c, depth + 1);
                }
            }
        }
    }

    IReadOnlyList<TreeRow> Rows()
    {
        _ = _tick.Value;
        _ = _expandVersion.Value;
        return _rows = Flatten();
    }

    Node TreePane()
    {
        _list = VirtualList(Rows, RowHeight, Row);
        _list.SizeFull();
        return Div().W(Length.Percent(0.42f)).MinW(220).HFull().BorderR().BorderColor(Line).Focusable()
            .Role(Role.List).Label("Elements")
            .OnKeyDown(TreeKey)
            .Child(_list);
    }

    Node Row(VirtualRow<TreeRow> row)
    {
        var disclosure = Text(() => row.Item.HasChildren ? row.Item.Expanded ? "▾" : "▸" : "").W(12).TextColor(Dim)
            .OnClick(_ => Toggle(row.Item)).Focusable(false);
        var kind = Text(() =>
        {
            _ = _tick.Value;
            return Live(row.Item) ? _target.KindOf(row.Item.Id) : "";
        }).TextColor(Tag).NoWrap();
        var hint = Text(() =>
        {
            _ = _tick.Value;
            return Live(row.Item) ? Hint(row.Item.Id) : "";
        }).TextColor(Dim).NoWrap().Truncate().MinW(0).FlexShrink();
        return Div().FlexRow().ItemsCenter().H(RowHeight).Gap(4).Cursor(CursorStyle.Pointer)
            .Bind(() => row.Item.Depth, static (n, d) => n.StyleRef.Padding = new Edges(0, 6, 0, 6 + d * 14))
            .Bg(() => IsSelected(row.Item) ? SelectedBack : Rgba.Transparent)
            .Hover(s => s.Bg(HoverBack))
            .OnHover(on => _target.Highlight(on && Live(row.Item) ? _store.NodeOf(row.Item.Id) : default))
            .OnClick(e =>
            {
                if (!Live(row.Item))
                {
                    return;
                }

                Select(_store.NodeOf(row.Item.Id));
                if (e.ClickCount == 2)
                {
                    Toggle(row.Item);
                }
            })
            .Focusable(false)
            .Role(Role.ListItem)
            .Label(() =>
            {
                _ = _tick.Value;
                var r = row.Item;
                return Live(r) ? Hint(r.Id) is { Length: > 0 } h ? $"{_target.KindOf(r.Id)} {h}" : _target.KindOf(r.Id) : "";
            })
            .Selected(() => IsSelected(row.Item))
            .Expanded(() => row.Item.Expanded)
            .Children(disclosure, kind, hint);
    }

    bool Live(TreeRow r) => _store.Tree.IsLive(r.Id, r.Gen);

    bool IsSelected(TreeRow r) => _selected.Value is var s && s.Id == r.Id && s.Gen == r.Gen;

    /// <summary>What a row says after the node's kind: a text node's text, else how it lays out and what it answers to.</summary>
    string Hint(int id)
    {
        var flags = _store.Ui[id].Flags;
        if ((flags & (UiFlags.Text | UiFlags.Editor)) != 0)
        {
            string text = _store.GetText(_store.NodeOf(id)).ReplaceLineEndings("⏎");
            return $"\"{(text.Length > 40 ? text[..40] + "…" : text)}\"";
        }
        ref readonly var st = ref _store.Tree.StyleOf(id);
        var sb = new StringBuilder();
        if (st.Display == Display.Grid)
        {
            sb.Append("grid");
        }
        else if (st.Direction == FlexDirection.Row)
        {
            sb.Append("row");
        }

        if (st.Hidden)
        {
            Add("hidden");
        }

        if (LayoutTree.IsScrollContainer(st))
        {
            Add("scroll");
        }

        if (_store.Clicks[id] != null)
        {
            Add("click");
        }

        if (_store.ActionsOf(id) is { HasContext: true } a)
        {
            Add(a.Describe());
        }

        return sb.ToString();

        void Add(string s) => (sb.Length > 0 ? sb.Append(" · ") : sb).Append(s);
    }

    void Toggle(TreeRow r)
    {
        if (!r.HasChildren)
        {
            return;
        }

        if (!_expanded.Remove((r.Id, r.Gen)))
        {
            _expanded.Add((r.Id, r.Gen));
        }

        _expandVersion.Value++;
    }

    bool TreeKey(KeyDownEvent k)
    {
        var rows = _rows;
        var sel = _selected.Peek();
        int at = rows.FindIndex(r => r.Id == sel.Id && r.Gen == sel.Gen);
        switch (k.Key)
        {
            case Key.Down when at + 1 < rows.Count: Go(at + 1); return true;
            case Key.Up when at > 0: Go(at - 1); return true;
            case Key.Right when at >= 0:
                if (rows[at].HasChildren && !rows[at].Expanded)
                {
                    Toggle(rows[at]);
                }
                else if (at + 1 < rows.Count && rows[at + 1].Depth > rows[at].Depth)
                {
                    Go(at + 1);
                }

                return true;
            case Key.Left when at >= 0:
                if (rows[at].Expanded)
                {
                    Toggle(rows[at]);
                }
                else
                {
                    for (int i = at - 1; i >= 0; i--)
                    {
                        if (rows[i].Depth < rows[at].Depth) { Go(i); break; }
                    }
                }

                return true;
        }
        return false;

        void Go(int i)
        {
            if (Live(rows[i]))
            {
                Select(_store.NodeOf(rows[i].Id));
            }
        }
    }

    // ---------------------------------------------------------------- details

    Node DetailsPane() =>
        Div().FlexCol().FlexGrow().MinW(0).HFull()
            .Show(() => _tab.Value == 0, ElementsPane, GraphPane);

    Node ElementsPane() =>
        Div().FlexCol().SizeFull().MinH(0).Children(
            Div().FlexCol().P(10).Gap(3).BorderB().BorderColor(Line).Children(
                Text(() => Describe(static (d, n) => $"{d._target.KindOf(n.Id)} #{n.Id}", "No node")).SemiBold().TextSize(13),
                Text(() => Describe(static (d, n) => d.PathOf(n.Id), "")).TextColor(Dim).Truncate(),
                Text(() => Describe(static (d, n) => d.BoxText(n.Id), "")).FontMono(),
                Text(() => Describe(static (d, n) => d._target.StatesText(n.Id) is { Length: > 0 } s ? "state: " + s : "", "")).TextColor(Dim).Truncate(),
                Text(() => Describe(static (d, n) => d._target.HandlersText(n.Id) is { Length: > 0 } s ? "handles: " + s : "", "")).TextColor(Dim).Truncate()),
            Div().FlexRow().ItemsCenter().Gap(6).Px(10).Py(6).Children(
                Text("Style").SemiBold(),
                Div().FlexGrow(),
                Text(() => _status.Value).TextColor(Dim).NoWrap(),
                Button(() => "Revert", Revert),
                Button(() => "Copy as code", CopyAsCode)),
            Div().FlexCol().FlexGrow().MinH(0).OverflowYScroll().Px(10).Pb(10)
                .For(() => Fields, StyleRow));

    static readonly IReadOnlyList<StyleField> Fields = Enumerable.Range(0, StyleEdit.Count).Select(i => (StyleField)i).ToArray();

    /// <summary>Text about the selected node, read on each refresh; <paramref name="none"/> when there is none.</summary>
    string Describe(Func<DevTools, Node, string> about, string none)
    {
        _ = _tick.Value;
        _ = _editVersion.Value;
        var n = _selected.Value;
        return n.IsAlive ? about(this, n) : none;
    }

    string PathOf(int id)
    {
        var tree = _store.Tree;
        var path = new List<string>();
        for (int n = id; n != 0 && path.Count < 8; n = tree.Parent(n))
        {
            path.Add(n == _target.Root.Id ? "window" : _target.KindOf(n));
        }

        path.Reverse();
        return string.Join(" › ", path);
    }

    string BoxText(int id)
    {
        var at = _store.WindowOrigin(id);
        ref readonly var b = ref _store.Tree.Box(id);
        return $"at {SignalWindow.Num(at.X)}, {SignalWindow.Num(at.Y)}   size {SignalWindow.Num(b.Width)} × {SignalWindow.Num(b.Height)}";
    }

    Node StyleRow(StyleField f)
    {
        var info = StyleEdit.Fields[(int)f];
        var input = TextField("", null, null, FieldColors);
        _store.EditorRef(input.Id).PassesUpDown = true;
        input.FlexGrow().MinW(0).H(22).FontMono().TextColor(Ink).Label(info.Name)
            .Bind(() =>
                {
                    _ = _tick.Value;
                    _ = _editVersion.Value;
                    return _selected.Value is { IsAlive: true } n ? StyleEdit.Read(_store, n.Id, f) : "";
                }, static (n, v) => { if (!n.IsFocused) { n.Text = v; } })
            .OnKeyDown(k =>
            {
                switch (k.Key)
                {
                    case Key.Enter: Commit(input, f, input.Text); return true;
                    case Key.Escape: input.Text = Current(f); return true;
                    case Key.Up or Key.Down:
                        float step = (k.Modifiers & Modifiers.Shift) != 0 ? 10 : (k.Modifiers & Modifiers.Alt) != 0 ? 0.1f : 1;
                        if (StyleEdit.Step(f, input.Text, k.Key == Key.Up ? step : -step, AutoSize(f)) is { } next)
                        {
                            Commit(input, f, next);
                        }

                        return true;
                }
                return false;
            })
            .OnFocus(on =>
            {
                if (!on && input.IsAlive && input.Text != Current(f))
                {
                    Commit(input, f, input.Text);
                }
            });
        var label = Text(info.Name).W(96).NoWrap()
            .TextColor(() => IsDefault(f) ? Dim : Ink);
        if (info.Kind is not (StyleEdit.Kind.Color or StyleEdit.Kind.OptionalColor))
        {
            // Dragging the name sideways steps the value: a step every 2 px, ten with Shift.
            label.Cursor(CursorStyle.ResizeEW)
                .OnMouseDown(d => _drag = (label, f, input, d.Position.X, input.Text))
                .OnMouseMove(m =>
                {
                    if (_drag is not { } drag || drag.Label != label || _window.Captured != label)
                    {
                        if (_drag?.Label == label)
                        {
                            _drag = null;
                        }

                        return;
                    }
                    float steps = MathF.Round((m.Position.X - drag.X) / 2);
                    if ((m.Modifiers & Modifiers.Shift) != 0)
                    {
                        steps *= 10;
                    }

                    if (StyleEdit.Step(f, drag.From, steps, AutoSize(f)) is { } next && next != input.Text)
                    {
                        Commit(input, f, next);
                    }
                });
        }
        var swatch = info.Kind is StyleEdit.Kind.Color or StyleEdit.Kind.OptionalColor
            ? Div().W(14).H(14).Rounded(3).Border(1).BorderColor(Line).Bg(() => SwatchOf(f))
            : Div().W(14);
        var mark = Text("●").TextColor(Edited).W(12).Label($"{info.Name} edited").Hidden(() => !IsEdited(f));
        return Div().FlexRow().ItemsCenter().Gap(6).H(26).Children(mark, label, swatch, input);
    }

    string Current(StyleField f) => _selected.Peek() is { IsAlive: true } n ? StyleEdit.Read(_store, n.Id, f) : "";

    bool IsDefault(StyleField f)
    {
        _ = _tick.Value;
        _ = _editVersion.Value;
        return _selected.Value is not { IsAlive: true } n || StyleEdit.IsDefault(_store, n.Id, f);
    }

    Rgba SwatchOf(StyleField f)
    {
        _ = _tick.Value;
        _ = _editVersion.Value;
        if (_selected.Value is not { IsAlive: true } n)
        {
            return Rgba.Transparent;
        }

        return f switch
        {
            StyleField.Background => _store.BackgroundOf(n.Id),
            StyleField.BorderColor => _store.Tree.StyleOf(n.Id).BorderColor,
            _ => _store.TextColorOf(n.Id) ?? Rgba.Transparent,
        };
    }

    /// <summary>Where an automatic width or height starts stepping from: the node's laid-out size.</summary>
    float AutoSize(StyleField f)
    {
        if (_selected.Peek() is not { IsAlive: true } n)
        {
            return 0;
        }

        ref readonly var b = ref _store.Tree.Box(n.Id);
        return f is StyleField.Height or StyleField.MinHeight or StyleField.MaxHeight ? b.Height : b.Width;
    }

    bool IsEdited(StyleField f)
    {
        _ = _editVersion.Value;
        return _selected.Value is { IsAlive: true } n && _edits.TryGetValue((n.Id, n.Gen), out var e) && e.ContainsKey(f);
    }

    /// <summary>Write <paramref name="text"/> to the selected node's property, remembering what it was the first time.</summary>
    void Commit(Node input, StyleField f, string text)
    {
        if (_selected.Peek() is not { IsAlive: true } node)
        {
            return;
        }

        string before = StyleEdit.Read(_store, node.Id, f);
        if (text.Trim() == before)
        {
            input.Text = before;
            return;
        }
        if (!StyleEdit.Write(node, f, text))
        {
            _status.Value = $"“{text.Trim()}” is not a {StyleEdit.Fields[(int)f].Name}";
            input.Text = before;
            return;
        }
        var key = (node.Id, node.Gen);
        if (!_edits.TryGetValue(key, out var edits))
        {
            _edits[key] = edits = new();
        }

        edits.TryAdd(f, before);
        string now = StyleEdit.Read(_store, node.Id, f);
        if (now == edits[f])
        {
            edits.Remove(f);   // back where it started: no longer an edit
        }

        input.Text = now;
        Reactive.Batch(() =>
        {
            _status.Value = "";
            _editVersion.Value++;
        });
        _target.RequestFrame();
    }

    /// <summary>Put the selected node's edited properties back as they were.</summary>
    void Revert()
    {
        if (_selected.Peek() is not { IsAlive: true } node || !_edits.Remove((node.Id, node.Gen), out var edits))
        {
            return;
        }

        foreach (var (f, was) in edits)
        {
            StyleEdit.Write(node, f, was);
        }

        Reactive.Batch(() =>
        {
            _status.Value = $"Reverted {edits.Count}";
            _editVersion.Value++;
        });
        _target.RequestFrame();
    }

    /// <summary>
    /// The builder calls for the selected node's edited properties, or with none edited, for every property not at
    /// its default: one per line, as an app writes them.
    /// </summary>
    internal string StyleCode()
    {
        if (_selected.Peek() is not { IsAlive: true } node)
        {
            return "";
        }

        var sb = new StringBuilder();
        bool edited = _edits.TryGetValue((node.Id, node.Gen), out var edits) && edits.Count > 0;
        foreach (var f in Fields)
        {
            if (edited ? !edits!.ContainsKey(f) : StyleEdit.IsDefault(_store, node.Id, f))
            {
                continue;
            }

            string line = StyleEdit.Code(f, StyleEdit.Read(_store, node.Id, f));
            if (line.Length > 0)
            {
                sb.Append(line).Append('\n');
            }
        }
        return sb.ToString();
    }

    void CopyAsCode()
    {
        string code = StyleCode();
        if (code.Length == 0)
        {
            _status.Value = "Nothing to copy";
            return;
        }
        _window.Clipboard.SetText(code);
        int lines = code.Count(c => c == '\n');
        _status.Value = $"Copied {lines} line{(lines == 1 ? "" : "s")}";
    }

    // ---------------------------------------------------------------- the reactive graph

    /// <summary>A box in the graph view: a computation or signal, or the node itself (Layer 0).</summary>
    internal readonly record struct GraphBox(int Id, int Gen, int Layer, float X, float Y, string Kind, string Label,
        string? Site, string? Value, int Runs, bool Flash, int Others);

    internal sealed record GraphModel(GraphBox[] Boxes, (int From, int To)[] Edges, float Width, float Height)
    {
        public static readonly GraphModel Empty = new([], [], 0, 0);
    }

    /// <summary>The graph as the view shows it for the selected node: built on each refresh.</summary>
    internal GraphModel Model => _model.Peek();

    GraphModel BuildGraph()
    {
        _ = _tick.Value;
        if (_tab.Value != 1 || _selected.Value is not { IsAlive: true } ui)
        {
            return GraphModel.Empty;
        }

        var g = _graph;
        g.Notes?.Prune(g);

        // Layer 1 holds the computations writing to the node; each next layer, what the one before read.
        var layers = new List<List<GraphItem>> { new() };
        var where = new Dictionary<int, int>();   // graph node → box index
        var first = new List<GraphItem>();
        GraphQuery.BindingsOf(g, ui.Id, ui.Gen, first);
        layers.Add(first);
        int count = first.Count;
        foreach (var b in first)
        {
            where[b.Id] = -1;
        }

        for (int l = 1; l < MaxLayers && count < MaxBoxes; l++)
        {
            var next = new List<GraphItem>();
            var reads = new List<GraphItem>();
            foreach (var item in layers[l])
            {
                reads.Clear();
                GraphQuery.Reads(g, item.Id, reads);
                foreach (var r in reads)
                {
                    if (where.TryAdd(r.Id, -1) && count++ < MaxBoxes)
                    {
                        next.Add(r);
                    }
                }
            }
            if (next.Count == 0)
            {
                break;
            }

            layers.Add(next);
        }

        int maxLayer = layers.Count - 1;
        long now = Dispatcher.Current.Now, flashUntil = 0;
        var boxes = new List<GraphBox>();
        float height = 0;
        for (int l = 0; l < layers.Count; l++)
        {
            float x = GraphPad + (maxLayer - l) * (BoxWidth + ColumnGap);
            if (l == 0)
            {
                boxes.Add(new GraphBox(ui.Id, ui.Gen, 0, x, GraphPad, "node", $"{_target.KindOf(ui.Id)} #{ui.Id}", null,
                    (_store.Ui[ui.Id].Flags & (UiFlags.Text | UiFlags.Editor)) != 0 ? GraphNotes.Format(_store.GetText(ui)) : null, 0, false, 0));
                height = Math.Max(height, GraphPad + BoxHeight);
                continue;
            }
            for (int i = 0; i < layers[l].Count; i++)
            {
                var item = layers[l][i];
                float y = GraphPad + i * (BoxHeight + BoxGap);
                where[item.Id] = boxes.Count;
                int runs = GraphQuery.Runs(g, item.Id);
                var key = (item.Id, item.Gen);
                long until = 0;
                if (_runsSeen.TryGetValue(key, out var seen))
                {
                    until = runs > seen.Runs ? now + Dispatcher.Ticks(TimeSpan.FromMilliseconds(700)) : seen.Until;
                }

                _runsSeen[key] = (runs, until);
                bool flash = until > now;
                if (flash)
                {
                    flashUntil = Math.Max(flashUntil, until);
                }

                var readers = new List<GraphItem>();
                GraphQuery.ReadBy(g, item.Id, readers);
                int others = 0;
                foreach (var r in readers)
                {
                    if (!where.ContainsKey(r.Id))
                    {
                        others++;
                    }
                }
                // The name if it has one, with where it was made below; else where it was made. A site is kept for
                // all made while recording, so one with neither was made before that.
                string? name = GraphQuery.Name(g, item.Id), site = GraphQuery.Site(g, item.Id);
                boxes.Add(new GraphBox(item.Id, item.Gen, l, x, y, GraphQuery.Kind(g, item.Id), name ?? site ?? "unnamed",
                    name != null ? site : site == null ? "made before recording" : null, Typed(g, item.Id), runs, flash, others));
                height = Math.Max(height, y + BoxHeight);
            }
        }

        // Paths: from what was read to what read it, and from each binding to the node.
        var edges = new List<(int, int)>();
        for (int b = 1; b < boxes.Count; b++)
        {
            var box = boxes[b];
            if (box.Layer == 1)
            {
                edges.Add((b, 0));
            }

            if (g.Nodes[box.Id].Kind is NodeKind.Effect or NodeKind.Memo)
            {
                var reads = new List<GraphItem>();
                GraphQuery.Reads(g, box.Id, reads);
                foreach (var r in reads)
                {
                    if (where.TryGetValue(r.Id, out int from) && from > 0)
                    {
                        edges.Add((from, b));
                    }
                }
            }
        }
        if (flashUntil > 0)
        {
            // One more refresh once the flashes are over, to put them out.
            _flashTimer.Cancel();
            _flashTimer = Dispatcher.Current.Schedule(flashUntil + 1, 0, Refresh);
        }
        return new GraphModel(boxes.ToArray(), edges.ToArray(), GraphPad * 2 + (maxLayer + 1) * BoxWidth + maxLayer * ColumnGap, height + GraphPad);

        static string? Typed(Graph g, int id) => GraphQuery.Value(g, id) is { } v
            ? GraphQuery.TypeOf(g, id) is { } t ? $"{v} : {t}" : v
            : null;
    }

    Node GraphPane()
    {
        var canvas = Canvas(() => _model.Value, static (c, m) =>
        {
            var stroke = new StrokeStyle(1.5f);
            foreach (var (from, to) in m.Edges)
            {
                var a = m.Boxes[from];
                var b = m.Boxes[to];
                float x0 = a.X + BoxWidth, y0 = a.Y + BoxHeight / 2, x1 = b.X, y1 = b.Y + BoxHeight / 2, mid = (x0 + x1) / 2;
                var path = new PathBuilder().MoveTo(x0, y0).CubicTo(mid, y0, mid, y1, x1, y1).ToPath();
                c.Stroke(path, stroke, a.Flash ? Accent : Line);
            }
        }).Absolute().Left(0).Top(0);
        var content = Div().Relative()
            .Bind(() => _model.Value, static (n, m) =>
            {
                ref var st = ref n.StyleRef;
                st.Width = m.Width;
                st.Height = m.Height;
            })
            .Child(canvas)
            .For(() => _model.Value.Boxes, GraphBoxNode);
        canvas.Bind(() => _model.Value, static (n, m) =>
        {
            ref var st = ref n.StyleRef;
            st.Width = m.Width;
            st.Height = m.Height;
        });
        var scroller = Div().FlexGrow().MinH(0).Child(content);
        scroller.StyleRef.OverflowX = Overflow.Scroll;
        scroller.StyleRef.OverflowY = Overflow.Scroll;
        return Div().FlexCol().SizeFull().MinH(0).Children(
            Text(() => _model.Value.Boxes.Length <= 1
                    ? "Nothing reactive writes to this node."
                    : _graph.Records
                        ? "Right to left: the node, what writes to it, what that reads. Sites and run counts count from when DevTools opened (IODINE_DEVTOOLS=1: from the start)."
                        : "")
                .TextColor(Dim).Px(10).Py(6).BorderB().BorderColor(Line),
            scroller);
    }

    static Node GraphBoxNode(GraphBox b)
    {
        var box = Div().Absolute().Left(b.X).Top(b.Y).W(BoxWidth).H(BoxHeight).FlexCol().Px(8).Py(5).Gap(1).Rounded(6)
            .Border(b.Flash ? 2 : 1).BorderColor(b.Flash ? Accent : Line).Bg(b.Layer == 0 ? SelectedBack : Raised)
            .OverflowHidden();
        box.Children(
            Text(b.Runs > 0 ? $"{b.Kind} · ran {b.Runs}×" : b.Kind).TextColor(Dim).TextSize(11).NoWrap().Truncate(),
            Text(b.Label).NoWrap().Truncate().SemiBold(),
            Text(b.Value is { } v ? b.Site is { } s ? $"{v}  ({s})" : v : b.Site ?? "").FontMono().TextSize(11).TextColor(b.Value != null ? ValueInk : Dim).NoWrap().Truncate());
        if (b.Others > 0)
        {
            box.Child(Text($"+{b.Others} other reader{(b.Others == 1 ? "" : "s")}").TextColor(Dim).TextSize(11).NoWrap());
        }

        return box;
    }
}
