using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Has a row show actions as a finger swipes it aside, as a <c>UITableView</c>'s rows do.</summary>
    /// <remarks>
    /// <para>The first action is at the screen's edge, and a swipe across most of the row does it at once. A tap anywhere else
    /// closes the row. Swiping one way does nothing where no actions are given for it, so a swipe back goes on to the screen.</para>
    /// <para>The same actions are in the row's context menu, which a held finger and a secondary click open, and VoiceOver
    /// offers them by name. Give the row a <c>NativeContextMenu</c> of its own after this one to have a longer menu instead.</para>
    /// <para>The functions are asked as the row is swiped and as the menu opens, so what an action says can follow the item:
    /// <c>() => [new(mail.Read ? "Unread" : "Read", () => …)]</c>. VoiceOver is offered at most the first four of each side.</para>
    /// <para>In a section that is edited, the red button before the row opens the actions at its end.</para>
    /// </remarks>
    /// <param name="row">A row of <see cref="Row(string, string, Func{string}, SvgDocument, IosAccessory, Node, Node, Func{bool}, Action)"/>.</param>
    /// <param name="trailing">Gives the actions at the row's end, the one at the edge first; <see langword="null"/> for none.</param>
    /// <param name="leading">Gives the actions at the row's start, the one at the edge first; <see langword="null"/> for none.</param>
    /// <param name="fullSwipe">Whether a long swipe does the first action.</param>
    /// <returns>The same row.</returns>
    public static Node SwipeActions(Node row, Func<IReadOnlyList<IosSwipeAction>>? trailing, Func<IReadOnlyList<IosSwipeAction>>? leading = null, bool fullSwipe = true)
    {
        var swipe = new RowSwipe(row, trailing, leading, fullSwipe, ListLook.Of(ListLook.Current.Value), Mirrored);
        if (ListLook.Parts.Value is { } parts)
        {
            parts.Swipe = swipe;
        }

        return row;
    }
}
