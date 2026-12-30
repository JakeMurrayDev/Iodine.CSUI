namespace Iodine.CSUI.Skins.Linux;

/// <summary>Represents a response of an <see cref="Adw.AlertDialog(Iodine.CSUI.Signal{bool}, string, string, ReadOnlySpan{AdwResponse})"/>: its button's title, what pressing it does before the dialog closes, and how it is drawn.</summary>
/// <param name="Title">The button's title.</param>
/// <param name="Pressed">What the response does, or <see langword="null"/> for only closing the dialog.</param>
/// <param name="Style">How the button is drawn: suggested for what the dialog is for, destructive for what can't be undone.</param>
/// <param name="IsDefault">Whether Enter gives the response from anywhere in the dialog.</param>
public sealed record AdwResponse(string Title, Action? Pressed = null, AdwButtonStyle Style = AdwButtonStyle.Standard, bool IsDefault = false);
