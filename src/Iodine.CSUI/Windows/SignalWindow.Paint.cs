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
        var window = _paintedWindow = new Bounds(0, 0, vp.Width * scale, vp.Height * scale);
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

        _store.FindStrays();
        PaintNode(_root.Id, Point.Zero, window, UiStore.RootTextStyle, scale);
        PaintOverlays(scale);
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
                if ((ui.Flags & UiFlags.Effects) != 0 && _store.EffectsOf(id).Transform.HasValue && _store.HasStrayed(id, _stamp))
                {
                    Profile?.Source(id, gen, FrameReason.LayerFallback, _store.Graph);
                    return false;
                }

                continue;
            }

            if (Profile != null) { Profile.Restyled = true; }
            if ((ui.Flags & UiFlags.Effects) != 0)
            {
                ref var fx = ref _store.EffectsOf(id);
                if (fx.Layer > 0 && fx.LayerStamp == _stamp)
                {
                    _scene.SetLayerOpacity(fx.Layer, fx.Opacity);
                    if (fx.Live)
                    {
                        MoveLayer(fx.Layer, fx.ToDevice(fx.PaintBox, scale));
                    }
                }
                else if (fx.Opacity != 1 || fx.KeepLayer || fx.Live)
                {
                    Profile?.Source(id, gen, FrameReason.LayerFallback, _store.Graph);
                    return false;
                }

                if (fx.Glass is { } glass)
                {
                    RestyleGlass(glass, in fx.PaintBox, scale);
                }
            }
            ref readonly var st = ref tree.StyleOf(id);
            var background = _store.BackgroundOf(in ui, in st);
            bool hovered = (ui.Flags & UiFlags.Hovered) != 0;
            if (ui.Quad >= 0)
            {
                var q = _scene.Quad(ui.Quad);
                if (q.Background.IsTransparent != background.IsTransparent && _store.KeepsClear(id))
                {
                    Profile?.Source(id, gen, FrameReason.MissingQuad, _store.Graph);
                    return false;
                }

                if (!Painter.TryRestyle(_scene, ref q, st, background, scale, hovered))
                {
                    Profile?.Source(id, gen, FrameReason.QuadFallback, _store.Graph);
                    return false;
                }

                _scene.RestyleQuad(ui.Quad, q);
            }
            else if (ui.Quad == Painter.NoQuad && Painter.HasQuad(st, background, hovered))
            {
                Profile?.Source(id, gen, FrameReason.MissingQuad, _store.Graph);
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
                        Profile?.Source(id, gen, FrameReason.OutlineFallback, _store.Graph);
                        return false;
                    }

                    Painter.FillOutline(ref q, o, st.CornerRadii, scale);
                    _scene.RestyleQuad(ui.Outline - 1, q);
                }
                else if (ui.Outline == 0 && !o.Color.IsTransparent)
                {
                    Profile?.Source(id, gen, FrameReason.OutlineFallback, _store.Graph);
                    return false;
                }
            }
            if ((ui.Flags & UiFlags.Text) != 0 && !_store.RecolorText(id, _scene))
            {
                Profile?.Source(id, gen, FrameReason.TextFallback, _store.Graph);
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
            if (!InView(ink.Offset(at).Scale(scale), mask) && !_store.HoldsStray(id))
            {
                return;
            }
        }
        else
        {
            float x = (ink.X + at.X) * scale, y = (ink.Y + at.Y) * scale, w = ink.Width * scale, h = ink.Height * scale;
            if (!(x < mask.X + mask.Width && mask.X < x + w && y < mask.Y + mask.Height && mask.Y < y + h
                && w > 0 && h > 0 && mask.Width > 0 && mask.Height > 0) && !_store.HoldsStray(id))
            {
                return;
            }
        }
        PaintBox(id, in st, in box, new Bounds(at.X, at.Y, box.Width, box.Height), mask, ts, scale);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool InView(in Bounds ink, Bounds mask) => _scene.MayShow(ink, mask);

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
                at = _store.Stuck(id, fx.StickTo, _sticky!.Port, parentOrigin, in box, at);
            }
        }

        var b = new Bounds(at.X, at.Y, box.Width, box.Height);
        bool noHits = _noHits, travels = _store.EffectsOf(id).Travels;
        int over = _deferred.Count;
        var e = PaintEffects(id, parentOrigin, in st, in box, b, mask, ts, scale);
        if (e != EffectsDone)
        {
            var ink = _store.Tree.Ink![id].Offset(at).Scale(scale);
            if (_scene.MayShow(ink, mask) || _store.HoldsStray(id))
            {
                if (travels && !noHits)
                {
                    Block(id, in b, in mask, scale);
                }

                PaintBox(id, in st, in box, b, mask, ts, scale);
            }

            if (e == EffectsLayer)
            {
                _scene.PopLayer();
            }
        }
        _noHits = noHits;
        if (travels && !_scene.InLiveLayer && !_scene.IsTransformed)
        {
            PaintOverlays(scale, over);
        }
    }

    /// <summary>A screen that leaves keeps presses from what is under it, wherever it has got to.</summary>
    void Block(int id, in Bounds b, in Bounds mask, float scale)
    {
        int at = _hitCount;
        if (_store.EffectsOf(id).Inert)
        {
            AddHitbox(id, in b, in mask, scale);
        }

        if (_hitCount > at)
        {
            _hits[at].Blocks = true;
        }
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
            _deferred.Add((id, parentOrigin, ts, fx.OverlayPriority, _noHits, _scene.Curve));
            return EffectsDone;
        }
        if (_noHits && fx.InFront && !_store.PointerPassesAround(id))
        {
            _noHits = false;
        }

        bool blocks = fx.Travels && !_noHits;
        if (fx.PassThrough || fx.Inert)
        {
            _noHits = true;
        }

        if (!(fx.Opacity != 1 || fx.KeepLayer || fx.Transform.HasValue || fx.Live))
        {
            return EffectsNone;
        }

        var m = fx.ToDevice(in b, scale);
        fx.Layer = _scene.PushLayer(m, fx.Opacity, fx.Live, fx.Glass is { MadeLive: true } glass && StaysNative(glass, in b, scale));
        fx.LayerStamp = _stamp;
        fx.PaintBox = b;
        if (!fx.Live)
        {
            return EffectsLayer;
        }

        if (blocks)
        {
            Block(id, in b, in mask, scale);
        }

        PaintLive(id, in st, in box, b, mask, ts, scale);
        return EffectsDone;
    }

    /// <summary>A live node, its layer pushed: nothing in it is skipped for lying outside the window now, since it may move into view.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintLive(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        var cull = _scene.LiveCull;
        _scene.LiveCull = Bounds.Infinite;
        PaintBox(id, in st, in box, b, mask, ts, scale);
        _scene.LiveCull = cull;
        _scene.PopLayer();
    }

    void PaintBox(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        if (st.SetsCurve)
        {
            PaintCurved(id, in st, in box, b, mask, ts, scale);
            return;
        }

        PaintWithOutline(id, in st, in box, b, mask, ts, scale);
    }

    /// <summary>A node that says how corners turn, its own and those of all it holds.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintCurved(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
    {
        var around = _scene.Curve;
        _scene.Curve = st.CornerCurve ?? around;
        PaintWithOutline(id, in st, in box, b, mask, ts, scale);
        _scene.Curve = around;
    }

    void PaintWithOutline(int id, in Style st, in LayoutBox box, Bounds b, Bounds mask, TextStyle ts, float scale)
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
        if (!_noHits && (_store.IsInteractive(id, in st) || _store.IsFilledBar(id, in ui, in st)))
        {
            int hits = _hitCount;
            hovered = AddHitbox(id, _store.HasHitOutset ? _store.HitBoundsOf(id, in b) : b, in mask, scale);
            if (_hitCount > hits)
            {
                _hits[hits].Bar = !_store.IsInteractive(id, in st);
            }
        }

        NoteHovered(id, ref ui, hovered);
        bool own = (ui.Flags & UiFlags.OwnBackground) != 0;
        var background = _store.BackgroundOf(in ui, in st);
        bool effects = (ui.Flags & UiFlags.Effects) != 0;
        bool shadowed = effects && PaintGlass(id, in st, in b, in mask, scale);
        ui.Quad = Painter.PaintBox(_scene, st, background, b, mask, scale, hovered,
            reserve: own || st.HoverBackground.HasValue || (ui.Flags & UiFlags.StateStyled) != 0,
            backdrop: effects ? _store.BackdropOf(id) : 0, shadowed);
        if ((ui.Flags & UiFlags.Text) != 0)
        {
            var shown = _store.WithOwnColor(in ui, ts.Refine(st));
            if (tree.FirstChild(id) != 0)
            {
                PaintParts(id, b.Origin, in shown, mask, scale);
                return;
            }

            _store.PaintText(id, _host.Text, _scene, b.Origin, shown, mask, scale);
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
            Painter.PushClip(_scene, in st, in b, Painter.Inner(st, b), scale);
        }

        var origin = b.Origin;
        bool group = effects && _store.GlassOf(id) is { Spacing: >= 0 };
        var groupAround = _nativeGroup;
        if (group)
        {
            BeginGlassGroup(_store.GlassOf(id)!, scale);
        }

        if ((ui.Flags & UiFlags.Editor) != 0)
        {
            PaintField(id, in box, in st, (ui.Flags & UiFlags.Focused) != 0, origin, cmask, cts, scale);
        }
        else
        {
            if (scroller)
            {
                ref var s = ref _store.ScrollRef(id);
                var held = tree.ClampScroll(id, s);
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

            if (_store.HasLate)
            {
                PaintChildrenLate(id, in st, b, first, origin, cmask, cts, scale);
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
        if (group)
        {
            _scene.EndGlassGroup();
            _nativeGroup = groupAround;
        }

        if (clip)
        {
            _scene.PopLayer();
        }

        if (liveClip)
        {
            _scene.LiveCull = _cullStack.Pop();
        }
    }

    /// <summary>Let the pointer find a node in <paramref name="b"/>, and say whether it is there now.</summary>
    bool AddHitbox(int id, in Bounds b, in Bounds mask, float scale)
    {
        var hit = new Hitbox { Id = id, Gen = _store.Tree.Generation(id), Mask = mask.Scale(1f / scale), Clip = _scene.CurrentClip };
        if (_scene.InLiveLayer)
        {
            Matrix3x2.Invert(_scene.LayerTransform, out hit.Inverse);
            hit.Transformed = true;
            hit.Bounds = b;
            hit.Layer = _scene.CurrentLayer;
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

        if (hit.Bounds.IsEmpty || hit.Mask.IsEmpty)
        {
            return false;
        }

        if (_hitCount == _hits.Length)
        {
            Array.Resize(ref _hits, _hits.Length * 2);
        }

        _hits[_hitCount++] = hit;
        return Hit(hit, _mouse, scale);
    }

    void NoteHovered(int id, ref UiRecord ui, bool hovered)
    {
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
    }

    /// <summary>
    /// Text made of other text: the parts' backgrounds, then all of the text, then the parts' outlines. A part takes the
    /// pointer, and is filled and outlined, in each stretch of a line it covers.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintParts(int id, Point at, in TextStyle ts, Bounds mask, float scale)
    {
        var inline = _store.PlacedParts(id, in ts, out var content);
        content += at;
        var around = _scene.Curve;
        bool outlines = false, drawings = false;
        for (int i = 0; i < inline.PartCount; i++)
        {
            ref readonly var part = ref inline.Parts[i];
            if (part.Drawn)
            {
                drawings = true;
                continue;
            }

            ref var ui = ref _store.Ui[part.Id];
            ref readonly var st = ref _store.Tree.StyleOf(part.Id);
            ui.PaintStamp = _stamp;
            ui.Outline = 0;
            ui.Quad = Painter.NoQuad;
            bool hovered = false;
            if (!_noHits && !part.NoHits && _store.IsInteractive(part.Id, in st))
            {
                for (int p = part.First; p >= 0; p = inline.Pieces[p].Next)
                {
                    hovered |= AddHitbox(part.Id, inline.Pieces[p].At.Offset(content), in mask, scale);
                }
            }

            NoteHovered(part.Id, ref ui, hovered);
            outlines |= UiStore.HasOutline(ui.Flags, in st);
            var background = _store.BackgroundOf(in ui, in st);
            if (part.First < 0 || st.Shadows.IsNone && !Painter.HasQuad(st, background, hovered))
            {
                continue;
            }

            PushFade(part.Opacity);
            _scene.Curve = part.Curve ?? around;
            for (int p = part.First; p >= 0; p = inline.Pieces[p].Next)
            {
                Painter.PaintBox(_scene, st, background, inline.Pieces[p].At.Offset(content), mask, scale, hovered);
            }

            _scene.Curve = around;
            PopFade(part.Opacity);
        }

        _store.PaintText(id, _host.Text, _scene, at, ts, mask, scale);
        if (drawings)
        {
            PaintDrawings(inline, at, content, mask, scale);
        }

        for (int i = 0; outlines && i < inline.PartCount; i++)
        {
            ref readonly var part = ref inline.Parts[i];
            if (part.Drawn)
            {
                continue;
            }

            ref readonly var st = ref _store.Tree.StyleOf(part.Id);
            var flags = _store.Ui[part.Id].Flags;
            if (!UiStore.HasOutline(flags, in st) || _store.OutlineOf(part.Id, flags, in st) is not { Color.IsTransparent: false } outline)
            {
                continue;
            }

            PushFade(part.Opacity);
            _scene.Curve = part.Curve ?? around;
            for (int p = part.First; p >= 0; p = inline.Pieces[p].Next)
            {
                Painter.PaintOutline(_scene, outline, st.CornerRadii, inline.Pieces[p].At.Offset(content), mask, scale);
            }

            _scene.Curve = around;
            PopFade(part.Opacity);
        }
    }

    /// <summary>The drawings in a paragraph, each as the node it is: with its own background, effects and handlers.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintDrawings(InlineText inline, Point at, Point content, Bounds mask, float scale)
    {
        bool noHits = _noHits;
        var curve = _scene.Curve;
        for (int i = 0; i < inline.PartCount; i++)
        {
            ref readonly var part = ref inline.Parts[i];
            if (!part.Drawn || part.First < 0)
            {
                continue;
            }

            var from = part.Parent < 0 ? at : content + inline.Parts[part.Parent].Box.Origin;
            float around = part.Parent < 0 ? 1 : inline.Parts[part.Parent].Opacity;
            _noHits = noHits || part.Parent >= 0 && inline.Parts[part.Parent].NoHits;
            _scene.Curve = part.Curve ?? curve;
            PushFade(around);
            PaintNode(part.Id, from, mask, part.Style, scale);
            PopFade(around);
        }

        _scene.Curve = curve;
        _noHits = noHits;
    }

    void PushFade(float opacity)
    {
        if (opacity != 1)
        {
            _scene.PushLayer(Matrix3x2.Identity, opacity);
        }
    }

    void PopFade(float opacity)
    {
        if (opacity != 1)
        {
            _scene.PopLayer();
        }
    }

    readonly Stack<Bounds> _cullStack = new();

    /// <summary>What painting nodes after those beside them needs, made with the window's first one: a window with none keeps only this reference.</summary>
    sealed class StickyPaint
    {
        /// <summary>The inside of the view that scrolls what is being painted, where sticky nodes stick, in paint space.</summary>
        public Bounds Port;

        /// <summary>Children waiting for their siblings to paint, a stack shared by every level of the walk.</summary>
        public readonly List<int> Later = [];
    }

    StickyPaint? _sticky;

    /// <summary>
    /// A node's children, in a store with nodes that are sticky or lie over those beside them: in order, these after the rest,
    /// as CSS paints positioned boxes after the boxes in flow, and with the node's inside as where they stick if it scrolls them.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void PaintChildrenLate(int id, in Style st, Bounds b, int first, Point origin, Bounds cmask, TextStyle cts, float scale)
    {
        var sticky = _sticky ??= new();
        var port = sticky.Port;
        if (_store.HasSticky && LayoutTree.IsScrollContainer(st))
        {
            sticky.Port = _store.ClearOf(id, Painter.Inner(st, b));
        }

        var tree = _store.Tree;
        var waiting = sticky.Later;
        int later = waiting.Count;
        for (int c = first; c != 0; c = tree.NextSibling(c))
        {
            if ((_store.Ui[c].Flags & UiFlags.Effects) != 0 && _store.IsLate(c))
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

    [MethodImpl(MethodImplOptions.NoInlining)]
    void LiveClip(in Bounds inner)
    {
        _cullStack.Push(_scene.LiveCull);
        _scene.LiveCull = _scene.ToLiveSpace(inner).Intersect(_scene.LiveCull);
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
            case ContentKind.Image when c.Image != null || c.Stream != null:
                {
                    var dest = UiStore.Fit(inner, c.Natural, c.Fit);
                    bool clip = !st.CornerRadii.IsZero || !inner.Contains(dest);
                    if (clip)
                    {
                        Painter.PushClip(_scene, in st, in b, in inner, scale);
                    }

                    if (c.Stream is { } stream)
                    {
                        UiStore.PaintStream(_scene, _host.Text, stream, dest.Scale(scale), mask);
                    }
                    else
                    {
                        UiStore.PaintImage(_scene, _host.Text, c.Image!, dest.Scale(scale), mask, 1);
                    }

                    if (clip)
                    {
                        _scene.PopLayer();
                    }

                    break;
                }
            case ContentKind.Svg when c.Svg is { } svg:
                svg.Paint(_scene, _host.Text.Paths, UiStore.Fit(inner, c.Natural, c.Fit == ImageFit.Fill ? ImageFit.Contain : c.Fit), scale, ts.Color, mask);
                break;
            case ContentKind.Native:
                {
                    var around = _scene.Curve;
                    _scene.Curve = Painter.InnerCurve(around, in st, in b);
                    _scene.InsertNative(c.Native!, inner.Scale(scale), mask, Painter.InnerRadii(st).Scale(scale));
                    _scene.Curve = around;
                    break;
                }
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
    /// Those of a screen in a stack that moves, put off since <paramref name="first"/>, are above that screen alone.
    /// </summary>
    void PaintOverlays(float scale, int first = 0)
    {
        int done = first, around = _overlayNow;
        var curveAround = _scene.Curve;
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
                var (id, origin, ts, _, noHits, curve) = _deferred[done];
                ref readonly var box = ref _store.Tree.Box(id);
                ref var fx = ref _store.EffectsOf(id);
                if (_store.Tree.StyleOf(id).Position == Position.Fixed)
                {
                    origin = default;
                }

                if (fx.Snap)
                {
                    var at = UiStore.Snapped(new Point(origin.X + box.X, origin.Y + box.Y), box.Width, box.Height, _host.LogicalSize);
                    origin = new Point(at.X - box.X, at.Y - box.Y);
                }
                _overlayNow = id;
                bool hits = _noHits;
                _noHits |= noHits;
                _scene.Curve = curve;
                PaintNode(id, origin, _paintedWindow, ts, scale);
                _noHits = hits;
                _overlayNow = around;
            }
        }
        _scene.Curve = curveAround;
        _deferred.RemoveRange(first, _deferred.Count - first);
    }

    /// <summary>Whether <paramref name="p"/> (logical px) falls on the hitbox, through its layer's transform, where the clips it is in show it.</summary>
    bool Hit(in Hitbox h, Point p, float scale)
    {
        if (!h.Mask.Contains(p))
        {
            return false;
        }

        var device = new Vector2(p.X * scale, p.Y * scale);
        if (h.Transformed)
        {
            var d = Vector2.Transform(device, h.Inverse);
            p = new Point(d.X / scale, d.Y / scale);
        }

        return h.Bounds.Contains(p) && (h.Clip == 0 || InsideClips(h.Clip, device));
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

    /// <summary>The images' pages the scene draws, which stay while it does, and among them those that move.</summary>
    void FindImages()
    {
        _animated.Clear();
        (_imagesShown, _imagesShownBefore) = (_imagesShownBefore, _imagesShown);
        var pages = _host.Text.Images;
        var images = _scene.SortedImages;
        int last = 0;
        for (int i = 0; i < _scene.ImageCount; i++)
        {
            int page = (int)images[i].Texture;
            if (page == last || _imagesShown.Contains(page))
            {
                continue;
            }

            last = page;
            _imagesShown.Add(page);
            pages.Hold(page);
            if (pages.IsAnimated(page) || pages.StreamOn(page) != null)
            {
                _animated.Add(page);
            }
        }

        LeaveImages(pages);
        WatchStreams(pages);
    }

    /// <summary>Let go of the pages the scene before drew.</summary>
    void LeaveImages(ImagePages pages)
    {
        foreach (int page in _imagesShownBefore)
        {
            pages.Drop(page);
        }

        _imagesShownBefore.Clear();
    }

    /// <summary>Have the streams drawn now wake this window with each frame, and those drawn before and not now leave it be.</summary>
    void WatchStreams(ImagePages? pages)
    {
        _streamsBefore.AddRange(_streams);
        _streams.Clear();
        for (int i = 0; pages != null && i < _animated.Count; i++)
        {
            if (pages.StreamOn(_animated[i]) is not { } stream)
            {
                continue;
            }

            _streams.Add(stream);
            if (!_streamsBefore.Remove(stream))
            {
                stream.Add(_streamWatch ??= new ImageStreamWatch(_dispatcher, StreamFrameCame));
            }
        }

        foreach (var gone in _streamsBefore)
        {
            gone.Remove(_streamWatch!);
        }

        _streamsBefore.Clear();
    }

    void StreamFrameCame()
    {
        if (_disposed)
        {
            return;
        }

        _streamDue = true;
        _windowHost?.RequestFrame();
    }

    List<int> _imagesShown = new(), _imagesShownBefore = new();
    readonly List<ImageStream> _streams = new(), _streamsBefore = new();
    ImageStreamWatch? _streamWatch;
    bool _streamDue;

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
        _streamDue = false;
        _streamWatch?.Answer();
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

    /// <summary>
    /// A drawn caret blinks: set a timer for when it next shows or hides, so a sleeping loop wakes then and
    /// the frame after restyles it. One timer, moved only when the time changes.
    /// </summary>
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
