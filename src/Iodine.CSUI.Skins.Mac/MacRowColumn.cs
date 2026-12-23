using Iodine.CSUI;

namespace Iodine.CSUI.Skins.Mac;

/// <summary>Represents a column of a Mac table that makes rows only for the items in view: its title, how a row's cell is built, and whether pressing its header sorts by it.</summary>
/// <typeparam name="T">The type of the items the table's rows show.</typeparam>
/// <param name="Title">The column's title, in its header.</param>
/// <param name="Cell">Builds a row's cell. Rows are reused for other items, so it reads <see cref="VirtualRow{T}.Item"/> in bindings.</param>
/// <param name="Width">The column's width in points, or the least it may have where it fills the table.</param>
/// <param name="SortId">The id the table's sort descriptor names this column by, or <see langword="null"/> when pressing its header does not sort.</param>
/// <param name="Fills">Whether the column takes the room the others leave.</param>
public sealed record MacRowColumn<T>(string Title, Func<VirtualRow<T>, Node> Cell, float Width = 120, string? SortId = null, bool Fills = false);
