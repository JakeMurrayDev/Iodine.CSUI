using System.Collections.Immutable;

using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>A height that a sheet rests at.</summary>
public readonly record struct IosDetent
{
    readonly float _height;

    IosDetent(float height) => _height = height;

    /// <summary>Gets the detent of about half the screen, from where the person sees what is behind.</summary>
    /// <value>The detent.</value>
    public static IosDetent Medium => new(-1);

    /// <summary>Gets the detent of a whole sheet, just under the status bar.</summary>
    /// <value>The detent.</value>
    public static IosDetent Large => default;

    /// <summary>Makes a detent of a height of the app's own.</summary>
    /// <param name="points">The height that the content has, without what the home indicator takes. No sheet is higher than a large one.</param>
    /// <returns>The detent.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> isn't more than 0.</exception>
    public static IosDetent Height(float points)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(points);
        return new(points);
    }

    internal bool IsLarge => _height == 0;

    /// <summary>The content's height where the most there is room for is <paramref name="most"/>. UIKit's medium one is 56 hundredths of it.</summary>
    internal float In(float most) => Math.Min(most, _height < 0 ? 0.56f * most : _height == 0 ? most : _height);
}

/// <summary>How <see cref="Ios.Sheet"/> shows a sheet.</summary>
public sealed record IosSheet
{
    /// <summary>Initializes a new instance of the <see cref="IosSheet"/> record.</summary>
    public IosSheet()
    {
    }

    /// <summary>Gets or initializes the heights the sheet rests at, the smallest first.</summary>
    /// <value>The detents; only <see cref="IosDetent.Large"/> by default.</value>
    public ImmutableArray<IosDetent> Detents { get; init; } = [IosDetent.Large];

    /// <summary>Gets or initializes the signal that holds the detent the sheet is at: the person's finger changes it, and so can the app.</summary>
    /// <value>The signal; <see langword="null"/>, the default, for a sheet that opens at its smallest and keeps it to itself.</value>
    public Signal<IosDetent>? Detent { get; init; }

    /// <summary>Gets or initializes a value indicating whether the sheet has a grabber at its top.</summary>
    /// <value><see langword="true"/> or <see langword="false"/>; <see langword="null"/>, the default, for one where there are several detents.</value>
    public bool? Grabber { get; init; }

    /// <summary>Gets or initializes the function that says whether only the app closes the sheet, read as a signal: while there is work in it that would be lost.</summary>
    /// <value>The function; <see langword="null"/>, the default, for never. While it is <see langword="true"/> the sheet gives way to a finger only a little and springs back.</value>
    public Func<bool>? Locked { get; init; }

    /// <summary>Gets or initializes the action run when the person tries to close a locked sheet: the place to ask whether to discard the work.</summary>
    /// <value>The action, or <see langword="null"/>.</value>
    public Action? OnLocked { get; init; }

    /// <summary>Gets or initializes what VoiceOver calls the sheet.</summary>
    /// <value>The name; <see langword="null"/>, the default, for the title of the page in it.</value>
    public string? Label { get; init; }
}
