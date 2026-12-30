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
    /// <summary>Gets or initializes the safe area for a row along the window's top or bottom, which clears the corners by being shorter.</summary>
    /// <value>
    /// <see cref="SafeArea"/> with more at the left and right, in logical pixels: for a round corner of the screen, or an iPad
    /// window's buttons. 0 before iOS 26, which doesn't say, and on a desktop.
    /// </value>
    public Edges RowCorners { get; init; }

    /// <summary>Gets or initializes the safe area for a column down the window's side, which clears the corners by starting lower or ending higher.</summary>
    /// <value>
    /// <see cref="SafeArea"/> with more at the top and bottom, in logical pixels. It differs where the safe area alone leaves a
    /// corner to the content, as on an iPhone Duo's outer screen. 0 before iOS 26, which doesn't say, and on a desktop.
    /// </value>
    public Edges ColumnCorners { get; init; }

    /// <summary>Gets or initializes the strip where a folding phone, held partly folded, bends through the window.</summary>
    /// <value>
    /// The strip, in window coordinates, from edge to edge, with the room UIKit leaves on either side; or
    /// <see langword="null"/> while the window is on one flat screen. What belongs together should be on one side of it.
    /// </value>
    public Bounds? Fold { get; init; }

    /// <summary>Gets or initializes how round the window's own corners are, which on a phone are the display's.</summary>
    /// <value>The radius, in logical pixels, for what should be as round as the window; 0 before iOS 26, which doesn't say, and on a desktop.</value>
    public float CornerRadius { get; init; }

    /// <summary>Returns the part of a window that nothing of the system's covers, on one side of the fold if there is one.</summary>
    /// <param name="window">The window's size, in logical pixels.</param>
    /// <param name="near">A point in the window: the side it is on is the one returned.</param>
    /// <returns>The box, in window coordinates; the same as <see cref="ClearArea"/> without a fold.</returns>
    public Bounds ClearAreaBeside(Size window, Point near)
    {
        var clear = ClearArea(window);
        if (Fold is not { } fold)
        {
            return clear;
        }

        bool across = fold.Width >= fold.Height;
        var first = across ? new Bounds(0, 0, window.Width, MathF.Max(0, fold.Y)) : new Bounds(0, 0, MathF.Max(0, fold.X), window.Height);
        var second = across ? new Bounds(0, fold.Bottom, window.Width, MathF.Max(0, window.Height - fold.Bottom))
            : new Bounds(fold.Right, 0, MathF.Max(0, window.Width - fold.Right), window.Height);
        bool before = across ? near.Y < fold.Y + fold.Height / 2 : near.X < fold.X + fold.Width / 2;
        var side = clear.Intersect(before ? first : second);
        return side.IsEmpty ? clear : side;
    }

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
