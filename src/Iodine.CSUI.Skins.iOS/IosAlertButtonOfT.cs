namespace Iodine.CSUI.Skins.iOS;

/// <summary>Represents a button of an alert about a value, made with <see cref="Ios.Alert{T}(Signal{T}, Func{T, string}, Func{T, string}, ReadOnlySpan{IosAlertButton{T}})"/>: as <see cref="IosAlertButton"/>, but what it does is given the value.</summary>
/// <typeparam name="T">The type of what the alert is about.</typeparam>
/// <param name="Title">The button's title.</param>
/// <param name="Role">What the button does. A primary one is filled with the tint, as UIKit draws an alert's <c>preferredAction</c>, and Return presses it.</param>
/// <param name="Pressed">What to do with the value the alert shows when it is pressed; the alert closes by itself. <see langword="null"/> for nothing more.</param>
public sealed record IosAlertButton<T>(string Title, IosButtonRole Role = IosButtonRole.Normal, Action<T>? Pressed = null);
