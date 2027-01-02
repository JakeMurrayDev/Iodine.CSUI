using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>A file in a list. The working copy has the same one in two lists when a part of it is staged.</summary>
readonly record struct FileKey(DiffSource In, string Path);

/// <summary>Files that differ, and which of them are chosen.</summary>
sealed class FileList
{
    readonly Signal<IReadOnlyList<FileChange>> _files = Signal<IReadOnlyList<FileChange>>([]);
    readonly DiffSource _source;

    /// <param name="source">What the files differ in.</param>
    /// <param name="selection">What is chosen. Lists that share it have one choice between them.</param>
    public FileList(DiffSource source, SelectionModel<FileKey> selection)
    {
        (_source, Selection) = (source, selection);
        Items = new ListCollection<FileChange, FileKey>(() => _files.Value, KeyOf, static f => f.Name);
        AllChosen = Items.Selected(selection);
    }

    public ListCollection<FileChange, FileKey> Items { get; }

    public SelectionModel<FileKey> Selection { get; }

    public IReadOnlyList<FileChange> Files => _files.Value;

    /// <summary>The first file chosen, if it is in this list.</summary>
    public FileChange? Chosen => Selection.TryGetFirst(out var key) ? Find(key) : null;

    /// <summary>Every file chosen in this list, in its order.</summary>
    public SelectedItems<FileChange, FileKey> AllChosen { get; }

    public FileKey KeyOf(FileChange file) => new(_source, file.Path);

    public FileChange? Find(FileKey key) => Items.IndexOf(key) is >= 0 and var i ? _files.Value[i] : null;

    /// <summary>Lists other files. Those chosen stay chosen where they are still listed.</summary>
    public void Take(IReadOnlyList<FileChange> files) => _files.Value = files;

    public void ChooseFirst()
    {
        if (_files.Peek() is [var first, ..])
        {
            Selection.Replace(KeyOf(first));
        }
        else
        {
            Selection.Clear();
        }
    }
}
