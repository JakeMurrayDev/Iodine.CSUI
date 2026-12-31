using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>
    /// All interactive nodes under the point, outermost first, where the last repaint drew them: the
    /// hitboxes it left. Rows scrolled out of view, or drawn by an earlier repaint only, left none.
    /// A node freed since is still listed; callers check each node as they reach it, since a handler
    /// can free nodes further along the path.
    /// </summary>
    void HitTest(Point p, List<(int Id, int Gen)> path) => HitTest(p, path, _lastScale);

    /// <summary>
    /// The same for what isn't a press, such as the wheel or something dropped: it goes through a bar that only keeps presses, to
    /// what lies under it.
    /// </summary>
    void HitTestPastBars(Point p, List<(int Id, int Gen)> path) => HitTest(p, path, _lastScale, pastBars: true);

    /// <summary>Gets what a press at a point does: drag the window, where the topmost node there was made with <see cref="Node.WindowDrag(bool)"/>, or go to the content.</summary>
    /// <param name="point">The point, in logical pixels from the window's top-left corner.</param>
    /// <returns><see cref="WindowRegion.Drag"/> if a press there drags the window; otherwise, <see cref="WindowRegion.Client"/>.</returns>
    /// <remarks>
    /// It reads what the last frame drew, as the pointer does: the topmost node the frame left a hitbox for decides, so a
    /// button inside a title bar, or an overlay over it, keeps its presses. The window answers its host's hit test with
    /// it once a node drags the window.
    /// </remarks>
    public WindowRegion RegionAt(Point point)
    {
        if (!_store.HasWindowDrag || _disposed)
        {
            return WindowRegion.Client;
        }

        var hits = _hits;
        for (int i = _hitCount - 1; i >= 0; i--)
        {
            if (!hits[i].Bar && Hit(hits[i], point, _lastScale))
            {
                int id = hits[i].Id;
                return _store.Tree.IsLive(id, hits[i].Gen) && _store.IsWindowDrag(id) && !_store.IsDisabled(id)
                    ? WindowRegion.Drag : WindowRegion.Client;
            }
        }

        return WindowRegion.Client;
    }

    Node At(List<(int Id, int Gen)> list, int i) { var (id, gen) = list[i]; return new Node(_store, id, gen); }

    /// <summary>
    /// The path is the topmost hitbox under the point (the last painted) and those of its ancestors under it: a
    /// sibling or an overlay drawn over a node keeps the pointer from it.
    /// </summary>
    void HitTest(Point p, List<(int Id, int Gen)> path, float scale, bool pastBars = false)
    {
        path.Clear();
        var hits = _hits;
        int layer = 0;
        Node reach = default;
        if (_store.HasModals)
        {
            layer = _store.ModalLayer(_root.Id, ModalMode.BlockPointer, out reach);
        }

        int top = -1;
        for (int i = _hitCount - 1; i >= 0; i--)
        {
            if (Hit(hits[i], p, scale) && !(hits[i].Bar && (pastBars || !IsSeen(in hits[i]))) && (layer == 0 || hits[i].Blocks || Reaches(in hits[i], layer, reach) != 0)) { top = i; break; }
        }

        if (top < 0)
        {
            return;
        }

        if (layer != 0 && hits[top].Blocks)
        {
            path.Add((hits[top].Id, hits[top].Gen));
            return;
        }

        var tree = _store.Tree;
        int topId = hits[top].Id;
        bool alive = tree.IsLive(topId, hits[top].Gen);
        int stop = layer == 0 ? 0 : Reaches(in hits[top], layer, reach);
        for (int i = 0; i < top; i++)
        {
            if (!Hit(hits[i], p, scale))
            {
                continue;
            }

            var (id, gen) = (hits[i].Id, hits[i].Gen);
            if (!alive) { if (layer == 0 || Reaches(in hits[i], layer, reach) != 0) { path.Add((id, gen)); } continue; }
            if (!tree.IsLive(id, gen))
            {
                continue;
            }

            for (int a = topId == stop ? 0 : tree.Parent(topId); a != 0; a = a == stop ? 0 : tree.Parent(a))
            {
                if (a == id) { path.Add((id, gen)); break; }
            }
        }
        path.Add((topId, hits[top].Gen));
    }

    /// <summary>
    /// The modal layer that kept the last hit test from what is under the pointer, if one did: the test hit nothing
    /// (a window is covered by its root, so only a layer leaves it empty) and a layer holds the pointer. Worked out
    /// when asked rather than kept, so the window stays the size it was.
    /// </summary>
    Node Blocked() => _path.Count == 0 && _store.HasModals
        && _store.ModalLayer(_root.Id, ModalMode.BlockPointer, out _) is var layer and not 0 ? _store.NodeOf(layer) : default;

    /// <summary>Whether what left a hitbox shows at all: its opacity, or that of something around it, can have changed without a repaint.</summary>
    bool IsSeen(in Hitbox h)
    {
        for (int n = _store.Tree.IsLive(h.Id, h.Gen) ? h.Id : 0; n != 0; n = _store.Tree.Parent(n))
        {
            if ((_store.Ui[n].Flags & UiFlags.Effects) != 0 && _store.EffectsOf(n).Opacity < 0.01f)
            {
                return false;
            }
        }

        return true;
    }

    int Reaches(in Hitbox h, int layer, Node reach)
    {
        if (!_store.Tree.IsLive(h.Id, h.Gen))
        {
            return 0;
        }

        if (_store.Within(h.Id, layer))
        {
            return layer;
        }

        if (reach.IsAlive && _store.Within(h.Id, reach.Id))
        {
            return reach.Id;
        }

        return _store.OverModalAround(h.Id);
    }

    /// <summary>A modal layer came on or went off: what the pointer is over is worked out again.</summary>
    internal void ModalChanged()
    {
        _hoverStale = true;
        _windowHost?.RequestFrame();
    }

    /// <summary>A finger landed. It hovers nothing itself, and what the mouse was left on stops being hovered.</summary>
    void StopHover()
    {
        if (_mouse.X < 0 && _hovered.Count == 0)
        {
            return;
        }

        _mouse = new Point(-1, -1);
        UpdateHover(fireHandlers: true);
    }

    void UpdateHover(bool fireHandlers)
    {
        HitTest(_mouse, _path);
        _hoverMouse = _mouse;
        var tree = _store.Tree;
        for (int i = 0; i < _path.Count; i++)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            if ((_store.Ui[n.Id].Flags & UiFlags.Hovered) != 0)
            {
                continue;
            }

            _store.Ui[n.Id].Flags |= UiFlags.Hovered;
            _store.SetState(n.Id, NodeStates.Hover, true);
            if (tree.StyleOf(n.Id).HoverBackground.HasValue)
            {
                _store.InvalidateBox(n.Id);
            }
        }
        for (int i = 0; i < _hovered.Count; i++)
        {
            var n = At(_hovered, i);
            if (!n.IsAlive)
            {
                continue;
            }
            if ((_store.Ui[n.Id].Flags & UiFlags.Hovered) == 0 || _path.Contains((n.Id, n.Gen)))
            {
                continue;
            }

            _store.Ui[n.Id].Flags &= ~UiFlags.Hovered;
            _store.SetState(n.Id, NodeStates.Hover, false);
            if (tree.StyleOf(n.Id).HoverBackground.HasValue)
            {
                _store.InvalidateBox(n.Id);
            }
        }
        (_hovered, _hoveredSpare) = (_hoveredSpare, _hovered);
        _hovered.Clear();
        _hovered.AddRange(_path);
        if (fireHandlers)
        {
            TellHover();
        }
        else
        {
            _hoverRecheck = true;
        }

        UpdateCursor();
    }

    /// <summary>
    /// Tells hover handlers what the pointer came onto and left since they were last told: on a move, and after a frame
    /// that found the pointer over other nodes without moving, as when a node is built or slides under it.
    /// </summary>
    void TellHover()
    {
        for (int i = 0; i < _hovered.Count; i++)
        {
            var n = At(_hovered, i);
            if (!n.IsAlive || _hoverTold.Contains(_hovered[i]) || _store.HoverHandler(n.Id) is not { } enter || _store.IsDisabled(n.Id))
            {
                continue;
            }

            _hoverTold.Add(_hovered[i]);
            _handlerNode = n;
            enter(true);
        }

        for (int i = _hoverTold.Count - 1; i >= 0; i--)
        {
            if (i >= _hoverTold.Count)
            {
                continue;
            }

            var told = _hoverTold[i];
            if (_hovered.Contains(told))
            {
                continue;
            }

            _hoverTold.RemoveAt(i);
            var n = new Node(_store, told.Id, told.Gen);
            if (n.IsAlive && _store.HoverHandler(n.Id) is { } leave && !_store.IsDisabled(n.Id))
            {
                _handlerNode = n;
                leave(false);
            }
        }
    }

    /// <summary>After a frame: hover handlers hear what the pointer is over now, if that changed while it stood still.</summary>
    void TellHoverLate()
    {
        _hoverRecheck = false;
        if (_mouse.X < 0 || HoverWaits || !HoverUntold())
        {
            return;
        }

        using var _ = Reactive.BatchScope();
        try { TellHover(); }
        catch (Exception error)
        {
            if (!Routed(error))
            {
                throw;
            }
        }

        _windowHost?.RequestFrame();
    }

    bool HoverUntold()
    {
        for (int i = 0; i < _hoverTold.Count; i++)
        {
            if (!_hovered.Contains(_hoverTold[i]))
            {
                return true;
            }
        }

        for (int i = 0; i < _hovered.Count; i++)
        {
            var n = At(_hovered, i);
            if (n.IsAlive && !_hoverTold.Contains(_hovered[i]) && _store.HoverHandler(n.Id) is not null && !_store.IsDisabled(n.Id))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The pointer's shape: from the node holding the pointer while a press is held (so dragging a selection
    /// out of a field keeps the I-beam), else from the innermost node under it. The first node, going outward,
    /// that sets a cursor or is a text field decides; with none, the arrow.
    /// </summary>
    void UpdateCursor()
    {
        if (_windowHost == null)
        {
            return;
        }

        var cursor = _dndActive ? CursorStyle.Grabbing : CursorStyle.Auto;
        if (_dndActive) { }
        else if (HeldNode is { IsAlive: true } held)
        {
            var tree = _store.Tree;
            for (int id = held.Id; id != 0 && cursor == CursorStyle.Auto; id = id == _root.Id ? 0 : tree.Parent(id))
            {
                cursor = CursorOf(id);
            }
        }
        else
        {
            for (int i = _hovered.Count - 1; i >= 0 && cursor == CursorStyle.Auto; i--)
            {
                if (_store.Tree.IsLive(_hovered[i].Id, _hovered[i].Gen))
                {
                    cursor = CursorOf(_hovered[i].Id);
                }
            }
        }

        if (cursor == CursorStyle.Auto)
        {
            cursor = CursorStyle.Arrow;
        }

        if (cursor == _cursor)
        {
            return;
        }

        _cursor = cursor;
        _windowHost.SetCursor(cursor);
    }

    CursorStyle CursorOf(int id)
    {
        var c = _store.Tree.StyleOf(id).Cursor;
        if (c != CursorStyle.Auto)
        {
            return c;
        }

        return (_store.Ui[id].Flags & (UiFlags.Editor | UiFlags.Selectable)) != 0 ? CursorStyle.Text : CursorStyle.Auto;
    }

    /// <summary>
    /// Whether text input has yet to follow the focus, or what the field there takes. A frame brings it up to date once it has
    /// painted, as only then is it known where the field shows. For a host that edits text itself it does so before: that host
    /// draws the caret in the field it follows, and the framework in any other.
    /// </summary>
    bool TextInputStale => !_textInputSynced || _textInputVersion != _store.TextInputVersion;

    /// <summary>
    /// Text input (and an input method's composition window) is on only while what has focus takes text: a
    /// field, or a node in the focus path with a text handler. Elsewhere keys arrive as keys alone, so an
    /// input method doesn't open over shortcuts.
    /// </summary>
    void UpdateTextInput()
    {
        if (_windowHost == null)
        {
            return;
        }
        _textInputSynced = !NeedsLayout;
        if (!_textInputSynced)
        {
            return;
        }

        _textInputVersion = _store.TextInputVersion;
        if (_windowHost.EditsText)
        {
            FollowText();
            return;
        }

        var focused = Focused;
        int target = focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Editor) != 0
            ? _store.EditorRef(focused.Id).ReadOnly || _store.IsDisabled(focused.Id) ? 0 : focused.Id
            : TextTaker(focused);

        _textInputTarget = target;
        if (target == 0)
        {
            _windowHost.StopTextInput();
            return;
        }
        _imeArea = _store.PlaceOf(target).Drawn;
        _imeCursor = 0;
        bool editor = (_store.Ui[target].Flags & UiFlags.Editor) != 0, secret = editor && _store.EditorRef(target).Secret != null;
        _textInputKind = secret ? TextInputKind.Password : TextInputKind.Text;
        _textInputTraits = editor ? _store.EditorRef(target).Traits.Resolved(secret) : default;
        _windowHost.StartTextInput(new TextInputArea(_imeArea, 0, _textInputKind) { Traits = _textInputTraits });
        if ((_store.Ui[target].Flags & UiFlags.Editor) != 0)
        {
            _repaint = true;
        }
    }
}
