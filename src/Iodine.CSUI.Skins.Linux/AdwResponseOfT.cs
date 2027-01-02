namespace Iodine.CSUI.Skins.Linux;

/// <summary>Represents a response of a dialog about a value, made with <see cref="Adw.AlertDialog{T}(Signal{T}, Func{T, string}, Func{T, string}, ReadOnlySpan{AdwResponse{T}})"/>: as <see cref="AdwResponse"/>, but what it does is given the value.</summary>
/// <typeparam name="T">The type of what the dialog is about.</typeparam>
/// <param name="Title">The button's title.</param>
/// <param name="Pressed">What the response does with the value the dialog shows, or <see langword="null"/> for only closing the dialog.</param>
/// <param name="Style">How the button is drawn: suggested for what the dialog is for, destructive for what can't be undone.</param>
/// <param name="IsDefault">Whether Enter gives the response from anywhere in the dialog.</param>
public sealed record AdwResponse<T>(string Title, Action<T>? Pressed = null, AdwButtonStyle Style = AdwButtonStyle.Standard, bool IsDefault = false);
