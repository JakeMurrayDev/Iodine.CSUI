using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// Distances from a scroll view's four edges (<see cref="ScrollArea.Overflow"/>), or how far it must be from each before
/// it counts as scrolled away from it (<see cref="ScrollArea.EdgeThreshold"/>).
/// </summary>
/// <param name="XStart">The distance from the start of a line: the left edge, or the right edge right to left.</param>
/// <param name="XEnd">The distance from the end of a line: the right edge, or the left edge right to left.</param>
/// <param name="YStart">The distance from the top edge.</param>
/// <param name="YEnd">The distance from the bottom edge.</param>
/// <remarks>X is along the line: start is where it begins reading (the right edge, right to left).</remarks>
public readonly record struct ScrollEdges(float XStart, float XEnd, float YStart, float YEnd)
{
    /// <summary>Makes edges with the same distance at every edge.</summary>
    /// <param name="distance">The distance from each edge.</param>
    /// <returns>The edges.</returns>
    public static ScrollEdges All(float distance) => new(distance, distance, distance, distance);
}

/// <summary>Specifies one edge of a scroll view, for <see cref="ScrollArea.IsAwayFrom"/>.</summary>
public enum ScrollEdge : byte
{
    /// <summary>Specifies the edge where a line starts: the left edge, or the right edge right to left.</summary>
    XStart,

    /// <summary>Specifies the edge where a line ends: the right edge, or the left edge right to left.</summary>
    XEnd,

    /// <summary>Specifies the top edge.</summary>
    YStart,

    /// <summary>Specifies the bottom edge.</summary>
    YEnd,
}

/// <summary>
/// A scroll view with scrollbars of its own: the view scrolls as any does (wheel, trackpad, dragging content, keys once
/// it has focus), and scrollbar parts styled as the app likes follow it.
/// <code>
/// var area = new ScrollArea();
/// area.Root(Div().H(300).Children(
///     area.Viewport(Div().SizeFull().OverflowYScroll().Child(area.Content(Div().Children(rows)))),
///     area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10).Padding(2)
///         .Child(area.Thumb(Div().W(6).Bg(gray).Radius(3))))));
/// </code>
/// </summary>
/// <remarks>
/// <para>A thumb drags the view, a press on a track jumps there and drags on, and the wheel over a scrollbar scrolls its
/// way. The window's own overlay scrollbars stay off the view.</para>
/// <para>Its parts say what is going on, for styles and bindings: Scrolling while its user scrolls and half a second
/// after (a scrollbar for its own axis), <see cref="IsHovering"/>, which ways the content overflows, and how far the view
/// is from each edge (<see cref="Overflow"/>), for shadows that fade in as content goes under an edge.</para>
/// </remarks>
public sealed class ScrollArea
{
    /// <summary>Represents the thumb's shortest length in logical pixels, however long the content.</summary>
    public const float MinThumb = 16;
    static readonly TimeSpan Linger = TimeSpan.FromMilliseconds(500);

    readonly Signal<bool> _scrollingX = Signal(false), _scrollingY = Signal(false), _hovering = Signal(false);
    readonly Signal<byte> _dragging = Signal((byte)0);
    readonly Signal<int> _parts = Signal(0);
    Ticker? _lingerX, _lingerY;
    Node _root, _viewport, _scrollbarX, _scrollbarY, _thumbX, _thumbY;
    ScrollState _last;
    Point _dragFrom, _dragScroll;

    /// <summary>The pointer that drags a scrollbar.</summary>
    byte _hand;

    /// <summary>Initializes a new instance of the <see cref="ScrollArea"/> class.</summary>
    /// <remarks>Make it where its parts are built, so it reads the <see cref="UI.ReadingDirection"/> there.</remarks>
    public ScrollArea() => Direction = ReadingDirection.Value;

    /// <summary>Gets or initializes which way the layout reads.</summary>
    /// <value>The reading direction; right to left, the start of a line is its right edge.</value>
    /// <remarks>By default it is the <see cref="UI.ReadingDirection"/> where the area is made.</remarks>
    public TextDirection Direction { get; init; }

    /// <summary>Gets or initializes how far the view must be from an edge before <see cref="IsAwayFrom"/> says it is.</summary>
    /// <value>The distance at each edge. The default is 0 at each.</value>
    public ScrollEdges EdgeThreshold { get; init; }

    /// <summary>Gets the view's offset, content and size, read as a signal.</summary>
    /// <value>The view's scroll state, or <c>default</c> until <see cref="Viewport"/> names the view.</value>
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

    /// <summary>Gets a value indicating whether its user is scrolling the area, either way, or did in the last half second, read as a signal.</summary>
    /// <value><see langword="true"/> if the area is scrolling; otherwise, <see langword="false"/>.</value>
    public bool IsScrolling => _scrollingX.Value || _scrollingY.Value;

    /// <summary>Gets a value indicating whether its user is scrolling the area across, or did in the last half second, read as a signal.</summary>
    /// <value><see langword="true"/> if the area is scrolling across; otherwise, <see langword="false"/>.</value>
    public bool IsScrollingX => _scrollingX.Value;

    /// <summary>Gets a value indicating whether its user is scrolling the area down, or did in the last half second, read as a signal.</summary>
    /// <value><see langword="true"/> if the area is scrolling down; otherwise, <see langword="false"/>.</value>
    public bool IsScrollingY => _scrollingY.Value;

    /// <summary>Gets a value indicating whether the pointer is over the area, read as a signal.</summary>
    /// <value><see langword="true"/> if the pointer is over the area; otherwise, <see langword="false"/>.</value>
    public bool IsHovering => _hovering.Value;

    /// <summary>Gets a value indicating whether the content is wider than the view, read as a signal.</summary>
    /// <value><see langword="true"/> if the content overflows across; otherwise, <see langword="false"/>.</value>
    public bool HasOverflowX => View.Range.Width > 0;

    /// <summary>Gets a value indicating whether the content is taller than the view, read as a signal.</summary>
    /// <value><see langword="true"/> if the content overflows down; otherwise, <see langword="false"/>.</value>
    public bool HasOverflowY => View.Range.Height > 0;

    /// <summary>Gets how far the view is from each edge of its content, read as a signal.</summary>
    /// <value>The distance from each edge: 0 on an axis it doesn't scroll, and within a pixel of an edge counted as at it.</value>
    public ScrollEdges Overflow
    {
        get
        {
            var v = View;
            var range = v.Range;
            float x = Snap(v.Offset.X - Least(v, down: false), range.Width), y = Snap(v.Offset.Y, range.Height);
            float xStart = Direction == TextDirection.RightToLeft ? range.Width - x : x;
            return new ScrollEdges(xStart, range.Width - xStart, y, range.Height - y);
        }
    }

    /// <summary>Tells whether the view is scrolled more than <see cref="EdgeThreshold"/> away from an edge, read as a signal.</summary>
    /// <param name="edge">The edge.</param>
    /// <returns><see langword="true"/> if the view is away from <paramref name="edge"/>; otherwise, <see langword="false"/>.</returns>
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

    /// <summary>Gets the size of the corner where the two scrollbars meet when the content overflows both ways, read as a signal.</summary>
    /// <value>As wide as the vertical scrollbar and as tall as the horizontal one, or zero unless the content overflows both ways.</value>
    /// <remarks>Shorten each scrollbar by it.</remarks>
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

    /// <summary>Makes a node the area: it holds the view and the scrollbars, and is Scrolling while either way scrolls.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.OnHover(h => _hovering.Set(h));
        node.State(NodeStates.Scrolling, () => IsScrolling);
        return node;
    }

    /// <summary>Makes a node the view that scrolls.</summary>
    /// <param name="node">The view.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Make it scroll the ways it should first (<c>OverflowYScroll()</c>, <c>OverflowXScroll()</c>, or
    /// <c>OverflowScroll()</c> for both); one that doesn't scroll is made to scroll down. It takes focus while its content
    /// overflows, so the keys scroll it, and draws no overlay scrollbars of the window's.
    /// </remarks>
    public Node Viewport(Node node)
    {
        _viewport = node;
        _parts.Set(_parts.Peek() + 1);
        if (!node.Style.Scrolls)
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

    /// <summary>Makes a node what the view scrolls over, laid out inside it: Scrolling as the view is.</summary>
    /// <param name="node">The content.</param>
    /// <returns>The node.</returns>
    public Node Content(Node node) => node.State(NodeStates.Scrolling, () => IsScrolling);

    /// <summary>Makes a node the scrollbar for one way, its track: place it over or beside the view as the design wants.</summary>
    /// <param name="node">The scrollbar.</param>
    /// <param name="orientation">The way it scrolls.</param>
    /// <param name="keepMounted">Whether it shows even while the content doesn't overflow that way.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A press on it jumps the thumb there and drags on, the wheel over it scrolls that way, and a press on it leaves
    /// focus where it is. At the end it would move past, the wheel goes on to what holds the area. On a phone or a tablet
    /// it only shows where the view is, and takes no finger. Assistive technology doesn't see it: the view, a scroll view
    /// to it, is what scrolls.
    /// </remarks>
    public Node Scrollbar(Node node, Orientation orientation = Orientation.Vertical, bool keepMounted = false)
    {
        bool down = orientation == Orientation.Vertical;
        if (_dragging.Peek() == (down ? 2 : 1))
        {
            EndDrag(_hand);
        }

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
            node.PartHidden(() => down ? !HasOverflowY : !HasOverflowX);
        }

        node.State(NodeStates.Scrolling, () => down ? IsScrollingY : IsScrollingX);
        node.OnMouseDown(e => TrackPress(e, down));
        node.OnPan(e => e.PointerId == _hand && DragTo(e.Position));
        node.OnMouseUp(e => EndDrag(e.PointerId));
        node.OnWheel(e => Wheel(e, down));
        return node;
    }

    /// <summary>Makes a node the thumb of a scrollbar, inside it: sized to how much of the content shows and moved along the track as the view scrolls.</summary>
    /// <param name="node">The thumb.</param>
    /// <param name="orientation">The way its scrollbar scrolls.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is never shorter than <see cref="MinThumb"/>. It is Dragging while dragged, and Scrolling as its scrollbar is.
    /// Letting a dragged thumb go ends Scrolling at once.
    /// </remarks>
    public Node Thumb(Node node, Orientation orientation = Orientation.Vertical)
    {
        bool down = orientation == Orientation.Vertical;
        if (down)
        {
            _thumbY = node;
            node.H(() => ThumbLength(true)).Transform(() => Transform.Translate(0, ThumbOffset(true)));
        }
        else
        {
            _thumbX = node;
            node.W(() => ThumbLength(false)).Transform(() => Transform.Translate(ThumbOffset(false), 0));
        }

        node.State(NodeStates.Scrolling | NodeStates.Dragging, () =>
            ((down ? IsScrollingY : IsScrollingX) ? NodeStates.Scrolling : 0)
            | (_dragging.Value == (down ? 2 : 1) ? NodeStates.Dragging : 0));
        node.OnMouseDown(e => ThumbPress(e, down));
        return node;
    }

    /// <summary>Makes a node the corner where the two scrollbars meet: sized to <see cref="CornerSize"/>, shown only while the content overflows both ways.</summary>
    /// <param name="node">The corner.</param>
    /// <returns>The node.</returns>
    public Node Corner(Node node)
    {
        node.AccessibilityHidden();
        node.PartHidden(() => !HasOverflowX || !HasOverflowY);
        node.Bind(() => CornerSize, static (n, size) => n.W(size.Width).H(size.Height));
        return node;
    }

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

    void ScrollTo(bool down, float offset)
    {
        var v = _viewport.ScrollOffset;
        var view = _viewport.Peek();
        float least = Least(view, down);
        offset = Math.Clamp(offset, least, least + (down ? view.Range.Height : view.Range.Width));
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
        float at = down ? view.Offset.Y : view.Offset.X, least = Least(view, down);
        if (delta > 0 ? at <= least : at >= least + (down ? view.Range.Height : view.Range.Width))
        {
            return false;
        }

        ScrollTo(down, at - delta);
        return true;
    }

    void ThumbPress(MouseDownEvent e, bool down)
    {
        if (!Takes(e))
        {
            return;
        }

        StartDrag(e, down);
    }

    void TrackPress(MouseDownEvent e, bool down)
    {
        if (!Takes(e))
        {
            return;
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
        var at = track.ToLocal(e.Position);
        ref readonly var st = ref track.Style;
        ref readonly var tst = ref thumb.Style;
        float start = down
            ? st.BorderWidths.Top + st.Padding.Top + tst.Margin.Top
            : st.BorderWidths.Left + st.Padding.Left + tst.Margin.Left;
        float length = ThumbLengthNow(down);
        float pointer = down ? at.Y : at.X;
        var view = _viewport.Peek();
        ScrollTo(down, Least(view, down) + (pointer - start - length / 2) / maxOffset * (down ? view.Range.Height : view.Range.Width));
        StartDrag(e, down);
    }

    /// <summary>Whether a press takes a scrollbar: not while another pointer has one, nor a finger's where fingers scroll the view itself.</summary>
    bool Takes(in MouseDownEvent e) =>
        e.Button == MouseButton.Left && _viewport.IsAlive && !IsHeld
        && !(e.Pointer == PointerKind.Touch && PlatformConventions.Current.Platform is PlatformKind.IOS or PlatformKind.Android);

    /// <summary>Whether a pointer has a scrollbar that is there: one taken away doesn't hear its pointer lift.</summary>
    bool IsHeld => _dragging.Peek() is var axis and not 0 && (axis == 2 ? _scrollbarY : _scrollbarX).IsAlive;

    void StartDrag(in MouseDownEvent e, bool down)
    {
        _hand = e.PointerId;
        _dragFrom = e.Position;
        _dragScroll = _viewport.Peek().Offset;
        _dragging.Set(down ? (byte)2 : (byte)1);
    }

    bool DragTo(Point at)
    {
        byte axis = _dragging.Peek();
        if (axis == 0 || !_viewport.IsAlive)
        {
            return false;
        }

        bool down = axis == 2;
        var track = down ? _scrollbarY : _scrollbarX;
        float maxOffset = MaxThumbOffset(down);
        if (maxOffset <= 0 || !track.IsAlive)
        {
            return true;
        }

        var range = _viewport.Peek().Range;
        var from = track.ToLocal(_dragFrom);
        at = track.ToLocal(at);
        float delta = down ? at.Y - from.Y : at.X - from.X;
        ScrollTo(down, (down ? _dragScroll.Y : _dragScroll.X) + delta / maxOffset * (down ? range.Height : range.Width));
        return true;
    }

    void EndDrag(byte pointer)
    {
        byte axis = _dragging.Peek();
        if (axis == 0 || pointer != _hand)
        {
            return;
        }

        _dragging.Set(0);
        if (axis == 2) { _lingerY?.Stop(); _scrollingY.Set(false); }
        else { _lingerX?.Stop(); _scrollingX.Set(false); }
    }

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

    float ThumbLengthNow(bool down) => Length(_viewport.Peek(), Track(down, track: false), down);
    float MaxThumbOffset(bool down) => Track(down, track: false) - ThumbLengthNow(down);

    /// <summary>The view's least offset one way: its left or top end. Read from right to left, it starts at 0 on its right.</summary>
    static float Least(ScrollState view, bool down) => !down && view.RightToLeft ? -view.Range.Width : 0;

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
    internal static ScrollState Peek(this Node view)
    {
        using var _ = UntrackScope();
        return view.ScrollState();
    }
}
