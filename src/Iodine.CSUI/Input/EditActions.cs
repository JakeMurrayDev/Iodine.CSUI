namespace Iodine.CSUI;

/// <summary>
/// Provides the actions that edit text: what a menu's Cut, Copy and Paste dispatch, and what a key binding may name.
/// </summary>
/// <remarks>
/// <para>
/// A focused text field, text area or selectable text handles them itself, and
/// <see cref="SignalWindow.CanDispatch{T}"/> says whether one applies now: Copy while there is a selection, Paste
/// while the clipboard holds text and the field takes edits, Undo while there is something to undo. A password field
/// copies and cuts nothing, and a read-only field changes nothing. Elsewhere they go, like any action, to the nearest
/// handler (<see cref="NodeExtensions.OnAction{T}(Node, Action{T})"/>); a list that selects several items handles
/// <see cref="SelectAll"/>, and a node with a <see cref="ChangeHistory"/> handles <see cref="Undo"/> and <see cref="Redo"/>.
/// </para>
/// <para>
/// The keys a field knows (Primary+X, C, V, A, Z) keep working without them. Keymap files name them
/// <c>edit::Cut</c>, <c>edit::Copy</c>, <c>edit::Paste</c>, <c>edit::SelectAll</c>, <c>edit::Undo</c>,
/// <c>edit::Redo</c> and <c>edit::Delete</c>.
/// </para>
/// </remarks>
public static class Edit
{
    /// <summary>Represents cutting the selection to the clipboard.</summary>
    public sealed record Cut
    {
        /// <summary>Initializes a new instance of the <see cref="Cut"/> record.</summary>
        public Cut()
        {
        }
    }

    /// <summary>Represents copying the selection to the clipboard.</summary>
    public sealed record Copy
    {
        /// <summary>Initializes a new instance of the <see cref="Copy"/> record.</summary>
        public Copy()
        {
        }
    }

    /// <summary>Represents pasting the clipboard's text over the selection.</summary>
    public sealed record Paste
    {
        /// <summary>Initializes a new instance of the <see cref="Paste"/> record.</summary>
        public Paste()
        {
        }
    }

    /// <summary>Represents selecting everything.</summary>
    public sealed record SelectAll
    {
        /// <summary>Initializes a new instance of the <see cref="SelectAll"/> record.</summary>
        public SelectAll()
        {
        }
    }

    /// <summary>Represents undoing the last edit.</summary>
    public sealed record Undo
    {
        /// <summary>Initializes a new instance of the <see cref="Undo"/> record.</summary>
        public Undo()
        {
        }
    }

    /// <summary>Represents making the last edit undone again.</summary>
    public sealed record Redo
    {
        /// <summary>Initializes a new instance of the <see cref="Redo"/> record.</summary>
        public Redo()
        {
        }
    }

    /// <summary>Represents deleting the selection without copying it.</summary>
    public sealed record Delete
    {
        /// <summary>Initializes a new instance of the <see cref="Delete"/> record.</summary>
        public Delete()
        {
        }
    }
}

/// <summary>The edit actions, in the order of <see cref="EditActionTypes.Ids"/>.</summary>
internal enum EditCommand : byte
{
    Cut,
    Copy,
    Paste,
    SelectAll,
    Undo,
    Redo,
    Delete,
}

internal static class EditActionTypes
{
    /// <summary>The type keys of the edit actions, indexed by <see cref="EditCommand"/>.</summary>
    internal static readonly int[] Ids =
    [
        TypeKey<Edit.Cut>.Id, TypeKey<Edit.Copy>.Id, TypeKey<Edit.Paste>.Id, TypeKey<Edit.SelectAll>.Id,
        TypeKey<Edit.Undo>.Id, TypeKey<Edit.Redo>.Id, TypeKey<Edit.Delete>.Id,
    ];
}
