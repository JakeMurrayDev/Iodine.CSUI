namespace Iodine.CSUI;

/// <summary>
/// Represents the colors of a contrast theme: the few a person picked in the OS's settings for every app to be drawn in.
/// </summary>
/// <remarks>
/// Windows has contrast themes. macOS and the Linux desktops have a setting for more contrast, which leaves the colors to
/// the app. A theme drawn in these comes from <c>Theme.WithContrastColors</c>.
/// </remarks>
public sealed record ContrastColors
{
    /// <summary>Initializes a new instance of the <see cref="ContrastColors"/> record.</summary>
    /// <remarks>Every color is transparent until it is set with an object initializer.</remarks>
    public ContrastColors()
    {
    }

    /// <summary>Gets or initializes the color of windows, panes and popups.</summary>
    /// <value>The background color.</value>
    public Rgba Background { get; init; }

    /// <summary>Gets or initializes the color of text on the background.</summary>
    /// <value>The text color.</value>
    public Rgba Text { get; init; }

    /// <summary>Gets or initializes the color of links on the background.</summary>
    /// <value>The link color.</value>
    public Rgba Link { get; init; }

    /// <summary>Gets or initializes the color of what can't be used now, on the background.</summary>
    /// <value>The color of disabled text.</value>
    public Rgba Disabled { get; init; }

    /// <summary>Gets or initializes the color behind what is selected, pressed or under the pointer.</summary>
    /// <value>The highlight color.</value>
    public Rgba Highlight { get; init; }

    /// <summary>Gets or initializes the color of text on <see cref="Highlight"/>.</summary>
    /// <value>The text color on the highlight.</value>
    public Rgba HighlightText { get; init; }

    /// <summary>Gets or initializes the color of buttons.</summary>
    /// <value>The button color.</value>
    public Rgba Button { get; init; }

    /// <summary>Gets or initializes the color of text on buttons, and of their borders.</summary>
    /// <value>The button text color.</value>
    public Rgba ButtonText { get; init; }
}
