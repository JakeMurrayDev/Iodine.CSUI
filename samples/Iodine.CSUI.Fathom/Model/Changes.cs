using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>What the working copy holds that the last commit doesn't, in two lists as git keeps it, and the commit being written.</summary>
sealed class Changes
{
    readonly Workspace _workspace;
    readonly Signal<WorkingCopy> _copy = Signal(WorkingCopy.Clean);

    public Changes(Workspace workspace)
    {
        _workspace = workspace;
        Unstaged = new FileList(SelectionMode.Multiple, () => Staged!.Choose([]), StageChosen);
        Staged = new FileList(SelectionMode.Multiple, () => Unstaged.Choose([]), UnstageChosen);
        Diff = new DiffModel(workspace);
    }

    public FileList Unstaged { get; }

    public FileList Staged { get; }

    /// <summary>The diff of the file chosen in either list.</summary>
    public DiffModel Diff { get; }

    /// <summary>Whether the working copy has been read.</summary>
    public Signal<bool> Known { get; } = Signal(false);

    /// <summary>The message of the commit being written.</summary>
    public Signal<string> Message { get; } = Signal("");

    public Signal<bool> Committing { get; } = Signal(false);

    /// <summary>Whether the user is being asked if the changes to <see cref="Discarding"/> may be thrown away.</summary>
    public Signal<bool> Asking { get; } = Signal(false);

    /// <summary>The files asked about.</summary>
    public IReadOnlyList<FileChange> Discarding { get; private set; } = [];

    /// <summary>How many files differ.</summary>
    public int Count => _copy.Value.Staged.Count + _copy.Value.Unstaged.Count;

    public bool CanCommit => _copy.Value.Staged.Count > 0 && !string.IsNullOrWhiteSpace(Message.Value) && !Committing.Value;

    /// <summary>What follows the lists' selections. The view makes it, so that it ends with it.</summary>
    /// <remarks>
    /// A change on disk makes another working copy of the same files, whose diffs may differ. Choosing more files leaves the
    /// first one, whose diff shows, as it is.
    /// </remarks>
    public void Follow()
    {
        var chosen = Memo(() => (Staged: Staged.Chosen, Unstaged: Unstaged.Chosen));
        Watch(() => (Copy: _copy.Value, Chosen: chosen.Value), now =>
        {
            var (staged, unstaged) = now.Chosen;
            Diff.Show(staged is null ? DiffSource.Unstaged : DiffSource.Staged, null, staged ?? unstaged);
        });
    }

    public void Take(WorkingCopy copy)
    {
        using var _ = BatchScope();
        bool staged = Staged.Chosen is not null;
        _copy.Value = copy;
        Known.Value = true;
        // one file stays chosen, in the list the last one was in while that has any
        bool inStaged = copy.Staged.Count > 0 && (staged || copy.Unstaged.Count == 0);
        Staged.Take(copy.Staged, chooses: inStaged);
        Unstaged.Take(copy.Unstaged, chooses: !inStaged);
    }

    public void StageChosen() => Stage([.. Unstaged.AllChosen]);

    public void UnstageChosen() => Unstage([.. Staged.AllChosen]);

    public void StageAll() => Stage(Unstaged.Files);

    public void UnstageAll() => Unstage(Staged.Files);

    void Stage(IReadOnlyList<FileChange> files)
    {
        if (files.Count > 0)
        {
            _workspace.Act(() => _workspace.Repository.Stage(files));
        }
    }

    void Unstage(IReadOnlyList<FileChange> files)
    {
        bool hasCommits = _workspace.State.Peek().Head is not null;
        if (files.Count > 0)
        {
            _workspace.Act(() => _workspace.Repository.Unstage(files, hasCommits));
        }
    }

    /// <summary>Whether part of the diff shown can be staged or unstaged: all of it is read, and git knows the file.</summary>
    public bool TakesParts => Diff.File.Value is { Kind: ChangeKind.Modified or ChangeKind.Renamed } && !Diff.Reading.Value && Diff.Document is not null;

    /// <summary>Stages some of the lines shown, or unstages them where they are staged.</summary>
    /// <param name="first">The first line.</param>
    /// <param name="end">The line after the last.</param>
    public void MoveLines(int first, int end)
    {
        if (TakesParts && Diff.Document is { } document)
        {
            bool unstages = Diff.Source == DiffSource.Staged;
            if (document.MakePatch(i => i >= first && i < end, unstages) is { } patch)
            {
                _workspace.Act(() => _workspace.Repository.ApplyToIndex(patch, unstages));
            }
        }
    }

    public void MoveHunk(int line)
    {
        if (Diff.Document is { } document)
        {
            var (first, end) = document.HunkOf(line, Diff.Read);
            MoveLines(first, end);
        }
    }

    /// <summary>Asks before the changes to the files chosen are thrown away. Files git doesn't know can't be put back, so they are left out.</summary>
    public void AskToDiscard()
    {
        Discarding = [.. Unstaged.AllChosen.Where(CanDiscard)];
        Asking.Value = true;
    }

    public bool CanDiscardChosen => !Asking.Value && Unstaged.AllChosen.Any(CanDiscard);

    static bool CanDiscard(FileChange file) => file.Kind is ChangeKind.Modified or ChangeKind.Deleted or ChangeKind.TypeChanged;

    /// <summary>Puts the files asked about back as they are staged or committed.</summary>
    public void Discard()
    {
        var files = Discarding;
        _workspace.Act(() =>
        {
            foreach (var file in files)
            {
                _workspace.Repository.Discard(file);
            }
        });
    }

    public void Commit()
    {
        string message = Message.Peek();
        Committing.Value = true;
        bool done = false;
        _workspace.Act(
            () => done = _workspace.Repository.Commit(message) is { } refused ? throw new GitException(refused) : true,
            () =>
            {
                using var _ = BatchScope();
                Committing.Value = false;
                // what was typed since then is of the next commit
                if (done && Message.Peek() == message)
                {
                    Message.Value = "";
                }
            });
    }
}
