using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>Represents how a Windows list looks and is named, beside its rows.</summary>
public sealed record WinListOptions
{
    /// <summary>Initializes a new instance of the <see cref="WinListOptions"/> record.</summary>
    public WinListOptions()
    {
    }

    /// <summary>Gets or initializes what the list is called, for assistive technology.</summary>
    /// <value>The name, or <see langword="null"/> for none.</value>
    public string? Label { get; init; }

    /// <summary>Gets or initializes the least height of a row.</summary>
    /// <value>The height in pixels, which larger text or content exceeds. The default is 40, WinUI's own.</value>
    public float RowHeight { get; init; } = 40;

    /// <summary>Gets or initializes a value indicating whether each row has a check box at its start in place of the line in the accent color.</summary>
    /// <value><see langword="true"/> for the boxes, as WinUI draws those of a list several items are chosen in. The default is
    /// <see langword="false"/>.</value>
    /// <remarks>A press on a box turns its row over and leaves the others as they are.</remarks>
    public bool SelectionBoxes { get; init; }

    /// <summary>Gets or initializes a value indicating whether the list is its pane, and not a box in one.</summary>
    /// <value><see langword="true"/> for one that takes the room it is given and has no size of its own, as WinUI's do.
    /// The default is <see langword="false"/>.</value>
    /// <remarks>Put it in a flex row or column that has a size, such as a pane of a split view. It is as <c>Flex1().MinW(0).MinH(0)</c>
    /// makes a node.</remarks>
    public bool Fills { get; init; }

    /// <summary>Gets or initializes what shows in place of the rows while there are none.</summary>
    /// <value>A function that builds it, in the middle of the list; or <see langword="null"/> for nothing.</value>
    /// <remarks>It is built as the last row goes, and freed as the first comes. What it says of why there are none, such as that nothing matches, can be a binding.</remarks>
    public Func<Node>? Empty { get; init; }
}
