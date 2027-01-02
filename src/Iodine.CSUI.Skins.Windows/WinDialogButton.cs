namespace Iodine.CSUI.Skins.Windows;

/// <summary>Represents a button of a <see cref="Win.ContentDialog(Iodine.CSUI.Signal{bool}, string, string, ReadOnlySpan{WinDialogButton})"/>: its title, what pressing it does before the dialog closes, and whether it is the default one.</summary>
/// <param name="Title">The button's title.</param>
/// <param name="Pressed">What pressing the button does, or <see langword="null"/> for only closing the dialog.</param>
/// <param name="IsDefault">Whether the button is filled with the accent color and pressed by Enter from anywhere in the dialog.</param>
public sealed record WinDialogButton(string Title, Action? Pressed = null, bool IsDefault = false)
{
    /// <summary>Gets or initializes what the button does first, which says whether it goes on: to <see cref="Pressed"/>, and to closing the dialog.</summary>
    /// <value>
    /// A function that returns <see langword="true"/> to go on, or <see langword="false"/> to keep the dialog open; or
    /// <see langword="null"/> to always go on.
    /// </value>
    /// <remarks>
    /// It can wait, as for a server. The dialog stays meanwhile, with the button disabled, and the token is cancelled if the
    /// person presses another button or Escape. An error it ends with goes to the nearest error boundary, and the dialog
    /// stays.
    /// <code>
    /// new WinDialogButton("Delete") { Closing = async stop =&gt; await server.DeleteAsync(file, stop) }
    /// </code>
    /// </remarks>
    public Func<CancellationToken, ValueTask<bool>>? Closing { get; init; }
}
