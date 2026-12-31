using Iodine.CSUI;

namespace Iodine.CSUI.Skins.iOS;

/// <summary>Represents one of the buttons a row swiped aside shows, as a <c>UIContextualAction</c> does.</summary>
/// <param name="Title">What the button says and VoiceOver offers.</param>
/// <param name="Run">What the action does. One that takes the row away is run once the row has slid out.</param>
public sealed record IosSwipeAction(string Title, Action Run)
{
    /// <summary>Gets or initializes a picture before the title.</summary>
    /// <value>The picture, drawn in white, or <see langword="null"/> for none. The default is <see langword="null"/>.</value>
    public SvgDocument? Icon { get; init; }

    /// <summary>Gets or initializes the button's color for a theme.</summary>
    /// <value>One of <see cref="IosColors"/>, or a function of the app's; <see langword="null"/> for gray, or red for one that is destructive. The default is <see langword="null"/>.</value>
    public Func<Theme, Rgba>? Color { get; init; }

    /// <summary>Gets or initializes a value indicating whether the action takes the row away.</summary>
    /// <value><see langword="true"/> to draw the button in red and close the row's place; otherwise, <see langword="false"/>. The default is <see langword="false"/>.</value>
    public bool Destructive { get; init; }

    internal Rgba Fill(Theme theme) => Color is { } color ? color(theme) : Destructive ? IosColors.SystemRed(theme) : IosColors.SystemGray3(theme);
}
