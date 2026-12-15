using System.Diagnostics;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>Gets or sets how long scrollbars stay after the view last scrolled, before they fade.</summary>
    /// <value>The time scrollbars stay; 900 milliseconds by default.</value>
    public TimeSpan ScrollbarLinger { get; set; } = TimeSpan.FromMilliseconds(900);

    /// <summary>Gets or sets a value indicating whether scroll views draw overlay scrollbars.</summary>
    /// <value><see langword="true"/>, the default, if scroll views draw overlay scrollbars; otherwise,
    /// <see langword="false"/>.</value>
    public bool Scrollbars
    {
        get => _scrollbars;
        set
        {
            if (_scrollbars == value)
            {
                return;
            }

            _scrollbars = value;
            _repaint = true;
        }
    }
    bool _scrollbars = true;

    /// <summary>Gets or sets the scrollbar thumb's colour, fully shown.</summary>
    /// <value>The thumb's colour.</value>
    public Rgba ScrollbarColor { get; set; } = new(0.6f, 0.62f, 0.66f, 0.55f);

    const float BarWidth = 6, BarInset = 2, MinThumb = 24;
    const double FadeSeconds = 0.25, WheelGlideSeconds = 0.12;

    /// <summary>A fling's speed falls by e every this many seconds (as iOS lists coast).</summary>
    const float FlingDecay = 0.325f;
    const float DragSlop = 4;

    sealed class Bar
    {
        public int Id, Gen;
        public long ActiveUntil;
        public int Stamp;
        public int QuadY = -1, QuadX = -1;
        public Bounds TrackY, TrackX, ThumbY, ThumbX;
        public float Alpha;
        public bool Hover;
        public Bar? NextSpare;
    }

    readonly Dictionary<int, Bar> _bars = new();
    readonly List<int> _barScratch = new();
    [ThreadStatic] static Bar? t_spareBars;
    [ThreadStatic] static int t_spareBarCount;
    TimerHandle _barTimer;
    long _barTimerAt;
    Bar? _barDrag;
    bool _barDragVertical;
    float _barGrab;

    Node _dragNode;
    Point _dragStart, _dragScrollStart;
    bool _dragging;
    readonly (long T, Point P)[] _dragSamples = new (long, Point)[8];
    int _dragSampleCount;

    readonly List<(Node Node, ScrollAlign Align, bool Animate, bool ByUser)> _scrollRequests = new();
    ScrollMotion? _motionField;
    ScrollMotion _motion => _motionField ??= new ScrollMotion(this);

    long Now => _dispatcher.Now;
    static long Ticks(double seconds) => (long)(seconds * Stopwatch.Frequency);

    void BeginBars() { }

    /// <summary>Forget the bars of views this repaint did not draw (scrolled away, hidden or freed).</summary>
    void EndBars()
    {
        if (_bars.Count == 0)
        {
            return;
        }

        _barScratch.Clear();
        foreach (var (id, bar) in _bars)
        {
            if (bar.Stamp != _stamp && bar != _barDrag)
            {
                _barScratch.Add(id);
            }
        }

        foreach (var id in _barScratch)
        {
            if (_bars.Remove(id, out var bar) && t_spareBarCount < 8)
            {
                bar.NextSpare = t_spareBars;
                t_spareBars = bar;
                t_spareBarCount++;
            }
        }

        ArmBarTimer();
    }

    Bar BarOf(int id)
    {
        if (!_bars.TryGetValue(id, out var bar))
        {
            if (t_spareBars is { } spare)
            {
                t_spareBars = spare.NextSpare;
                t_spareBarCount--;
                spare.NextSpare = null;
                bar = spare;
                bar.ActiveUntil = 0;
                bar.Stamp = 0;
                bar.QuadY = bar.QuadX = -1;
                bar.TrackY = bar.TrackX = bar.ThumbY = bar.ThumbX = default;
                bar.Alpha = 0;
                bar.Hover = false;
            }
            else
            {
                bar = new Bar();
            }

            bar.Id = id;
            bar.Gen = _store.Tree.Generation(id);
            _bars.Add(id, bar);
        }
        else if (!_store.Tree.IsLive(bar.Id, bar.Gen))
        {
            bar.Gen = _store.Tree.Generation(id);
        }

        return bar;
    }

    float AlphaOf(Bar bar, long now)
    {
        if (bar == _barDrag || bar.Hover)
        {
            return 1;
        }

        long since = now - bar.ActiveUntil;
        if (since <= 0)
        {
            return bar.ActiveUntil == 0 ? 0 : 1;
        }

        double t = since / (double)Stopwatch.Frequency;
        return t >= FadeSeconds ? 0 : (float)(1 - t / FadeSeconds);
    }

    /// <summary>Draw a scroll view's thumbs over its content, inside its border, as quads a fade restyles.</summary>
    void PaintBars(int id, in Style st, Bounds b, Bounds mask, float scale)
    {
        if (!_scrollbars || _store.HasOwnScrollbars(id))
        {
            return;
        }

        var tree = _store.Tree;
        var content = tree.ContentSize(id);
        ref readonly var box = ref tree.Box(id);
        var s = _store.ScrollOf(id);
        float maxY = content.Height - box.Height, maxX = content.Width - box.Width;
        bool vertical = st.OverflowY == Overflow.Scroll && maxY > 0.5f;
        bool horizontal = st.OverflowX == Overflow.Scroll && maxX > 0.5f;
        if (!vertical && !horizontal)
        {
            if (_bars.TryGetValue(id, out var gone))
            {
                gone.Stamp = 0;
            }

            return;
        }
        var bar = BarOf(id);
        bar.Stamp = _stamp;
        bar.Alpha = AlphaOf(bar, Now);
        var inner = Painter.Inner(st, b);
        var color = ScrollbarColor;
        color = color.WithAlpha(color.A * bar.Alpha);
        bar.QuadY = bar.QuadX = -1;
        if (vertical)
        {
            bar.TrackY = new Bounds(inner.Right - BarWidth - BarInset, inner.Y + BarInset, BarWidth, inner.Height - 2 * BarInset - (horizontal ? BarWidth + BarInset : 0));
            float len = MathF.Min(bar.TrackY.Height, MathF.Max(MinThumb, bar.TrackY.Height * box.Height / content.Height));
            float y = bar.TrackY.Y + (bar.TrackY.Height - len) * Math.Clamp(s.Y / maxY, 0, 1);
            bar.ThumbY = new Bounds(bar.TrackY.X, y, BarWidth, len);
            bar.QuadY = Thumb(bar.ThumbY, color, mask, scale);
        }
        if (horizontal)
        {
            bar.TrackX = new Bounds(inner.X + BarInset, inner.Bottom - BarWidth - BarInset, inner.Width - 2 * BarInset - (vertical ? BarWidth + BarInset : 0), BarWidth);
            float len = MathF.Min(bar.TrackX.Width, MathF.Max(MinThumb, bar.TrackX.Width * box.Width / content.Width));
            float along = Math.Clamp(s.X / maxX + (tree.IsRightToLeft(id) ? 1 : 0), 0, 1);
            float x = bar.TrackX.X + (bar.TrackX.Width - len) * along;
            bar.ThumbX = new Bounds(x, bar.TrackX.Y, len, BarWidth);
            bar.QuadX = Thumb(bar.ThumbX, color, mask, scale);
        }
    }

    int Thumb(Bounds thumb, Rgba color, Bounds mask, float scale) =>
        _scene.InsertQuad(new QuadPrim
        {
            Bounds = thumb.Scale(scale),
            ContentMask = mask,
            Background = color,
            CornerRadii = Corners.All(BarWidth / 2 * scale),
        });

    /// <summary>Whether a drawn thumb's fade has moved on since it was drawn (so a frame is due).</summary>
    bool BarsDue
    {
        get
        {
            if (_bars.Count == 0)
            {
                return false;
            }

            long now = Now;
            foreach (var bar in _bars.Values)
            {
                if (bar.Stamp == _stamp && AlphaOf(bar, now) != bar.Alpha)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Restyle thumbs whose fade moved, in last frame's scene; ask for frames while one fades.</summary>
    void UpdateBars()
    {
        if (_bars.Count == 0)
        {
            return;
        }

        long now = Now;
        bool fading = false;
        foreach (var bar in _bars.Values)
        {
            if (bar.Stamp != _stamp)
            {
                continue;
            }

            float a = AlphaOf(bar, now);
            if (a > 0 && a < 1)
            {
                fading = true;
            }

            if (a == bar.Alpha)
            {
                continue;
            }

            bar.Alpha = a;
            var color = ScrollbarColor;
            color = color.WithAlpha(color.A * a);
            Recolor(bar.QuadY, color);
            Recolor(bar.QuadX, color);
        }
        if (fading)
        {
            _windowHost?.RequestFrame();
        }

        ArmBarTimer();
    }

    void Recolor(int quad, Rgba color)
    {
        if (quad < 0)
        {
            return;
        }

        var q = _scene.Quad(quad);
        q.Background = color;
        _scene.RestyleQuad(quad, q);
    }

    /// <summary>Wake the loop when a shown bar starts to fade: one timer, moved only when that time moves.</summary>
    void ArmBarTimer()
    {
        long next = long.MaxValue, now = Now;
        foreach (var bar in _bars.Values)
        {
            if (bar.ActiveUntil > now && bar != _barDrag && !bar.Hover)
            {
                next = Math.Min(next, bar.ActiveUntil);
            }
        }

        if (next == long.MaxValue) { _barTimer.Cancel(); return; }
        if (next == _barTimerAt && _barTimer.IsActive)
        {
            return;
        }

        _barTimer.Cancel();
        _barTimerAt = next;
        _barTimer = _dispatcher.Schedule(next + 1, 0, s_wake);
    }

    /// <summary>The view scrolled: show its bars for a while.</summary>
    void ShowBars(int id)
    {
        if (!_scrollbars || _store.HasOwnScrollbars(id))
        {
            return;
        }

        if (!_bars.TryGetValue(id, out var bar))
        {
            bar = BarOf(id);
        }

        bar.ActiveUntil = Now + Ticks(ScrollbarLinger.TotalSeconds);
    }

    Bar? BarAt(Point p, out bool vertical)
    {
        vertical = false;
        foreach (var bar in _bars.Values)
        {
            if (bar.Stamp != _stamp || !_store.Tree.IsLive(bar.Id, bar.Gen))
            {
                continue;
            }

            var at = OnBar(bar, p);
            if (bar.QuadY >= 0 && bar.TrackY.Dilate(2).Contains(at)) { vertical = true; return bar; }
            if (bar.QuadX >= 0 && bar.TrackX.Dilate(2).Contains(at))
            {
                return bar;
            }
        }
        return null;
    }

    /// <summary>A point in the window where a bar's track and thumb are kept: before the transforms around its view.</summary>
    Point OnBar(Bar bar, Point p) => _store.HasTransforms ? _store.PlaceOf(bar.Id).Untransformed(p) : p;

    /// <summary>A press on a scrollbar: on the thumb it drags; on the track it pages toward the press.</summary>
    bool BarMouseDown(in MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left)
        {
            return false;
        }

        var bar = BarAt(d.Position, out bool vertical);
        if (bar is null || bar.Alpha <= 0)
        {
            return false;
        }

        var thumb = vertical ? bar.ThumbY : bar.ThumbX;
        var at = OnBar(bar, d.Position);
        if (thumb.Dilate(2).Contains(at))
        {
            _barDrag = bar;
            _barDragVertical = vertical;
            _barGrab = vertical ? at.Y - thumb.Y : at.X - thumb.X;
            ShowBars(bar.Id);
            return true;
        }
        int id = bar.Id;
        ref readonly var box = ref _store.Tree.Box(id);
        var s = _motion.TargetOf(id) ?? _store.ScrollOf(id);
        float page = (vertical ? box.Height : box.Width) * 0.9f;
        bool forward = vertical ? at.Y > thumb.Y : at.X > thumb.X;
        var to = vertical ? new Point(s.X, s.Y + (forward ? page : -page)) : new Point(s.X + (forward ? page : -page), s.Y);
        _motion.GlideTo(new Node(_store, bar.Id, bar.Gen), Clamp(id, to), WheelGlideSeconds * 2);
        ShowBars(id);
        return true;
    }

    bool BarMouseMove(in MouseMoveEvent m)
    {
        var hover = BarAt(m.Position, out _);
        foreach (var bar in _bars.Values)
        {
            bool h = bar == hover;
            if (h == bar.Hover)
            {
                continue;
            }

            bar.Hover = h;
            if (!h)
            {
                ShowBars(bar.Id);
            }
        }
        var drag = _barDrag;
        if (drag is null)
        {
            return false;
        }

        if (!_store.Tree.IsLive(drag.Id, drag.Gen)) { _barDrag = null; return false; }
        int id = drag.Id;
        var tree = _store.Tree;
        ref readonly var box = ref tree.Box(id);
        var content = tree.ContentSize(id);
        var s = _store.ScrollOf(id);
        var at = OnBar(drag, m.Position);
        if (_barDragVertical)
        {
            float room = drag.TrackY.Height - drag.ThumbY.Height;
            float f = room > 0 ? (at.Y - _barGrab - drag.TrackY.Y) / room : 0;
            s = new Point(s.X, f * (content.Height - box.Height));
        }
        else
        {
            float room = drag.TrackX.Width - drag.ThumbX.Width;
            float f = room > 0 ? (at.X - _barGrab - drag.TrackX.X) / room : 0;
            s = new Point((tree.IsRightToLeft(id) ? f - 1 : f) * (content.Width - box.Width), s.Y);
        }
        _motion.Stop(id);
        SetScroll(id, Clamp(id, s));
        return true;
    }

    bool BarMouseUp()
    {
        if (_barDrag is not { } drag)
        {
            return false;
        }

        _barDrag = null;
        if (_store.Tree.IsLive(drag.Id, drag.Gen))
        {
            ShowBars(drag.Id);
        }

        ArmBarTimer();
        return true;
    }

    Point Clamp(int id, Point s) => _store.Tree.ClampScroll(id, s);

    /// <summary>
    /// Set a view's offset; returns whether it moved. Moving shows its bars and repaints. <paramref name="byUser"/>: input
    /// moved it (wheel, drag, keys, its bars, focus moving by key), not code; a <see cref="ScrollState"/> says so.
    /// </summary>
    internal bool SetScroll(int id, Point s, bool byUser = true)
    {
        ref var cur = ref _store.ScrollRef(id);
        if (cur == s)
        {
            return false;
        }

        cur = s;
        _store.Tree.MarkMoved(id, MoveMarks.Scrolled);
        _repaint = true;
        ShowBars(id);
        _store.ScrollMoved(id, byUser);
        return true;
    }

    /// <summary>
    /// The wheel: the innermost view under the pointer that can move that way takes it. A trackpad's precise
    /// deltas move it at once (the system adds momentum); a wheel's notches glide.
    /// </summary>
    bool OnScroll(in ScrollWheelEvent e)
    {
        _mouse = e.Position;
        bool elastic = e.Precise && PlatformConventions.Current.ElasticScroll;
        if (elastic)
        {
            if (e.Phase != ScrollPhase.Momentum)
            {
                if (_gestures != null)
                {
                    _gestures.MomentumSpent = false;
                }
            }
            else if (_gestures is { MomentumSpent: true })
            {
                return true;
            }

            if (_gestures is { Stretches.Count: > 0 } && ScrollStretched(e))
            {
                return true;
            }
        }

        HitTest(e.Position, _path);
        Node atEnd = default;
        Point beyond = default;
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            if (_store.WheelHandler(n.Id) is { } wheel && !_store.IsDisabled(n.Id))
            {
                _handlerNode = n;
                if (wheel(e with { LocalPosition = LocalAt(n.Id, e.Position) }))
                {
                    return true;
                }

                if (!n.IsAlive)
                {
                    continue;
                }
            }
            if ((_store.Ui[n.Id].Flags & UiFlags.Editor) != 0 && _store.EditorScroll(n.Id, e.Delta))
            {
                return true;
            }

            ref readonly var st = ref _store.Tree.StyleOf(n.Id);
            if (st.OverflowY != Overflow.Scroll && st.OverflowX != Overflow.Scroll)
            {
                continue;
            }

            var from = e.Precise ? _store.ScrollOf(n.Id) : _motion.TargetOf(n.Id) ?? _store.ScrollOf(n.Id);
            var unclamped = new Point(
                st.OverflowX == Overflow.Scroll ? from.X - e.Delta.X : from.X,
                st.OverflowY == Overflow.Scroll ? from.Y - e.Delta.Y : from.Y);
            var to = Clamp(n.Id, unclamped);
            if (to == from && _motion.TargetOf(n.Id) is null)
            {
                if (elastic && !atEnd.IsAlive && unclamped != to)
                {
                    (atEnd, beyond) = (n, unclamped - to);
                }

                continue;
            }

            if (e.Precise)
            {
                _motion.Stop(n.Id);
                SetScroll(n.Id, to);
                if (elastic && unclamped != to)
                {
                    StretchBy(n, unclamped - to, e.Phase == ScrollPhase.Momentum);
                }
            }
            else
            {
                _motion.GlideTo(n, to, WheelGlideSeconds);
                ShowBars(n.Id);
            }
            return true;
        }

        if (atEnd.IsAlive)
        {
            StretchBy(atEnd, beyond, e.Phase == ScrollPhase.Momentum);
            return true;
        }

        return false;
    }

    const float KeyLine = 40;

    /// <summary>
    /// A key no node took scrolls the innermost scroll view holding focus (the focused node, if it is one) that can move
    /// that way, gliding as a wheel's notches do: the arrows by a line, Page Up and Page Down (and Space, Shift+Space
    /// back) by most of the view, Home and End to either end.
    /// </summary>
    bool ScrollByKey(Node focused, in KeyDownEvent k)
    {
        if (!focused.IsAlive || k.Key is not (Key.Up or Key.Down or Key.Left or Key.Right or Key.PageUp or Key.PageDown
            or Key.Space or Key.Home or Key.End))
        {
            return false;
        }
        if ((_store.Ui[focused.Id].Flags & UiFlags.Editor) != 0)
        {
            return false;
        }

        var mods = k.Modifiers;
        if (mods != Modifiers.None && !(k.Key == Key.Space && mods == Modifiers.Shift))
        {
            return false;
        }

        var tree = _store.Tree;
        for (int id = focused.Id; id != 0; id = tree.StyleOf(id).Position == Position.Fixed ? 0 : tree.Parent(id))
        {
            ref readonly var st = ref tree.StyleOf(id);
            if (!LayoutTree.IsScrollContainer(st))
            {
                continue;
            }

            ref readonly var box = ref tree.Box(id);
            var view = Painter.Inner(st, new Bounds(0, 0, box.Width, box.Height));
            float page = MathF.Max(KeyLine, MathF.Max(view.Height, 0) * 0.875f);
            var from = _motion.TargetOf(id) ?? _store.ScrollOf(id);
            var end = Clamp(id, new Point(tree.IsRightToLeft(id) ? float.MinValue : float.MaxValue, float.MaxValue));
            Point to = k.Key switch
            {
                Key.Up => new(from.X, from.Y - KeyLine),
                Key.Down => new(from.X, from.Y + KeyLine),
                Key.Left => new(from.X - KeyLine, from.Y),
                Key.Right => new(from.X + KeyLine, from.Y),
                Key.PageUp => new(from.X, from.Y - page),
                Key.PageDown => new(from.X, from.Y + page),
                Key.Space => new(from.X, from.Y + (mods == Modifiers.Shift ? -page : page)),
                Key.Home => st.OverflowY == Overflow.Scroll ? new(from.X, 0) : new(0, from.Y),
                Key.End => st.OverflowY == Overflow.Scroll ? new(from.X, end.Y) : new(end.X, from.Y),
                _ => from,
            };
            if (st.OverflowX != Overflow.Scroll)
            {
                to = new Point(from.X, to.Y);
            }

            if (st.OverflowY != Overflow.Scroll)
            {
                to = new Point(to.X, from.Y);
            }

            to = Clamp(id, to);
            if (to == from)
            {
                continue;
            }

            _motion.GlideTo(_store.NodeOf(id), to, WheelGlideSeconds);
            ShowBars(id);
            return true;
        }
        return false;
    }

    /// <summary>A press on a drag-scroll view (not on a field) may become a drag: note where it began.</summary>
    void DragMouseDown(in MouseDownEvent d)
    {
        _dragNode = default;
        _dragging = false;
        if (d.Button != MouseButton.Left)
        {
            return;
        }

        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            var flags = _store.Ui[n.Id].Flags;
            if ((flags & (UiFlags.Editor | UiFlags.Selectable)) != 0)
            {
                return;
            }

            if ((flags & UiFlags.Effects) == 0 || !_store.EffectsOf(n.Id).DragScroll)
            {
                continue;
            }

            if (!LayoutTree.IsScrollContainer(_store.Tree.StyleOf(n.Id)))
            {
                continue;
            }

            _dragNode = n;
            _dragStart = d.Position;
            _dragScrollStart = _store.ScrollOf(n.Id);
            _dragSampleCount = 0;
            Sample(d.Position);
            _motion.Stop(n.Id);
            return;
        }
    }

    void Sample(Point p)
    {
        if (_dragSampleCount == _dragSamples.Length)
        {
            Array.Copy(_dragSamples, 1, _dragSamples, 0, _dragSamples.Length - 1);
            _dragSampleCount--;
        }
        _dragSamples[_dragSampleCount++] = (Now, p);
    }

    /// <summary>How far the pointer moved over a node, before the transforms around it: a view at half size scrolls twice as far to keep up.</summary>
    Point Moved(int id, Point from, Point to)
    {
        if (!_store.HasTransforms)
        {
            return to - from;
        }

        var place = _store.PlaceOf(id);
        return place.ToLocal(to) - place.ToLocal(from);
    }

    bool DragMouseMove(in MouseMoveEvent m)
    {
        if (!_dragNode.IsAlive)
        {
            return false;
        }

        var delta = new Point(m.Position.X - _dragStart.X, m.Position.Y - _dragStart.Y);
        if (!_dragging && MathF.Abs(delta.X) + MathF.Abs(delta.Y) < DragSlop)
        {
            return false;
        }

        if (!_dragging)
        {
            _dragging = true;
            _downPath.Clear();
            _capture = default;
        }
        Sample(m.Position);
        delta = Moved(_dragNode.Id, _dragStart, m.Position);
        ref readonly var st = ref _store.Tree.StyleOf(_dragNode.Id);
        var s = new Point(
            st.OverflowX == Overflow.Scroll ? _dragScrollStart.X - delta.X : _dragScrollStart.X,
            st.OverflowY == Overflow.Scroll ? _dragScrollStart.Y - delta.Y : _dragScrollStart.Y);
        SetScroll(_dragNode.Id, Clamp(_dragNode.Id, s));
        return true;
    }

    /// <summary>Let go of a drag: moving fast enough over the last ~80 ms, it coasts.</summary>
    bool DragMouseUp(in MouseUpEvent u)
    {
        var node = _dragNode;
        bool dragging = _dragging;
        _dragNode = default;
        _dragging = false;
        if (!dragging || !node.IsAlive)
        {
            return false;
        }

        Sample(u.Position);
        long now = Now, window = Ticks(0.08);
        int first = _dragSampleCount - 1;
        while (first > 0 && now - _dragSamples[first - 1].T <= window)
        {
            first--;
        }

        var (t0, p0) = _dragSamples[first];
        var (t1, p1) = _dragSamples[_dragSampleCount - 1];
        double dt = (t1 - t0) / (double)Stopwatch.Frequency;
        if (dt <= 0.004)
        {
            return true;
        }

        var moved = Moved(node.Id, p0, p1);
        var v = new Point(-(float)(moved.X / dt), -(float)(moved.Y / dt));
        ref readonly var st = ref _store.Tree.StyleOf(node.Id);
        if (st.OverflowX != Overflow.Scroll)
        {
            v = new Point(0, v.Y);
        }

        if (st.OverflowY != Overflow.Scroll)
        {
            v = new Point(v.X, 0);
        }

        if (MathF.Abs(v.X) + MathF.Abs(v.Y) > 60)
        {
            _motion.Fling(node, v);
        }

        return true;
    }

    /// <summary>
    /// Before layout: scroll lists asked to show an index, then let each make rows for its view. A row that throws can
    /// have an error boundary take lists away, its own among them: then it starts over, so none is passed by.
    /// </summary>
    void UpdateVirtualLists(Size vp)
    {
        var lists = _store.VirtualLists;
        for (int i = 0; i < lists.Count; i++)
        {
            var list = lists[i];
            var node = list.Node;
            if (!node.IsAlive || !Contains(node.Id))
            {
                continue;
            }

            if (list.TakeRequest() is { } r)
            {
                var tree = _store.Tree;
                ref readonly var st = ref tree.StyleOf(node.Id);
                ref readonly var box = ref tree.Box(node.Id);
                var view = Painter.Inner(st, new Bounds(0, 0, box.Width, box.Height));
                var s = _motion.TargetOf(node.Id) ?? _store.ScrollOf(node.Id);
                float start = tree.IsRightToLeft(node.Id) ? view.Right - r.Start - r.Size : r.Start + view.X;
                var to = Clamp(node.Id, list.Horizontal
                    ? new Point(Along(start, r.Size, view.X, view.Width, s.X, Sideways(node.Id, r.Align)), s.Y)
                    : new Point(s.X, Along(r.Start + view.Y, r.Size, view.Y, view.Height, s.Y, r.Align)));
                if (to != s)
                {
                    if (r.Animate)
                    {
                        _motion.GlideTo(node, to, WheelGlideSeconds * 2.5, byUser: false);
                    }
                    else { _motion.Stop(node.Id); SetScroll(node.Id, to, byUser: false); }
                }
            }
            int count = lists.Count;
            list.Update();
            if (lists.Count < count)
            {
                i = -1;
            }
        }
    }

    /// <summary>After layout: whether any list found rows of another height than it assumed (and so must be laid out again).</summary>
    bool MeasureVirtualLists()
    {
        var lists = _store.VirtualLists;
        bool again = false;
        for (int i = 0; i < lists.Count; i++)
        {
            var node = lists[i].Node;
            if (node.IsAlive && Contains(node.Id))
            {
                again |= lists[i].Measure();
            }
        }
        return again;
    }

    internal Point? GlideTarget(int id) => _motion.TargetOf(id);

    internal void MoveGlide(int id, Point to) => _motion.Move(id, to);

    internal void RequestScrollIntoView(Node n, ScrollAlign align, bool animate, bool byUser = false)
    {
        _scrollRequests.Add((n, align, animate, byUser));
        _windowHost?.RequestFrame();
    }

    /// <summary>Scroll each view around each requested node so the node shows. Runs after layout. Returns whether anything moved.</summary>
    bool ScrollRequested()
    {
        bool moved = false;
        var tree = _store.Tree;
        foreach (var (n, align, animate, byUser) in _scrollRequests)
        {
            if (!n.IsAlive || !Contains(n.Id))
            {
                continue;
            }

            ref readonly var nb = ref tree.Box(n.Id);
            var r = new Bounds(0, 0, nb.Width, nb.Height);
            for (int c = n.Id, p = tree.Parent(c); p != 0; c = p, p = tree.Parent(p))
            {
                if (tree.StyleOf(c).Position == Position.Fixed)
                {
                    break;
                }

                ref readonly var cb = ref tree.Box(c);
                r = r.Offset(new Point(cb.X, cb.Y));
                ref readonly var st = ref tree.StyleOf(p);
                if (!LayoutTree.IsScrollContainer(st))
                {
                    continue;
                }

                ref readonly var pb = ref tree.Box(p);
                var view = Painter.Inner(st, new Bounds(0, 0, pb.Width, pb.Height));
                var s = _motion.TargetOf(p) ?? _store.ScrollOf(p);
                float x = st.OverflowX == Overflow.Scroll ? Along(r.X, r.Width, view.X, view.Width, s.X, Sideways(p, align)) : s.X;
                float y = st.OverflowY == Overflow.Scroll ? Along(r.Y, r.Height, view.Y, view.Height, s.Y, align) : s.Y;
                var to = Clamp(p, new Point(x, y));
                var node = _store.NodeOf(p);
                if (to != s)
                {
                    if (animate)
                    {
                        _motion.GlideTo(node, to, WheelGlideSeconds * 2.5, byUser);
                    }
                    else { _motion.Stop(p); moved |= SetScroll(p, to, byUser); }
                }
                r = r.Offset(new Point(-to.X, -to.Y));
            }
        }
        _scrollRequests.Clear();
        return moved;
    }

    /// <summary>An alignment across a view, as one counted from the left.</summary>
    ScrollAlign Sideways(int view, ScrollAlign align) => !_store.Tree.IsRightToLeft(view) ? align : align switch
    {
        ScrollAlign.Start => ScrollAlign.End,
        ScrollAlign.End => ScrollAlign.Start,
        _ => align,
    };

    /// <summary>The offset along one axis that shows [start, start + size) in [view, view + viewSize) by <paramref name="align"/>.</summary>
    static float Along(float start, float size, float view, float viewSize, float s, ScrollAlign align) => align switch
    {
        ScrollAlign.Start => start - view,
        ScrollAlign.Center => start + size / 2 - (view + viewSize / 2),
        ScrollAlign.End => start + size - (view + viewSize),
        _ when size >= viewSize => start - s < view || start + size - s > view + viewSize ? start - view : s,
        _ when start - s < view => start - view,
        _ when start + size - s > view + viewSize => start + size - (view + viewSize),
        _ => s,
    };

    /// <summary>
    /// The window's moving scroll views: glides (wheel notches, paging, animated scrolls into view) ease out
    /// over a fixed time toward a target that later notches push further; flings coast, slowing exponentially,
    /// until slow or at an end. Ticked by the animator at the start of each frame.
    /// </summary>
    sealed class ScrollMotion(SignalWindow window) : IAnimation
    {
        struct Item
        {
            public int Id, Gen;
            public bool Fling, ByUser;
            public Point From, To, Velocity;
            public long Start, Duration, Last;

            /// <summary>The share of a glide's way covered at its last tick.</summary>
            public float Eased;
        }

        readonly List<Item> _items = new();
        public int Slot { get; set; } = -1;

        public Point? TargetOf(int id)
        {
            foreach (var it in _items)
            {
                if (it.Id == id && !it.Fling)
                {
                    return it.To;
                }
            }

            return null;
        }

        /// <summary>
        /// A glide's view was put somewhere else, with its content: it goes on from there to <paramref name="to"/>, covering
        /// what is left of the way in what is left of the time.
        /// </summary>
        public void Move(int id, Point to)
        {
            var now = window._store.ScrollOf(id);
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (it.Id == id && !it.Fling)
                {
                    float left = MathF.Max(1e-3f, 1 - it.Eased);
                    it.From = new Point(to.X + (now.X - to.X) / left, to.Y + (now.Y - to.Y) / left);
                    it.To = to;
                    _items[i] = it;
                }
            }
        }

        public void GlideTo(Node n, Point to, double seconds, bool byUser = true)
        {
            Stop(n.Id);
            long now = window.Now;
            _items.Add(new Item { Id = n.Id, Gen = n.Gen, From = window._store.ScrollOf(n.Id), To = to, Start = now, Duration = Ticks(seconds), ByUser = byUser });
            Run();
        }

        public void Fling(Node n, Point velocity)
        {
            Stop(n.Id);
            _items.Add(new Item { Id = n.Id, Gen = n.Gen, Fling = true, ByUser = true, Velocity = velocity, Last = window.Now });
            Run();
        }

        void Run()
        {
            if (Slot < 0)
            {
                Animator.Current.Start(this);
            }

            window._repaint = true;
        }

        public void Stop(int id)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (_items[i].Id == id)
                {
                    _items.RemoveAt(i);
                }
            }
        }

        public void StopAll()
        {
            _items.Clear();
            if (Slot >= 0)
            {
                Animator.Current.Stop(this);
            }
        }

        public bool Tick(long now)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                var it = _items[i];
                if (!window._store.Tree.IsLive(it.Id, it.Gen)) { _items.RemoveAt(i); continue; }
                int id = it.Id;
                bool done;
                Point at;
                if (!it.Fling)
                {
                    double t = it.Duration <= 0 ? 1 : Math.Min(1, (now - it.Start) / (double)it.Duration);
                    float e = 1 - (float)Math.Pow(1 - t, 3);
                    at = new Point(it.From.X + (it.To.X - it.From.X) * e, it.From.Y + (it.To.Y - it.From.Y) * e);
                    done = t >= 1;
                    it.Eased = e;
                    _items[i] = it;
                }
                else
                {
                    float dt = MathF.Min((now - it.Last) / (float)Stopwatch.Frequency, 1 / 15f);
                    it.Last = now;
                    var s = window._store.ScrollOf(id);
                    float k = MathF.Exp(-dt / FlingDecay);
                    at = new Point(s.X + it.Velocity.X * FlingDecay * (1 - k), s.Y + it.Velocity.Y * FlingDecay * (1 - k));
                    it.Velocity = new Point(it.Velocity.X * k, it.Velocity.Y * k);
                    var clamped = window.Clamp(id, at);
                    done = MathF.Abs(it.Velocity.X) + MathF.Abs(it.Velocity.Y) < 20 || clamped != at;
                    at = clamped;
                    _items[i] = it;
                }
                window.SetScroll(id, window.Clamp(id, at), it.ByUser);
                if (done)
                {
                    _items.RemoveAt(i);
                }
            }
            return _items.Count > 0;
        }
    }
}
