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

    /// <summary>What to show after the next layout: a node, in the views around it, or a place of a view.</summary>
    readonly List<(Node Node, ScrollAlign Align, bool Animate, bool ByUser, Point? Place)> _scrollRequests = new();

    /// <summary>How many of the requests, the first ones, wait for what holds their node to finish opening.</summary>
    int _waitingScrolls;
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
        var content = _store.WholeContent(id);
        ref readonly var box = ref tree.Box(id);
        var s = _store.WholeOffset(id, _store.ScrollOf(id));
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
        var inner = _store.ClearOf(id, Painter.Inner(st, b));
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

    /// <summary>
    /// A press on a scrollbar: on the thumb it drags; on the track it pages toward the press. A finger's goes to what
    /// lies under the bar, which it scrolls by moving.
    /// </summary>
    bool BarMouseDown(in MouseDownEvent d)
    {
        if (d.Button != MouseButton.Left || PlatformConventions.Current.Touches(d.Pointer))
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
        if (m.PointerId != 0)
        {
            return false;
        }

        var hover = m.Pointer == PointerKind.Touch ? null : BarAt(m.Position, out _);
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
        var content = _store.WholeContent(id);
        var s = _store.ScrollOf(id);
        var at = OnBar(drag, m.Position);
        if (_barDragVertical)
        {
            float room = drag.TrackY.Height - drag.ThumbY.Height;
            float f = room > 0 ? (at.Y - _barGrab - drag.TrackY.Y) / room : 0;
            s = new Point(s.X, f * (content.Height - box.Height) - tree.OriginOf(id));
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

        if (byUser)
        {
            DropWaitingScrolls();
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
    /// deltas move it at once (the system adds momentum); a wheel's notches glide, none further than a page of the view.
    /// </summary>
    bool OnScroll(in ScrollWheelEvent e)
    {
        _mouse = e.Position;
        if (e.Precise && e.Phase is ScrollPhase.Began or ScrollPhase.Changed or ScrollPhase.Ended && PlatformConventions.Current.TrackpadCoasts)
        {
            return TrackpadScrolled(e);
        }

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

        HitTestPastBars(e.Position, _path);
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
            var by = e.Precise ? e.Delta : WithinPage(n.Id, st, e.Delta);
            var unclamped = new Point(
                st.OverflowX == Overflow.Scroll ? from.X - by.X : from.X,
                st.OverflowY == Overflow.Scroll ? from.Y - by.Y : from.Y);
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

    Point WithinPage(int id, in Style st, Point by)
    {
        var view = ViewOf(id, st);
        float across = MathF.Max(KeyLine, view.Width * WheelNotch.Page), down = MathF.Max(KeyLine, view.Height * WheelNotch.Page);
        return new Point(Math.Clamp(by.X, -across, across), Math.Clamp(by.Y, -down, down));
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

            float page = MathF.Max(KeyLine, ViewOf(id, st).Height * WheelNotch.Page);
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
                Key.Home => st.OverflowY == Overflow.Scroll ? new(from.X, -tree.OriginOf(id)) : new(0, from.Y),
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

            if (k.Key is Key.Home or Key.End)
            {
                _motion.JumpTo(_store.NodeOf(id), to);
            }
            else
            {
                _motion.GlideTo(_store.NodeOf(id), to, WheelGlideSeconds);
            }

            ShowBars(id);
            return true;
        }
        return false;
    }

    /// <summary>Scroll the innermost view at or around a node that can go that way, by most of what it shows. Returns whether one moved.</summary>
    bool ScrollPage(int node, int across, int down)
    {
        var tree = _store.Tree;
        for (int id = node; id != 0; id = tree.StyleOf(id).Position == Position.Fixed ? 0 : tree.Parent(id))
        {
            ref readonly var st = ref tree.StyleOf(id);
            if (!LayoutTree.IsScrollContainer(st) || (across != 0 ? st.OverflowX : st.OverflowY) != Overflow.Scroll)
            {
                continue;
            }

            var view = ViewOf(id, st);
            var from = _store.ScrollOf(id);
            var to = Clamp(id, new Point(from.X + across * MathF.Max(KeyLine, view.Width * WheelNotch.Page), from.Y + down * MathF.Max(KeyLine, view.Height * WheelNotch.Page)));
            if (to != from)
            {
                _motion.Stop(id);
                SetScroll(id, to);
                return true;
            }
        }

        return false;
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
            if (!LaysOut(node))
            {
                continue;
            }

            var s = _motion.TargetOf(node.Id) ?? _store.ScrollOf(node.Id);
            if (list.TakeRequest(s) is { } r && r.To != s)
            {
                TakeFromFinger(node.Id);
                if (r.Animate)
                {
                    _motion.JumpTo(node, r.To, byUser: false);
                }
                else
                {
                    _motion.Stop(node.Id);
                    SetScroll(node.Id, r.To, byUser: false);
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
            if (LaysOut(lists[i].Node))
            {
                again |= lists[i].Measure();
            }
        }
        return again;
    }

    /// <summary>
    /// Whether layout gives a node a place: it is in this window, and neither it nor anything around it is hidden. The
    /// rows of a hidden list have no height, so making more to fill its view would go on until every item had one.
    /// </summary>
    bool LaysOut(Node node)
    {
        if (!node.IsAlive)
        {
            return false;
        }

        var tree = _store.Tree;
        int top = 0;
        for (int n = node.Id; n != 0; n = tree.Parent(n))
        {
            if (tree.StyleOf(n).Hidden)
            {
                return false;
            }

            top = n;
        }

        return top == _root.Id;
    }

    internal Point? GlideTarget(int id) => _motion.TargetOf(id);

    /// <summary>
    /// The app takes a view somewhere, which ends what moved it. Easing starts after the next layout, which knows how far the
    /// content goes. Returns whether it does; else the view is to be put there.
    /// </summary>
    internal bool ScrollTo(Node view, Point to, bool animate)
    {
        foreach (var list in _store.VirtualLists)
        {
            if (list.Node == view)
            {
                list.DropRequest();
            }
        }

        _motionField?.Stop(view.Id);
        TakeFromFinger(view.Id);
        PlaceAsked(view, to, animate);
        return animate;
    }

    /// <summary>
    /// A place was asked for in a view: what was asked of it before is given up. If a node in it was to be shown, that still
    /// scrolls the other views around the node, and leaves this one alone.
    /// </summary>
    internal void PlaceAsked(Node view, Point to, bool animate)
    {
        bool shows = animate;
        for (int i = _scrollRequests.Count - 1; i >= 0; i--)
        {
            var (node, _, _, _, place) = _scrollRequests[i];
            bool within = node.IsAlive && _store.Within(node.Id, view.Id);
            if (within && i < _waitingScrolls)
            {
                _scrollRequests.RemoveAt(i);
                _waitingScrolls--;
            }
            else if (place is not null && node == view)
            {
                _scrollRequests.RemoveAt(i);
            }
            else
            {
                shows |= within;
            }
        }

        if (shows)
        {
            _scrollRequests.Add((view, ScrollAlign.Nearest, animate, false, to));
            _windowHost?.RequestFrame();
        }
    }

    /// <summary>Where a view goes that was told so after the request at <paramref name="asked"/>, or null if none told it.</summary>
    Point? PlacedSince(int asked, int view)
    {
        for (int i = asked + 1; i < _scrollRequests.Count; i++)
        {
            if (_scrollRequests[i] is { Place: { } to } later && later.Node.Id == view)
            {
                return later.Animate ? Clamp(view, new Point(to.X, to.Y - _store.Tree.OriginOf(view))) : _motion.TargetOf(view) ?? _store.ScrollOf(view);
            }
        }

        return null;
    }

    internal void MoveGlide(int id, Point to) => _motion.Move(id, to);

    /// <summary>Layout starts a view's content further down: what is kept of places in it counts from there.</summary>
    internal void OriginMoved(int id, float by)
    {
        _motionField?.Shift(id, by);
        ShiftDrags(id, by);
    }

    internal void RequestScrollIntoView(Node n, ScrollAlign align, bool animate, bool byUser = false)
    {
        DropWaitingScrolls();
        _scrollRequests.Add((n, align, animate, byUser, null));
        _store.WillShow(this, n);
        _windowHost?.RequestFrame();
    }

    /// <summary>The person scrolled, or something newer is to be shown: what waited no longer moves the views.</summary>
    void DropWaitingScrolls()
    {
        _scrollRequests.RemoveRange(0, _waitingScrolls);
        _waitingScrolls = 0;
    }

    /// <summary>
    /// Scroll each view around each requested node so the node shows. Runs after layout. Returns whether anything moved.
    /// A node a view can't scroll to yet, since a part around it or inside it is still sliding open, is asked for again in
    /// the next frame.
    /// </summary>
    bool ScrollRequested()
    {
        bool moved = false;
        int waiting = 0;
        _waitingScrolls = 0;
        var tree = _store.Tree;
        for (int i = 0; i < _scrollRequests.Count; i++)
        {
            var (n, align, animate, byUser, place) = _scrollRequests[i];
            if (!n.IsAlive || !Contains(n.Id))
            {
                continue;
            }

            if (place is { } to)
            {
                int kept = 0;
                for (int k = 0; k < waiting; k++)
                {
                    if (!_store.Within(_scrollRequests[k].Node.Id, n.Id))
                    {
                        _scrollRequests[kept++] = _scrollRequests[k];
                    }
                }

                waiting = kept;
                if (animate)
                {
                    _motion.JumpTo(n, Clamp(n.Id, new Point(to.X, to.Y - tree.OriginOf(n.Id))), byUser);
                }

                continue;
            }

            ref readonly var nb = ref tree.Box(n.Id);
            bool editor = align == ScrollAlign.Nearest && (_store.Ui[n.Id].Flags & UiFlags.Editor) != 0;
            moved |= Show(n.Id, new Bounds(0, 0, nb.Width, nb.Height), editor ? _store.CaretBox(n.Id) : null, align, animate, byUser, out bool early, asked: i);
            if (early)
            {
                _scrollRequests[waiting++] = _scrollRequests[i];
            }
        }

        _scrollRequests.RemoveRange(waiting, _scrollRequests.Count - waiting);
        _waitingScrolls = waiting;
        return moved;
    }

    /// <summary>
    /// Scroll each view around a node so the box <paramref name="r"/> in it shows. A view the box doesn't fit in shows
    /// <paramref name="caret"/> of it instead, when there is one: a long text whose reader is somewhere in it stays there.
    /// Returns whether anything moved; <paramref name="early"/> when a view can't show it yet. A view that was told where to go
    /// after the request at <paramref name="asked"/> goes there.
    /// </summary>
    bool Show(int id, Bounds r, Bounds? caret, ScrollAlign align, bool animate, bool byUser, out bool early, int asked)
    {
        var tree = _store.Tree;
        bool moved = false, opening = false;
        early = false;
        for (int c = id, p = tree.Parent(c); p != 0; c = p, p = tree.Parent(p))
        {
            if (tree.StyleOf(c).Position == Position.Fixed)
            {
                break;
            }

            opening |= Opening(c);
            ref readonly var cb = ref tree.Box(c);
            if (_store.RestsThrough(c) is { } through)
            {
                r = DrawnPlace.Around(r, through);
                caret = caret is { } line ? DrawnPlace.Around(line, through) : null;
            }

            var by = new Point(cb.X, cb.Y - AboveOrigin(p, c));
            r = r.Offset(by);
            caret = caret?.Offset(by);
            ref readonly var st = ref tree.StyleOf(p);
            if (!LayoutTree.IsScrollContainer(st))
            {
                continue;
            }

            var view = ViewOf(p, st);
            if (caret is { } at && (st.OverflowY == Overflow.Scroll && r.Height > view.Height || st.OverflowX == Overflow.Scroll && r.Width > view.Width))
            {
                (r, caret) = (at, null);
            }

            if (PlacedSince(asked, p) is { } placed)
            {
                by = new Point(-placed.X, -placed.Y);
                r = r.Offset(by);
                caret = caret?.Offset(by);
                continue;
            }

            var s = _motion.TargetOf(p) ?? _store.ScrollOf(p);
            float x = st.OverflowX == Overflow.Scroll ? Along(r.X, r.Width, view.X, view.Width, s.X, Sideways(p, align)) : s.X;
            float y = st.OverflowY == Overflow.Scroll ? Along(r.Y, r.Height, view.Y, view.Height, s.Y, align) : s.Y;
            var wanted = new Point(x, y);
            var to = Clamp(p, wanted);
            var node = _store.NodeOf(p);
            if (to != s)
            {
                TakeFromFinger(p);
                if (animate)
                {
                    _motion.JumpTo(node, to, byUser);
                }
                else { _motion.Stop(p); moved |= SetScroll(p, to, byUser); }
            }

            early |= to != wanted && (opening || OpeningWithin(id));
            by = new Point(-to.X, -to.Y);
            r = r.Offset(by);
            caret = caret?.Offset(by);
        }

        return moved;
    }

    /// <summary>
    /// How far above its box a row of a long virtual list belongs. One kept for its focus, whose place is above where layout
    /// starts the list's content, is laid out at the origin instead.
    /// </summary>
    float AboveOrigin(int view, int row)
    {
        if (_store.Tree.OriginOf(view) == 0)
        {
            return 0;
        }

        foreach (var list in _store.VirtualLists)
        {
            if (list.Node.Id == view)
            {
                return list.AboveOrigin(row);
            }
        }

        return 0;
    }

    /// <summary>
    /// The user moved a field's caret, or wrote at it: scroll the views around the field so its line shows. A host that edits
    /// the text itself hangs a handle to drag under the line, which is to show too.
    /// </summary>
    bool ShowCaret(Node field)
    {
        const float Handle = 20;
        if (!Contains(field.Id) || !_store.Tree.IsLayoutValid(field.Id))
        {
            return false;
        }

        var caret = _store.CaretBox(field.Id);
        if (_windowHost is { CoversText: true })
        {
            caret = caret with { Height = caret.Height + Handle };
        }

        return Show(field.Id, caret, caret: null, ScrollAlign.Nearest, animate: false, byUser: true, out _, _scrollRequests.Count);
    }

    bool Opening(int id) => _store.IsTransitioning(id) || (_store.StatesNow(id) & NodeStates.Starting) != 0;

    bool OpeningWithin(int id)
    {
        for (int c = _store.Tree.FirstChild(id); c != 0; c = _store.Tree.NextSibling(c))
        {
            if (Opening(c) || OpeningWithin(c))
            {
                return true;
            }
        }

        return false;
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
        _ when size >= viewSize => start - s <= view && start + size - s >= view + viewSize ? s : start - view,
        _ when start - s < view => start - view,
        _ when start + size - s > view + viewSize => start + size - (view + viewSize),
        _ => s,
    };

    /// <summary>
    /// The window's moving scroll views: glides (wheel notches, paging) ease out over a fixed time toward a target that
    /// later notches push further; jumps (to an end, an item or a node) take longer the further they go and ease in and
    /// out; flings coast, slowing exponentially, until slow or at an end. Ticked by the animator at the start of each frame. A person who asks for less motion gets
    /// a glide's end at its first tick; a fling goes on from their own finger, and coasts.
    /// </summary>
    sealed class ScrollMotion(SignalWindow window) : IAnimation
    {
        struct Item
        {
            public int Id, Gen;
            public bool Fling, ByUser, EasesIn;

            /// <summary>Whether a fling that reaches the view's end stretches it and springs back.</summary>
            public bool Bounces;

            /// <summary>A fling's speed falls by e every this many seconds.</summary>
            public float Decay;
            public Point From, To, Velocity;
            public long Duration, Last;

            /// <summary>How much of its duration a glide has run.</summary>
            public long Run;

            /// <summary>The most a frame moves a glide on by: a jump's skips nothing of the way when a frame is late.</summary>
            public long Longest;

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

        /// <summary>A glide's view counts its offsets from a place <paramref name="by"/> further down.</summary>
        public void Shift(int id, float by)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Id == id && !_items[i].Fling)
                {
                    var it = _items[i];
                    it.From = new Point(it.From.X, it.From.Y - by);
                    it.To = new Point(it.To.X, it.To.Y - by);
                    _items[i] = it;
                }
            }
        }

        public void GlideTo(Node n, Point to, double seconds) => Add(n, to, seconds, longest: double.MaxValue, easesIn: false, byUser: true);

        /// <summary>
        /// Takes a view to a place any distance away, in the time browsers take: a 60th of a second by the square root of
        /// the distance. It eases in and out, so that what passes shows where it goes, unless the view is on its way
        /// already. A late frame, as the rows of the place are made, delays it and doesn't cut it short.
        /// </summary>
        public void JumpTo(Node n, Point to, bool byUser = true)
        {
            var from = window._store.ScrollOf(n.Id);
            float distance = MathF.Max(MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y));
            double seconds = Math.Clamp(Math.Sqrt(distance) / 60, ShortestJump, LongestJump);
            Add(n, to, seconds, LongestJumpFrame, easesIn: TargetOf(n.Id) is null, byUser);
        }

        const double ShortestJump = 0.15, LongestJump = 0.7, LongestJumpFrame = 1 / 30.0;

        void Add(Node n, Point to, double seconds, double longest, bool easesIn, bool byUser)
        {
            Stop(n.Id);
            _items.Add(new Item
            {
                Id = n.Id, Gen = n.Gen, From = window._store.ScrollOf(n.Id), To = to, ByUser = byUser, EasesIn = easesIn,
                Last = window.Now, Duration = Preferences.Still ? 0 : Ticks(seconds),
                Longest = longest == double.MaxValue ? long.MaxValue : Ticks(longest),
            });
            Run();
        }

        public void Fling(Node n, Point velocity, PointerKind pointer)
        {
            Stop(n.Id);
            var conventions = PlatformConventions.Current;
            bool touch = conventions.Touches(pointer);
            _items.Add(new Item
            {
                Id = n.Id, Gen = n.Gen, Fling = true, ByUser = true, Velocity = velocity, Last = window.Now,
                Bounces = touch && conventions.ElasticScroll,
                Decay = touch ? conventions.TouchFlingSeconds : PlatformConventions.FlingSeconds,
            });
            Run();
        }

        /// <summary>Whether a view around a node coasts since it was let go.</summary>
        public bool CoastsAround(int id)
        {
            foreach (var it in _items)
            {
                if (it.Fling && window._store.Tree.IsLive(it.Id, it.Gen) && window._store.Within(id, it.Id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Stops a view that was let go and coasts. Returns whether it did.</summary>
        public bool StopFling(int id)
        {
            for (int i = _items.Count - 1; i >= 0; i--)
            {
                if (_items[i].Id == id && _items[i].Fling)
                {
                    _items.RemoveAt(i);
                    return true;
                }
            }

            return false;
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
                    it.Run += Math.Min(now - it.Last, it.Longest);
                    it.Last = now;
                    double t = it.Duration <= 0 ? 1 : Math.Min(1, it.Run / (double)it.Duration);
                    float e = (float)(it.EasesIn ? t * t * (3 - 2 * t) : 1 - Math.Pow(1 - t, 3));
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
                    float k = MathF.Exp(-dt / it.Decay);
                    at = new Point(s.X + it.Velocity.X * it.Decay * (1 - k), s.Y + it.Velocity.Y * it.Decay * (1 - k));
                    it.Velocity = new Point(it.Velocity.X * k, it.Velocity.Y * k);
                    var clamped = window.Clamp(id, at);
                    bool ends = clamped != at;
                    if (ends && it.Bounces)
                    {
                        var into = new Point(clamped.X != at.X ? it.Velocity.X : 0, clamped.Y != at.Y ? it.Velocity.Y : 0);
                        window.Bounce(new Node(window._store, id, it.Gen), into);
                        it.Velocity -= into;
                        ends = false;
                    }

                    done = MathF.Abs(it.Velocity.X) + MathF.Abs(it.Velocity.Y) < 20 || ends;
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
