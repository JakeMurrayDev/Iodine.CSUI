using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

/// <summary>Represents how a list or a table looks and is named, beside its rows.</summary>
public sealed record MacListOptions
{
    /// <summary>Initializes a new instance of the <see cref="MacListOptions"/> record.</summary>
    public MacListOptions()
    {
    }

    /// <summary>Gets or initializes what the list or table is called, for assistive technology.</summary>
    /// <value>The name, or <see langword="null"/> for none.</value>
    public string? Label { get; init; }

    /// <summary>Gets or initializes the height of a row.</summary>
    /// <value>The height in points. The default is 24, AppKit's own.</value>
    public float RowHeight { get; init; } = 24;

    /// <summary>Gets or initializes a value indicating whether the list or table is its pane, and not a box in one.</summary>
    /// <value><see langword="true"/> for one that takes the room it is given, without a size, a border or round corners of its own, as AppKit has without a bezel.
    /// The default is <see langword="false"/>.</value>
    /// <remarks>Put it in a flex row or column that has a size, such as a pane of a split view. It is as <c>Flex1().MinW(0).MinH(0)</c>
    /// makes a node, and keeps its background.</remarks>
    public bool Fills { get; init; }

    /// <summary>Gets or initializes what shows in place of the rows while there are none.</summary>
    /// <value>A function that builds it, in the middle of the list or table and in the color of secondary text; or
    /// <see langword="null"/> for nothing.</value>
    /// <remarks>It is built as the last row goes, and freed as the first comes. What it says of why there are none, such as that nothing matches, can be a binding.</remarks>
    public Func<Node>? Empty { get; init; }
}
