namespace Iodine.CSUI;

public sealed partial class Popup
{
    /// <summary>
    /// Returns the node that what is chosen in the popup acts on, and so dispatches its actions from: what had focus before the popup
    /// took it, rather than what has it now.
    /// </summary>
    /// <param name="area">
    /// What the popup is about, such as the area of a context menu, which comes before any focus elsewhere; the default node for none.
    /// </param>
    /// <returns>
    /// What had focus (<see cref="FocusBefore"/>), if it is in <paramref name="area"/> or there is no area; otherwise the area, the
    /// trigger the popup is open on, or where the popup is in the tree. The default node, if it was an item of a list in the area that has
    /// gone from the list since: there is nothing left to act on.
    /// </returns>
    /// <remarks>
    /// Pressing a button gives it focus, so what had focus before the popup it opens is the button. The result follows the trigger, and what
    /// had focus is known while the popup is open and not after.
    /// </remarks>
    public Node ActionSource(Node area = default)
    {
        var before = _before.Node;
        if (area.IsAlive)
        {
            return before.IsAlive && area.Contains(before) ? before : _before.ItemHasGone && area.Contains(_before.Returns) ? default : area;
        }

        if (before.IsAlive)
        {
            return before;
        }

        return ActiveTrigger is { IsAlive: true } trigger ? trigger : _host;
    }
}
