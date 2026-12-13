using System.Collections.Immutable;

namespace Iodine.CSUI.Tracker;

/// <summary>
/// What someone has changed in an issue and not saved: kept per issue, apart from any row or editor showing it, so
/// sorting, filtering, scrolling, selecting another issue or closing a window loses none of it.
/// </summary>
public sealed class Draft
{
    public Draft(Issue saved)
    {
        Id = saved.Id;
        _base = new Signal<Issue>(saved);
        Title = new Signal<string>(saved.Title);
        Status = new Signal<IssueStatus>(saved.Status);
        Priority = new Signal<Priority>(saved.Priority);
        Description = new Signal<string>(saved.Description);
        Formats = new Signal<ImmutableArray<FormatRun>>(saved.Formats);
        Labels = new SelectionModel<string>(SelectionMode.Multiple);
        var details = new ChangeDetails(ChangeReason.None);
        Labels.Set(saved.Labels.AsSpan(), ref details);
    }

    readonly Signal<Issue> _base;

    public int Id { get; }

    /// <summary>Gets the issue as saved when the draft began, or when it was last saved; reading it tracks it.</summary>
    public Issue Base => _base.Value;

    public Signal<string> Title { get; }

    public Signal<IssueStatus> Status { get; }

    public Signal<Priority> Priority { get; }

    public Signal<string> Description { get; }

    /// <summary>Gets the description's formats, as an editor last reported them: bold, italic, underline and strikethrough only.</summary>
    public Signal<ImmutableArray<FormatRun>> Formats { get; }

    public SelectionModel<string> Labels { get; }

    /// <summary>Gets whether a save is under way.</summary>
    public Signal<bool> Saving { get; } = new(false);

    /// <summary>Gets the change saving would make, or whether there is one; reading it tracks every part of the draft.</summary>
    public bool IsDirty =>
        Differs(_base.Value);

    bool Differs(Issue saved) =>
        Title.Value.Trim() != saved.Title || Status.Value != saved.Status || Priority.Value != saved.Priority
        || Description.Value != saved.Description || !Formats.Value.SequenceEqual(saved.Formats)
        || !SortedLabels().SequenceEqual(saved.Labels);

    public bool PeekDirty() => Untrack(() => IsDirty);

    /// <summary>The issue as the draft has it, to save.</summary>
    public Issue ToIssue() => Untrack(() => _base.Value with
    {
        Title = Title.Value.Trim(),
        Status = Status.Value,
        Priority = Priority.Value,
        Labels = SortedLabels(),
        Description = Description.Value,
        Formats = Formats.Value,
        Updated = DateTime.UtcNow.Ticks,
    });

    /// <summary>Gets a number that changes each time the draft is put back, so editors show it afresh.</summary>
    public Signal<int> Resets { get; } = new(0);

    /// <summary>Puts every part of the draft back to the issue as saved.</summary>
    public void Reset()
    {
        var saved = _base.Peek();
        using var batch = Reactive.BatchScope();
        Title.Value = saved.Title;
        Status.Value = saved.Status;
        Priority.Value = saved.Priority;
        Description.Value = saved.Description;
        Formats.Value = saved.Formats;
        var details = new ChangeDetails(ChangeReason.None);
        Labels.Set(saved.Labels.AsSpan(), ref details);
        Resets.Value = Resets.Peek() + 1;
    }

    /// <summary>Takes a newly saved issue as the draft's base: what the draft holds beyond it stays a change.</summary>
    public void Saved(Issue issue) => _base.Value = issue;

    /// <summary>Keeps only bold, italic, underline and strikethrough, dropping plain runs.</summary>
    public static ImmutableArray<FormatRun> Normalize(FormatRunEnumerator runs)
    {
        var kept = ImmutableArray.CreateBuilder<FormatRun>();
        foreach (var run in runs)
        {
            var flags = run.Format.Flags & (FormatFlags.Bold | FormatFlags.Italic | FormatFlags.Underline | FormatFlags.Strikethrough);
            if (flags != FormatFlags.None && run.Length > 0)
            {
                kept.Add(new FormatRun(run.Start, run.Length, new TextFormat(flags)));
            }
        }

        return kept.ToImmutable();
    }

    ImmutableArray<string> SortedLabels() => [.. Labels.ToImmutableArray().Order(StringComparer.Ordinal)];

    static T Untrack<T>(Func<T> read) => UI.Untrack(read);
}

/// <summary>The drafts of every issue someone has opened, by id.</summary>
public sealed class DraftSet
{
    readonly Dictionary<int, Draft> _drafts = [];
    readonly Signal<int> _version = new(0);

    /// <summary>Gets the draft of an issue, making a clean one if there is none.</summary>
    public Draft For(Issue issue)
    {
        if (!_drafts.TryGetValue(issue.Id, out var draft))
        {
            _drafts[issue.Id] = draft = new Draft(issue);
            _version.Value = _version.Peek() + 1;
        }

        return draft;
    }

    /// <summary>Gets an issue's draft if it has one, tracking the set.</summary>
    public Draft? Find(int id)
    {
        _ = _version.Value;
        return _drafts.GetValueOrDefault(id);
    }

    /// <summary>Whether an issue has changes not saved, tracking the draft.</summary>
    public bool IsDirty(int id) => Find(id)?.IsDirty == true;

    /// <summary>The drafts with changes not saved, in id order, without tracking.</summary>
    public List<Draft> Dirty() => [.. _drafts.Values.Where(d => d.PeekDirty()).OrderBy(d => d.Id)];

    public int Count => _drafts.Count;

    /// <summary>How many drafts hold changes not saved, tracking every draft.</summary>
    public int CountDirty()
    {
        _ = _version.Value;
        int n = 0;
        foreach (var draft in _drafts.Values)
        {
            if (draft.IsDirty)
            {
                n++;
            }
        }

        return n;
    }

    /// <summary>Forgets an issue's draft, and so its changes.</summary>
    public void Drop(int id)
    {
        if (_drafts.Remove(id))
        {
            _version.Value = _version.Peek() + 1;
        }
    }

    /// <summary>Forgets the drafts that hold no change, except those still in use.</summary>
    public void DropClean(Func<int, bool> inUse)
    {
        List<int>? clean = null;
        foreach (var (id, draft) in _drafts)
        {
            if (!inUse(id) && !draft.PeekDirty() && !draft.Saving.Peek())
            {
                (clean ??= []).Add(id);
            }
        }

        if (clean is null)
        {
            return;
        }

        foreach (int id in clean)
        {
            _drafts.Remove(id);
        }

        _version.Value = _version.Peek() + 1;
    }
}
