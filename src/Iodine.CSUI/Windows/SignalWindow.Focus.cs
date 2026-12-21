namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>An opening popup whose holder was still hidden until the frame resolved its styles.</summary>
    internal Popup? PendingPopupFocus { get; set; }

    /// <summary>
    /// Move focus to <paramref name="n"/> (or nowhere, for <c>default</c>), telling both nodes. Focus shows as
    /// visible when it came from the keyboard, or lands on a text field.
    /// </summary>
    internal void SetFocus(Node n) => _focus.Set(n);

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

    /// <summary>Focus is about to move: a key held down on the node losing it lets go without pressing it.</summary>
    internal void FocusLeaving()
    {
        if (_spaceHeld != default)
        {
            ReleaseSpace();
        }
    }

    /// <summary>Focus moved: the caret blinks from the start, and text input and the accessibility tree follow.</summary>
    internal void FocusMoved()
    {
        ResetBlink();
        UpdateTextInput();
        _accessDirty = true;
    }

    /// <summary>Gets the id of the window's root, where the focus states stop.</summary>
    internal int RootId => _root.Id;

    readonly List<(int Id, int Gen)> _pressed = new();

    void ClearPressed()
    {
        foreach (var (id, gen) in _pressed)
        {
            if (_store.Tree.IsLive(id, gen))
            {
                _store.SetState(id, NodeStates.Active, false);
            }
        }

        _pressed.Clear();
    }

    /// <summary>A node was disabled: focus, a held press and pointer capture inside it end.</summary>
    internal void Disabled(int id)
    {
        bool Inside(Node n)
        {
            if (!n.IsAlive)
            {
                return false;
            }

            for (int a = n.Id; a != 0; a = _store.Tree.Parent(a))
            {
                if (a == id)
                {
                    return true;
                }
            }

            return false;
        }
        if (Inside(Focused) && !_store.CanHoldFocus(Focused.Id))
        {
            ClearFocus();
        }

        if (Inside(_spaceHeld))
        {
            ReleaseSpace();
        }

        if (Inside(_capture))
        {
            _capture = default;
        }

        for (int i = _pressed.Count - 1; i >= 0; i--)
        {
            if (Inside(At(_pressed, i)))
            {
                _store.SetState(_pressed[i].Id, NodeStates.Active, false);
                _pressed.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// The stop Tab (or Shift+Tab) goes to from <paramref name="current"/> (0 for none), within the modal layer that
    /// keeps Tab to itself; 0 when there is none.
    /// </summary>
    internal int TabTarget(int current, bool backward) => _focus.TabTarget(current, backward);
}
