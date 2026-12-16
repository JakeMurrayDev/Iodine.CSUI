using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    internal void SetClick(Node n, Action<ClickEvent> handler)
    {
        int id = Check(n);
        Clicks[id] = Clicks[id] is { } earlier ? handler + earlier : handler;
        GainHandler(id, (Ui[id].Flags & UiFlags.NotFocusable) != 0 ? UiFlags.Click : UiFlags.Click | UiFlags.Focusable);
        Tree.MarkChanged(id);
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
    internal sealed record PanHandler(Func<PanEvent, bool> Handler, Orientation? Along, PanHandler? Earlier);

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

    internal int AccessKeyIn(int scope, char key) => FindInput(scope, DialogButtonRole.None, char.ToUpperInvariant(key));

    int FindInput(int scope, DialogButtonRole role, char key)
    {
        foreach (var (id, input) in _input)
        {
            if (role != DialogButtonRole.None ? input.DialogRole != role : input.AccessKey != key)
            {
                continue;
            }

            if (ShownWithin(id, scope) && !IsDisabled(id))
            {
                return id;
            }
        }

        return 0;
    }

    bool ShownWithin(int id, int scope)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden || IsInert(n, Ui[n].Flags))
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

    internal bool CanFocus(int id)
    {
        return (Ui[id].Flags & UiFlags.Focusable) != 0 && CanHoldFocus(id) && IsShown(id);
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

    internal void Click(Node n)
    {
        int id = Check(n);
        if (Clicks[id] is null || IsDisabled(id))
        {
            return;
        }

        if (_windows.TryGetValue(RootOf(id), out var window))
        {
            window.Press(n);
        }
        else
        {
            Clicks[id]!(new ClickEvent(default, MouseButton.Left, Pointer: PointerKind.Keyboard));
        }
    }

    internal void RequestFocus(Node n)
    {
        int id = Check(n);
        if (_windows.TryGetValue(RootOf(id), out var window))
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
        || (Ui[id].Flags & UiFlags.StateStyled) != 0
        || st.HoverBackground.HasValue || st.OverflowY == Overflow.Scroll || st.OverflowX == Overflow.Scroll
        || st.Cursor != CursorStyle.Auto;
}
