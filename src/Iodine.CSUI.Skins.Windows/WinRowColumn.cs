using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>Represents a column of a Windows table that makes rows only for the items in view: its title, how a row's cell is built, and whether pressing its header sorts by it.</summary>
/// <typeparam name="T">The type of the items the table's rows show.</typeparam>
public sealed record WinRowColumn<T> : WinTableColumn<T>
{
    /// <summary>Initializes a new instance of the <see cref="WinRowColumn{T}"/> record.</summary>
    /// <param name="Title">The column's title, in its header.</param>
    /// <param name="Cell">Builds a row's cell. Rows are reused for other items, so it reads <see cref="VirtualRow{T}.Item"/> in bindings.</param>
    /// <param name="Width">The column's width in pixels at the usual text size, growing with it, or the least it may shrink to where it fills the table.</param>
    /// <param name="SortId">The id the table's sort descriptor names this column by, or <see langword="null"/> when pressing its header does not sort.</param>
    /// <param name="Fills">Whether the column takes the room the others leave.</param>
    public WinRowColumn(string Title, Func<VirtualRow<T>, Node> Cell, float Width = 140, string? SortId = null, bool Fills = false)
        : base(Title, Width, SortId, Fills) => this.Cell = Cell;

    /// <summary>Gets or initializes what builds a row's cell.</summary>
    /// <value>A function that builds the cell. Rows are reused for other items, so it reads <see cref="VirtualRow{T}.Item"/> in bindings.</value>
    public Func<VirtualRow<T>, Node> Cell { get; init; }
}
