namespace Iodine.CSUI.Skins.iOS;

/// <summary>Represents a button of an alert or an action sheet, as a <c>UIAlertAction</c> does.</summary>
/// <param name="Title">The button's title.</param>
/// <param name="Role">What the button does. A primary one is filled with the tint, as UIKit draws an alert's <c>preferredAction</c>, and Return presses it.</param>
/// <param name="Pressed">What to do when it is pressed; the alert closes by itself. <see langword="null"/> for nothing more.</param>
public sealed record IosAlertButton(string Title, IosButtonRole Role = IosButtonRole.Normal, Action? Pressed = null);
