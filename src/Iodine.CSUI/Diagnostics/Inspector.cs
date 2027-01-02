using System.Globalization;
using System.Text;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>Gets or sets the keys that open and close the inspector.</summary>
    /// <value>The inspector's keystroke, or <see langword="null"/> for none. ⌥⌘I on macOS and iOS and Ctrl+Alt+I elsewhere by default.</value>
    /// <remarks>
    /// On a window on the platform, the shortcut opens <see cref="CSUI.DevTools"/> and picks for it instead; pressed while
    /// picking, it stops picking.
    /// </remarks>
    public Keystroke? InspectorShortcut { get; set; } = Keystroke.Parse("alt-secondary-i");

    bool _inspecting, _picking, _swallowUp;
    Node _inspected;

    /// <summary>Gets or sets a value indicating whether the inspector shows.</summary>
    /// <value><see langword="true"/> if the inspector shows; otherwise, <see langword="false"/>.</value>
    /// <remarks>
    /// <para>The inspector shows a node's box, style, states and handlers. It draws straight into the window's scene,
    /// above everything, and makes no nodes: the app's tree, hit testing and accessibility are as they were.</para>
    /// <para>Opening it starts picking: the node under the pointer is outlined, and a click selects it. While picking,
    /// the arrow keys walk to the node's parent (Up), first child (Down) and siblings (Left and Right), and Enter or
    /// Escape stops picking. Once a node is picked, the app has its input back.</para>
    /// </remarks>
    public bool InspectorOpen
    {
        get => _inspecting;
        set
        {
            if (value == _inspecting)
            {
                return;
            }

            _inspecting = _picking = value;
            if (!value)
            {
                _inspected = default;
            }

            InspectorChanged();
        }
    }

    /// <summary>Gets a value indicating whether a click picks a node rather than going to the app.</summary>
    /// <value><see langword="true"/> if the inspector is open and picking; otherwise, <see langword="false"/>.</value>
    public bool InspectorPicking => _inspecting && _picking;

    /// <summary>Gets the node the inspector shows.</summary>
    /// <value>
    /// The node under the pointer while picking, else the one picked; the default <see cref="Node"/> for none or a
    /// freed one.
    /// </value>
    public Node Inspected => _inspected.IsAlive ? _inspected : default;

    /// <summary>Shows <paramref name="node"/> in the inspector, opening it and ending picking.</summary>
    /// <param name="node">The node to show.</param>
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
            if (_devtools != null || (_host is PlatformWindow && !_inspecting))
            {
                var dev = _devtools ?? OpenDevTools();
                if (_picking)
                {
                    StopPicking();
                }
                else
                {
                    dev.Pick();
                }

                return true;
            }
            if (!_inspecting)
            {
                InspectorOpen = true;
            }
            else if (_picking)
            {
                InspectorOpen = false;
            }
            else
            {
                _picking = true;
                InspectorChanged();
            }
            return true;
        }
        if (!_inspecting)
        {
            return false;
        }

        _repaint = true;
        if (!_picking)
        {
            if (_inspected.IsAlive)
            {
                return false;
            }

            _inspected = default;
            return false;
        }
        if (e.TryGetValue(out MouseMoveEvent m))
        {
            if (m.Pointer != PointerKind.Touch)
            {
                _mouse = m.Position;
            }

            _inspected = NodeAt(m.Position);
            InspectorChanged();
            return true;
        }
        if (e.TryGetValue(out MouseDownEvent d))
        {
            _inspected = NodeAt(d.Position);
            _picking = false;
            _swallowUp = true;
            Picked();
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
                    for (int c = p == 0 ? 0 : tree.FirstChild(p); c != 0 && c != at; c = tree.NextSibling(c))
                    {
                        next = c;
                    }

                    break;
                case Key.Enter or Key.Escape:
                    _picking = false;
                    if (k.Key == Key.Enter)
                    {
                        Picked();
                    }
                    else if (_devtools != null)
                    {
                        StopPicking();
                    }

                    InspectorChanged();
                    return true;
                default: return false;
            }
            if (next != 0)
            {
                _inspected = _store.NodeOf(next);
            }

            InspectorChanged();
            return true;
        }
        return false;
    }

    /// <summary>The innermost node drawn under <paramref name="p"/>, plain boxes and text included; clipped parts don't count.</summary>
    Node NodeAt(Point p)
    {
        int id = Find(_root.Id);
        return id == 0 ? default : _store.NodeOf(id);

        int Find(int id)
        {
            var tree = _store.Tree;
            ref readonly var st = ref tree.StyleOf(id);
            if (st.Hidden)
            {
                return 0;
            }

            var at = _store.PlaceOf(id).ToLocal(p);
            ref readonly var box = ref tree.Box(id);
            bool inside = at.X >= 0 && at.Y >= 0 && at.X < box.Width && at.Y < box.Height;
            if (!inside && st.ClipsContent)
            {
                return 0;
            }

            int found = 0;
            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                if (Find(c) is var f and not 0)
                {
                    found = f;
                }
            }

            return found != 0 ? found : inside ? id : 0;
        }
    }

    static readonly Rgba MarginTint = new(0.96f, 0.62f, 0.25f, 0.35f), BorderTint = new(0.98f, 0.84f, 0.35f, 0.4f),
        PaddingTint = new(0.45f, 0.78f, 0.42f, 0.35f), ContentTint = new(0.38f, 0.62f, 0.95f, 0.35f),
        PanelBack = new(0.07f, 0.075f, 0.085f, 0.94f), Ink = new(0.86f, 0.87f, 0.9f, 1), Dim = new(0.56f, 0.59f, 0.64f, 1),
        Heading = new(1, 1, 1, 1), Outline = new(0.3f, 0.6f, 1f, 1);

    const float PanelWidth = 360, LineHeight = 17, FontSize = 12;

    void PaintInspector(Bounds window, float scale)
    {
        if (!_inspecting)
        {
            return;
        }

        _noHits = true;
        _scene.PushLayer(System.Numerics.Matrix3x2.Identity, 1);
        if (_inspected.IsAlive)
        {
            PaintBoxModel(_inspected.Id, window, scale);
        }
        if (_devtools == null)
        {
            PaintPanel(window, scale);
        }

        _scene.PopLayer();
        _noHits = false;
    }

    void PaintBoxModel(int id, Bounds window, float scale)
    {
        var tree = _store.Tree;
        ref readonly var st = ref tree.StyleOf(id);
        var place = _store.PlaceOf(id);
        ref readonly var b = ref tree.Box(id);
        var border = place.Box;
        var margin = Grow(border, st.Margin);
        var padding = Shrink(border, st.BorderWidths);
        var content = Shrink(padding, st.Padding);
        _scene.PushLayer(new Transform(place.Transform, 0, 0).ToDevice(default, scale), 1);
        Ring(margin, border, MarginTint);
        Ring(border, padding, BorderTint);
        Ring(padding, content, PaddingTint);
        Fill(content, ContentTint, 0);
        Painter.PaintBox(_scene, new Style { BorderColor = Outline, BorderWidths = Edges.All(1) }, border, window, scale, false);
        _scene.PopLayer();

        border = place.Drawn;
        string tag = $"{KindOf(id)}  {Num(b.Width)} × {Num(b.Height)}";
        var line = _host.Text.Shape(tag, FontSize);
        float w = line.Width + 12, h = LineHeight + 4;
        float x = Math.Clamp(border.X, 0, Math.Max(0, window.Width / scale - (_devtools == null ? PanelWidth : 0) - w));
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
            if (r.Width <= 0 || r.Height <= 0)
            {
                return;
            }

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
            if (y > vh - LineHeight)
            {
                break;
            }

            if (kind == 2)
            {
                y += 6;
            }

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
            var at = _store.PlaceOf(id).Drawn;

            var path = new List<string>();
            for (int n = id; n != 0 && path.Count < 7; n = tree.Parent(n))
            {
                path.Add(n == _root.Id ? "window" : KindOf(n));
            }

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
            var shown = st;
            shown.Background = _store.BackgroundOf(id);
            if (_store.TextColorOf(id) is { } tc)
            {
                shown.TextColor = tc;
            }

            foreach (var s in StyleLines(shown))
            {
                lines.Add((s, 0));
            }

            if (lines.Count == before)
            {
                lines.Add(("defaults", 1));
            }

            lines.Add(("State", 2));
            string states = StatesText(id);
            lines.Add((states.Length > 0 ? states : "none", states.Length > 0 ? 0 : 1));

            string handlers = HandlersText(id);
            if (handlers.Length > 0)
            {
                lines.Add(("Handles", 2));
                lines.Add((handlers, 0));
            }
        }
        var f = LastStats;
        lines.Add(("Last frame", 2));
        lines.Add(($"{Num(f.CpuMs, 2)} ms  (layout {Num(f.LayoutMs, 2)}, paint {Num(f.PaintMs, 2)})", 0));
        lines.Add(($"{NodeCount():N0} nodes, {f.Quads:N0} quads, {f.Sprites:N0} glyphs", 0));
        return lines;
    }

    /// <summary>What node <paramref name="id"/> is in now: hovered, focused, its styled states, its scroll.</summary>
    internal string StatesText(int id)
    {
        var flags = _store.Ui[id].Flags;
        var states = new List<string>();
        if ((flags & UiFlags.Hovered) != 0)
        {
            states.Add("hovered");
        }

        if ((flags & UiFlags.Focused) != 0)
        {
            states.Add("focused");
        }

        if (_store.IsDisabled(id))
        {
            states.Add("disabled");
        }

        var on = _store.StatesNow(id);
        if (on != NodeStates.None)
        {
            states.Add("styled as " + on.ToString().ToLowerInvariant().Replace(",", " +"));
        }

        if ((flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(_store.Tree.StyleOf(id))) { var s = _store.WholeOffset(id, _store.ScrollOf(id)); states.Add($"scrolled {Num(s.X)}, {Num(s.Y)}"); }
        return string.Join(", ", states);
    }

    /// <summary>What node <paramref name="id"/> answers to: its handlers, key context and actions, role.</summary>
    internal string HandlersText(int id)
    {
        var flags = _store.Ui[id].Flags;
        var handlers = new List<string>();
        if (_store.HasClick(id))
        {
            handlers.Add("click");
        }

        if ((flags & UiFlags.MouseDown) != 0)
        {
            handlers.Add("mouse down");
        }

        if ((flags & UiFlags.Hover) != 0)
        {
            handlers.Add("hover");
        }

        if ((flags & UiFlags.Input) != 0)
        {
            handlers.Add("keys/focus");
        }

        if ((flags & UiFlags.Focusable) != 0)
        {
            handlers.Add("focusable");
        }

        if ((flags & UiFlags.Draggable) != 0)
        {
            handlers.Add("draggable");
        }

        if ((flags & UiFlags.DropTarget) != 0)
        {
            handlers.Add("drop target");
        }

        if (_store.ActionsOf(id) is { } actions)
        {
            if (actions.HasContext)
            {
                handlers.Add($"key context {actions.Describe()}");
            }

            if (actions.Handlers.Count > 0)
            {
                handlers.Add($"{actions.Handlers.Count} action{(actions.Handlers.Count == 1 ? "" : "s")}");
            }
        }
        if ((flags & UiFlags.StateStyled) != 0)
        {
            handlers.Add("state styles");
        }

        if (_store.AccessOf(id) is { Role: not Role.Unknown } info)
        {
            handlers.Add($"role {info.Role}");
        }

        return string.Join(", ", handlers);
    }

    /// <summary>How many nodes this window's tree holds (not other windows', DevTools' among them).</summary>
    internal int NodeCount()
    {
        if (!_root.IsAlive)
        {
            return 0;
        }

        var tree = _store.Tree;
        return Count(_root.Id);

        int Count(int id)
        {
            int n = 1;
            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                n += Count(c);
            }

            return n;
        }
    }

    internal DevTools? _devtools;

    /// <summary>Gets the DevTools window open on this window.</summary>
    /// <value>The open <see cref="CSUI.DevTools"/>, or <see langword="null"/> for none.</value>
    public DevTools? DevTools => _devtools;

    /// <summary>Opens DevTools on this window in a platform window of its own, or returns the one already open.</summary>
    /// <returns>The DevTools looking at this window.</returns>
    /// <remarks>
    /// The inspector's shortcut does this for a window on the platform. The DevTools window closes with this one.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// This window's host is not a <see cref="PlatformWindow"/>: give such a window a host with
    /// <see cref="OpenDevTools(IRenderHost)"/>.
    /// </exception>
    public DevTools OpenDevTools()
    {
        if (_devtools != null)
        {
            return _devtools;
        }

        if (_host is not PlatformWindow platform)
        {
            throw new InvalidOperationException("Iodine: This window is not on the platform: open DevTools with a host of its own, OpenDevTools(host).");
        }

        return CSUI.DevTools.InPlatformWindow(this, platform);
    }

    /// <summary>Opens DevTools on this window, drawn by <paramref name="host"/>, or returns the one already open.</summary>
    /// <param name="host">What draws the DevTools window: a test host, or a window the app made.</param>
    /// <returns>The DevTools looking at this window.</returns>
    public DevTools OpenDevTools(IRenderHost host) => _devtools ?? new CSUI.DevTools(this, host, null);

    internal IRenderHost Host => _host;

    internal Node Captured => HeldNode;
    internal UiStore Store => _store;
    internal bool Picking => _picking;
    internal void RequestFrame() => _windowHost?.RequestFrame();

    /// <summary>Pick for DevTools: the node under the pointer is outlined, and a click hands it over.</summary>
    internal void StartPicking()
    {
        _inspecting = _picking = true;
        _inspected = default;
        _devtools?.PickingChanged(true);
        InspectorChanged();
    }

    internal void StopPicking()
    {
        _picking = false;
        _inspecting = false;
        _inspected = default;
        _devtools?.PickingChanged(false);
        InspectorChanged();
    }

    /// <summary>A node picked while DevTools is open goes to it, and the outline goes until DevTools asks for one.</summary>
    void Picked()
    {
        if (_devtools is not { } dev)
        {
            return;
        }

        var node = _inspected;
        _inspecting = false;
        _inspected = default;
        dev.PickingChanged(false);
        if (node.IsAlive)
        {
            dev.Select(node);
        }
    }

    /// <summary>Outline <paramref name="node"/> for DevTools (a row hovered in its tree), or nothing for none.</summary>
    internal void Highlight(Node node)
    {
        if (_picking)
        {
            return;
        }

        bool show = node.IsAlive;
        if (!show && !_inspecting)
        {
            return;
        }

        _inspecting = show;
        _inspected = node;
        InspectorChanged();
    }

    static IEnumerable<string> StyleLines(Style st)
    {
        var d = Style.Default;
        if (st.Display == Display.Grid)
        {
            yield return "grid";
        }
        else if (st.Direction != d.Direction || st.Wrap != d.Wrap)
        {
            yield return $"flex {st.Direction.ToString().ToLowerInvariant()}{(st.Wrap != FlexWrap.NoWrap ? " " + st.Wrap.ToString().ToLowerInvariant() : "")}";
        }

        if (st.Position != d.Position)
        {
            yield return $"position {st.Position.ToString().ToLowerInvariant()}";
        }

        if (st.Width != d.Width || st.Height != d.Height)
        {
            yield return $"size {Len(st.Width)} × {Len(st.Height)}";
        }

        if (st.MinWidth != d.MinWidth || st.MinHeight != d.MinHeight)
        {
            yield return $"min {Len(st.MinWidth)} × {Len(st.MinHeight)}";
        }

        if (st.MaxWidth != d.MaxWidth || st.MaxHeight != d.MaxHeight)
        {
            yield return $"max {Len(st.MaxWidth)} × {Len(st.MaxHeight)}";
        }

        if (st.FlexGrow != d.FlexGrow || st.FlexShrink != d.FlexShrink || st.FlexBasis != d.FlexBasis)
        {
            yield return $"grow {Num(st.FlexGrow)}  shrink {Num(st.FlexShrink)}  basis {Len(st.FlexBasis)}";
        }

        if (st.AspectRatio != 0)
        {
            yield return $"aspect {Num(st.AspectRatio, 3)}";
        }

        if (st.Padding != d.Padding)
        {
            yield return $"padding {EdgesText(st.Padding)}";
        }

        if (st.Margin != d.Margin)
        {
            yield return $"margin {EdgesText(st.Margin)}";
        }

        if (st.RowGap != 0 || st.ColumnGap != 0)
        {
            yield return $"gap {Num(st.RowGap)} rows, {Num(st.ColumnGap)} columns";
        }

        if (st.AlignItems != d.AlignItems || st.JustifyContent != d.JustifyContent)
        {
            yield return $"align {st.AlignItems.ToString().ToLowerInvariant()}  justify {st.JustifyContent.ToString().ToLowerInvariant()}";
        }

        if (st.OverflowX != Overflow.Visible || st.OverflowY != Overflow.Visible)
        {
            yield return $"overflow {st.OverflowX.ToString().ToLowerInvariant()} {st.OverflowY.ToString().ToLowerInvariant()}";
        }

        if (!st.Background.IsTransparent)
        {
            yield return $"background {Hex(st.Background)}";
        }

        if (!st.BackgroundGradient.IsNone)
        {
            yield return "background gradient";
        }

        if (!st.BorderWidths.IsZero)
        {
            var all = st.BorderColor;
            yield return st.HasSideColors()
                ? $"border {EdgesText(st.BorderWidths)} {Hex(st.BorderTopColor ?? all)} {Hex(st.BorderRightColor ?? all)} {Hex(st.BorderBottomColor ?? all)} {Hex(st.BorderLeftColor ?? all)}"
                : $"border {EdgesText(st.BorderWidths)} {Hex(all)}";
        }

        for (int i = 0; i < st.Shadows.Count; i++)
        {
            var sh = st.Shadows[i];
            yield return $"shadow {Num(sh.Offset.X)} {Num(sh.Offset.Y)} {Num(sh.Blur)} {Num(sh.Spread)} {Hex(sh.Color)}{(sh.Inset ? " inset" : "")}";
        }

        if (st.CornerRadii != d.CornerRadii)
        {
            yield return $"radius {Num(st.CornerRadii.TopLeft)} {Num(st.CornerRadii.TopRight)} {Num(st.CornerRadii.BottomRight)} {Num(st.CornerRadii.BottomLeft)}";
        }

        if (st.CornerCurve is { } curve)
        {
            yield return curve == CornerCurve.Continuous ? "continuous corners" : "circular corners";
        }

        if (st.TextColor is { } tc)
        {
            yield return $"text {Hex(tc)}";
        }

        if (st.FontSize is { } fs || st.FontWeight is not null)
        {
            yield return $"font {(st.FontSize is { } size ? Num(size) + " px" : "inherited")} {st.FontWeight?.ToString().ToLowerInvariant()}";
        }

        if (st.FixedTextSize is { } isFixed)
        {
            yield return isFixed ? "text size fixed" : "text size follows the person's";
        }

        if (st.LetterSpacing is { } spacing)
        {
            yield return $"letter spacing {Num(spacing, 3)}";
        }

        if (st.FontFeatures is { } features)
        {
            yield return $"font features {features.ToString().ToLowerInvariant()}";
        }

        if (st.Underline is { } under)
        {
            yield return under ? "underline" : "no underline";
        }

        if (st.Strikethrough is { } struck)
        {
            yield return struck ? "strikethrough" : "no strikethrough";
        }

        if (st.Cursor != d.Cursor)
        {
            yield return $"cursor {st.Cursor.ToString().ToLowerInvariant()}";
        }
    }

    internal string KindOf(int id)
    {
        var flags = _store.Ui[id].Flags;
        if ((flags & UiFlags.Editor) != 0)
        {
            return _store.EditorRef(id).Multiline ? "textarea" : "textfield";
        }

        if ((flags & UiFlags.Text) != 0)
        {
            return "text";
        }

        if (_store.ContentOf(id) is { } content)
        {
            return content.Kind.ToString().ToLowerInvariant();
        }

        return "div";
    }

    static Bounds Grow(Bounds r, Edges e) => new(r.X - e.Left, r.Y - e.Top, r.Width + e.Horizontal, r.Height + e.Vertical);
    static Bounds Shrink(Bounds r, Edges e) => new(r.X + e.Left, r.Y + e.Top, Math.Max(0, r.Width - e.Horizontal), Math.Max(0, r.Height - e.Vertical));
    internal static string Num(float v, int digits = 1) => Math.Round(v, digits).ToString(CultureInfo.InvariantCulture);
    internal static string Num(double v, int digits) => Math.Round(v, digits).ToString(CultureInfo.InvariantCulture);
    internal static string Len(Length l) => l.Kind switch { LengthKind.Px => Num(l.Value) + " px", LengthKind.Fraction => Num(l.Value * 100) + "%", LengthKind.Text => Num(l.Value) + " text px", LengthKind.Characters => Num(l.Value) + " characters", _ => "auto" };
    internal static string EdgesText(Edges e) => e.Top == e.Right && e.Right == e.Bottom && e.Bottom == e.Left ? Num(e.Top)
        : $"{Num(e.Top)} {Num(e.Right)} {Num(e.Bottom)} {Num(e.Left)}";
    internal static string Hex(Rgba c)
    {
        if (c.IsWide)
        {
            var p3 = WideColor.P3FromSrgb(new(WideColor.ToLinear(c.R), WideColor.ToLinear(c.G), WideColor.ToLinear(c.B)));
            return $"P3 {Num(WideColor.FromLinear(p3.X), 2)} {Num(WideColor.FromLinear(p3.Y), 2)} {Num(WideColor.FromLinear(p3.Z), 2)}{(c.A < 1 ? " " + Num(c.A, 2) : "")}";
        }

        var sb = new StringBuilder("#");
        foreach (var v in (ReadOnlySpan<float>)[c.R, c.G, c.B])
        {
            sb.Append(((int)MathF.Round(Math.Clamp(v, 0, 1) * 255)).ToString("X2", CultureInfo.InvariantCulture));
        }

        if (c.A < 1)
        {
            sb.Append(' ').Append(Num(c.A, 2));
        }

        return sb.ToString();
    }
}
