using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    bool _ringsReserved;

    bool RingShowsHere()
    {
        foreach (var (id, _) in _store.RingsShown())
        {
            if (Contains(id))
            {
                return true;
            }
        }

        return false;
    }

    void Paint(Size vp, float scale)
    {
        _stamp = Interlocked.Increment(ref s_nextStamp);
        _caretQuad = -1;
        _ringsReserved = RingShowsHere();
        _scene.Begin(vp * scale);
        _paintHovered.Clear();
        _hitCount = 0;
        _deferred.Clear();
        BeginBars();
        var window = new Bounds(0, 0, vp.Width * scale, vp.Height * scale);
        if (_store.Tree.FixedPlaced is { Count: > 0 } placed)
        {
            foreach (var (id, gen) in placed)
            {
                if (_store.Tree.IsLive(id, gen))
                {
                    _store.EffectsRef(id);
                }
            }

            placed.Clear();
        }
        if (_store.HasSticky)
        {
            (_sticky ??= new()).Port = new Bounds(0, 0, vp.Width, vp.Height);
        }

        PaintNode(_root.Id, Point.Zero, window, TextStyle.Default, scale);
        PaintOverlays(window, scale);
        PaintPreview(window, scale);
        PaintInspector(window, scale);
        EndBars();
        _scene.Finish();
    }

    /// <summary>
    /// Restyle queued boxes in last frame's scene. Returns false if one needs a repaint instead: it drew
    /// no quad last frame and needs one now.
    /// </summary>
    bool Restyle(float scale)
    {
        var tree = _store.Tree;
        foreach (var (id, gen, root) in _store.Restyles)
        {
            if (root != _root.Id || !tree.IsLive(id, gen))
            {
                continue;
            }

            ref var ui = ref _store.Ui[id];
            if (ui.PaintStamp != _stamp)
            {
                continue;
            }

            if ((ui.Flags & UiFlags.Effects) != 0)
            {
                ref var fx = ref _store.EffectsOf(id);
                if (fx.Layer > 0 && fx.LayerStamp == _stamp)
                {
                    _scene.SetLayerOpacity(fx.Layer, fx.Opacity);
                    if (fx.Live)
                    {
                        MoveLayer(fx.Layer, fx.Transform is { } t ? t.ToDevice(fx.PaintBox, scale) : Matrix3x2.Identity);
                    }
                }
                else if (fx.Opacity != 1 || fx.KeepLayer || fx.Live)
                {
                    return false;
                }
            }
            ref readonly var st = ref tree.StyleOf(id);
            var background = _store.BackgroundOf(in ui, in st);
            bool hovered = (ui.Flags & UiFlags.Hovered) != 0;
            if (ui.Quad >= 0)
            {
                var q = _scene.Quad(ui.Quad);
                Painter.Fill(ref q, st, background, scale, hovered);
                _scene.RestyleQuad(ui.Quad, q);
            }
            else if (ui.Quad == Painter.NoQuad && Painter.HasQuad(st, background, hovered))
            {
                return false;
            }

            if (UiStore.HasOutline(ui.Flags, in st))
            {
                var o = _store.OutlineOf(id, ui.Flags, in st);
                if (ui.Outline > 0)
                {
                    var q = _scene.Quad(ui.Outline - 1);
                    if (q.BorderWidths.Top != o.Width * scale
                        || MathF.Abs(q.Bounds.Size.Width - (tree.Box(id).Width + 2 * (o.Offset + o.Width)) * scale) > 0.01f)
                    {
                        return false;
                    }

                    Painter.FillOutline(ref q, o, st.CornerRadii, scale);
                    _scene.RestyleQuad(ui.Outline - 1, q);
                }
                else if (ui.Outline == 0 && !o.Color.IsTransparent)
                {
                    return false;
                }
            }
            if ((ui.Flags & UiFlags.Text) != 0 && !_store.RecolorText(id, _scene))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Move a live layer in the kept scene, and the hitboxes drawn in it. Hover is worked out again next frame,
    /// as it is when content moves under a still pointer on a repaint.
    /// </summary>
    void MoveLayer(int layer, in Matrix3x2 transform)
    {
        if (_scene.LayerLocalTransform(layer) == transform)
        {
            return;
        }

        _scene.SetLayerTransform(layer, transform);
        int end = _scene.LayerEnd(layer);
        for (int i = 0; i < _hitCount; i++)
        {
            ref var h = ref _hits[i];
            if (h.Layer >= layer && h.Layer < end)
            {
                Matrix3x2.Invert(_scene.Layers[h.Layer].Transform, out h.Inverse);
            }
        }
        _hoverStale = true;
        _windowHost?.RequestFrame();
    }

    bool _hoverStale;

    Bounds _cull = Bounds.Infinite;

    void PaintNode(int id, Point parentOrigin, Bounds mask, TextStyle ts, float scale)
    {
        var tree = _store.Tree;
        ref readonly var st = ref tree.StyleOf(id);
        if (st.Hidden)
        {
            return;
        }

        ref readonly var box = ref tree.Box(id);
        var at = new Point(parentOrigin.X + box.X, parentOrigin.Y + box.Y);
        if ((_store.Ui[id].Flags & UiFlags.Effects) != 0)
        {
            PaintWithEffects(id, parentOrigin, in st, in box, at, mask, ts, scale);
            return;
        }
        ref readonly var ink = ref tree.Ink![id];
        if (_scene.IsTransformed || _scene.InLiveLayer)
        {
            if (!InView(ink.Offset(at).Scale(scale), mask))
            {
                return;
            }
        }
        else
        {
            float x = (ink.X + at.X) * scale, y = (ink.Y + at.Y) * scale, w = ink.Width * scale, h = ink.Height * scale;
            if (!(x < mask.X + mask.Width && mask.X < x + w && y < mask.Y + mask.Height && mask.Y < y + h
                && w > 0 && h > 0 && mask.Width > 0 && mask.Height > 0))
            {
                return;
            }
        }
        PaintBox(id, in st, in box, new Bounds(at.X, at.Y, box.Width, box.Height), mask, ts, scale);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool InView(in Bounds ink, Bounds mask) => _scene.InLiveLayer ? InLiveView(ink) : _scene.ToWindow(ink).Intersects(mask);

    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintWithEffects(int id, Point parentOrigin, in Style st, in LayoutBox box, Point at, Bounds mask, TextStyle ts, float scale)
    {
        if (st.Position == Position.Fixed && id != _overlayNow)
        {
            at = new Point(box.X, box.Y);
        }
        else if (_store.HasSticky)
        {
            ref var fx = ref _store.EffectsOf(id);
            if (fx.Sticky)
            {
                at = Stuck(id, fx.StickTo, parentOrigin, in box, at);
            }
        }

        var b = new Bounds(at.X, at.Y, box.Width, box.Height);
        bool noHits = _noHits;
        var e = PaintEffects(id, parentOrigin, in st, in box, b, mask, ts, scale);
        if (e != EffectsDone)
        {
            var ink = _store.Tree.Ink![id].Offset(at).Scale(scale);
            if (_scene.InLiveLayer ? InLiveView(ink) : _scene.ToWindow(ink).Intersects(mask))
            {
                PaintBox(id, in st, in box, b, mask, ts, scale);
            }

            if (e == EffectsLayer)
            {
                _scene.PopLayer();
            }
        }
        _noHits = noHits;
    }

    const int EffectsNone = 0, EffectsLayer = 1, EffectsDone = 2;

    /// <summary>
    /// A node with effects: an overlay is put off until the rest is painted, and opacity and a transform draw the
    /// node and what it holds through a layer of their own, which a live node paints here. Says whether the node
    /// is done, has a layer pushed, or neither.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    int PaintEffects(int id, Point parentOrigin, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        ref var fx = ref _store.EffectsOf(id);
        if (fx.Overlay && id != _overlayNow)
        {
            _deferred.Add((id, parentOrigin, ts, fx.OverlayPriority, _noHits));
            return EffectsDone;
        }
        if (fx.PassThrough || fx.Inert)
        {
            _noHits = true;
        }

        if (!(fx.Opacity != 1 || fx.KeepLayer || fx.Transform.HasValue || fx.Live))
        {
            return EffectsNone;
        }

        var m = fx.Transform is { } t ? t.ToDevice(b, scale) : Matrix3x2.Identity;
        fx.Layer = _scene.PushLayer(m, fx.Opacity, fx.Live);
        fx.LayerStamp = _stamp;
        fx.PaintBox = b;
        if (!fx.Live)
        {
            return EffectsLayer;
        }

        PaintLive(id, in st, in box, b, mask, ts, scale);
        return EffectsDone;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool InLiveView(in Bounds ink) => _scene.ToLiveSpace(ink).Intersects(_cull);

    /// <summary>A live node, its layer pushed: nothing in it is skipped for lying outside the window now, since it may move into view.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintLive(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        var cull = _cull;
        _cull = Bounds.Infinite;
        PaintBox(id, in st, in box, b, mask, ts, scale);
        _cull = cull;
        _scene.PopLayer();
    }

    void PaintBox(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        PaintBoxAndContent(id, in st, in box, b, mask, ts, scale);
        if (UiStore.DrawsOutline(_store.Ui[id].Flags, in st, _ringsReserved))
        {
            PaintOutline(id, in st, b, mask, scale);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintOutline(int id, in Style st, Bounds b, Bounds mask, float scale)
    {
        ref var ui = ref _store.Ui[id];
        int q = Painter.PaintOutline(_scene, _store.OutlineOf(id, ui.Flags, in st), st.CornerRadii, b, mask, scale);
        ui.Outline = q >= 0 ? q + 1 : -1;
    }

    void PaintBoxAndContent(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        var tree = _store.Tree;
        ref var ui = ref _store.Ui[id];
        ui.PaintStamp = _stamp;
        ui.Outline = 0;
        bool hovered = false;
        if (!_noHits && _store.IsInteractive(id, in st))
        {
            var hit = new Hitbox { Id = id, Gen = tree.Generation(id), Mask = mask.Scale(1f / scale) };
            if (_scene.InLiveLayer)
            {
                Matrix3x2.Invert(_scene.LayerTransform, out hit.Inverse);
                hit.Transformed = true;
                hit.Bounds = b;
                hit.Layer = _scene.CurrentLayer;
                hit.Clip = _scene.CurrentClip;
            }
            else if (_scene.IsTransformed)
            {
                Matrix3x2.Invert(_scene.LayerTransform, out hit.Inverse);
                hit.Transformed = true;
                hit.Bounds = b;
            }
            else
            {
                hit.Bounds = b.Intersect(hit.Mask);
            }

            if (!hit.Bounds.IsEmpty && !hit.Mask.IsEmpty)
            {
                if (_hitCount == _hits.Length)
                {
                    Array.Resize(ref _hits, _hits.Length * 2);
                }

                _hits[_hitCount++] = hit;
                hovered = Hit(hit, _mouse, scale);
            }
        }
        if ((ui.Flags & UiFlags.StateStyled) != 0 && hovered != ((ui.Flags & UiFlags.Hovered) != 0))
        {
            _store.SetState(id, NodeStates.Hover, hovered);
            _windowHost?.RequestFrame();
        }
        if (hovered)
        {
            ui.Flags |= UiFlags.Hovered;
            _paintHovered.Add((id, _store.Tree.Generation(id)));
        }
        else
        {
            ui.Flags &= ~UiFlags.Hovered;
        }
        bool own = (ui.Flags & UiFlags.OwnBackground) != 0;
        var background = _store.BackgroundOf(in ui, in st);
        ui.Quad = Painter.PaintBox(_scene, st, background, b, mask, scale, hovered,
            reserve: own || st.HoverBackground.HasValue || (ui.Flags & UiFlags.StateStyled) != 0,
            backdrop: (ui.Flags & UiFlags.Effects) != 0 ? _store.BackdropOf(id) : 0);
        if ((ui.Flags & UiFlags.Text) != 0)
        {
            _store.PaintText(id, _host.Text, _scene, b.Origin, _store.WithOwnColor(in ui, ts.Refine(st)), mask, scale);
            return;
        }
        if ((ui.Flags & UiFlags.Content) != 0)
        {
            PaintContent(id, in st, b, _store.WithOwnColor(in ui, ts.Refine(st)), mask, scale);
            return;
        }
        int first = tree.FirstChild(id);
        bool scroller = (ui.Flags & UiFlags.Scroll) != 0 && LayoutTree.IsScrollContainer(st);
        if (first == 0 && !scroller)
        {
            return;
        }

        var cts = _store.WithOwnColor(in ui, ts.Refine(st));
        var cmask = mask;
        bool clip = false, liveClip = false;
        if (st.ClipsContent)
        {
            if (_scene.InLiveLayer)
            {
                LiveClip(Painter.Inner(st, b).Scale(scale));
                clip = liveClip = true;
            }
            else
            {
                cmask = _scene.ToWindow(Painter.Inner(st, b).Scale(scale)).Intersect(mask);
                clip = !st.CornerRadii.IsZero || !_scene.IsAxisAligned;
            }
        }
        if (clip)
        {
            _scene.PushClip(Painter.Inner(st, b).Scale(scale), Painter.InnerRadii(st).Scale(scale));
        }

        var origin = b.Origin;
        if ((ui.Flags & UiFlags.Editor) != 0)
        {
            PaintField(id, in box, in st, (ui.Flags & UiFlags.Focused) != 0, origin, cmask, cts, scale);
        }
        else
        {
            if (scroller)
            {
                var content = tree.ContentSize(id);
                ref var s = ref _store.ScrollRef(id);
                var held = new Point(
                    Math.Clamp(s.X, 0, MathF.Max(0, content.Width - box.Width)),
                    Math.Clamp(s.Y, 0, MathF.Max(0, content.Height - box.Height)));
                if (held != s)
                {
                    s = held;
                    tree.MarkMoved(id, MoveMarks.Scrolled);
                }
                origin -= s;
                if (_gestures is { Stretches.Count: > 0 })
                {
                    origin -= StretchOf(id);
                }
            }

            if (_store.HasSticky)
            {
                PaintChildrenSticky(in st, b, first, origin, cmask, cts, scale);
            }
            else
            {
                for (int c = first; c != 0; c = tree.NextSibling(c))
                {
                    PaintNode(c, origin, cmask, cts, scale);
                }
            }

            if (scroller)
            {
                PaintBars(id, in st, b, cmask, scale);
            }
        }
        if (clip)
        {
            _scene.PopLayer();
        }

        if (liveClip)
        {
            _cull = _cullStack.Pop();
        }
    }

    readonly Stack<Bounds> _cullStack = new();

    /// <summary>What painting sticky nodes needs, made with the window's first one: a window with none keeps only this reference.</summary>
    sealed class StickyPaint
    {
        /// <summary>The inside of the view that scrolls what is being painted, where sticky nodes stick, in paint space.</summary>
        public Bounds Port;

        /// <summary>Sticky children waiting for their siblings to paint, a stack shared by every level of the walk.</summary>
        public readonly List<int> Later = [];
    }

    StickyPaint? _sticky;

    /// <summary>
    /// A node's children, in a store that holds sticky nodes: in order, the sticky ones after the rest, as CSS paints
    /// positioned boxes after the boxes in flow, and with the node's inside as where they stick if it scrolls them.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintChildrenSticky(in Style st, Bounds b, int first, Point origin, Bounds cmask, TextStyle cts, float scale)
    {
        var sticky = _sticky ??= new();
        var port = sticky.Port;
        if (LayoutTree.IsScrollContainer(st))
        {
            sticky.Port = Painter.Inner(st, b);
        }

        var tree = _store.Tree;
        var waiting = sticky.Later;
        int later = waiting.Count;
        for (int c = first; c != 0; c = tree.NextSibling(c))
        {
            if ((_store.Ui[c].Flags & UiFlags.Effects) != 0 && _store.IsSticky(c))
            {
                waiting.Add(c);
                continue;
            }

            PaintNode(c, origin, cmask, cts, scale);
        }

        for (int i = later; i < waiting.Count; i++)
        {
            PaintNode(waiting[i], origin, cmask, cts, scale);
        }

        waiting.RemoveRange(later, waiting.Count - later);
        sticky.Port = port;
    }

    /// <summary>
    /// Where a sticky node is drawn: where layout put it, moved to stay the distances it asks from the edges of the view
    /// that scrolls it, but never out of the box that holds it, nor past where layout put it away from that edge.
    /// </summary>
    Point Stuck(int id, Edges edges, Point parentOrigin, in LayoutBox box, Point at)
    {
        var tree = _store.Tree;
        int parent = tree.Parent(id);
        Bounds holder;
        var port = _sticky!.Port;
        if (parent == 0)
        {
            holder = port;
        }
        else
        {
            ref readonly var pst = ref tree.StyleOf(parent);
            ref readonly var pbox = ref tree.Box(parent);
            if (LayoutTree.IsScrollContainer(pst))
            {
                var content = tree.ContentSize(parent);
                holder = new Bounds(parentOrigin.X, parentOrigin.Y, MathF.Max(content.Width, pbox.Width), MathF.Max(content.Height, pbox.Height));
            }
            else
            {
                holder = Painter.Inner(pst, new Bounds(parentOrigin.X, parentOrigin.Y, pbox.Width, pbox.Height));
                var p = pst.Padding;
                holder = new Bounds(holder.X + p.Left, holder.Y + p.Top, MathF.Max(0, holder.Width - p.Horizontal), MathF.Max(0, holder.Height - p.Vertical));
            }
        }

        float x = at.X, y = at.Y;
        if (!float.IsNaN(edges.Top) && y < port.Y + edges.Top)
        {
            y = MathF.Max(at.Y, MathF.Min(port.Y + edges.Top, holder.Bottom - box.Height));
        }
        else if (!float.IsNaN(edges.Bottom) && y + box.Height > port.Bottom - edges.Bottom)
        {
            y = MathF.Min(at.Y, MathF.Max(port.Bottom - edges.Bottom - box.Height, holder.Y));
        }

        if (!float.IsNaN(edges.Left) && x < port.X + edges.Left)
        {
            x = MathF.Max(at.X, MathF.Min(port.X + edges.Left, holder.Right - box.Width));
        }
        else if (!float.IsNaN(edges.Right) && x + box.Width > port.Right - edges.Right)
        {
            x = MathF.Min(at.X, MathF.Max(port.Right - edges.Right - box.Width, holder.X));
        }

        return new Point(x, y);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void LiveClip(in Bounds inner)
    {
        _cullStack.Push(_cull);
        _cull = _scene.ToLiveSpace(inner).Intersect(_cull);
    }

    /// <summary>An image, SVG drawing or canvas, in the box inside its padding and border.</summary>
    void PaintContent(int id, in Style st, Bounds b, TextStyle ts, Bounds mask, float scale)
    {
        var c = _store.ContentOf(id)!;
        var p = st.Padding;
        var inner = Painter.Inner(st, b);
        inner = new Bounds(inner.X + p.Left, inner.Y + p.Top, MathF.Max(0, inner.Width - p.Horizontal), MathF.Max(0, inner.Height - p.Vertical));
        switch (c.Kind)
        {
            case ContentKind.Image when c.Image is { } image:
                {
                    var dest = UiStore.Fit(inner, c.Natural, c.Fit);
                    bool clip = !st.CornerRadii.IsZero || !inner.Contains(dest);
                    if (clip)
                    {
                        _scene.PushClip(inner.Scale(scale), Painter.InnerRadii(st).Scale(scale));
                    }

                    UiStore.PaintImage(_scene, _host.Text, image, dest.Scale(scale), mask, 1);
                    if (clip)
                    {
                        _scene.PopLayer();
                    }

                    break;
                }
            case ContentKind.Svg when c.Svg is { } svg:
                svg.Paint(_scene, _host.Text.Paths, UiStore.Fit(inner, c.Natural, c.Fit == ImageFit.Fill ? ImageFit.Contain : c.Fit), scale, ts.Color, mask);
                break;
            case ContentKind.Canvas when c.Draw is { } draw:
                {
                    var canvas = _canvas;
                    canvas.Scene = _scene;
                    canvas.Text = _host.Text;
                    canvas.Origin = inner.Origin;
                    canvas.Scale = scale;
                    canvas.Size = inner.Size;
                    if (_scene.InLiveLayer)
                    {
                        canvas.Mask = mask;
                        _scene.PushClip(inner.Scale(scale), default);
                        draw.Run(canvas);
                        _scene.PopLayer();
                    }
                    else
                    {
                        canvas.Mask = _scene.ToWindow(inner.Scale(scale)).Intersect(mask);
                        draw.Run(canvas);
                    }
                    break;
                }
        }
    }

    /// <summary>
    /// Paint the overlays the walk put off, above everything, outside the clips, transforms and opacity around
    /// them: by priority, then in the order met. One inside an overlay is met while painting that one, and follows.
    /// </summary>
    void PaintOverlays(Bounds window, float scale)
    {
        int done = 0;
        while (done < _deferred.Count)
        {
            for (int i = done + 1; i < _deferred.Count; i++)
            {
                var item = _deferred[i];
                int j = i - 1;
                while (j >= done && _deferred[j].Priority > item.Priority) { _deferred[j + 1] = _deferred[j]; j--; }
                _deferred[j + 1] = item;
            }
            int end = _deferred.Count;
            for (; done < end; done++)
            {
                var (id, origin, ts, _, noHits) = _deferred[done];
                ref readonly var box = ref _store.Tree.Box(id);
                ref var fx = ref _store.EffectsOf(id);
                if (_store.Tree.StyleOf(id).Position == Position.Fixed)
                {
                    origin = default;
                }

                if (fx.Snap)
                {
                    var vp = _host.LogicalSize;
                    float x = origin.X + box.X, y = origin.Y + box.Y;
                    float dx = MathF.Max(-x, MathF.Min(0, vp.Width - (x + box.Width)));
                    float dy = MathF.Max(-y, MathF.Min(0, vp.Height - (y + box.Height)));
                    origin = new Point(origin.X + dx, origin.Y + dy);
                }
                _overlayNow = id;
                bool hits = _noHits;
                _noHits |= noHits;
                PaintNode(id, origin, window, ts, scale);
                _noHits = hits;
                _overlayNow = 0;
            }
        }
        _deferred.Clear();
    }

    /// <summary>Whether <paramref name="p"/> (logical px) falls on the hitbox, through its layer's transform.</summary>
    bool Hit(in Hitbox h, Point p, float scale)
    {
        if (!h.Mask.Contains(p))
        {
            return false;
        }

        if (!h.Transformed)
        {
            return h.Bounds.Contains(p);
        }

        var device = new Vector2(p.X * scale, p.Y * scale);
        var d = Vector2.Transform(device, h.Inverse);
        return h.Bounds.Contains(new Point(d.X / scale, d.Y / scale)) && (h.Clip == 0 || InsideClips(h.Clip, device));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool InsideClips(uint clip, Vector2 device) => _scene.InsideClips(clip, device);

    /// <summary>
    /// Hover as painted came from each box alone; what is on top decides. A node painted hovered that is not on
    /// the hit path (an overlay or a later sibling covers it) is unhovered, and its quad restyled.
    /// </summary>
    void SettleHover(float scale)
    {
        if (_hovered.Count == 0)
        {
            return;
        }

        HitTest(_mouse, _path, scale);
        for (int i = _hovered.Count - 1; i >= 0; i--)
        {
            var n = At(_hovered, i);
            if (_path.Contains((n.Id, n.Gen)))
            {
                continue;
            }

            _hovered.RemoveAt(i);
            if (!n.IsAlive)
            {
                continue;
            }

            ref var ui = ref _store.Ui[n.Id];
            ui.Flags &= ~UiFlags.Hovered;
            if ((ui.Flags & UiFlags.StateStyled) != 0) { _store.SetState(n.Id, NodeStates.Hover, false); _windowHost?.RequestFrame(); }
            if (ui.Quad < 0)
            {
                continue;
            }

            ref readonly var st = ref _store.Tree.StyleOf(n.Id);
            var q = _scene.Quad(ui.Quad);
            Painter.Fill(ref q, st, _store.BackgroundOf(in ui, in st), scale, hovered: false);
            _scene.RestyleQuad(ui.Quad, q);
        }
    }

    /// <summary>
    /// A drawn caret blinks: set a timer for when it next shows or hides, so a sleeping loop wakes then and
    /// the frame after restyles it. One timer, moved only when the time changes.
    /// </summary>
    /// <summary>The animated images' pages among the images the scene draws (none to look for, most of the time).</summary>
    void FindAnimations()
    {
        _animated.Clear();
        var pages = _host.Text.Images;
        if (pages.AnimationCount == 0)
        {
            return;
        }

        var images = _scene.SortedImages;
        for (int i = 0; i < _scene.ImageCount; i++)
        {
            int page = (int)images[i].Texture;
            if (pages.IsAnimated(page) && !_animated.Contains(page))
            {
                _animated.Add(page);
            }
        }
    }

    /// <summary>Move each animated image drawn to its frame for now: a layer chosen or a frame uploaded, nothing repainted.</summary>
    void Animate()
    {
        long now = _dispatcher.Now, due = long.MaxValue;
        var pages = _host.Text.Images;
        foreach (int page in _animated)
        {
            due = Math.Min(due, pages.Animate(page, now));
        }

        _animationDue = due;
    }

    void AskForNextAnimationFrame()
    {
        if (_animated.Count == 0)
        {
            _animationDue = long.MaxValue;
        }

        if (_animationDue == long.MaxValue) { _animationTimer.Cancel(); return; }
        if (_animationDue == _animationAt && _animationTimer.IsActive)
        {
            return;
        }

        _animationTimer.Cancel();
        _animationAt = _animationDue;
        _animationTimer = _dispatcher.Schedule(_animationDue, 0, s_wake);
    }

    void AskForNextBlink()
    {
        long period = BlinkTicks;
        if (_caretQuad < 0 || period <= 0)
        {
            _blinkTimer.Cancel();
            return;
        }
        long now = _dispatcher.Now;
        long next = _blinkFrom + ((now - _blinkFrom) / period + 1) * period;
        if (next == _blinkAt && _blinkTimer.IsActive)
        {
            return;
        }

        _blinkTimer.Cancel();
        _blinkAt = next;
        _blinkTimer = _dispatcher.Schedule(next, 0, s_wake);
    }
}
