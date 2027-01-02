using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Linux;

/// <summary>Represents how a list or a column view looks and is named, beside its rows.</summary>
public sealed record AdwListOptions
{
    /// <summary>Initializes a new instance of the <see cref="AdwListOptions"/> record.</summary>
    public AdwListOptions()
    {
    }

    /// <summary>Gets or initializes what the view is called, for assistive technology.</summary>
    /// <value>The name, or <see langword="null"/> for none.</value>
    public string? Label { get; init; }

    /// <summary>Gets or initializes the least height of a row, which larger text or content exceeds.</summary>
    /// <value>The height in pixels, or <see langword="null"/>, the default, for 48 in a list and 36 in a column view.</value>
    /// <remarks>It can be left out, where the other skins have a number, because these options serve both, and no one height is the default of both.</remarks>
    public float? RowHeight { get; init; }

    /// <summary>Gets or initializes a value indicating whether the view is its pane, and not a box in one.</summary>
    /// <value><see langword="true"/> for one that takes the room it is given and has no size of its own, as GTK's do in a scrolled window.
    /// The default is <see langword="false"/>.</value>
    /// <remarks>Put it in a flex row or column that has a size, such as a pane of a split view. It is as <c>Flex1().MinW(0).MinH(0)</c>
    /// makes a node, and keeps its background.</remarks>
    public bool Fills { get; init; }

    /// <summary>Gets or initializes what shows in place of the rows while there are none.</summary>
    /// <value>A function that builds it, in the middle of the view and in the color of dimmed text; or
    /// <see langword="null"/> for nothing.</value>
    /// <remarks>It is built as the last row goes, and freed as the first comes. What it says of why there are none, such as that nothing matches, can be a binding.</remarks>
    public Func<Node>? Empty { get; init; }
}
