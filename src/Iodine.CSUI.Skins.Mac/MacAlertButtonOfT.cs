namespace Iodine.CSUI.Skins.Mac;

/// <summary>Represents a button of an alert about a value, made with <see cref="Mac.Alert{T}(Signal{T}, Func{T, string}, Func{T, string}, ReadOnlySpan{MacAlertButton{T}})"/>: as <see cref="MacAlertButton"/>, but what it does is given the value.</summary>
/// <typeparam name="T">The type of what the alert is about.</typeparam>
/// <param name="Title">The button's title.</param>
/// <param name="Role">What the button does in the alert: the default button is pressed by Return and the cancel button by Escape.</param>
/// <param name="Pressed">What pressing the button does with the value the alert shows, or <see langword="null"/> for only closing the alert.</param>
public sealed record MacAlertButton<T>(string Title, MacButtonRole Role = MacButtonRole.Normal, Action<T>? Pressed = null);
