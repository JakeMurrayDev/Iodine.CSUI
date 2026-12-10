using System.Globalization;
using System.Text;

namespace Iodine.Signals;

/// <summary>
/// The inspector: press <see cref="SignalWindow.InspectorShortcut"/> (⌥⌘I, or Ctrl+Alt+I elsewhere) to pick a node
/// under the pointer and see its box, style, states and handlers. It draws straight into the window's scene, above
/// everything, and makes no nodes: the app's tree, hit testing and accessibility are as they were.
/// </summary>
public sealed partial class SignalWindow
{
    /// <summary>The keys that open and close the inspector, or null for none. ⌥⌘I on macOS, Ctrl+Alt+I elsewhere.</summary>
    public Keystroke? InspectorShortcut { get; set; } = Keystroke.Parse("alt-secondary-i");

    bool _inspecting, _picking, _swallowUp;
    Node _inspected;

    /// <summary>Whether the inspector shows. Opening it starts picking: the node under the pointer is outlined, a click selects it.</summary>
    public bool InspectorOpen
    {
        get => _inspecting;
        set
        {
            if (value == _inspecting) return;
            _inspecting = _picking = value;
            if (!value) _inspected = default;
            InspectorChanged();
        }
    }

    /// <summary>Whether a click picks a node rather than going to the app.</summary>
    public bool InspectorPicking => _inspecting && _picking;

    /// <summary>The node the inspector shows: the one under the pointer while picking, else the one picked.</summary>
    public Node Inspected => _inspected.IsAlive ? _inspected : default;

    /// <summary>Show <paramref name="node"/> in the inspector, opening it and ending picking.</summary>
    public void Inspect(Node node)
    {
        _inspecting = true;
        _picking = false;
        _inspected = node;
        InspectorChanged();
    }

    void InspectorChanged()
    {
        _repaint = true;
        _windowHost?.RequestFrame();
    }

    /// <summary>Input while the inspector is open, or its shortcut: returns whether it was the inspector's.</summary>
    bool InspectorEvent(in InputEvent e)
    {
        if (e.TryGetValue(out KeyDownEvent k) && InspectorShortcut is { } key && key == new Keystroke(k.Key, k.Modifiers))
        {
            // Closed: open and pick. Picking: close. Showing a picked node: pick again.
            if (!_inspecting) InspectorOpen = true;
            else if (_picking) InspectorOpen = false;
            else
            {
                _picking = true;
                InspectorChanged();
            }
            return true;
        }
        if (!_inspecting) return false;
        _repaint = true;    // the panel shows live values: draw it again after whatever this does
        if (!_picking)
        {
            if (_inspected.IsAlive) return false;
            _inspected = default;
            return false;
        }
        if (e.TryGetValue(out MouseMoveEvent m))
        {
            _mouse = m.Position;
            _inspected = NodeAt(m.Position);
            InspectorChanged();
            return true;
        }
        if (e.TryGetValue(out MouseDownEvent d))
        {
            _inspected = NodeAt(d.Position);
            _picking = false;
            _swallowUp = true;
            InspectorChanged();
            return true;
        }
        if (e.TryGetValue(out MouseUpEvent _) && _swallowUp)
        {
            _swallowUp = false;
            return true;
        }
        if (e.TryGetValue(out k))
        {
            var tree = _store.Tree;
            int at = _inspected.IsAlive ? _inspected.Id : _root.Id, next = 0;
            switch (k.Key)
            {
                case Key.Up: next = at == _root.Id ? at : tree.Parent(at); break;
                case Key.Down: next = tree.FirstChild(at); break;
                case Key.Right: next = tree.NextSibling(at); break;
                case Key.Left:
                    int p = tree.Parent(at);
                    for (int c = p == 0 ? 0 : tree.FirstChild(p); c != 0 && c != at; c = tree.NextSibling(c)) next = c;
                    break;
                case Key.Enter or Key.Escape:
                    _picking = false;
                    InspectorChanged();
                    return true;
                default: return false;
            }
            if (next != 0) _inspected = new Node(next, tree.Generation(next));
            InspectorChanged();
            return true;
        }
        return false;
    }

    /// <summary>The innermost node drawn under <paramref name="p"/>, plain boxes and text included; clipped parts don't count.</summary>
    Node NodeAt(Point p)
    {
        int id = Find(_root.Id);
        return id == 0 ? default : new Node(id, _store.Tree.Generation(id));

        int Find(int id)
        {
            var tree = _store.Tree;
            ref readonly var st = ref tree.StyleOf(id);
            if (st.Hidden) return 0;
            var at = _store.WindowOrigin(id);
            ref readonly var box = ref tree.Box(id);
            bool inside = p.X >= at.X && p.Y >= at.Y && p.X < at.X + box.Width && p.Y < at.Y + box.Height;
            if (!inside && st.ClipsContent) return 0;
            int found = 0;
            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
                if (Find(c) is var f and not 0) found = f;   // the last child drawn is on top
            return found != 0 ? found : inside ? id : 0;
        }
    }

    // ---------------------------------------------------------------- drawing

    static readonly Rgba MarginTint = new(0.96f, 0.62f, 0.25f, 0.35f), BorderTint = new(0.98f, 0.84f, 0.35f, 0.4f),
        PaddingTint = new(0.45f, 0.78f, 0.42f, 0.35f), ContentTint = new(0.38f, 0.62f, 0.95f, 0.35f),
        PanelBack = new(0.07f, 0.075f, 0.085f, 0.94f), Ink = new(0.86f, 0.87f, 0.9f, 1), Dim = new(0.56f, 0.59f, 0.64f, 1),
        Heading = new(1, 1, 1, 1), Outline = new(0.3f, 0.6f, 1f, 1);

    const float PanelWidth = 360, LineHeight = 17, FontSize = 12;

    void PaintInspector(Bounds window, float scale)
    {
        if (!_inspecting) return;
        _noHits = true;
        _scene.PushLayer(System.Numerics.Matrix3x2.Identity, 1);
        if (_inspected.IsAlive) PaintBoxModel(_inspected.Id, window, scale);
        PaintPanel(window, scale);
        _scene.PopLayer();
        _noHits = false;
    }

    void PaintBoxModel(int id, Bounds window, float scale)
    {
        var tree = _store.Tree;
        ref readonly var st = ref tree.StyleOf(id);
        var at = _store.WindowOrigin(id);
        ref readonly var b = ref tree.Box(id);
        var border = new Bounds(at.X, at.Y, b.Width, b.Height);
        var margin = Grow(border, st.Margin);
        var padding = Shrink(border, st.BorderWidths);
        var content = Shrink(padding, st.Padding);
        Ring(margin, border, MarginTint);
        Ring(border, padding, BorderTint);
        Ring(padding, content, PaddingTint);
        Fill(content, ContentTint, 0);
        Painter.PaintBox(_scene, new Style { BorderColor = Outline, BorderWidths = Edges.All(1) }, border, window, scale, false);

        // A tag with what it is and its size, above the box if there is room, else below.
        string tag = $"{KindOf(id)}  {Num(b.Width)} × {Num(b.Height)}";
        var line = _host.Text.Shape(tag, FontSize);
        float w = line.Width + 12, h = LineHeight + 4;
        float x = Math.Clamp(border.X, 0, Math.Max(0, window.Width / scale - PanelWidth - w));
        float y = border.Y - h - 4 >= 0 ? border.Y - h - 4 : border.Y + border.Height + 4;
        Fill(new Bounds(x, y, w, h), PanelBack, 4);
        _host.Text.Paint(_scene, line, new Point(x + 6, y + 3), Heading, window, scale);

        void Ring(Bounds outer, Bounds inner, Rgba c)
        {
            Fill(new Bounds(outer.X, outer.Y, outer.Width, inner.Y - outer.Y), c, 0);
            Fill(new Bounds(outer.X, inner.Y + inner.Height, outer.Width, outer.Y + outer.Height - inner.Y - inner.Height), c, 0);
            Fill(new Bounds(outer.X, inner.Y, inner.X - outer.X, inner.Height), c, 0);
            Fill(new Bounds(inner.X + inner.Width, inner.Y, outer.X + outer.Width - inner.X - inner.Width, inner.Height), c, 0);
        }

        void Fill(Bounds r, Rgba c, float radius)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            Painter.PaintBox(_scene, new Style { Background = c, CornerRadii = Corners.All(radius) }, r, window, scale, false);
        }
    }

    void PaintPanel(Bounds window, float scale)
    {
        float vw = window.Width / scale, vh = window.Height / scale;
        var panel = new Bounds(vw - PanelWidth, 0, PanelWidth, vh);
        Painter.PaintBox(_scene, new Style { Background = PanelBack with { A = 1 } }, panel, window, scale, false);
        float x = panel.X + 14, y = 12;
        var mask = new Bounds(panel.X * scale, 0, panel.Width * scale, window.Height);
        foreach (var (text, kind) in PanelLines())
        {
            if (y > vh - LineHeight) break;
            if (kind == 2) y += 6;
            var line = _host.Text.Shape(text, FontSize);
            _host.Text.Paint(_scene, line, new Point(x, y), kind == 1 ? Dim : kind == 2 ? Heading : Ink, mask, scale);
            y += LineHeight;
        }
    }

    /// <summary>The panel's lines: text, and 0 for a value, 1 for a hint, 2 for a heading.</summary>
    List<(string, int)> PanelLines()
    {
        var lines = new List<(string, int)>
        {
            ("Inspector", 2),
            (_picking ? "Picking: click a node, or walk with ↑ ↓ ← →; Enter keeps it" : $"{InspectorShortcut} picks again, then closes", 1),
        };
        if (_inspected.IsAlive)
        {
            int id = _inspected.Id;
            var tree = _store.Tree;
            var flags = _store.Ui[id].Flags;
            ref readonly var st = ref tree.StyleOf(id);
            ref readonly var b = ref tree.Box(id);
            var at = _store.WindowOrigin(id);

            var path = new List<string>();
            for (int n = id; n != 0 && path.Count < 7; n = tree.Parent(n)) path.Add(n == _root.Id ? "window" : KindOf(n));
            path.Reverse();
            lines.Add((string.Join(" › ", path), 1));
            lines.Add(($"{KindOf(id)} #{id}", 2));
            if ((flags & (UiFlags.Text | UiFlags.Editor)) != 0)
            {
                string text = _store.GetText(_inspected).ReplaceLineEndings("⏎");
                lines.Add(($"\"{(text.Length > 44 ? text[..44] + "…" : text)}\"", 0));
            }
            lines.Add(($"at {Num(at.X)}, {Num(at.Y)}   size {Num(b.Width)} × {Num(b.Height)}", 0));

            lines.Add(("Style", 2));
            int before = lines.Count;
            // Bound colours live beside the style; show what the node paints with.
            var shown = st;
            shown.Background = _store.BackgroundOf(id);
            if (_store.TextColorOf(id) is { } tc) shown.TextColor = tc;
            foreach (var s in StyleLines(shown)) lines.Add((s, 0));
            if (lines.Count == before) lines.Add(("defaults", 1));

            lines.Add(("State", 2));
            var states = new List<string>();
            if ((flags & UiFlags.Hovered) != 0) states.Add("hovered");
            if ((flags & UiFlags.Focused) != 0) states.Add("focused");
            if (_store.IsDisabled(id)) states.Add("disabled");
            var on = _store.StatesNow(id);
            if (on != NodeStates.None) states.Add("styled as " + on.ToString().ToLowerInvariant().Replace(",", " +"));
            if ((flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(st)) { var s = _store.ScrollOf(id); states.Add($"scrolled {Num(s.X)}, {Num(s.Y)}"); }
            lines.Add((states.Count > 0 ? string.Join(", ", states) : "none", states.Count > 0 ? 0 : 1));

            var handlers = new List<string>();
            if (_store.Clicks[id] != null) handlers.Add("click");
            if ((flags & UiFlags.MouseDown) != 0) handlers.Add("mouse down");
            if ((flags & UiFlags.Hover) != 0) handlers.Add("hover");
            if ((flags & UiFlags.Input) != 0) handlers.Add("keys/focus");
            if ((flags & UiFlags.Focusable) != 0) handlers.Add("focusable");
            if ((flags & UiFlags.Draggable) != 0) handlers.Add("draggable");
            if ((flags & UiFlags.DropTarget) != 0) handlers.Add("drop target");
            if (_store.ActionsOf(id) is { } actions)
            {
                if (actions.Context != 0) handlers.Add($"key context {KeyContexts.Name(actions.Context)}");
                if (actions.Handlers.Count > 0) handlers.Add($"{actions.Handlers.Count} action{(actions.Handlers.Count == 1 ? "" : "s")}");
            }
            if ((flags & UiFlags.StateStyled) != 0) handlers.Add("state styles");
            if (_store.AccessOf(id) is { Role: not Role.Unknown } info) handlers.Add($"role {info.Role}");
            if (handlers.Count > 0)
            {
                lines.Add(("Handles", 2));
                lines.Add((string.Join(", ", handlers), 0));
            }
        }
        var f = LastStats;
        lines.Add(("Last frame", 2));
        lines.Add(($"{Num(f.CpuMs, 2)} ms  (layout {Num(f.LayoutMs, 2)}, paint {Num(f.PaintMs, 2)})", 0));
        lines.Add(($"{UI.LiveCounts.Nodes:N0} nodes, {f.Quads:N0} quads, {f.Sprites:N0} glyphs", 0));
        return lines;
    }

    static IEnumerable<string> StyleLines(Style st)
    {
        var d = Style.Default;
        if (st.Display == Display.Grid) yield return "grid";
        else if (st.Direction != d.Direction || st.Wrap != d.Wrap)
            yield return $"flex {st.Direction.ToString().ToLowerInvariant()}{(st.Wrap != FlexWrap.NoWrap ? " " + st.Wrap.ToString().ToLowerInvariant() : "")}";
        if (st.Position != d.Position) yield return $"position {st.Position.ToString().ToLowerInvariant()}";
        if (st.Width != d.Width || st.Height != d.Height) yield return $"size {Len(st.Width)} × {Len(st.Height)}";
        if (st.MinWidth != d.MinWidth || st.MinHeight != d.MinHeight) yield return $"min {Len(st.MinWidth)} × {Len(st.MinHeight)}";
        if (st.MaxWidth != d.MaxWidth || st.MaxHeight != d.MaxHeight) yield return $"max {Len(st.MaxWidth)} × {Len(st.MaxHeight)}";
        if (st.FlexGrow != d.FlexGrow || st.FlexShrink != d.FlexShrink || st.FlexBasis != d.FlexBasis)
            yield return $"grow {Num(st.FlexGrow)}  shrink {Num(st.FlexShrink)}  basis {Len(st.FlexBasis)}";
        if (st.AspectRatio != 0) yield return $"aspect {Num(st.AspectRatio, 3)}";
        if (st.Padding != d.Padding) yield return $"padding {EdgesText(st.Padding)}";
        if (st.Margin != d.Margin) yield return $"margin {EdgesText(st.Margin)}";
        if (st.RowGap != 0 || st.ColumnGap != 0) yield return $"gap {Num(st.RowGap)} rows, {Num(st.ColumnGap)} columns";
        if (st.AlignItems != d.AlignItems || st.JustifyContent != d.JustifyContent)
            yield return $"align {st.AlignItems.ToString().ToLowerInvariant()}  justify {st.JustifyContent.ToString().ToLowerInvariant()}";
        if (st.OverflowX != Overflow.Visible || st.OverflowY != Overflow.Visible)
            yield return $"overflow {st.OverflowX.ToString().ToLowerInvariant()} {st.OverflowY.ToString().ToLowerInvariant()}";
        if (!st.Background.IsTransparent) yield return $"background {Hex(st.Background)}";
        if (!st.BackgroundGradient.IsNone) yield return "background gradient";
        if (!st.BorderWidths.IsZero) yield return $"border {EdgesText(st.BorderWidths)} {Hex(st.BorderColor)}";
        if (st.CornerRadii != d.CornerRadii) yield return $"radius {Num(st.CornerRadii.TopLeft)} {Num(st.CornerRadii.TopRight)} {Num(st.CornerRadii.BottomRight)} {Num(st.CornerRadii.BottomLeft)}";
        if (st.TextColor is { } tc) yield return $"text {Hex(tc)}";
        if (st.FontSize is { } fs || st.FontWeight is not null)
            yield return $"font {(st.FontSize is { } size ? Num(size) + " px" : "inherited")} {st.FontWeight?.ToString().ToLowerInvariant()}";
        if (st.Cursor != d.Cursor) yield return $"cursor {st.Cursor.ToString().ToLowerInvariant()}";
    }

    string KindOf(int id)
    {
        var flags = _store.Ui[id].Flags;
        if ((flags & UiFlags.Editor) != 0) return _store.EditorRef(id).Multiline ? "textarea" : "textfield";
        if ((flags & UiFlags.Text) != 0) return "text";
        if (_store.ContentOf(id) is { } content) return content.Kind.ToString().ToLowerInvariant();
        return "div";
    }

    static Bounds Grow(Bounds r, Edges e) => new(r.X - e.Left, r.Y - e.Top, r.Width + e.Horizontal, r.Height + e.Vertical);
    static Bounds Shrink(Bounds r, Edges e) => new(r.X + e.Left, r.Y + e.Top, Math.Max(0, r.Width - e.Horizontal), Math.Max(0, r.Height - e.Vertical));
    static string Num(float v, int digits = 1) => Math.Round(v, digits).ToString(CultureInfo.InvariantCulture);
    static string Num(double v, int digits) => Math.Round(v, digits).ToString(CultureInfo.InvariantCulture);
    static string Len(Length l) => l.Kind switch { LengthKind.Px => Num(l.Value) + " px", LengthKind.Percent => Num(l.Value) + "%", _ => "auto" };
    static string EdgesText(Edges e) => e.Top == e.Right && e.Right == e.Bottom && e.Bottom == e.Left ? Num(e.Top)
        : $"{Num(e.Top)} {Num(e.Right)} {Num(e.Bottom)} {Num(e.Left)}";
    static string Hex(Rgba c)
    {
        var sb = new StringBuilder("#");
        foreach (var v in (ReadOnlySpan<float>)[c.R, c.G, c.B]) sb.Append(((int)MathF.Round(Math.Clamp(v, 0, 1) * 255)).ToString("X2", CultureInfo.InvariantCulture));
        if (c.A < 1) sb.Append(' ').Append(Num(c.A, 2));
        return sb.ToString();
    }
}
