namespace Iodine.CSUI;

/// <summary>Represents what the system covers of a window: a phone's status bar, notch and home indicator, and its on-screen keyboard.</summary>
/// <remarks>A window on a desktop has none: every value is 0.</remarks>
/// <param name="SafeArea">How far in from each edge of the window the system's own bars, and the corners and cutouts of the screen, reach, in logical pixels.</param>
/// <param name="Keyboard">
/// How far up from the window's bottom edge a docked on-screen keyboard reaches, in logical pixels, or 0 without one. It is
/// measured from the edge, not from the safe area, so the two overlap there.
/// </param>
public readonly record struct WindowInsets(Edges SafeArea, float Keyboard)
{
    /// <summary>Returns the part of a window that nothing of the system's covers.</summary>
    /// <param name="window">The window's size, in logical pixels.</param>
    /// <returns>The box inside the safe area and above the keyboard, in window coordinates; with no width or height where the insets leave none.</returns>
    public Bounds ClearArea(Size window)
    {
        float left = MathF.Max(0, SafeArea.Left), top = MathF.Max(0, SafeArea.Top);
        float right = window.Width - MathF.Max(0, SafeArea.Right), bottom = window.Height - MathF.Max(0, MathF.Max(SafeArea.Bottom, Keyboard));
        return new Bounds(left, top, MathF.Max(0, right - left), MathF.Max(0, bottom - top));
    }
}
