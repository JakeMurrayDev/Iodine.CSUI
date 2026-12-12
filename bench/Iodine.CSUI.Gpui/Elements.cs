namespace Iodine.CSUI.Gpui;

/// <summary>
/// An element lives for one frame. The window drives it through request-layout → prepaint → paint.
/// Positions arrive as the parent's absolute origin; the element adds its own layout offset.
/// </summary>
public abstract class Element
{
    /// <summary>This frame's layout node: an id in the window's <see cref="LayoutTree"/>.</summary>
    protected internal int Node;

    protected internal abstract int RequestLayout(Window w);
    protected internal abstract void Prepaint(Window w, Point parentOrigin);
    protected internal abstract void Paint(Window w);

    public static implicit operator Element(string text) => new TextElement(text);
}

/// <summary>Scroll position shared between a view's state and the div that scrolls.</summary>
public sealed class ScrollHandle
{
    public Point Offset;
    public float MaxX, MaxY;

    public void ScrollBy(Point delta)
    {
        Offset = new Point(Math.Clamp(Offset.X - delta.X, 0, MaxX), Math.Clamp(Offset.Y - delta.Y, 0, MaxY));
    }
}

/// <summary>A styled container — GPUI's <c>div()</c>.</summary>
public sealed class Div : Element, IStyled
{
    Style _style = Style.Default;
    List<Element>? _children;
    Listener<ClickEvent>? _onClick;
    Listener<MouseDownEvent>? _onMouseDown;
    Listener<bool>? _onHover;
    ScrollHandle? _scroll;

    Bounds _bounds;
    Bounds _mask;
    Hitbox? _hitbox;

    public ref Style StyleRef => ref _style;

    public Div Child(Element child)
    {
        (_children ??= new()).Add(child);
        return this;
    }

    public Div Child<T>(Entity<T> view) where T : class, IRender<T> => Child(view.View());

    public Div Children(IEnumerable<Element> children)
    {
        _children ??= new();
        _children.AddRange(children);
        return this;
    }

    public Div Children(params Element[] children) => Children((IEnumerable<Element>)children);

    public Div OnClick(Listener<ClickEvent> handler) { _onClick = handler; return this; }
    public Div OnMouseDown(Listener<MouseDownEvent> handler) { _onMouseDown = handler; return this; }
    public Div OnHover(Listener<bool> handler) { _onHover = handler; return this; }
    public Div TrackScroll(ScrollHandle handle) { _scroll = handle; return this; }
    public Div When(bool condition, Func<Div, Div> then) => condition ? then(this) : this;

    bool NeedsHitbox => _onClick != null || _onMouseDown != null || _onHover != null || _scroll != null || _style.HoverBackground.HasValue;

    protected internal override int RequestLayout(Window w)
    {
        var tree = w.Layout;
        int node = tree.Alloc();
        tree.SetStyle(node, in _style);
        if (_children != null)
        {
            var saved = w.TextStyle;
            w.TextStyle = saved.Refine(_style);
            foreach (var c in _children)
            {
                tree.AppendChild(node, c.RequestLayout(w));
            }

            w.TextStyle = saved;
        }
        return Node = node;
    }

    protected internal override void Prepaint(Window w, Point parentOrigin)
    {
        var box = w.Layout.Box(Node);   // a copy: cached views below may grow the tree
        _bounds = new Bounds(parentOrigin.X + box.X, parentOrigin.Y + box.Y, box.Width, box.Height);
        _mask = w.ContentMask;
        if (NeedsHitbox)
        {
            _hitbox = w.InsertHitbox(_bounds);
        }

        if (_children == null)
        {
            return;
        }

        var origin = _bounds.Origin;
        if (_scroll != null)
        {
            var content = w.Layout.ContentSize(Node);
            _scroll.MaxX = MathF.Max(0, content.Width - box.Width);
            _scroll.MaxY = MathF.Max(0, content.Height - box.Height);
            _scroll.Offset = new Point(Math.Clamp(_scroll.Offset.X, 0, _scroll.MaxX), Math.Clamp(_scroll.Offset.Y, 0, _scroll.MaxY));
            origin -= _scroll.Offset;
        }
        var savedText = w.TextStyle;
        w.TextStyle = savedText.Refine(_style);
        w.ContentMask = Painter.ChildMask(_style, _bounds, _mask, w.ScaleFactor);
        foreach (var c in _children)
        {
            c.Prepaint(w, origin);
        }

        w.ContentMask = _mask;
        w.TextStyle = savedText;
    }

    protected internal override void Paint(Window w)
    {
        bool hovered = _hitbox?.IsHovered ?? false;
        Painter.PaintBox(w.NextScene, _style, _bounds, _mask, w.ScaleFactor, hovered);
        RegisterListeners(w, hovered);
        if (_children == null)
        {
            return;
        }

        var savedText = w.TextStyle;
        w.TextStyle = savedText.Refine(_style);
        foreach (var c in _children)
        {
            c.Paint(w);
        }

        w.TextStyle = savedText;
    }

    void RegisterListeners(Window w, bool wasHovered)
    {
        var hb = _hitbox;
        if (hb == null)
        {
            return;
        }

        if (_onMouseDown is { } down)
        {
            w.OnMouseEvent((e, win, app) => { if (e.TryGetValue(out MouseDownEvent d) && hb.IsHovered) { down(d, win, app); } });
        }

        if (_onClick is { } click)
        {
            w.OnMouseEvent((e, win, app) =>
            {
                if (e.TryGetValue(out MouseUpEvent u) && hb.IsHovered && hb.Bounds.Contains(win.MouseDownPosition))
                {
                    click(new ClickEvent(u.Position, u.Button), win, app);
                    win.StopPropagation();
                }
            });
        }

        if (_onHover != null || _style.HoverBackground.HasValue)
        {
            var view = w.CurrentView;
            var onHover = _onHover;
            bool repaint = _style.HoverBackground.HasValue;
            w.OnMouseEvent((e, win, app) =>
            {
                if (e.Kind != InputKind.MouseMove || hb.IsHovered == wasHovered)
                {
                    return;
                }

                onHover?.Invoke(hb.IsHovered, win, app);
                if (repaint)
                {
                    win.NotifyView(view);
                }
            });
        }
        if (_scroll is { } scroll)
        {
            var view = w.CurrentView;
            w.OnMouseEvent((e, win, app) =>
            {
                if (!e.TryGetValue(out ScrollWheelEvent s) || !hb.IsHovered)
                {
                    return;
                }

                scroll.ScrollBy(s.Delta);
                win.NotifyView(view);
                win.StopPropagation();
            });
        }
    }
}

/// <summary>A run of text. Measured during layout through the window's line cache.</summary>
public sealed class TextElement : Element, IMeasurable
{
    readonly string _text;
    TextStyle _style;
    ShapedLine? _line;
    TextSystem? _ts;
    Point _origin;
    Bounds _mask;

    public TextElement(string text) => _text = text;

    protected internal override int RequestLayout(Window w)
    {
        _style = w.TextStyle;
        _ts = w.Text;
        int node = w.Layout.Alloc();
        w.Layout.SetLeaf(node, w.AddLeaf(this));
        return Node = node;
    }

    public Size Measure(float availableWidth)
    {
        _line ??= _ts!.Shape(_text, _style.FontSize);
        return new Size(_line.Width, _line.LineHeight);
    }

    protected internal override void Prepaint(Window w, Point parentOrigin)
    {
        var box = w.Layout.Box(Node);
        _origin = new Point(parentOrigin.X + box.X, parentOrigin.Y + box.Y);
        _mask = w.ContentMask;
    }

    protected internal override void Paint(Window w)
    {
        _line ??= _ts!.Shape(_text, _style.FontSize);
        w.Text.Paint(w.NextScene, _line, _origin, _style.Color, _mask, w.ScaleFactor);
    }
}

/// <summary>Type-erased view handle (GPUI's <c>AnyView</c>).</summary>
public abstract class AnyView
{
    public abstract EntityId Id { get; }
    internal abstract Element Render(Window window, App app);
}

internal sealed class View<T>(Entity<T> entity) : AnyView where T : class, IRender<T>
{
    public override EntityId Id => entity.Id;
    internal override Element Render(Window window, App app) => app.UpdateEntity(entity, (s, cx) => s.Render(window, cx));
}

/// <summary>
/// Embeds a view in its parent's element tree. Uncached views render during request-layout and are
/// layout-transparent. Cached views take a fixed outer style, render lazily in prepaint as their own
/// layout root, and replay last frame's hitboxes/listeners/primitives when nothing they depend on changed.
/// </summary>
public sealed class ViewElement : Element
{
    readonly AnyView _view;
    readonly bool _cached;
    readonly Style _cacheStyle;
    Element? _child;
    int _record = -1;          // our record in the frame being built
    int _reuseFrom = -1;       // record in the previous frame we replay
    int _reuseStart, _reuseEnd;
    Bounds _bounds;

    internal ViewElement(AnyView view, bool cached, Style cacheStyle)
    {
        _view = view;
        _cached = cached;
        _cacheStyle = cacheStyle;
    }

    protected internal override int RequestLayout(Window w)
    {
        if (_cached)
        {
            int node = w.Layout.Alloc();
            w.Layout.SetStyle(node, in _cacheStyle);
            return Node = node;
        }
        _record = w.BeginViewRecord(_view.Id, cached: false);
        w.PushView(_view.Id);
        _child = w.RenderView(_view, _record);
        var childNode = _child.RequestLayout(w);
        w.PopView();
        w.Record(_record).RecordEnd = w.RecordCount;
        return Node = childNode;
    }

    protected internal override void Prepaint(Window w, Point parentOrigin)
    {
        if (!_cached)
        {
            ref var r = ref w.Record(_record);
            r.HitboxStart = w.HitboxCount;
            w.PushView(_view.Id);
            _child!.Prepaint(w, parentOrigin);
            w.PopView();
            w.Record(_record).HitboxEnd = w.HitboxCount;
            return;
        }

        var box = w.Layout.Box(Node);
        _bounds = new Bounds(parentOrigin.X + box.X, parentOrigin.Y + box.Y, box.Width, box.Height);
        if (w.TryReuse(_view.Id, _bounds, out var old))
        {
            _reuseFrom = old;
            (_reuseStart, _reuseEnd) = w.ReusePrepaint(old);
            return;
        }

        // Render fresh; everything below renders fresh too (GPUI sets `refreshing` here).
        bool savedRefreshing = w.Refreshing;
        w.Refreshing = true;
        _record = w.BeginViewRecord(_view.Id, cached: true);
        int hitStart = w.HitboxCount;
        w.PushView(_view.Id);
        long t0 = Clock.Now;
        _child = w.RenderView(_view, _record);
        var childNode = _child.RequestLayout(w);
        long t1 = Clock.Now;
        FlexLayout.Compute(w.Layout, childNode, _bounds.Size);
        w.AddLayoutTime(Clock.Ms(t1));
        w.AddRenderTime(Clock.Between(t0, t1));
        _child.Prepaint(w, _bounds.Origin);
        w.PopView();
        w.Refreshing = savedRefreshing;
        ref var rec = ref w.Record(_record);
        rec.Bounds = _bounds;
        rec.Mask = w.ContentMask;
        rec.TextStyle = w.TextStyle;
        rec.HitboxStart = hitStart;
        rec.HitboxEnd = w.HitboxCount;
        rec.RecordEnd = w.RecordCount;
    }

    protected internal override void Paint(Window w)
    {
        if (_reuseFrom >= 0)
        {
            w.ReusePaint(_reuseFrom, _reuseStart, _reuseEnd);
            return;
        }
        int lisStart = w.ListenerCount, opsStart = w.NextScene.OpCount;
        w.PushView(_view.Id);
        _child!.Paint(w);
        w.PopView();
        ref var rec = ref w.Record(_record);
        rec.ListenerStart = lisStart;
        rec.ListenerEnd = w.ListenerCount;
        rec.OpsStart = opsStart;
        rec.OpsEnd = w.NextScene.OpCount;
    }
}

/// <summary>Builder used to describe a cached view's outer box.</summary>
public sealed class StyleBuilder : IStyled
{
    Style _style = Style.Default;
    public ref Style StyleRef => ref _style;
    public Style Build() => _style;
}

public static class ViewExtensions
{
    /// <summary>Embed this view (rendered whenever its parent renders).</summary>
    public static ViewElement View<T>(this Entity<T> entity) where T : class, IRender<T> =>
        new(new View<T>(entity), cached: false, default);

    /// <summary>Embed this view with caching; <paramref name="outer"/> fixes its outer box since its content is not laid out unless it re-renders.</summary>
    public static ViewElement Cached<T>(this Entity<T> entity, Func<StyleBuilder, StyleBuilder> outer) where T : class, IRender<T> =>
        new(new View<T>(entity), cached: true, outer(new StyleBuilder()).Build());
}

/// <summary>Element constructors: <c>using static Iodine.CSUI.Gpui.Ui;</c></summary>
public static class Ui
{
    public static Div Div() => new();
    public static TextElement Text(string text) => new(text);
}
