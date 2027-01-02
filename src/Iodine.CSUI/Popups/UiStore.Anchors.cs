namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    /// <summary>The popups open on a node that isn't a trigger of their own, which close if it goes: shown by code, and tooltips.</summary>
    List<Popup>? _anchored;

    internal void WatchAnchor(Popup popup)
    {
        var list = _anchored ??= new(2);
        list.RemoveAll(static p => p.WatchedAnchor == default);
        if (!list.Contains(popup))
        {
            list.Add(popup);
        }
    }

    internal void UnwatchAnchor(Popup popup) => _anchored?.Remove(popup);

    /// <summary>What <paramref name="id"/> holds leaves the window or shows something else, as a virtual list's row does.</summary>
    void AnchorsLeaving(int id)
    {
        if (_anchored is not { Count: > 0 } list)
        {
            return;
        }

        foreach (var popup in list)
        {
            if (popup.WatchedAnchor is { IsAlive: true } anchor && Within(anchor.Id, id))
            {
                popup.AnchorGone();
            }
        }
    }

    /// <summary>Nodes were freed: the popups open on one of them by code close.</summary>
    void AnchorsFreed()
    {
        if (_anchored is not { Count: > 0 } list)
        {
            return;
        }

        for (int i = list.Count - 1; i >= 0; i--)
        {
            var popup = list[i];
            if (popup.WatchedAnchor is var anchor && anchor != default && !anchor.IsAlive)
            {
                list.RemoveAt(i);
                popup.AnchorGone();
            }
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether focus moves because a popup that closes gives it back. That doesn't close one
    /// that has just opened and is still to take focus, as a menu's item shows; focus the app or the person moves does.
    /// </summary>
    internal bool FocusGoesBack { get; set; }

    /// <summary>How many popups have opened at a point, as context menus do. A press that opened one opens no native menu too.</summary>
    internal int OpenedAtPoint { get; set; }

    /// <summary>The innermost popup whose parts hold a node, or null.</summary>
    internal Popup? PopupAround(int id)
    {
        for (; id != 0 && _popups is { Count: > 0 } popups; id = Tree.Parent(id))
        {
            if (popups.TryGetValue(id, out var held) && held.Host.IsAlive)
            {
                return held.Popup;
            }
        }

        return null;
    }

    /// <summary>
    /// The popups open beside a node in <paramref name="popup"/> whose own parts are elsewhere, or null for none. Of two each
    /// beside a node in the other, neither is in the other.
    /// </summary>
    internal List<Popup>? OpenedIn(Popup popup)
    {
        List<Popup>? found = null;
        foreach (var (_, held) in _popups ?? [])
        {
            if (held.Host.IsAlive && held.Popup.IsOpenedIn(popup) && !popup.IsOpenedIn(held.Popup))
            {
                (found ??= []).Add(held.Popup);
            }
        }

        return found;
    }
}
