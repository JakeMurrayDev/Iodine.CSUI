using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>Represents how a Windows table looks and is named, beside its rows and columns.</summary>
/// <typeparam name="T">The type of the items the table's rows show.</typeparam>
public sealed record WinTableOptions<T>
{
    /// <summary>Initializes a new instance of the <see cref="WinTableOptions{T}"/> record.</summary>
    public WinTableOptions()
    {
    }

    /// <summary>Gets or initializes what the table is called, for assistive technology.</summary>
    /// <value>The name, or <see langword="null"/> for none.</value>
    public string? Label { get; init; }

    /// <summary>Gets or initializes the least height of a row.</summary>
    /// <value>The height in pixels, which larger text or content exceeds. The default is 36.</value>
    public float RowHeight { get; init; } = 36;

    /// <summary>Gets or initializes what names a row to assistive technology.</summary>
    /// <value>Writes an item's name into the text it is given, or <see langword="null"/> for the text of the row's first cell.</value>
    /// <remarks>No string is made until a screen reader asks for the name, so a virtual table's rows are named anew for nothing as it scrolls.</remarks>
    public Action<TextBuilder, T>? RowName { get; init; }

    /// <summary>Gets or initializes a value indicating whether the table has a check box for each row, before its columns, and one over them for all.</summary>
    /// <value><see langword="true"/> for the boxes, as WinUI draws those of a list several items are chosen in. The default is
    /// <see langword="false"/>.</value>
    /// <remarks>A press on a box turns its row over and leaves the others as they are; the rest of the row selects as it does
    /// without boxes. The column's id is <c>"selection"</c>.</remarks>
    public bool SelectionBoxes { get; init; }

    /// <summary>Gets or initializes a value indicating whether the table is its pane, and not a box in one.</summary>
    /// <value><see langword="true"/> for one that takes the room it is given and has no height of its own. The default is
    /// <see langword="false"/>.</value>
    /// <remarks>Put it in a flex row or column that has a size, such as a pane of a split view. It is as <c>Flex1().MinW(0).MinH(0)</c>
    /// makes a node.</remarks>
    public bool Fills { get; init; }

    /// <summary>Gets or initializes what shows in place of the rows while there are none.</summary>
    /// <value>A function that builds it, in the middle of the table under the header; or <see langword="null"/> for nothing.</value>
    public Func<Node>? Empty { get; init; }
}
