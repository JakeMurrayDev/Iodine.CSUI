using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Fathom;

/// <summary>What a window shows of its repository.</summary>
enum Page : byte
{
    Changes,
    History,
}

/// <summary>
/// One repository open in a window. Git runs on background threads; what it says goes into signals on the UI thread, which
/// the views follow.
/// </summary>
sealed class Workspace : IDisposable
{
    readonly Opening _opening;
    SignalWindow? _window;
    FolderWatcher? _watcher;
    Task _acting = Task.CompletedTask;
    bool _refreshing, _again;

    /// <exception cref="GitException">The folder isn't in a repository.</exception>
    public Workspace(Opening opening)
    {
        _opening = opening;
        Repository = opening.Repository.GetAwaiter().GetResult();
        History = new History(this);
        Changes = new Changes(this);
    }

    public Repository Repository { get; }

    public History History { get; }

    public Changes Changes { get; }

    /// <summary>Where the repository stands, as last read.</summary>
    public Signal<RepositoryState> State { get; } = Signal(RepositoryState.Empty);

    /// <summary>Whether <see cref="State"/> has been read.</summary>
    public Signal<bool> Opened { get; } = Signal(false);

    public Signal<Page> Page { get; } = Signal(Fathom.Page.History);

    /// <summary>What went wrong, for the window to say; <see langword="null"/> once it is dismissed.</summary>
    public Signal<string?> Problem { get; } = Signal<string?>(null);

    /// <summary>Shows what was read while the window was made, and reads the rest.</summary>
    public void Start(SignalWindow window, bool watch = true)
    {
        _window = window;
        var dispatcher = Dispatcher.Current;
        _watcher = watch ? new FolderWatcher(Repository.Root, Repository.GitDirectory, () => dispatcher.Post(Refresh)) : null;
        Run(async ctx =>
        {
            try
            {
                var look = await _opening.First;
                using var _ = BatchScope();
                State.Value = look.State;
                Opened.Value = true;
                History.Begin(look);
            }
            finally
            {
                // what changed since the first look shows too: the folder is watched before it is read again
                if (_watcher is { } watcher)
                {
                    await ctx.Background(_ => watcher.Start());
                }

                Refresh();
            }
        });
    }

    /// <summary>Runs work that ends with the window. A failure of git's is shown; anything else is a defect.</summary>
    /// <param name="work">The work.</param>
    /// <param name="busy">Says that it goes on. Work that was cancelled leaves it to the work that took its place.</param>
    public TaskHandle? Run(Func<AsyncContext, Task> work, Signal<bool>? busy = null)
    {
        busy?.Value = true;
        return _window?.Spawn(async ctx =>
        {
            try
            {
                await work(ctx);
            }
            catch (GitException e)
            {
                // git that was stopped halfway has nothing to say
                if (!ctx.CancellationToken.IsCancellationRequested)
                {
                    Problem.Value = e.Message;
                }
            }

            if (!ctx.CancellationToken.IsCancellationRequested)
            {
                busy?.Value = false;
            }
        });
    }

    /// <summary>Where a file is on disk.</summary>
    public string PathOf(FileChange file) => Path.Combine(Repository.Root, file.Path);

    public void Copy(string? text)
    {
        if (text is not null)
        {
            _window?.Clipboard.SetText(text);
        }
    }

    /// <summary>Reads again where the repository stands and what changed. While that goes on, being asked again means once more after it.</summary>
    public void Refresh()
    {
        if (_window is null)
        {
            return;
        }

        if (_refreshing)
        {
            _again = true;
            return;
        }

        _refreshing = true;
        Run(async ctx =>
        {
            try
            {
                do
                {
                    _again = false;
                    var state = await ctx.Background(Repository.ReadState);
                    if (!Opened.Peek() || !state.SameCommits(State.Peek()))
                    {
                        State.Value = state;
                        Opened.Value = true;
                        History.Reload(state);
                    }

                    Changes.Take(await ctx.Background(Repository.ReadWorkingCopy));
                }
                while (_again);
            }
            finally
            {
                _refreshing = false;
            }
        });
    }

    /// <summary>Changes the repository, one change after another, and reads it again.</summary>
    /// <param name="change">Runs git. It isn't cancelled halfway.</param>
    /// <param name="after">What to do on the UI thread once it is done, or failed.</param>
    public void Act(Action change, Action? after = null)
    {
        var before = _acting;
        _acting = Run(async ctx =>
        {
            await before;
            try
            {
                await ctx.Background(change);
            }
            finally
            {
                after?.Invoke();
                Refresh();
            }
        })?.Task ?? Task.CompletedTask;
    }

    public void Dispose() => _watcher?.Dispose();
}
