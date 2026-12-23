namespace Iodine.CSUI.Fathom;

/// <summary>
/// Says when something in a repository changed: a file of the working copy, what is staged, a branch or a commit. The OS
/// tells of changes, so watching costs nothing while there are none.
/// </summary>
sealed class FolderWatcher : IDisposable
{
    /// <summary>How long nothing must have changed before it is said, so that a build or a checkout is told of once.</summary>
    static readonly TimeSpan s_quiet = TimeSpan.FromMilliseconds(150);

    /// <summary>The longest a change goes untold while others keep coming.</summary>
    static readonly TimeSpan s_longest = TimeSpan.FromSeconds(1);

    readonly List<FileSystemWatcher> _watchers = [];
    readonly Timer _timer;
    readonly Lock _gate = new(), _starting = new();
    readonly string _root, _gitDirectory;
    long _first;
    bool _ended;

    public FolderWatcher(string root, string gitDirectory, Action changed)
    {
        // the OS names files by where they are, so a folder reached through a link is watched by its own path
        _root = Real(root);
        _gitDirectory = Real(gitDirectory);
        _timer = new Timer(_ =>
        {
            lock (_gate)
            {
                _first = 0;
            }

            changed();
        });
    }

    /// <summary>Starts watching. The OS takes some 50 ms to, so it is for a background thread.</summary>
    public void Start()
    {
        lock (_starting)
        {
            if (_ended)
            {
                return;
            }

            Watch(_root);
            if (!IsIn(_gitDirectory, _root))
            {
                Watch(_gitDirectory);
            }
        }
    }

    static string Real(string folder) => new DirectoryInfo(folder).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.GetFullPath(folder);

    static bool IsIn(string path, string folder) => path.StartsWith(folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    void Watch(string folder)
    {
        var watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes,
        };
        watcher.Changed += (_, e) => Heard(e.FullPath);
        watcher.Created += (_, e) => Heard(e.FullPath);
        watcher.Deleted += (_, e) => Heard(e.FullPath);
        watcher.Renamed += (_, e) => Heard(e.FullPath);
        // too much changed at once to be told of file by file
        watcher.Error += (_, _) => Heard(null);
        watcher.EnableRaisingEvents = true;
        _watchers.Add(watcher);
    }

    /// <summary>Whether a change to a file says anything about the repository. Git's store of objects and its locks don't.</summary>
    internal static bool Matters(string path, string gitDirectory)
    {
        int name = path.LastIndexOf(gitDirectory, StringComparison.Ordinal);
        if (name < 0)
        {
            return true;
        }

        var inside = path.AsSpan(name + gitDirectory.Length).TrimStart(Path.DirectorySeparatorChar);
        return inside.Length > 0 && !inside.StartsWith("objects", StringComparison.Ordinal) && !inside.EndsWith(".lock", StringComparison.Ordinal);
    }

    void Heard(string? path)
    {
        if (path is not null && !Matters(path, _gitDirectory))
        {
            return;
        }

        lock (_gate)
        {
            long now = Environment.TickCount64;
            _first = _first == 0 ? now : _first;
            double left = Math.Max(0, s_longest.TotalMilliseconds - (now - _first));
            _timer.Change(TimeSpan.FromMilliseconds(Math.Min(s_quiet.TotalMilliseconds, left)), Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_starting)
        {
            _ended = true;
            foreach (var watcher in _watchers)
            {
                watcher.Dispose();
            }
        }

        _timer.Dispose();
    }
}
