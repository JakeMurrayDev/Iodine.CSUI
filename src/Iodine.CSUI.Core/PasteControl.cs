namespace Iodine.CSUI;

/// <summary>Specifies what a system's own paste button shows.</summary>
public enum PasteButtonLabel : byte
{
    /// <summary>Specifies an icon and the word, in the person's language.</summary>
    IconAndText,

    /// <summary>Specifies the icon alone.</summary>
    Icon,

    /// <summary>Specifies the word alone.</summary>
    Text,
}

/// <summary>A paste button of the system's own, which a press on hands over what is on the clipboard without the system asking the person first.</summary>
internal interface IPasteControl : IDisposable
{
    /// <summary>Puts the button where its node was just drawn.</summary>
    /// <param name="place">Where that is, and how the node looks.</param>
    void Place(in PastePlace place);
}

/// <summary>Where a paste button is, and how the node it stands for looks.</summary>
/// <param name="Box">The node's box, in logical pixels in the window.</param>
/// <param name="Clip">The part of the window that the node may show in.</param>
/// <param name="Shown">Whether the button shows at all: not while something lies over the node.</param>
/// <param name="Radius">The radius of the node's corners.</param>
/// <param name="Background">The node's background, transparent for the system's own.</param>
/// <param name="Foreground">The color of the node's text, or <see langword="null"/> for the system's own.</param>
internal readonly record struct PastePlace(Bounds Box, Bounds Clip, bool Shown, float Radius, Rgba Background, Rgba? Foreground);
