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
}
