using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>Files that differ, and which of them are chosen.</summary>
sealed class FileList
{
    readonly Signal<IReadOnlyList<FileChange>> _files = Signal<IReadOnlyList<FileChange>>([]);

    /// <param name="mode">Whether several can be chosen.</param>
    /// <param name="picked">Told when the user chooses.</param>
    /// <param name="acted">What Return or a double click does.</param>
    public FileList(SelectionMode mode, Action? picked = null, Action? acted = null)
    {
        Selection = new SelectionModel<string>(mode)
        {
            OnChange = (ReadOnlySpan<string> keys, ref ChangeDetails details) =>
            {
                if (details.Reason != ChangeReason.None && keys.Length > 0)
                {
                    picked?.Invoke();
                }
            },
        };
        var items = new ListCollection<FileChange, string>(() => _files.Value, static f => f.Path, static f => f.Name);
        AllChosen = items.Selected(Selection);
        List = new ListBox<string>(items, Selection)
        {
            OnAction = acted is null ? null : _ => acted(),
        };
    }

    public ListBox<string> List { get; }

    public SelectionModel<string> Selection { get; }

    public IReadOnlyList<FileChange> Files => _files.Value;

    /// <summary>The file whose diff shows: the first of those chosen.</summary>
    public FileChange? Chosen => Selection.TryGetFirst(out string? path) && List.Items.IndexOf(path) is >= 0 and var i ? _files.Value[i] : null;

    /// <summary>Every file chosen, in the order listed.</summary>
    public SelectedItems<FileChange, string> AllChosen { get; }

    /// <summary>Chooses a file that a menu is opened over, unless it is one of those chosen already.</summary>
    public void PointAt(string path)
    {
        if (!Selection.IsSelected(path))
        {
            var details = new ChangeDetails(ChangeReason.TriggerPress);
            Selection.Set([path], ref details);
        }
    }

    /// <summary>Lists other files. Those chosen stay chosen where they are still listed.</summary>
    /// <param name="files">The files.</param>
    /// <param name="chooses">Whether one must be chosen: where none of the old ones is left, the one in the first's place.</param>
    public void Take(IReadOnlyList<FileChange> files, bool chooses = true)
    {
        using var _ = BatchScope();
        using var untracked = UntrackScope();
        int place = Chosen is { } chosen ? _files.Value.ToList().IndexOf(chosen) : 0;
        var paths = files.Select(static f => f.Path).ToHashSet();
        string[] left = [.. _files.Value.Where(f => Selection.IsSelected(f.Path) && paths.Contains(f.Path)).Select(static f => f.Path)];
        if (left.Length == 0 && chooses && files.Count > 0)
        {
            left = [files[Math.Clamp(place, 0, files.Count - 1)].Path];
        }

        _files.Value = files;
        Choose(left);
    }

    public void Choose(ReadOnlySpan<string> paths)
    {
        var details = new ChangeDetails(ChangeReason.None);
        Selection.Set(paths, ref details);
    }
}
