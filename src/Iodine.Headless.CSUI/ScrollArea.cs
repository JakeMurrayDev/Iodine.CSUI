using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Distances from a scroll view's four edges (<see cref="ScrollArea.Overflow"/>), or how far it must be from each before
/// it counts as scrolled away from it (<see cref="ScrollArea.EdgeThreshold"/>). X is along the line: start is where it
/// begins reading (the right edge, right to left).
/// </summary>
public readonly record struct ScrollEdges(float XStart, float XEnd, float YStart, float YEnd)
{
    /// <summary>The same distance at every edge.</summary>
    public static ScrollEdges All(float distance) => new(distance, distance, distance, distance);
}

/// <summary>One edge of a scroll view, for <see cref="ScrollArea.IsAwayFrom"/>.</summary>
public enum ScrollEdge : byte { XStart, XEnd, YStart, YEnd }

/// <summary>
/// A scroll view with scrollbars of its own: the view scrolls as any does (wheel, trackpad, dragging content, keys once
/// it has focus), and scrollbar parts styled as the app likes follow it. A thumb drags the view, a press on a track
/// jumps there and drags on, and the wheel over a scrollbar scrolls its way. The window's own overlay scrollbars stay
/// off the view.
/// <para>Its parts say what is going on, for styles and bindings: Scrolling while its user scrolls and half a second
/// after (a scrollbar for its own axis), <see cref="IsHovering"/>, which ways the content overflows, and how far the view
/// is from each edge (<see cref="Overflow"/>), for shadows that fade in as content goes under an edge.</para>
/// <code>
/// var area = new ScrollArea();
/// area.Root(Div().H(300).Children(
///     area.Viewport(Div().SizeFull().OverflowYScroll().Child(area.Content(Div().Children(rows)))),
///     area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10).Padding(2)
///         .Child(area.Thumb(Div().W(6).Bg(grey).Radius(3))))));
/// </code>
/// </summary>
public sealed class ScrollArea
{
    /// <summary>The thumb's shortest length (logical px), however long the content.</summary>
    public const float MinThumb = 16;
    static readonly TimeSpan Linger = TimeSpan.FromMilliseconds(500);

    readonly Signal<bool> _scrollingX = Signal(false), _scrollingY = Signal(false), _hovering = Signal(false);
    readonly Signal<byte> _dragging = Signal((byte)0);   // 0, or the axis a thumb drag moves: 1 across, 2 down
    // Moved as the view or a scrollbar is named: parts made before them (a scrollbar ahead of the view, a corner
    // ahead of the scrollbars) read it while they find nothing, and run again then.
    readonly Signal<int> _parts = Signal(0);
    Ticker? _lingerX, _lingerY;
    Node _root, _viewport, _scrollbarX, _scrollbarY, _thumbX, _thumbY;
    ScrollState _last;
    // A thumb drag: where the pointer went down, and the view's offset then.
    Point _dragFrom, _dragScroll;

    /// <summary>A scroll area. Make it where its parts are built, so it reads the <see cref="UI.ReadingDirection"/> there.</summary>
    public ScrollArea() => Direction = ReadingDirection.Value;

    /// <summary>Which way the layout reads: right to left, the start of a line is its right edge.</summary>
    public TextDirection Direction { get; init; }

    /// <summary>How far the view must be from an edge before <see cref="IsAwayFrom"/> says it is (0 at each by default).</summary>
    public ScrollEdges EdgeThreshold { get; init; }

    /// <summary>The view's offset, content and size; default until <see cref="Viewport"/>. Read as a signal.</summary>
    public ScrollState View
    {
        get
        {
            if (_viewport.IsAlive)
            {
                return _viewport.ScrollState();
            }

            _ = _parts.Value;
            return default;
        }
    }

    /// <summary>Whether its user is scrolling it, either way, or did in the last half second. Read as a signal.</summary>
    public bool IsScrolling => _scrollingX.Value || _scrollingY.Value;

    /// <summary>As <see cref="IsScrolling"/>, across. Read as a signal.</summary>
    public bool IsScrollingX => _scrollingX.Value;

    /// <summary>As <see cref="IsScrolling"/>, down. Read as a signal.</summary>
    public bool IsScrollingY => _scrollingY.Value;

    /// <summary>Whether the pointer is over the area. Read as a signal.</summary>
    public bool IsHovering => _hovering.Value;

    /// <summary>Whether the content is wider than the view. Read as a signal.</summary>
    public bool HasOverflowX => View.Range.Width > 0;

    /// <summary>Whether the content is taller than the view. Read as a signal.</summary>
    public bool HasOverflowY => View.Range.Height > 0;

    /// <summary>
    /// How far the view is from each edge of its content (0 on an axis it doesn't scroll), within a pixel of an edge
    /// counted as at it. Read as a signal.
    /// </summary>
    public ScrollEdges Overflow
    {
        get
        {
            var v = View;
            var range = v.Range;
            float x = Snap(v.Offset.X, range.Width), y = Snap(v.Offset.Y, range.Height);
            float xStart = Direction == TextDirection.RightToLeft ? range.Width - x : x;
            return new ScrollEdges(xStart, range.Width - xStart, y, range.Height - y);
        }
    }

    /// <summary>Whether the view is scrolled more than <see cref="EdgeThreshold"/> away from <paramref name="edge"/>. Read as a signal.</summary>
    public bool IsAwayFrom(ScrollEdge edge)
    {
        var o = Overflow;
        var t = EdgeThreshold;
        return edge switch
        {
            ScrollEdge.XStart => o.XStart > Math.Max(0, t.XStart),
            ScrollEdge.XEnd => o.XEnd > Math.Max(0, t.XEnd),
            ScrollEdge.YStart => o.YStart > Math.Max(0, t.YStart),
            _ => o.YEnd > Math.Max(0, t.YEnd),
        };
    }

    /// <summary>
    /// Where the two scrollbars meet when the content overflows both ways: as wide as the vertical scrollbar and as tall
    /// as the horizontal one (zero otherwise), to shorten each by. Read as a signal.
    /// </summary>
    public Size CornerSize
    {
        get
        {
            if (!HasOverflowX || !HasOverflowY)
            {
                return default;
            }

            if (!_scrollbarX.IsAlive || !_scrollbarY.IsAlive)
            {
                _ = _parts.Value;
            }

            float w = _scrollbarY.IsAlive ? _scrollbarY.BoundsIn().Width : 0;
            float h = _scrollbarX.IsAlive ? _scrollbarX.BoundsIn().Height : 0;
            return new Size(w, h);
        }
    }

    // ---------------------------------------------------------------------------------- parts

    /// <summary>Make <paramref name="node"/> the area: it holds the view and the scrollbars, and is Scrolling while either way scrolls.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.OnHover(h => _hovering.Set(h));
        node.State(NodeStates.Scrolling, () => IsScrolling);
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> the view that scrolls: make it scroll the ways it should first
    /// (<c>OverflowYScroll()</c>, <c>OverflowXScroll()</c>, or <c>OverflowScroll()</c> for both); one that doesn't scroll is made to scroll down. It
    /// takes focus while its content overflows, so the keys scroll it, and draws no overlay scrollbars of the window's.
    /// </summary>
    public Node Viewport(Node node)
    {
        _viewport = node;
        _parts.Set(_parts.Peek() + 1);
        if (!LayoutTree.IsScrollContainer(node.Style))
        {
            node.OverflowYScroll();
        }

        node.Scrollbars(false);
        _lingerX = Ticker(() => _scrollingX.Set(false));
        _lingerY = Ticker(() => _scrollingY.Set(false));
        node.Bind(() => node.ScrollState(), (_, state) => Moved(state));
        node.Bind(() => HasOverflowX || HasOverflowY, static (n, overflows) => n.Focusable(overflows));
        node.State(NodeStates.Scrolling, () => IsScrolling);
        return node;
    }

    /// <summary>Make <paramref name="node"/> what the view scrolls over, laid out inside it: Scrolling as the view is.</summary>
    public Node Content(Node node) => node.State(NodeStates.Scrolling, () => IsScrolling);

    /// <summary>
    /// Make <paramref name="node"/> the scrollbar for one way, its track: place it over or beside the view as the design
    /// wants. It shows only while the content overflows that way, unless <paramref name="keepMounted"/>; a press on it
    /// jumps the thumb there and drags on, the wheel over it scrolls that way, and a press on it leaves focus where it
    /// is. Assistive technology doesn't see it: the view, a scroll view to it, is what scrolls.
    /// </summary>
    public Node Scrollbar(Node node, Orientation orientation = Orientation.Vertical, bool keepMounted = false)
    {
        bool down = orientation == Orientation.Vertical;
        if (down)
        {
            _scrollbarY = node;
        }
        else
        {
            _scrollbarX = node;
        }

        _parts.Set(_parts.Peek() + 1);
        node.AccessibilityHidden().KeepsFocus();
        if (!keepMounted)
        {
            node.Hidden(() => down ? !HasOverflowY : !HasOverflowX);
        }

        node.State(NodeStates.Scrolling, () => down ? IsScrollingY : IsScrollingX);
        node.OnMouseDown(e => TrackPress(e, down));
        node.OnMouseMove(m => DragTo(m.Position));
        node.OnMouseUp(_ => EndDrag());
        node.OnWheel(e => Wheel(e, down));
        return node;
    }

    /// <summary>
    /// Make <paramref name="node"/> the thumb of the scrollbar for <paramref name="orientation"/>, inside it: sized to how
    /// much of the content shows (never under <see cref="MinThumb"/>) and moved along the track as the view scrolls. It
    /// is Dragging while dragged, and Scrolling as its scrollbar is.
    /// </summary>
    public Node Thumb(Node node, Orientation orientation = Orientation.Vertical)
    {
        bool down = orientation == Orientation.Vertical;
        if (down)
        {
            _thumbY = node;
        }
        else
        {
            _thumbX = node;
        }

        node.Bind(() => ThumbLength(down), (n, length) =>
        {
            if (down)
            {
                n.H(length);
            }
            else
            {
                n.W(length);
            }
        });
        node.Bind(() => ThumbOffset(down), (n, at) => n.Transform(down ? Transform.Translate(0, at) : Transform.Translate(at, 0)));
        node.State(NodeStates.Scrolling | NodeStates.Dragging, () =>
            ((down ? IsScrollingY : IsScrollingX) ? NodeStates.Scrolling : 0)
            | (_dragging.Value == (down ? 2 : 1) ? NodeStates.Dragging : 0));
        node.OnMouseDown(e => ThumbPress(e, down));   // moves and the release reach its scrollbar, around it
        return node;
    }

    /// <summary>Make <paramref name="node"/> the corner where the two scrollbars meet: sized to <see cref="CornerSize"/>, shown only while the content overflows both ways.</summary>
    public Node Corner(Node node)
    {
        node.AccessibilityHidden();
        node.Hidden(() => !HasOverflowX || !HasOverflowY);
        node.Bind(() => CornerSize, static (n, size) => n.W(size.Width).H(size.Height));
        return node;
    }

    // ---------------------------------------------------------------------------------- scrolling

    void Moved(ScrollState now)
    {
        var was = _last;
        _last = now;
        if (!now.ByUser)
        {
            return;
        }

        if (now.Offset.X != was.Offset.X)
        {
            MarkScrolling(down: false);
        }

        if (now.Offset.Y != was.Offset.Y)
        {
            MarkScrolling(down: true);
        }
    }

    void MarkScrolling(bool down)
    {
        if (down)
        {
            _scrollingY.Set(true);
            _lingerY?.Start(Linger);
        }
        else
        {
            _scrollingX.Set(true);
            _lingerX?.Start(Linger);
        }
    }

    // Move the view to `offset` along one way (clamped), as its user did with a scrollbar.
    void ScrollTo(bool down, float offset)
    {
        var v = _viewport.ScrollOffset;
        var range = _viewport.Peek().Range;
        offset = Math.Clamp(offset, 0, down ? range.Height : range.Width);
        var to = down ? new Point(v.X, offset) : new Point(offset, v.Y);
        if (to == v)
        {
            return;
        }

        _viewport.ScrollOffset = to;
        MarkScrolling(down);
    }

    bool Wheel(ScrollWheelEvent e, bool down)
    {
        if (!_viewport.IsAlive || (e.Modifiers & Modifiers.Control) != 0)
        {
            return false;
        }

        float delta = down ? e.Delta.Y : e.Delta.X;
        if (delta == 0)
        {
            return false;
        }

        var view = _viewport.Peek();
        float at = down ? view.Offset.Y : view.Offset.X, max = down ? view.Range.Height : view.Range.Width;
        // At the end it would move past: the wheel goes on to what holds the area.
        if (delta > 0 ? at <= 0 : at >= max)
        {
            return false;
        }

        ScrollTo(down, at - delta);
        return true;
    }

    // ---------------------------------------------------------------------------------- thumb and track

    void ThumbPress(MouseDownEvent e, bool down)
    {
        if (e.Button != MouseButton.Left || !_viewport.IsAlive)
        {
            return;
        }

        StartDrag(e.Position, down);
    }

    void TrackPress(MouseDownEvent e, bool down)
    {
        if (e.Button != MouseButton.Left || !_viewport.IsAlive || _dragging.Peek() != 0)
        {
            return;   // a thumb press began a drag
        }

        var thumb = down ? _thumbY : _thumbX;
        var track = down ? _scrollbarY : _scrollbarX;
        if (!thumb.IsAlive || !track.IsAlive)
        {
            return;
        }

        float maxOffset = MaxThumbOffset(down);
        if (maxOffset <= 0)
        {
            return;
        }
        // Jump so the thumb's middle is under the pointer, then drag on from there.
        var origin = track.WindowPosition;
        ref readonly var st = ref track.Style;
        ref readonly var tst = ref thumb.Style;
        float start = down
            ? origin.Y + st.BorderWidths.Top + st.Padding.Top + tst.Margin.Top
            : origin.X + st.BorderWidths.Left + st.Padding.Left + tst.Margin.Left;
        float length = ThumbLengthNow(down);
        float pointer = down ? e.Position.Y : e.Position.X;
        var range = _viewport.Peek().Range;
        ScrollTo(down, (pointer - start - length / 2) / maxOffset * (down ? range.Height : range.Width));
        StartDrag(e.Position, down);
    }

    void StartDrag(Point at, bool down)
    {
        _dragFrom = at;
        _dragScroll = _viewport.Peek().Offset;
        _dragging.Set(down ? (byte)2 : (byte)1);
    }

    void DragTo(Point at)
    {
        byte axis = _dragging.Peek();
        if (axis == 0 || !_viewport.IsAlive)
        {
            return;
        }

        bool down = axis == 2;
        float maxOffset = MaxThumbOffset(down);
        if (maxOffset <= 0)
        {
            return;   // the thumb fills the track: dragging it moves nothing
        }

        var range = _viewport.Peek().Range;
        float delta = down ? at.Y - _dragFrom.Y : at.X - _dragFrom.X;
        ScrollTo(down, (down ? _dragScroll.Y : _dragScroll.X) + delta / maxOffset * (down ? range.Height : range.Width));
    }

    void EndDrag()
    {
        byte axis = _dragging.Peek();
        if (axis == 0)
        {
            return;
        }

        _dragging.Set(0);
        // Let go: the scrollbar stops showing as scrolled at once.
        if (axis == 2) { _lingerY?.Stop(); _scrollingY.Set(false); }
        else { _lingerX?.Stop(); _scrollingX.Set(false); }
    }

    // ---------------------------------------------------------------------------------- thumb geometry

    // The track's length inside its border and padding, less the thumb's margins: where the thumb can be.
    float Track(bool down, bool track)
    {
        var bar = down ? _scrollbarY : _scrollbarX;
        var thumb = down ? _thumbY : _thumbX;
        if (!bar.IsAlive)
        {
            return 0;
        }

        var b = track ? bar.BoundsIn() : bar.Layout.Local;
        ref readonly var st = ref bar.Style;
        float length = down ? b.Height - st.BorderWidths.Vertical - st.Padding.Vertical : b.Width - st.BorderWidths.Horizontal - st.Padding.Horizontal;
        if (thumb.IsAlive)
        {
            ref readonly var tst = ref thumb.Style;
            length -= down ? tst.Margin.Vertical : tst.Margin.Horizontal;
        }
        return Math.Max(0, length);
    }

    float Length(ScrollState v, float track, bool down)
    {
        float view = down ? v.View.Height : v.View.Width, content = down ? v.Content.Height : v.Content.Width;
        return content <= 0 ? MinThumb : Math.Max(MinThumb, track * Math.Min(1, view / content));
    }

    // Read as signals: the view's state and the track's laid-out box.
    // Both read the view through View, so a thumb made before the view runs again once it is named.
    float ThumbLength(bool down)
    {
        var v = View;
        return _viewport.IsAlive ? Length(v, Track(down, track: true), down) : MinThumb;
    }

    float ThumbOffset(bool down)
    {
        var v = View;
        if (!_viewport.IsAlive)
        {
            return 0;
        }

        float track = Track(down, track: true);
        float range = down ? v.Range.Height : v.Range.Width;
        float room = track - Length(v, track, down);
        if (range <= 0 || room <= 0)
        {
            return 0;
        }

        return (down ? v.Offset.Y : v.Offset.X) / range * room;
    }

    // Untracked, for the pointer handlers.
    float ThumbLengthNow(bool down) => Length(_viewport.Peek(), Track(down, track: false), down);
    float MaxThumbOffset(bool down) => Track(down, track: false) - ThumbLengthNow(down);

    // Within a pixel of either end counts as at it.
    static float Snap(float offset, float max)
    {
        if (max <= 0)
        {
            return 0;
        }

        offset = Math.Clamp(offset, 0, max);
        return offset < 1 ? 0 : offset > max - 1 ? max : offset;
    }
}

static class ScrollAreaNodes
{
    // The view's state without reading it as a signal.
    internal static ScrollState Peek(this Node view)
    {
        using var _ = UntrackScope();
        return view.ScrollState();
    }
}
