using Iodine.CSUI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

/// <summary>Represents what the columns of Windows tables share: the title, the width, and how the column sorts, hides and is edited.</summary>
/// <typeparam name="T">The type of the items the table's rows show.</typeparam>
public abstract record WinTableColumn<T>
{
    private protected WinTableColumn(string title, float width, string? sortId, bool fills) =>
        (Title, Width, SortId, Fills) = (title, width, sortId, fills);

    /// <summary>Gets or initializes the column's title.</summary>
    /// <value>The text in its header, or the header's name to assistive technology where <see cref="Header"/> builds it.</value>
    public string Title { get; init; }

    /// <summary>Gets or initializes the column's width.</summary>
    /// <value>The width in pixels at the usual text size, growing with it. Where the column fills the table, the least
    /// it may shrink to, whatever the text size.</value>
    public float Width { get; init; }

    /// <summary>Gets or initializes the id the table's sort descriptor names the column by.</summary>
    /// <value>The id, or <see langword="null"/> when pressing its header does not sort.</value>
    public string? SortId { get; init; }

    /// <summary>Gets or initializes a value indicating whether the column takes the room the others leave.</summary>
    /// <value><see langword="true"/> to share that room with the others that fill; <see langword="false"/> to keep its width.</value>
    public bool Fills { get; init; }

    /// <summary>Gets or initializes the id the table names the column's cells by.</summary>
    /// <value>The id that <see cref="HL.Table{TKey}.FocusCell"/>, <see cref="HL.Table{TKey}.BeginEdit"/> and
    /// <see cref="HL.Table{TKey}.EditedCell"/> use. The default is <see langword="null"/>, for <see cref="SortId"/> or, without
    /// one, <see cref="Title"/>.</value>
    public string? Id { get; init; }

    /// <summary>Gets or initializes what builds the column's header in place of its title's text.</summary>
    /// <value>A function that builds the node, or <see langword="null"/> for <see cref="Title"/>.</value>
    public Func<Node>? Header { get; init; }

    /// <summary>Gets or initializes where the header and the cells sit in the column.</summary>
    /// <value>The start by default; <see cref="Alignment.End"/> for a column of numbers.</value>
    public Alignment Align { get; init; } = Alignment.Start;

    /// <summary>Gets or initializes whether the column is hidden.</summary>
    /// <value>A function read as a signal, or <see langword="null"/> for never.</value>
    public Func<bool>? Hidden { get; init; }

    /// <summary>Gets or initializes how wide the table must be for the column to show.</summary>
    /// <value>The table's width in pixels at the usual text size, growing with it, below which the column hides. The default is 0,
    /// for always.</value>
    public float ShowsFrom { get; init; }

    /// <summary>Gets or initializes what edits a cell of the column in its place.</summary>
    /// <value>A function that makes the editor of an item's cell as its edit begins, or <see langword="null"/> when the cells can't be
    /// edited.</value>
    /// <remarks><see cref="HL.Table{TKey}.Editable"/> says what begins an edit and what ends it.</remarks>
    public Func<T, HL.TableCellEditor>? Editor { get; init; }

    /// <summary>Gets or initializes which items' cells <see cref="Editor"/> edits.</summary>
    /// <value>A function that says whether an item's can be, or <see langword="null"/> for all.</value>
    public Func<T, bool>? CanEdit { get; init; }
}
