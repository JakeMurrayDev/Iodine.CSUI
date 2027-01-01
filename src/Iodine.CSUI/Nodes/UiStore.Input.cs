using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    internal struct ClickEntry
    {
        public int Slot;
        public int Arg;
    }

    abstract class ClickInvoker
    {
        public abstract void Invoke(Delegate fn, object state, int arg, ClickEvent e);
    }

    sealed class StateClickInvoker<TState> : ClickInvoker where TState : class
    {
        public static readonly StateClickInvoker<TState> Instance = new();

        public override void Invoke(Delegate fn, object state, int arg, ClickEvent e) =>
            Unsafe.As<Action<TState, ClickEvent>>(fn)(Unsafe.As<TState>(state), e);
    }

    sealed class StateArgClickInvoker<TState> : ClickInvoker where TState : class
    {
        public static readonly StateArgClickInvoker<TState> Instance = new();

        public override void Invoke(Delegate fn, object state, int arg, ClickEvent e) =>
            Unsafe.As<Action<TState, int, ClickEvent>>(fn)(Unsafe.As<TState>(state), arg, e);
    }

    struct SharedClick
    {
        public ClickInvoker? Invoker;
        public Delegate? Fn;
        public object? State;
        public int RefCount;
        public int NextFree;
    }

    Action<ClickEvent>?[] _plainClicks = new Action<ClickEvent>?[32];
    int[] _plainClickNext = new int[32];
    int _plainClickTop = 1, _freePlainClick, _livePlainClicks;

    SharedClick[] _sharedClicks = new SharedClick[16];
    int _sharedClickTop = 1, _freeSharedClick, _liveSharedClicks;
    readonly Dictionary<(Delegate Fn, object State), int> _sharedClickIndex = new();
    Delegate? _mruClickFn0, _mruClickFn1;
    object? _mruClickState0, _mruClickState1;
    int _mruClickSlot0, _mruClickSlot1;
    Dictionary<int, List<ClickEntry>>? _extraClicks;
    readonly List<ClickEntry> _clickSnapshot = new();

    long ClicksReservedBytes =>
        (long)_clicks.Length * Unsafe.SizeOf<ClickEntry>()
        + (long)_plainClicks.Length * (IntPtr.Size + sizeof(int))
        + (long)_sharedClicks.Length * Unsafe.SizeOf<SharedClick>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool HasClick(int id) => (Ui[id].Flags & UiFlags.Click) != 0;

    internal void SetClick(Node n, Action<ClickEvent> handler)
    {
        int id = Check(n);
        int slot = _freePlainClick;
        if (slot != 0)
        {
            _freePlainClick = _plainClickNext[slot];
        }
        else
        {
            if (_plainClickTop == _plainClicks.Length)
            {
                int next = _plainClicks.Length + _plainClicks.Length / 2;
                Array.Resize(ref _plainClicks, next);
                Array.Resize(ref _plainClickNext, next);
            }

            slot = _plainClickTop++;
        }

        _plainClicks[slot] = handler;
        _plainClickNext[slot] = 0;
        _livePlainClicks++;
        AttachClick(id, new ClickEntry { Slot = slot });
    }

    internal void SetClick<TState>(Node n, TState state, Action<TState, ClickEvent> handler) where TState : class
    {
        int id = Check(n);
        int slot = RetainSharedClick(StateClickInvoker<TState>.Instance, handler, Unsafe.As<TState, object>(ref state));
        AttachClick(id, new ClickEntry { Slot = -slot });
    }

    internal void SetClick<TState>(Node n, TState state, int arg, Action<TState, int, ClickEvent> handler) where TState : class
    {
        int id = Check(n);
        int slot = RetainSharedClick(StateArgClickInvoker<TState>.Instance, handler, Unsafe.As<TState, object>(ref state));
        AttachClick(id, new ClickEntry { Slot = -slot, Arg = arg });
    }

    int RetainSharedClick(ClickInvoker invoker, Delegate handler, object state)
    {
        if (_mruClickSlot0 != 0 && ReferenceEquals(_mruClickFn0, handler) && ReferenceEquals(_mruClickState0, state))
        {
            _sharedClicks[_mruClickSlot0].RefCount++;
            return _mruClickSlot0;
        }

        if (_mruClickSlot1 != 0 && ReferenceEquals(_mruClickFn1, handler) && ReferenceEquals(_mruClickState1, state))
        {
            _sharedClicks[_mruClickSlot1].RefCount++;
            return _mruClickSlot1;
        }

        var key = (handler, state);
        if (_sharedClickIndex.TryGetValue(key, out int slot))
        {
            _sharedClicks[slot].RefCount++;
            CacheSharedClick(handler, state, slot);
            return slot;
        }

        slot = _freeSharedClick;
        if (slot != 0)
        {
            _freeSharedClick = _sharedClicks[slot].NextFree;
        }
        else
        {
            if (_sharedClickTop == _sharedClicks.Length)
            {
                Array.Resize(ref _sharedClicks, _sharedClicks.Length * 2);
            }

            slot = _sharedClickTop++;
        }

        _sharedClicks[slot] = new SharedClick { Invoker = invoker, Fn = handler, State = state, RefCount = 1 };
        _sharedClickIndex[key] = slot;
        _liveSharedClicks++;
        CacheSharedClick(handler, state, slot);
        return slot;
    }

    void CacheSharedClick(Delegate handler, object state, int slot)
    {
        _mruClickFn1 = _mruClickFn0;
        _mruClickState1 = _mruClickState0;
        _mruClickSlot1 = _mruClickSlot0;
        _mruClickFn0 = handler;
        _mruClickState0 = state;
        _mruClickSlot0 = slot;
    }

    void AttachClick(int id, ClickEntry entry)
    {
        ref var current = ref _clicks[id];
        if (current.Slot != 0)
        {
            var extra = _extraClicks ??= new();
            if (!extra.TryGetValue(id, out var list))
            {
                extra[id] = list = new List<ClickEntry>(2);
            }

            list.Add(current);
        }

        current = entry;
        GainHandler(id, (Ui[id].Flags & UiFlags.NotFocusable) != 0 ? UiFlags.Click : UiFlags.Click | UiFlags.Focusable);
        Tree.MarkChanged(id);
    }

    internal void InvokeClick(int id, ClickEvent e)
    {
        var first = _clicks[id];
        if (first.Slot == 0)
        {
            return;
        }

        if (_extraClicks is not { Count: > 0 } extra || !extra.TryGetValue(id, out var list) || list.Count == 0)
        {
            InvokeClickEntry(first, e);
            return;
        }

        int start = _clickSnapshot.Count;
        _clickSnapshot.Add(first);
        for (int i = list.Count - 1; i >= 0; i--)
        {
            _clickSnapshot.Add(list[i]);
        }

        int end = _clickSnapshot.Count;
        try
        {
            for (int i = start; i < end; i++)
            {
                InvokeClickEntry(_clickSnapshot[i], e);
            }
        }
        finally
        {
            _clickSnapshot.RemoveRange(start, end - start);
        }
    }

    void InvokeClickEntry(ClickEntry entry, ClickEvent e)
    {
        if (entry.Slot > 0)
        {
            _plainClicks[entry.Slot]?.Invoke(e);
        }
        else if (entry.Slot < 0)
        {
            ref readonly var sh = ref _sharedClicks[-entry.Slot];
            sh.Invoker?.Invoke(sh.Fn!, sh.State!, entry.Arg, e);
        }
    }

    void FreeClick(int id)
    {
        ref var current = ref _clicks[id];
        if (current.Slot != 0)
        {
            ReleaseClickSlot(current.Slot);
            current = default;
        }

        if (_extraClicks is { Count: > 0 } extra && extra.Remove(id, out var list))
        {
            for (int i = 0; i < list.Count; i++)
            {
                ReleaseClickSlot(list[i].Slot);
            }
        }
    }

    void ReleaseClickSlot(int slot)
    {
        if (slot > 0)
        {
            _plainClicks[slot] = null;
            _plainClickNext[slot] = _freePlainClick;
            _freePlainClick = slot;
            if (--_livePlainClicks == 0)
            {
                _plainClickTop = 1;
                _freePlainClick = 0;
            }
        }
        else if (slot < 0)
        {
            int s = -slot;
            ref var sh = ref _sharedClicks[s];
            if (--sh.RefCount == 0)
            {
                if (_mruClickSlot0 == s)
                {
                    _mruClickFn0 = null;
                    _mruClickState0 = null;
                    _mruClickSlot0 = 0;
                }

                if (_mruClickSlot1 == s)
                {
                    _mruClickFn1 = null;
                    _mruClickState1 = null;
                    _mruClickSlot1 = 0;
                }

                _sharedClickIndex.Remove((sh.Fn!, sh.State!));
                sh = new SharedClick { NextFree = _freeSharedClick };
                _freeSharedClick = s;
                if (--_liveSharedClicks == 0)
                {
                    _sharedClickTop = 1;
                    _freeSharedClick = 0;
                }
            }
        }
    }

    void TrimClicks()
    {
        int top = _plainClickTop;
        while (top > 1 && _plainClicks[top - 1] is null)
        {
            top--;
        }

        if (top < _plainClickTop)
        {
            int head = 0, tail = 0;
            for (int f = _freePlainClick; f != 0;)
            {
                int next = _plainClickNext[f];
                if (f < top)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        _plainClickNext[tail] = f;
                    }

                    tail = f;
                }

                f = next;
            }

            if (tail != 0)
            {
                _plainClickNext[tail] = 0;
            }

            _freePlainClick = head;
            _plainClickTop = top;
        }

        int pCap = Math.Max(32, top);
        if (pCap < _plainClicks.Length)
        {
            Array.Resize(ref _plainClicks, pCap);
            Array.Resize(ref _plainClickNext, pCap);
        }

        int sTop = _sharedClickTop;
        while (sTop > 1 && _sharedClicks[sTop - 1].RefCount == 0)
        {
            sTop--;
        }

        if (sTop < _sharedClickTop)
        {
            int head = 0, tail = 0;
            for (int f = _freeSharedClick; f != 0;)
            {
                int next = _sharedClicks[f].NextFree;
                if (f < sTop)
                {
                    if (tail == 0)
                    {
                        head = f;
                    }
                    else
                    {
                        _sharedClicks[tail].NextFree = f;
                    }

                    tail = f;
                }

                f = next;
            }

            if (tail != 0)
            {
                _sharedClicks[tail].NextFree = 0;
            }

            _freeSharedClick = head;
            _sharedClickTop = sTop;
        }

        int sCap = Math.Max(16, sTop);
        if (sCap < _sharedClicks.Length)
        {
            Array.Resize(ref _sharedClicks, sCap);
        }

        _sharedClickIndex.TrimExcess();
        _extraClicks?.TrimExcess();
    }

    internal void SetMouseDown(Node n, Action<MouseDownEvent> handler)
    {
        int id = Check(n);
        _mouseDown[id] = (Ui[id].Flags & UiFlags.MouseDown) != 0 && _mouseDown[id] is { } earlier ? handler + earlier : handler;
        GainHandler(id, UiFlags.MouseDown);
    }

    internal void SetMouseUp(Node n, Action<MouseUpEvent> handler)
    {
        int id = Check(n);
        var table = _mouseUp ??= new();
        table[id] = table.TryGetValue(id, out var earlier) ? handler + earlier : handler;
        GainHandler(id, UiFlags.Input);
    }

    internal Action<MouseUpEvent>? MouseUpHandler(int id) =>
        _mouseUp is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 && table.TryGetValue(id, out var h) ? h : null;

    internal void SetWheel(Node n, Func<ScrollWheelEvent, bool> handler)
    {
        int id = Check(n);
        var table = _wheel ??= new();
        table[id] = table.TryGetValue(id, out var earlier) ? Node.Before(handler, earlier) : handler;
        GainHandler(id, UiFlags.Input);
    }

    internal Func<ScrollWheelEvent, bool>? WheelHandler(int id) =>
        _wheel is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 && table.TryGetValue(id, out var h) ? h : null;

    internal void SetPinch(Node n, Func<PinchEvent, bool> handler)
    {
        int id = Check(n);
        var table = _pinch ??= new();
        table[id] = table.TryGetValue(id, out var earlier) ? Node.Before(handler, earlier) : handler;
        GainHandler(id, UiFlags.Input);
    }

    internal Func<PinchEvent, bool>? PinchHandler(int id) =>
        _pinch is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 && table.TryGetValue(id, out var h) ? h : null;

    /// <summary>A node's pan handlers, the one added last first. Each has its own direction, so each is asked on its own.</summary>
    internal sealed record PanHandler(Func<PanEvent, bool> Handler, Orientation? Along, PanHandler? Earlier)
    {
        /// <summary>The stack whose swipe back it is; null for any other pan.</summary>
        public ScreenStack? Stack { get; init; }
    }

    internal void SetPan(Node n, Func<PanEvent, bool> handler, Orientation? along)
    {
        int id = Check(n);
        var table = _pan ??= new();
        table[id] = new(handler, along, table.GetValueOrDefault(id));
        GainHandler(id, UiFlags.Input);
    }

    internal PanHandler? PanHandlerOf(int id) =>
        _pan is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 ? table.GetValueOrDefault(id) : null;

    internal void SetLongPress(Node n, Func<LongPressEvent, bool> handler)
    {
        int id = Check(n);
        var table = _longPress ??= new();
        table[id] = table.TryGetValue(id, out var earlier) ? Node.Before(handler, earlier) : handler;
        GainHandler(id, UiFlags.Input);
    }

    internal Func<LongPressEvent, bool>? LongPressHandler(int id) =>
        _longPress is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 ? table.GetValueOrDefault(id) : null;

    internal void SetHover(Node n, Action<bool> handler)
    {
        int id = Check(n);
        _hover[id] = (Ui[id].Flags & UiFlags.Hover) != 0 && _hover[id] is { } earlier ? handler + earlier : handler;
        GainHandler(id, UiFlags.Hover);
    }

    internal ref InputHandlers InputRef(Node n)
    {
        int id = Check(n);
        GainHandler(id, UiFlags.Input);
        return ref CollectionsMarshal.GetValueRefOrAddDefault(_input, id, out _);
    }

    internal int DialogButtonIn(int scope, DialogButtonRole role) => FindInput(scope, role, '\0');

    /// <summary>Whether a button of a dialog or window shows but is disabled, so that its key does nothing rather than something else.</summary>
    internal bool IsDialogButtonOff(int scope, DialogButtonRole role) => FindInput(scope, role, '\0', disabled: true) != 0;

    internal int AccessKeyIn(int scope, char key) => FindInput(scope, DialogButtonRole.None, char.ToUpperInvariant(key));

    int FindInput(int scope, DialogButtonRole role, char key, bool disabled = false)
    {
        foreach (var (id, input) in _input)
        {
            if (role != DialogButtonRole.None ? input.DialogRole != role : input.AccessKey != key)
            {
                continue;
            }

            if (ShownWithin(id, scope) && IsDisabled(id) == disabled)
            {
                return id;
            }
        }

        return 0;
    }

    bool ShownWithin(int id, int scope)
    {
        bool front = false;
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden || CutsOff(n, ref front))
            {
                return false;
            }

            if (n == scope)
            {
                return true;
            }
        }

        return false;
    }

    internal ref InputHandlers InputOf(int id) =>
        ref (Ui[id].Flags & UiFlags.Input) != 0 ? ref CollectionsMarshal.GetValueRefOrNullRef(_input, id) : ref Unsafe.NullRef<InputHandlers>();

    internal void GainFlag(Node n, UiFlags flag) => GainHandler(Check(n), flag);

    internal void SetFlag(Node n, UiFlags flag, bool on)
    {
        int id = Check(n);
        if (on)
        {
            Ui[id].Flags |= flag;
        }
        else
        {
            Ui[id].Flags &= ~flag;
        }
    }

    /// <summary>What is being hidden or removed while the node in it that had focus hears that it lost it, which nothing in it can take back; or 0.</summary>
    internal int Going { get; set; }

    internal bool IsGoing(int id) => Going != 0 && Within(id, Going);

    internal bool CanFocus(int id)
    {
        return (Ui[id].Flags & UiFlags.Focusable) != 0 && CanHoldFocus(id) && IsShown(id) && !IsGoing(id);
    }

    /// <summary>Whether neither a node nor one holding it is hidden.</summary>
    internal bool IsShown(int id)
    {
        for (int a = id; a != 0; a = Tree.Parent(a))
        {
            if (Tree.StyleOf(a).Hidden)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The outermost of a node and those holding it that is hidden, or 0: as the next frame will have it, where a state-styled
    /// node's own style was written since the last one.
    /// </summary>
    internal int HiddenAround(int id)
    {
        int top = 0;
        for (int a = id; a != 0; a = Tree.Parent(a))
        {
            if ((Ui[a].Flags & UiFlags.StateStyled) != 0 && _states[a] is { Queued: true } states ? states.Base.Hidden : Tree.StyleOf(a).Hidden)
            {
                top = a;
            }
        }

        return top;
    }

    /// <summary>Whether a node may hold focus now: not disabled, or disabled but focusable when disabled.</summary>
    internal bool CanHoldFocus(int id) => !IsDisabled(id) || (Ui[id].Flags & UiFlags.FocusableDisabled) != 0;

    internal void SetFocusable(Node n, bool focusable)
    {
        int id = Check(n);
        if (focusable)
        {
            Ui[id].Flags &= ~UiFlags.NotFocusable;
            GainHandler(id, UiFlags.Focusable);
        }
        else
        {
            Ui[id].Flags = Ui[id].Flags & ~UiFlags.Focusable | UiFlags.NotFocusable;
        }

        Tree.MarkChanged(id);
    }

    internal void RequestScrollIntoView(Node n, ScrollAlign align, bool animate)
    {
        int id = Check(n);
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.RequestScrollIntoView(n, align, animate);
        }
    }

    /// <summary>Where a view is gliding to, or null for one that isn't.</summary>
    internal Point? GlideTarget(int id) => _windows.TryGetValue(RootOf(id), out var window) ? window.GlideTarget(id) : null;

    /// <summary>A gliding view was moved with its content: the glide goes on from there to <paramref name="to"/>.</summary>
    internal void MoveGlide(int id, Point to)
    {
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.MoveGlide(id, to);
        }
    }

    /// <summary>
    /// Layout starts a view's content <paramref name="by"/> further down than it did, so its offset, and every place in it a
    /// glide or a drag keeps, is that much less. Nothing moves on screen.
    /// </summary>
    internal void MoveOrigin(int id, float by)
    {
        Tree.SetOrigin(id, Tree.OriginOf(id) + by);
        Tree.GrowContent(id, sideways: false, -by);
        ref var at = ref ScrollRef(id);
        at = new Point(at.X, at.Y - by);
        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.OriginMoved(id, by);
        }
    }

    internal void Click(Node n)
    {
        int id = Check(n);
        if (!HasClick(id) || IsDisabled(id))
        {
            return;
        }

        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.Press(n);
        }
        else
        {
            InvokeClick(id, new ClickEvent(default, MouseButton.Left, Pointer: PointerKind.Keyboard));
        }
    }

    /// <summary>
    /// Gives a node focus, or notes that it is to have it: once it is in a window, or, on a screen that is on its way out, when
    /// the person comes back to that screen.
    /// </summary>
    internal void RequestFocus(Node n)
    {
        n = ControlOf(n);
        int id = Check(n);
        if (LeavingAround(id) is { } leaving)
        {
            leaving.Focused = n;
        }
        else if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.SetFocus(n);
        }
        else
        {
            PendingFocus = n;
        }
    }

    /// <summary>
    /// Gives a node focus in the next frame, or this one while it draws, once its bindings have run: a row that is about to
    /// show another item may still be disabled, as its last one was.
    /// </summary>
    internal void FocusInFrame(Node n)
    {
        InvalidatePaint(Check(n));
        PendingFocus = n;
    }

    void GainHandler(int id, UiFlags handler)
    {
        ref var ui = ref Ui[id];
        if (ui.PaintStamp != 0 && !IsInteractive(id, Tree.StyleOf(id)))
        {
            InvalidatePaint(id);
        }
        else if ((handler & ~ui.Flags & UiFlags.Focusable) != 0 && ui.PaintStamp != 0)
        {
            InvalidatePaint(id);
        }

        if ((handler & UiFlags.Focusable) != 0 && Themes.Provided.Value is { } theme)
        {
            _ringThemes[id] = theme;
        }

        ui.Flags |= handler;
    }

    internal Action<MouseDownEvent>? MouseDownHandler(int id) =>
        (Ui[id].Flags & UiFlags.MouseDown) != 0 ? _mouseDown[id] : null;

    internal Action<bool>? HoverHandler(int id) =>
        (Ui[id].Flags & UiFlags.Hover) != 0 ? _hover[id] : null;

    internal bool IsInteractive(int id, in Style st) =>
        (Ui[id].Flags & (UiFlags.Handlers | UiFlags.Focusable | UiFlags.KeepsFocus)) != 0
        || ((Ui[id].Flags & UiFlags.Effects) != 0 && _effects[id].DragScroll)
        || ((Ui[id].Flags & UiFlags.StateStyled) != 0 && _states[id].Answers)
        || st.HoverBackground.HasValue || st.OverflowY == Overflow.Scroll || st.OverflowX == Overflow.Scroll
        || st.Cursor != CursorStyle.Auto
        || ((Ui[id].Flags & UiFlags.Content) != 0 && _contents[id].Native != null);
}
