namespace Iodine.CSUI.Skins.Mac;

/// <summary>Represents a button of a <see cref="Mac.Alert(Signal{bool}, string, string, ReadOnlySpan{MacAlertButton})"/>: its title, its role, and what pressing it does before the alert closes.</summary>
/// <param name="Title">The button's title.</param>
/// <param name="Role">What the button does in the alert: the default button is pressed by Return and the cancel button by Escape.</param>
/// <param name="Pressed">What pressing the button does, or <see langword="null"/> for only closing the alert.</param>
public sealed record MacAlertButton(string Title, MacButtonRole Role = MacButtonRole.Normal, Action? Pressed = null);
