namespace Iodine.CSUI.Skins.Windows;

/// <summary>Represents a button of a <see cref="Win.ContentDialog(Iodine.CSUI.Signal{bool}, string, string, ReadOnlySpan{WinDialogButton})"/>: its title, what pressing it does before the dialog closes, and whether it is the default one.</summary>
/// <param name="Title">The button's title.</param>
/// <param name="Pressed">What pressing the button does, or <see langword="null"/> for only closing the dialog.</param>
/// <param name="IsDefault">Whether the button is filled with the accent color and pressed by Enter from anywhere in the dialog.</param>
public sealed record WinDialogButton(string Title, Action? Pressed = null, bool IsDefault = false);
