using System.Text;

using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// The commits, as a table lists them: they show from the first ones git writes, while the rest are read. A search looks
/// through them in the background, and what it has found so far shows as well.
/// </summary>
sealed class History
{
    /// <summary>How many of the newest commits are listed at once where git must walk all of them before it can put them in order.</summary>
    const int FirstLook = 1000;

    /// <summary>How long a selection must rest before what it names is read, so that a held arrow key reads one commit, not all it passes.</summary>
    static readonly TimeSpan s_rest = TimeSpan.FromMilliseconds(40);

    readonly Workspace _workspace;
    readonly Signal<CommitLog> _log = Signal(new CommitLog());
    readonly Signal<RowList> _read = Signal(RowList.Empty);
    readonly Signal<int> _lanes = Signal(1);
    readonly Signal<RowList?> _found = Signal<RowList?>(null);
    readonly Signal<string?> _selected = Signal<string?>(null);
    GraphPages _graph;
    TaskHandle? _reading, _searching, _opening;
    (string Hash, bool Show)? _wanted;
    bool _moving;

    public History(Workspace workspace)
    {
        _workspace = workspace;
        _graph = new GraphPages(_log.Peek());
        Selection = new SelectionModel<int> { OnChange = Chosen };
        Table = new Table<int>(new RowKeys(() => Rows), Selection);
        Files = new FileList(SelectionMode.Single);
        Diff = new DiffModel(workspace);
    }

    public Table<int> Table { get; }

    public SelectionModel<int> Selection { get; }

    /// <summary>The commit the details are of, by its hash.</summary>
    public string? Selected => _selected.Value;

    /// <summary>The first line of its message.</summary>
    public string? SelectedSubject => _selected.Value is { } hash && _log.Value.Find(hash) is >= 0 and var row ? Encoding.UTF8.GetString(_log.Value.SubjectOf(row)) : null;

    /// <summary>The commit chosen, once it is read.</summary>
    public Signal<CommitDetails?> Details { get; } = Signal<CommitDetails?>(null);

    /// <summary>The files that commit changed.</summary>
    public FileList Files { get; }

    /// <summary>The diff of the one chosen.</summary>
    public DiffModel Diff { get; }

    /// <summary>Whether commits are still being read.</summary>
    public Signal<bool> Reading { get; } = Signal(false);

    /// <summary>What to look for in subjects, authors and hashes.</summary>
    public Signal<string> Query { get; } = Signal("");

    /// <summary>Whether the search has more to look through.</summary>
    public Signal<bool> Searching { get; } = Signal(false);

    /// <summary>The log the rows are of.</summary>
    public CommitLog Log => _log.Value;

    /// <summary>How many commits have been read.</summary>
    public int Read => _read.Value.Count;

    /// <summary>The most lanes the graph has had side by side so far.</summary>
    public int Lanes => _lanes.Value;

    /// <summary>The rows the table lists. Each row asks for them as it is reused, so they are made only when they change.</summary>
    public RowList Rows => _found.Value ?? _read.Value;

    /// <summary>The names on each commit, by its hash, the checked out branch first.</summary>
    public Dictionary<string, Ref[]>.AlternateLookup<ReadOnlySpan<char>> Names { get; private set; } = new Dictionary<string, Ref[]>().GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The graph's lines at a row.</summary>
    public (GraphPage Page, int Row) GraphAt(int row) => _graph.At(row, _read.Peek().Count);

    /// <summary>What follows the selection and the search field. The view makes it, so that it ends with it.</summary>
    public void Follow()
    {
        Effect(() =>
        {
            string? hash = _selected.Value;
            Untrack(() => Open(hash));
        });
        Effect(() =>
        {
            string query = Query.Value.Trim();
            Untrack(() => Search(query));
        });
        Effect(() =>
        {
            var file = Files.Chosen;
            Untrack(() => Diff.Show(DiffSource.Commit, Details.Peek()?.Hash, file));
        });
    }

    /// <summary>Reads the commits again after a name moved. The ones listed stay until there are as many new ones as the view needs.</summary>
    public void Reload(RepositoryState state)
    {
        _reading?.Cancel();
        Names = NamesOf(state).GetAlternateLookup<ReadOnlySpan<char>>();
        bool first = _read.Peek().Count == 0;
        if (first && state.Head is { } head)
        {
            _wanted = (head, false);
        }

        CommitLog log = new();
        _reading = _workspace.Run(async ctx =>
        {
            if (first && !_workspace.Repository.ListsInOrderAtOnce)
            {
                CommitLog look = new();
                await ctx.Background(cancel => _workspace.Repository.ReadLog(state, look.Parse, inOrder: false, most: FirstLook, cancel: cancel));
                Take(look, look.Read);
            }

            var progress = new Progress(ctx.Dispatcher, read =>
            {
                if (!ctx.CancellationToken.IsCancellationRequested && (_log.Peek() == log || read >= LastShown() + 100))
                {
                    Take(log, read);
                }
            });
            await ctx.Background(cancel => _workspace.Repository.ReadLog(
                state,
                bytes =>
                {
                    log.Parse(bytes);
                    progress.Report(log.Read);
                },
                cancel: cancel));
            Take(log, log.Read);
            _wanted = null;
        }, Reading);
    }

    int LastShown() => Table.Layout is VirtualList<int> list ? list.Rendered.End : 0;

    static Dictionary<string, Ref[]> NamesOf(RepositoryState state) => state.Refs.GroupBy(static r => r.Hash)
        .ToDictionary(static g => g.Key, g => g.OrderBy(r => r.Kind == RefKind.Branch && r.Name == state.Branch ? -1 : (int)r.Kind).ToArray());

    /// <summary>Lists what has been read, from another log or more of the same one.</summary>
    void Take(CommitLog log, int read)
    {
        using var _ = BatchScope();
        if (_log.Peek() != log)
        {
            string? selected = _wanted?.Hash ?? _selected.Peek();
            _graph = new GraphPages(log);
            _log.Value = log;
            _read.Value = RowList.Empty;
            _found.Value = Query.Peek().Trim().Length > 0 ? RowList.Empty : null;
            Move(static (selection, _) =>
            {
                var details = new ChangeDetails(ChangeReason.None);
                selection.Clear(ref details);
            }, 0);
            _wanted = selected is null ? null : (selected, _wanted?.Show ?? false);
            Search(Query.Peek().Trim());
        }

        _read.Value = new EveryRow(read);
        _lanes.Value = log.MostLanes;
        if (_wanted is { } wanted && log.Find(wanted.Hash) is >= 0 and var row && row < read)
        {
            _wanted = null;
            Select(row, wanted.Show);
        }
    }

    /// <summary>Changes the selection without it counting as the user's choice.</summary>
    void Move(Action<SelectionModel<int>, int> move, int row)
    {
        _moving = true;
        move(Selection, row);
        _moving = false;
    }

    void Select(int row, bool show)
    {
        Move(static (selection, row) =>
        {
            var details = new ChangeDetails(ChangeReason.None);
            selection.Set([row], ref details);
        }, row);
        _selected.Value = _log.Peek().HashOf(row);
        if (show && Rows.IndexOf(row) is >= 0 and var index)
        {
            Table.Layout?.ScrollToIndex(index, ScrollAlign.Center);
        }
    }

    /// <summary>Chooses a commit that a menu is opened over, unless it is the one chosen already.</summary>
    public void PointAt(int row)
    {
        if (!Selection.IsSelected(row))
        {
            var details = new ChangeDetails(ChangeReason.TriggerPress);
            Selection.Set([row], ref details);
        }
    }

    void Chosen(ReadOnlySpan<int> rows, ref ChangeDetails details)
    {
        if (!_moving)
        {
            _wanted = null;
            _selected.Value = rows.Length > 0 ? _log.Peek().HashOf(rows[0]) : null;
        }
    }

    /// <summary>Selects a commit and scrolls to it, as soon as it has been read.</summary>
    public void GoTo(string hash)
    {
        using var _ = BatchScope();
        int row = _log.Peek().Find(hash);
        if (row >= 0 && row < _read.Peek().Count)
        {
            if (Untrack(() => Rows).IndexOf(row) < 0)
            {
                Query.Value = "";
                _found.Value = null;
            }

            Select(row, show: true);
        }
        else
        {
            _wanted = (hash, true);
        }
    }

    // ---- the commit chosen ----

    void Open(string? hash)
    {
        _opening?.Cancel();
        if (hash is null)
        {
            Details.Value = null;
            Files.Take([]);
            return;
        }

        if (Details.Peek()?.Hash == hash)
        {
            return;
        }

        _opening = _workspace.Run(async ctx =>
        {
            await ctx.Delay(s_rest);
            var details = await ctx.Background(cancel => _workspace.Repository.ReadCommit(hash, cancel));
            using var _ = BatchScope();
            Details.Value = details;
            Files.Take(details.Files);
        });
    }

    // ---- searching ----

    void Search(string query)
    {
        _searching?.Cancel();
        if (query.Length == 0)
        {
            int kept = Selection.TryGetFirst(out int row) ? row : -1;
            Searching.Value = false;
            _found.Value = null;
            if (kept >= 0)
            {
                After(TimeSpan.Zero, () => Table.Layout?.ScrollToIndex(kept, ScrollAlign.Center));
            }

            return;
        }

        var log = _log.Peek();
        _searching = _workspace.Run(async ctx =>
        {
            // more letters are on their way
            await ctx.Delay(s_rest);
            var search = new CommitSearch(log, query);
            var found = new Chunks<int>();
            _found.Value = new FoundRows(found, 0);
            var progress = new Progress(ctx.Dispatcher, count =>
            {
                if (!ctx.CancellationToken.IsCancellationRequested)
                {
                    _found.Value = new FoundRows(found, count);
                }
            });
            int from = 0;
            while (true)
            {
                int to = _read.Peek().Count;
                if (to > from)
                {
                    int start = from;
                    await ctx.Background(cancel => search.Look(start, to, found, progress, cancel));
                    from = to;
                    _found.Value = new FoundRows(found, found.Count);
                }
                else if (!Reading.Peek())
                {
                    break;
                }
                else
                {
                    await ctx.Delay(TimeSpan.FromMilliseconds(50));
                }
            }
        }, Searching);
    }
}

/// <summary>Looks through commits for words in their subject, their author's name or address, or the start of their hash.</summary>
sealed class CommitSearch(CommitLog log, string query)
{
    readonly char[] _subject = new char[CommitLog.MostSubject];
    readonly Dictionary<string, bool> _authors = new(ReferenceEqualityComparer.Instance as IEqualityComparer<string>);
    readonly bool _maybeHash = query.Length >= 4 && query.All(char.IsAsciiHexDigit);

    public void Look(int from, int to, Chunks<int> found, Progress progress, CancellationToken cancel)
    {
        for (int row = from; row < to; row++)
        {
            if (row % 4096 == 0)
            {
                cancel.ThrowIfCancellationRequested();
                progress.Report(found.Count);
            }

            if (Matches(row))
            {
                found.Add(row);
            }
        }
    }

    bool Matches(int row)
    {
        int length = Encoding.UTF8.GetChars(log.SubjectOf(row), _subject);
        if (_subject.AsSpan(0, length).Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var (name, address) = log.AuthorOf(row);
        if (!_authors.TryGetValue(address, out bool wrote))
        {
            wrote = name.Contains(query, StringComparison.OrdinalIgnoreCase) || address.Contains(query, StringComparison.OrdinalIgnoreCase);
            _authors.Add(address, wrote);
        }

        if (wrote || !_maybeHash)
        {
            return wrote;
        }

        Span<char> hash = stackalloc char[Math.Min(query.Length, 40)];
        log.WriteHash(row, hash);
        return query.Length <= 40 && hash.Equals(query, StringComparison.OrdinalIgnoreCase);
    }
}
