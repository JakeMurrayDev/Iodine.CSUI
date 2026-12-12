namespace Iodine.CSUI;

public static partial class UI
{
    /// <summary>
    /// Returns a row of a dialog's buttons in the order the platform puts them, with <paramref name="confirm"/> made the
    /// default button and <paramref name="cancel"/> the cancel button.
    /// </summary>
    /// <remarks>
    /// Where the confirming button comes last (macOS and GNOME), the row reads: the alternative, Cancel, then the
    /// confirming button. Where it comes first (Windows), it reads: the confirming button, the alternative, then Cancel.
    /// The row is a plain flex row: style it as any node.
    /// </remarks>
    /// <param name="confirm">The button that confirms the dialog, such as Save.</param>
    /// <param name="cancel">The button that cancels it, or <see langword="default"/> for none.</param>
    /// <param name="alternative">A button that does something else, such as Don't Save, or <see langword="default"/> for none.</param>
    /// <returns>The row.</returns>
    public static Node DialogButtons(Node confirm, Node cancel = default, Node alternative = default)
    {
        confirm.DefaultButton();
        if (cancel.IsAlive)
        {
            cancel.CancelButton();
        }

        var row = Div().FlexRow();
        if (PlatformConventions.Current.ButtonOrder == ButtonOrder.AffirmativeFirst)
        {
            row.Child(confirm);
            if (alternative.IsAlive)
            {
                row.Child(alternative);
            }

            if (cancel.IsAlive)
            {
                row.Child(cancel);
            }
        }
        else
        {
            if (alternative.IsAlive)
            {
                row.Child(alternative);
            }

            if (cancel.IsAlive)
            {
                row.Child(cancel);
            }

            row.Child(confirm);
        }

        return row;
    }
}
