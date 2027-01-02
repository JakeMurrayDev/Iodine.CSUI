namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>Gets the window's focus, for the store to tell it what is hidden or removed.</summary>
    internal FocusManager Focus => _focus;

    /// <summary>An opening popup whose holder was still hidden until the frame resolved its styles.</summary>
    internal Popup? PendingPopupFocus { get; set; }

    /// <summary>
    /// Move focus to <paramref name="n"/> (or nowhere, for <c>default</c>), telling both nodes. Focus shows as
    /// visible when it came from the keyboard, or lands on a text field. If one of the system's own views had the keyboard, it
    /// lets go, and focus moves anew, so that a field that never lost it takes the keyboard again.
    /// </summary>
    internal void SetFocus(Node n)
    {
        bool toEdit = n.IsAlive && _windowHost is { EditsText: true } && TextTarget(n) != 0;
        bool took = n.IsAlive && _windowHost is { } host && host.TakeKeyboard(toEdit);
        if (took)
        {
            _focus.Set(default);
        }

        _focus.Set(n);
        if (took && toEdit && Focused != n)
        {
            _windowHost!.TakeKeyboard(toEdit: false);
        }
    }

    /// <summary>Moves focus to what a pointer pressed, or nowhere, which takes the keyboard from the system's own views as well.</summary>
    void SetPointerFocus(Node n)
    {
        if (!n.IsAlive)
        {
            _windowHost?.TakeKeyboard(toEdit: false);
        }

        SetFocus(n);
    }

    /// <summary>Takes focus away from whatever has it.</summary>
    public void ClearFocus() => SetFocus(default);

    /// <summary>
    /// Returns the node that most recently had focus and still can take it, outside <paramref name="outside"/>. A popup
    /// returns focus here when its trigger is gone.
    /// </summary>
    internal Node RecentFocus(Node outside) => _focus.RecentFocus(outside);

    /// <summary><paramref name="id"/> is about to leave the window or show something else: focus inside it lets go.</summary>
    internal void Leaving(int id) => _focus.Leaving(id);

    internal bool FocusVisible => _focus.Visible;

    /// <summary>Whether focus is going to what is around the node that had it and went, rather than where a person or the app sent it.</summary>
    internal bool MovesFocusOut => _focus.IsMovingOut;

    /// <summary>Focus is about to move: a key held down on the node losing it lets go without pressing it.</summary>
    internal void FocusLeaving()
    {
        if (_spaceHeld != default)
        {
            ReleaseSpace();
        }
    }

    /// <summary>
    /// Focus moved: the caret blinks from the start, and text input and the accessibility tree follow. With the on-screen
    /// keyboard up, the views around a field scroll its caret clear of it.
    /// </summary>
    internal void FocusMoved()
    {
        ResetBlink();
        UpdateTextInput();
        if (HostInsets.Keyboard > 0)
        {
            KeepCaretClear();
        }

        _accessDirty = true;
    }

    /// <summary>Gets the id of the window's root, where the focus states stop.</summary>
    internal int RootId => _root.Id;

    /// <summary>
    /// A node was disabled or enabled. If the focus stays in it, what is being composed there is kept, as nothing more can come of
    /// it, and text input stops, or starts again, with the next frame.
    /// </summary>
    internal void TextInputMayChange(int id)
    {
        if (!Focused.IsAlive || !IsIn(Focused, id))
        {
            return;
        }

        if ((_store.Ui[Focused.Id].Flags & UiFlags.Editor) != 0 && _store.IsDisabled(Focused.Id))
        {
            _store.ClientKeep(Focused.Id);
        }

        _store.TextInputVersion++;
        _store.InvalidatePaint(Focused.Id);
    }

    bool IsIn(Node n, int id)
    {
        for (int a = n.IsAlive ? n.Id : 0; a != 0; a = _store.Tree.Parent(a))
        {
            if (a == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A node was disabled: focus, a held press and pointer capture inside it end, whichever pointers press it.</summary>
    internal void Disabled(int id)
    {
        bool Inside(Node n) => IsIn(n, id);
        if (Inside(Focused) && !_store.CanHoldFocus(Focused.Id))
        {
            var was = Focused;
            ClearFocus();
            _focus.GoOnFrom(was);
        }

        if (Inside(_spaceHeld))
        {
            ReleaseSpace();
        }

        foreach (var p in Presses)
        {
            if (p == null)
            {
                continue;
            }

            if (Inside(p.Capture))
            {
                p.Capture = default;
            }

            for (int i = p.Active.Count - 1; i >= 0; i--)
            {
                if (Inside(At(p.Active, i)))
                {
                    var node = p.Active[i];
                    p.Active.RemoveAt(i);
                    Unpress(node);
                }
            }
        }
    }

    /// <summary>
    /// The stop Tab (or Shift+Tab) goes to from <paramref name="current"/> (0 for none), within the modal layer that
    /// keeps Tab to itself; 0 when there is none.
    /// </summary>
    internal int TabTarget(int current, bool backward) => _focus.TabTarget(current, backward);
}
