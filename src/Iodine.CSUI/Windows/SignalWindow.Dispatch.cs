using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>Delivers input to the window.</summary>
    /// <param name="e">The event.</param>
    /// <returns><see langword="true"/> if anything took the event: a key or text handler that returned
    /// <see langword="true"/>, a field, Tab moving focus, or a pointer event over an interactive node; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>
    /// Handlers run inside one reactive batch. An app can give keys nobody took to its own shortcuts.
    /// </remarks>
    public bool Dispatch(InputEvent e)
    {
        if (_disposed)
        {
            return false;
        }

        using var _ = Reactive.BatchScope();
        _handlerNode = default;
        IdleTrim.Touch();
        _focus.Settle();

        try { return DispatchEvent(e); }
        catch (Exception error)
        {
            if (!Routed(error))
            {
                throw;
            }

            return true;
        }
    }

    /// <summary>Whether a boundary around the node whose handler threw took the error.</summary>
    bool Routed(Exception error)
    {
        var from = _handlerNode;
        _handlerNode = default;
        return _store.RouteHandlerError(from, error);
    }

    /// <summary>The node whose handler runs now, for routing its error to a boundary.</summary>
    Node _handlerNode;

    /// <summary>The node whose handler runs now, for a handler shared by many nodes.</summary>
    internal Node HandlerNode => _handlerNode;

    /// <summary>The innermost node under the pointer while a press is dispatched, for a handler on a node that holds many.</summary>
    internal Node PressTarget => _path.Count > 0 ? At(_path, _path.Count - 1) : default;

    bool DispatchEvent(InputEvent e)
    {
        if ((_inspecting || InspectorShortcut != null) && InspectorEvent(e))
        {
            return true;
        }
        if (e is MouseDownEvent or ScrollWheelEvent or WindowFocusEvent)
        {
            _barKey = Key.Unknown;
        }

        switch (e)
        {
            case MouseMoveEvent m:
                {
                    bool took = OnMouseMove(m);
                    if (_store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Move, m.Position, PathTarget(), default, m.Modifiers, m.Pointer) { BlockedBy = Blocked() });
                    }

                    return took;
                }
            case MouseDownEvent d:
                {
                    bool bar = false;
                    bool took = OnMouseDown(d, ref bar);
                    if (!bar && _store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Down, d.Position, PathTarget(), d.Button, d.Modifiers, d.Pointer) { BlockedBy = Blocked() });
                    }

                    return took;
                }
            case MouseUpEvent u:
                {
                    bool took = OnMouseUp(u);
                    if (_store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Up, u.Position, PathTarget(), u.Button, u.Modifiers, u.Pointer) { BlockedBy = Blocked() });
                    }

                    return took;
                }
            case ScrollWheelEvent s: return OnScroll(s);
            case PinchEvent p: return OnPinch(p);
            case KeyDownEvent k:
                {
                    bool held = k.IsRepeat && k.Key == _barKey;
                    _barKey = Key.Unknown;
                    bool took = OnKeyDown(k);
                    if (!took && (held || !k.IsRepeat) && k is { Key: Key.AltLeft, Modifiers: Modifiers.Alt } or { Key: Key.F10, Modifiers: Modifiers.None })
                    {
                        _barKey = k.Key;
                    }

                    return took;
                }
            case KeyUpEvent k:
                {
                    bool alone = k.Key == _barKey && k.Key != Key.Unknown;
                    _barKey = Key.Unknown;
                    if (OnKeyUp(k))
                    {
                        return true;
                    }

                    if (!alone || EnterMenuBar is not { } enter)
                    {
                        return false;
                    }

                    enter();
                    return true;
                }
            case TextInputEvent t: return OnTextInput(t);
            case CompositionEvent c: return OnComposition(c);
            case PointerLeaveEvent:
                {
                    bool took = OnPointerLeave();
                    if (_store.HasWindowPointers)
                    {
                        WindowPointer(new WindowPointerEvent(PointerPhase.Leave, new Point(-1, -1), default));
                    }

                    return took;
                }
            case WindowFocusEvent f: return OnWindowFocus(f);
            case FileDropEvent f: return OnFileDrop(f);
            case TextDropEvent t: return OnTextDrop(t);
            case DropHoverEvent h: return OnDropHover(h);
            default: return false;
        }
    }

    /// <summary>The key that enters the menu bar when it comes up, if nothing else happens first: Alt or F10 that nothing took, held however long.</summary>
    Key _barKey;

    /// <summary>
    /// What gives the keyboard to a menu bar the OS draws in the window, which is Windows's, or null without one. The
    /// window calls it for Alt or F10 pressed alone, since SDL takes every key before Windows can. It is the left Alt: the
    /// right one is AltGr on many keyboards, and SDL reports both as Alt.
    /// </summary>
    internal Action? EnterMenuBar { get; set; }

    Node PathTarget()
    {
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            if (At(_path, i) is { IsAlive: true } n)
            {
                return n;
            }
        }

        return default;
    }

    void WindowPointer(in WindowPointerEvent e) => _store.WindowPointer(this, e);

    internal bool Holds(int id) => Contains(id);

    internal void RunWindowHandler(Node node, Action<WindowPointerEvent> handler, in WindowPointerEvent e)
    {
        _handlerNode = node;
        handler(e);
    }

    internal void RunWindowFocus(Node node, Action<Node> handler, Node now)
    {
        var was = _handlerNode;
        _handlerNode = node;
        handler(now);
        _handlerNode = was;
    }

    internal void RunWindowActive(Node node, Action<bool> handler, bool active)
    {
        var was = _handlerNode;
        _handlerNode = node;
        handler(active);
        _handlerNode = was;
    }

    internal bool RunWindowKey(Node node, Func<KeyDownEvent, bool> handler, in KeyDownEvent k)
    {
        _handlerNode = node;
        return handler(k);
    }

    bool OnPointerLeave()
    {
        bool hovering = _hovered.Count > 0;
        _mouse = new Point(-1, -1);
        UpdateHover(fireHandlers: true);
        return hovering;
    }

    bool OnWindowFocus(in WindowFocusEvent f)
    {
        if (!f.Focused)
        {
            ShowAccessKeys(false);
        }

        if (f.Focused && _menuBar != null)
        {
            NativeMenus.Activated(this);
        }

        bool changed = IsWindowFocused != f.Focused;
        IsWindowFocused = f.Focused;
        if (changed && _store.HasWindowActive)
        {
            _store.WindowActive(this, f.Focused);
        }
        if (Focused.IsAlive && (_store.Ui[Focused.Id].Flags & UiFlags.Editor) != 0) { _repaint = true; ResetBlink(); }
        if (!f.Focused)
        {
            _spaceHeld = default;
            AbandonPress(_mouse, Modifiers.None);
            ClearPressed();
        }

        return false;
    }

    bool OnMouseMove(in MouseMoveEvent m)
    {
        _mouse = m.Position;
        if (BarMouseMove(m))
        {
            return true;
        }

        if (_contest is not { Owner.Kind: DragKind.Scroll or DragKind.Source })
        {
            UpdateHover(fireHandlers: true);
        }

        if (DragMoved(m))
        {
            return true;
        }

        if (_capture.IsAlive)
        {
            int id = _capture.Id;
            var flags = _store.Ui[id].Flags;
            if ((flags & UiFlags.Editor) != 0) { _store.EditorPointerMove(id, m.Position); ResetBlink(); }
            else if ((flags & UiFlags.Selectable) != 0)
            {
                _store.SelectablePointerMove(id, m.Position);
            }

            if (_capture.IsAlive && MouseMoveHandler(id) is { } captured && !_store.IsDisabled(id)) { _handlerNode = _capture; captured(m with { LocalPosition = LocalAt(id, m.Position) }); }
            return true;
        }
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive || MouseMoveHandler(n.Id) is not { } move || _store.IsDisabled(n.Id))
            {
                continue;
            }

            _handlerNode = n;
            move(m with { LocalPosition = LocalAt(n.Id, m.Position) });
            return true;
        }
        return _path.Count > 0;
    }

    /// <summary>A point in the window from the top-left corner of a node, before the transforms on it and around it.</summary>
    Point LocalAt(int id, Point window) => _store.PlaceOf(id).ToLocal(window);

    Action<MouseMoveEvent>? MouseMoveHandler(int id)
    {
        ref var h = ref _store.InputOf(id);
        return Unsafe.IsNullRef(ref h) ? null : h.MouseMove;
    }

    bool OnMouseDown(in MouseDownEvent d, ref bool bar)
    {
        _mouse = d.Position;
        _focus.FromKeyboard = false;
        AbandonPress(d.Position, d.Modifiers);
        if (BarMouseDown(d)) { bar = true; return true; }
        HitTest(d.Position, _path);
        _downPath.Clear();
        foreach (var (id, gen) in _path)
        {
            if (_store.Tree.IsLive(id, gen) && !_store.IsDisabled(id))
            {
                _downPath.Add((id, gen));
            }
        }

        _downClicks = Math.Max(1, d.ClickCount);
        _downButton = d.Button;
        if (d.Button == MouseButton.Left)
        {
            Node focus = default;
            bool keep = false;
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                var n = At(_path, i);
                if (!n.IsAlive)
                {
                    continue;
                }

                var flags = _store.Ui[n.Id].Flags;
                if ((flags & UiFlags.KeepsFocus) != 0) { keep = true; break; }
                if ((flags & UiFlags.Focusable) != 0) { focus = n; break; }
            }
            if (!keep)
            {
                SetFocus(focus);
            }
            ClearPressed();
            foreach (var (id, gen) in _path)
            {
                if (_store.Tree.IsLive(id, gen) && (_store.Ui[id].Flags & UiFlags.StateStyled) != 0 && !_store.IsDisabled(id))
                {
                    _store.SetState(id, NodeStates.Active, true);
                    _pressed.Add((id, gen));
                }
            }
            _capture = default;
            for (int i = _path.Count - 1; i >= 0; i--)
            {
                var n = At(_path, i);
                if (!n.IsAlive || _store.IsDisabled(n.Id))
                {
                    continue;
                }

                if ((_store.Ui[n.Id].Flags & UiFlags.Editor) != 0)
                {
                    _capture = n;
                    _store.EditorPointerDown(n.Id, d.Position, d.ClickCount, extend: (d.Modifiers & Modifiers.Shift) != 0);
                    ResetBlink();
                    break;
                }
                if ((_store.Ui[n.Id].Flags & UiFlags.Selectable) != 0)
                {
                    if (focus.IsAlive && focus != n)
                    {
                        continue;
                    }

                    _capture = n;
                    _store.SelectablePointerDown(n.Id, d.Position, d.ClickCount, extend: (d.Modifiers & Modifiers.Shift) != 0);
                    break;
                }
                if (MouseMoveHandler(n.Id) != null) { _capture = n; break; }
            }
        }
        Contend(d);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (n.IsAlive && _store.MouseDownHandler(n.Id) is { } down && !_store.IsDisabled(n.Id)) { _handlerNode = n; down(d with { LocalPosition = LocalAt(n.Id, d.Position) }); }
        }
        return _path.Count > 0;
    }

    bool OnMouseUp(in MouseUpEvent u)
    {
        _mouse = u.Position;
        Contender drag = default;
        List<Exception>? errors = null;
        bool pressed = u.Button == _downButton;
        if (pressed)
        {
            if (_contest is { } c)
            {
                drag = c.Owner;
                c.Sample(Now, u.Position);
                c.Clear();
            }

            _downButton = NoButton;
            Released(u, ref errors);
        }

        bool took = true;
        try { took = LetGo(u, drag, pressed); }
        catch (Exception error) when (errors != null)
        {
            if (!Routed(error))
            {
                errors.Add(error);
            }
        }

        Rethrow(errors);
        return took;
    }

    /// <summary>What a button coming up does once the nodes it pressed have heard it: end a drag, or click.</summary>
    bool LetGo(in MouseUpEvent u, in Contender drag, bool pressed)
    {
        if (u.Button == MouseButton.Left)
        {
            ClearPressed();
        }

        if (drag.Kind != DragKind.None)
        {
            _capture = default;
            _downPath.Clear();
            UpdateCursor();
        }

        if (u.Button == MouseButton.Left && (BarMouseUp() || DragReleased(drag, u)))
        {
            _capture = default;
            _downPath.Clear();
            UpdateCursor();
            return true;
        }
        if (u.Button == MouseButton.Left)
        {
            if (_capture.IsAlive)
            {
                ReleaseTextDrag(_capture.Id);
            }

            bool held = _capture.IsAlive;
            _capture = default;
            if (held)
            {
                UpdateCursor();
            }
        }
        HitTest(u.Position, _path);
        for (int i = _path.Count - 1; i >= 0; i--)
        {
            var n = At(_path, i);
            if (!n.IsAlive)
            {
                continue;
            }

            var click = _store.Clicks[n.Id];
            if (click != null && pressed && u.Button == MouseButton.Left && _downClicks > 0 && _downPath.Contains((n.Id, n.Gen)) && !_store.IsDisabled(n.Id))
            {
                _handlerNode = n;
                click(new ClickEvent(u.Position, u.Button, u.Modifiers, _downClicks, u.Pointer) { LocalPosition = LocalAt(n.Id, u.Position) });
                break;
            }
        }
        return _path.Count > 0;
    }

    /// <summary>
    /// The button that pressed comes up: the nodes the press went through hear it, innermost first, wherever the
    /// pointer is now. One disabled since still hears it, so a drag it began can end.
    /// </summary>
    void Released(in MouseUpEvent u, ref List<Exception>? errors)
    {
        for (int i = _downPath.Count - 1; i >= 0; i--)
        {
            if (i < _downPath.Count)
            {
                PressEnded(At(_downPath, i), u, ref errors);
            }
        }
    }

    /// <summary>
    /// Tell a node that a press on it ended. An error is kept from the nodes still to be told: it goes to the boundary
    /// around the node, or with <paramref name="errors"/> to <see cref="Rethrow"/>. Nothing is clicked after one.
    /// </summary>
    void PressEnded(Node n, in MouseUpEvent u, ref List<Exception>? errors)
    {
        if (!n.IsAlive || _store.MouseUpHandler(n.Id) is not { } up)
        {
            return;
        }

        _handlerNode = n;
        try { up(u with { LocalPosition = LocalAt(n.Id, u.Position) }); }
        catch (Exception error)
        {
            _downClicks = 0;
            if (!Routed(error))
            {
                (errors ??= new()).Add(error);
            }
        }
    }

    void Rethrow(List<Exception>? errors)
    {
        if (errors != null)
        {
            _handlerNode = default;
        }

        if (errors is [var only])
        {
            ExceptionDispatchInfo.Throw(only);
        }
        else if (errors != null)
        {
            throw new AggregateException("Iodine: more than one handler threw as a press ended.", errors);
        }
    }

    /// <summary>End a drag selecting text in a field or selectable text.</summary>
    void ReleaseTextDrag(int id)
    {
        var flags = _store.Ui[id].Flags;
        if ((flags & UiFlags.Editor) != 0)
        {
            _store.EditorPointerUp(id);
        }
        else if ((flags & UiFlags.Selectable) != 0)
        {
            _store.SelectablePointerUp(id);
        }
    }

    bool OnKeyDown(in KeyDownEvent k)
    {
        if (!k.Key.IsModifier())
        {
            _focus.FromKeyboard = true;
        }
        else if (k.Key is Key.AltLeft or Key.AltRight)
        {
            ShowAccessKeys(true);
        }

        if (_dndActive && k.Key == Key.Escape)
        {
            CancelDrag();
            return true;
        }
        var focused = Focused;
        if (focused.IsAlive && _store.IsDisabled(focused.Id))
        {
            focused = default;
        }

        if (focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Editor) != 0 && _store.EditorKeyDown(focused.Id, k, Clipboard))
        {
            ResetBlink();
            return true;
        }
        if (focused.IsAlive && (_store.Ui[focused.Id].Flags & UiFlags.Selectable) != 0 && _store.SelectableKeyDown(focused.Id, k, Clipboard))
        {
            return true;
        }
        if (MatchBindings(k))
        {
            return true;
        }

        if (Bubble(k, static h => h.KeyDown))
        {
            return true;
        }
        if (_store.WindowKey(this, k))
        {
            return true;
        }
        focused = Focused;
        if (focused.IsAlive && TakesActivation(focused.Id, k.Key, k.Modifiers))
        {
            if (k.IsRepeat)
            {
                return true;
            }

            if (k.Key == Key.Enter || PressesOnKeyDown(focused.Id))
            {
                Press(focused);
            }
            else
            {
                HoldSpace(focused);
            }

            return true;
        }
        if (k.Key == Key.Tab && (k.Modifiers & ~Modifiers.Shift) == 0)
        {
            _focus.MoveByTab(backward: (k.Modifiers & Modifiers.Shift) != 0);
            return true;
        }

        if (k.Modifiers == Modifiers.None && k.Key is Key.Enter or Key.Escape
            && _store.DialogButtonIn(DialogScope(), k.Key == Key.Enter ? DialogButtonRole.Default : DialogButtonRole.Cancel) is var button and not 0)
        {
            if (!k.IsRepeat)
            {
                Press(_store.NodeOf(button));
            }

            return true;
        }

        if (k.Modifiers == Modifiers.Alt && PlatformConventions.Current.AccessKeys && AccessKeyChar(k.Key) is var letter and not '\0'
            && _store.AccessKeyIn(DialogScope(), letter) is var keyed and not 0)
        {
            var target = _store.NodeOf(keyed);
            if ((_store.Ui[keyed].Flags & UiFlags.Editor) != 0 || _store.Clicks[keyed] is null)
            {
                SetFocus(target);
            }
            else if (!k.IsRepeat)
            {
                Press(target);
            }

            return true;
        }

        return ScrollByKey(focused, k);
    }

    int DialogScope() =>
        _store.HasModals && _store.ModalLayer(_root.Id, ModalMode.TrapFocus, out _) is var layer and not 0 ? layer : _root.Id;

    static char AccessKeyChar(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (char)('A' + (key - Key.A)),
        >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
        _ => '\0',
    };

    static readonly ConditionalWeakTable<SignalWindow, Signal<bool>> s_accessKeysShown = new();

    /// <summary>
    /// Gets a value indicating whether access keys show: while Alt is held, where the platform uses access keys.
    /// </summary>
    /// <value><see langword="true"/> while access keys show; otherwise, <see langword="false"/>.</value>
    /// <remarks>Read in a binding, it follows the key, so a label can underline its access key only then.</remarks>
    public bool AccessKeysShown => s_accessKeysShown.GetValue(this, static _ => new Signal<bool>(false)).Value;

    void ShowAccessKeys(bool on)
    {
        if (s_accessKeysShown.TryGetValue(this, out var shown) && (!on || PlatformConventions.Current.AccessKeys))
        {
            shown.Value = on;
        }
    }

    bool OnKeyUp(in KeyUpEvent k)
    {
        if (k.Key is Key.AltLeft or Key.AltRight)
        {
            ShowAccessKeys(false);
        }

        if (k.Key == Key.Space && _spaceHeld != default)
        {
            var n = _spaceHeld;
            ReleaseSpace();
            if (n.IsAlive && n == Focused && TakesActivation(n.Id, Key.Space, Modifiers.None))
            {
                Press(n);
            }

            return true;
        }
        return Bubble(k, static h => h.KeyUp);
    }

    bool PressesOnKeyDown(int id)
    {
        ref var input = ref _store.InputOf(id);
        return !Unsafe.IsNullRef(ref input) && input.PressOnKeyDown;
    }

    bool TakesActivation(int id, Key key, Modifiers modifiers) =>
        key is Key.Enter or Key.Space && modifiers == Modifiers.None
        && (_store.Ui[id].Flags & (key == Key.Enter ? UiFlags.Editor | UiFlags.NoEnterActivation : UiFlags.Editor)) == 0
        && _store.Clicks[id] != null && !_store.IsDisabled(id)
        && (key == Key.Enter || _store.AccessOf(id)?.Role != Role.Link);

    /// <summary>Click <paramref name="node"/> at its centre with the primary button, as a key or an assistive technology presses it.</summary>
    internal void Press(Node node)
    {
        if (_store.Clicks[node.Id] is not { } click)
        {
            return;
        }

        ref readonly var box = ref _store.Tree.Box(node.Id);
        var centre = new Point(box.Width / 2, box.Height / 2);
        _handlerNode = node;
        click(new ClickEvent(node.ToWindow(centre), MouseButton.Left, Pointer: PointerKind.Keyboard) { LocalPosition = centre });
    }

    Node _spaceHeld;

    void HoldSpace(Node n)
    {
        ReleaseSpace();
        _spaceHeld = n;
        if ((_store.Ui[n.Id].Flags & UiFlags.StateStyled) == 0)
        {
            return;
        }

        _store.SetState(n.Id, NodeStates.Active, true);
        _pressed.Add((n.Id, n.Gen));
    }

    void ReleaseSpace()
    {
        var n = _spaceHeld;
        _spaceHeld = default;
        if (!_pressed.Remove((n.Id, n.Gen)) || !n.IsAlive)
        {
            return;
        }

        _store.SetState(n.Id, NodeStates.Active, false);
    }

    bool OnTextInput(in TextInputEvent t)
    {
        var focused = Focused;
        if (Types(focused, in t))
        {
            return true;
        }

        if (Bubble(t, static h => h.TextInput))
        {
            return true;
        }

        var now = Focused;
        return now != focused && Types(now, in t);
    }

    bool Types(Node editor, in TextInputEvent t)
    {
        if (editor.IsAlive && (_store.Ui[editor.Id].Flags & UiFlags.Editor) != 0 && !_store.IsDisabled(editor.Id) && _store.EditorTextInput(editor.Id, t))
        {
            ResetBlink();
            return true;
        }

        return false;
    }

    /// <summary>The input method's text in progress goes to the focused editor, shown in place.</summary>
    bool OnComposition(in CompositionEvent c)
    {
        var focused = Focused;
        if (!focused.IsAlive || (_store.Ui[focused.Id].Flags & UiFlags.Editor) == 0 || _store.IsDisabled(focused.Id))
        {
            return false;
        }

        ResetBlink();
        return _store.EditorComposition(focused.Id, c);
    }

    /// <summary>
    /// Offer a keyboard event to the focused node, then each ancestor up to the root, until a handler
    /// returns true. With nothing focused, only the root is asked. A handler may free nodes, so the next
    /// one up is taken before it runs and checked after.
    /// </summary>
    bool Bubble<T>(T e, Func<InputHandlers, Func<T, bool>?> pick)
    {
        var tree = _store.Tree;
        var n = Focused.IsAlive ? Focused : _root;
        while (n.IsAlive)
        {
            int p = n.Id == _root.Id ? 0 : tree.Parent(n.Id);
            var up = p != 0 ? _store.NodeOf(p) : default;
            ref var h = ref _store.InputOf(n.Id);
            if (!Unsafe.IsNullRef(ref h) && pick(h) is { } handler && !_store.IsDisabled(n.Id))
            {
                _handlerNode = n;
                if (handler(e))
                {
                    return true;
                }
            }
            n = up;
        }
        return false;
    }
}
