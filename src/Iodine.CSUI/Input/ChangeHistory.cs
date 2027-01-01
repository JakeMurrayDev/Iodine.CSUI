namespace Iodine.CSUI;

/// <summary>
/// The changes a person made in an app, each with what makes it and what takes it back: what Undo and Redo go through.
/// <code>
/// var history = new ChangeHistory();
///
/// void Delete(Note note)
/// {
///     int at = notes.IndexOf(note);
///     history.Do("Delete note", () =&gt; notes.RemoveAt(at), () =&gt; notes.Insert(at, note));
/// }
///
/// Div().SizeFull().Undoes(history)                                                  // the keys, and the Edit menu
/// Text(() =&gt; history.NextUndo is { } name ? "Undo: " + name : "Nothing to undo")
/// </code>
/// </summary>
/// <remarks>
/// <para><see cref="NodeExtensions.Undoes(Node, ChangeHistory)"/> gives a node the keys and the actions
/// <see cref="Edit.Undo"/> and <see cref="Edit.Redo"/>. A text field keeps a history of its own, of its typing.</para>
/// <para>A step undone stays until another change is made, so it can be made again. An app can have several histories, such as
/// one for each document.</para>
/// <para>What a change does is one batch: bindings hear of it once. A change made by another, as it is made, undone or made
/// again, is part of that one and no step of its own, so undoing can call the methods that change things.</para>
/// </remarks>
public sealed class ChangeHistory
{
    /// <summary>A change, or several under one name, in the order they were made.</summary>
    readonly record struct Step(string Name, Action? Make, Action? Undo, Step[]? Parts = null);

    /// <summary>The steps, oldest first: those before <see cref="_done"/> can be undone, and the others were.</summary>
    readonly List<Step> _steps = [];
    readonly Signal<string?> _nextUndo = new(null);
    readonly Signal<string?> _nextRedo = new(null);
    readonly List<Step> _group = [];
    readonly int _limit = 200;
    string _groupName = "";
    int _done, _groups;
    bool _running;

    /// <summary>Initializes a new instance of the <see cref="ChangeHistory"/> class.</summary>
    public ChangeHistory()
    {
    }

    /// <summary>Gets or initializes the most steps kept; past it the oldest go.</summary>
    /// <value>The number of steps, a group being one. The default is 200.</value>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int Limit
    {
        get => _limit;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _limit = value;
        }
    }

    /// <summary>Gets or initializes the handler told that a change was undone, with its name, however it was asked for.</summary>
    /// <value>The handler, or <see langword="null"/> for none. It is the place to say what was undone.</value>
    public Action<string>? OnUndo { get; init; }

    /// <summary>Gets or initializes the handler told that a change was made again, with its name, however it was asked for.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    public Action<string>? OnRedo { get; init; }

    /// <summary>Gets a value indicating whether there is a change to undo, read as a signal.</summary>
    /// <value><see langword="true"/> if there is a change to undo; otherwise, <see langword="false"/>.</value>
    public bool CanUndo => _nextUndo.Value is not null;

    /// <summary>Gets a value indicating whether there is an undone change to make again, read as a signal.</summary>
    /// <value><see langword="true"/> if there is a change to make again; otherwise, <see langword="false"/>.</value>
    public bool CanRedo => _nextRedo.Value is not null;

    /// <summary>Gets the name of the change <see cref="Undo"/> would take back, read as a signal.</summary>
    /// <value>The name, or <see langword="null"/> with nothing to undo.</value>
    public string? NextUndo => _nextUndo.Value;

    /// <summary>Gets the name of the change <see cref="Redo"/> would make again, read as a signal.</summary>
    /// <value>The name, or <see langword="null"/> with nothing to make again.</value>
    public string? NextRedo => _nextRedo.Value;

    /// <summary>Makes a change and keeps it.</summary>
    /// <param name="name">What the change is, as a menu would say it after "Undo".</param>
    /// <param name="make">Makes the change, now and whenever it is made again.</param>
    /// <param name="undo">Takes the change back.</param>
    /// <remarks>A change that throws isn't kept.</remarks>
    public void Do(string name, Action make, Action undo)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(make);
        ArgumentNullException.ThrowIfNull(undo);
        using var _ = Reactive.BatchScope();
        if (_running)
        {
            make();
            return;
        }

        _running = true;
        try { make(); }
        finally { _running = false; }

        Keep(new Step(name, make, undo));
    }

    /// <summary>Keeps a change that is already made, such as where a drag ended.</summary>
    /// <param name="name">What the change is, as a menu would say it after "Undo".</param>
    /// <param name="make">Makes the change again.</param>
    /// <param name="undo">Takes the change back.</param>
    public void Add(string name, Action make, Action undo)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(make);
        ArgumentNullException.ThrowIfNull(undo);
        if (!_running)
        {
            Keep(new Step(name, make, undo));
        }
    }

    /// <summary>Makes one step of the changes kept until what it returns is disposed.</summary>
    /// <param name="name">What the changes are together.</param>
    /// <returns>The group, to dispose at its end: <c>using (history.Group("Import")) { … }</c>.</returns>
    /// <remarks>
    /// A group in another is part of it, and one that kept nothing leaves no step. One cut short by an exception keeps the
    /// changes made until then.
    /// </remarks>
    public GroupHandle Group(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_groups++ == 0)
        {
            _groupName = name;
        }

        return new GroupHandle(this);
    }

    /// <summary>Takes the last change back.</summary>
    /// <returns><see langword="true"/> if there was one; otherwise, <see langword="false"/>.</returns>
    /// <remarks>If taking it back throws, it stays the next to undo.</remarks>
    /// <exception cref="InvalidOperationException">A change is being made, or a group is open.</exception>
    public bool Undo() => Move(forward: false);

    /// <summary>Makes the change that was undone last again.</summary>
    /// <returns><see langword="true"/> if there was one; otherwise, <see langword="false"/>.</returns>
    /// <remarks>If making it throws, it stays the next to make again.</remarks>
    /// <exception cref="InvalidOperationException">A change is being made, or a group is open.</exception>
    public bool Redo() => Move(forward: true);

    /// <summary>Forgets every change, as when another document is opened.</summary>
    public void Clear()
    {
        _steps.Clear();
        _group.Clear();
        _done = 0;
        Tell();
    }

    void Keep(Step step)
    {
        if (_groups > 0)
        {
            _group.Add(step);
            return;
        }

        _steps.RemoveRange(_done, _steps.Count - _done);
        if (_steps.Count == _limit)
        {
            _steps.RemoveAt(0);
        }

        _steps.Add(step);
        _done = _steps.Count;
        Tell();
    }

    void EndGroup()
    {
        if (--_groups > 0 || _group.Count == 0)
        {
            return;
        }

        Step[] parts = [.. _group];
        _group.Clear();
        Keep(new Step(_groupName, null, null, parts));
    }

    bool Move(bool forward)
    {
        if (_running || _groups > 0)
        {
            throw new InvalidOperationException("Iodine: A change is undone or made again on its own, not while another is made or a group is open.");
        }

        if (forward ? _done == _steps.Count : _done == 0)
        {
            return false;
        }

        using var _ = Reactive.BatchScope();
        int from = _done;
        var step = _steps[forward ? from : from - 1];
        _running = true;
        try
        {
            Run(step, forward);
        }
        finally
        {
            _running = false;
        }

        if (_steps.Count > 0)
        {
            _done = forward ? from + 1 : from - 1;
        }

        Tell();
        (forward ? OnRedo : OnUndo)?.Invoke(step.Name);
        return true;
    }

    static void Run(in Step step, bool forward)
    {
        if (step.Parts is not { } parts)
        {
            (forward ? step.Make : step.Undo)!();
            return;
        }

        for (int i = 0; i < parts.Length; i++)
        {
            Run(parts[forward ? i : parts.Length - 1 - i], forward);
        }
    }

    void Tell()
    {
        using var _ = Reactive.BatchScope();
        _nextUndo.Value = _done > 0 ? _steps[_done - 1].Name : null;
        _nextRedo.Value = _done < _steps.Count ? _steps[_done].Name : null;
    }

    /// <summary>Represents a group started by <see cref="Group"/>; disposing it ends the group.</summary>
    public readonly ref struct GroupHandle : IDisposable
    {
        readonly ChangeHistory? _history;

        internal GroupHandle(ChangeHistory history) => _history = history;

        /// <inheritdoc />
        public void Dispose() => _history?.EndGroup();
    }
}
