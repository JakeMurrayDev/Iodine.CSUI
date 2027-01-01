using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>Represents a cell of a <see cref="Table{TKey}"/>.</summary>
/// <typeparam name="TKey">The type of the rows' keys.</typeparam>
/// <param name="Key">The key of the cell's row.</param>
/// <param name="Column">The id of the cell's column.</param>
public readonly record struct TableCell<TKey>(TKey Key, string Column)
    where TKey : notnull;

/// <summary>Represents how the edit of a table's cell ended.</summary>
/// <typeparam name="TKey">The type of the rows' keys.</typeparam>
/// <param name="Key">The key of the cell's row.</param>
/// <param name="Column">The id of the cell's column.</param>
/// <param name="Kept">Whether what was entered was kept.</param>
/// <param name="Problem">Why what was entered couldn't be kept as the person went elsewhere, or <see langword="null"/>.</param>
public readonly record struct TableCellEdit<TKey>(TKey Key, string Column, bool Kept, string? Problem)
    where TKey : notnull;

/// <summary>
/// Represents what edits one cell of a table, made as the edit begins (<see cref="Table{TKey}.Editable"/>): the nodes typed or
/// chosen in, and how what was entered is kept.
/// </summary>
/// <example>
/// <code>
/// table.Editable("name", id =>
/// {
///     var draft = Signal(people[id].Name);
///     return new TableCellEditor(TextField(draft), () => people.Rename(id, draft.Value));
/// });
/// </code>
/// </example>
public sealed class TableCellEditor
{
    /// <summary>Initializes a new instance of the <see cref="TableCellEditor"/> class.</summary>
    /// <param name="content">The editor: a text field, a combo box, or any nodes. It is made as wide as its
    /// cell, and its first Tab stop takes focus, with its text selected.</param>
    /// <param name="commit">Keeps what was entered and returns <see langword="null"/>, or returns why it can't be kept.</param>
    public TableCellEditor(Node content, Func<string?> commit)
    {
        ArgumentNullException.ThrowIfNull(commit);
        Content = content;
        Commit = commit;
    }

    /// <summary>Gets the editor's nodes.</summary>
    /// <value>The node that goes over the cell.</value>
    public Node Content { get; }

    /// <summary>Gets what keeps what was entered.</summary>
    /// <value>A function that keeps it and returns <see langword="null"/>, or returns why it can't be kept, in words for the person.</value>
    public Func<string?> Commit { get; }

    /// <summary>Gets or initializes the least width of the editor.</summary>
    /// <value>The width in pixels, for an editor that needs more than a narrow column has. The default is 0, for the width of the
    /// cell.</value>
    public float MinWidth { get; init; }

    /// <summary>Gets or initializes what is wrong with what is entered now, to say it as it is typed.</summary>
    /// <value>A function read as a signal that returns the problem, or <see langword="null"/> while there is none; or
    /// <see langword="null"/> to find problems only as it is kept. While it returns one, the edit can't be kept.</value>
    public Func<string?>? Problem { get; init; }
}
