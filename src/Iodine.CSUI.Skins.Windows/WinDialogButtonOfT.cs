namespace Iodine.CSUI.Skins.Windows;

/// <summary>Represents a button of a dialog about a value, made with <see cref="Win.ContentDialog{T}(Signal{T}, Func{T, string}, Func{T, string}, ReadOnlySpan{WinDialogButton{T}})"/>: as <see cref="WinDialogButton"/>, but what it does is given the value.</summary>
/// <typeparam name="T">The type of what the dialog is about.</typeparam>
/// <param name="Title">The button's title.</param>
/// <param name="Pressed">What pressing the button does with the value the dialog shows, or <see langword="null"/> for only closing the dialog.</param>
/// <param name="IsDefault">Whether the button is filled with the accent color and pressed by Enter from anywhere in the dialog.</param>
public sealed record WinDialogButton<T>(string Title, Action<T>? Pressed = null, bool IsDefault = false)
{
    /// <summary>Gets or initializes what the button does first, which says whether it goes on: to <see cref="Pressed"/>, and to closing the dialog.</summary>
    /// <value>
    /// A function given the value that returns <see langword="true"/> to go on, or <see langword="false"/> to keep the
    /// dialog open; or <see langword="null"/> to always go on.
    /// </value>
    /// <remarks>It can wait, as <see cref="WinDialogButton.Closing"/> does. <see cref="Pressed"/> is then given the same value, even if
    /// the dialog has another by that time, and the dialog stays open with the other one.</remarks>
    public Func<T, CancellationToken, ValueTask<bool>>? Closing { get; init; }
}
