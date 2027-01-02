using System.Text;

namespace Iodine.CSUI.Fathom;

/// <summary>What a name in a repository stands for.</summary>
enum RefKind : byte
{
    Branch,
    Remote,
    Tag,
}

/// <summary>A branch or tag and the commit it is on.</summary>
sealed record Ref(string FullName, string Name, RefKind Kind, string Hash);

/// <summary>Where the repository stands: what is checked out, and every name in it.</summary>
/// <param name="Branch">The branch checked out, or <see langword="null"/> when none is.</param>
/// <param name="Head">The commit checked out, or <see langword="null"/> before the first one.</param>
/// <param name="Refs">Branches, remotes' branches and tags, each kind by name.</param>
sealed record RepositoryState(string? Branch, string? Head, IReadOnlyList<Ref> Refs)
{
    public static readonly RepositoryState Empty = new(null, null, []);

    /// <summary>Whether two states name the same commits, so that the history needs no second reading.</summary>
    public bool SameCommits(RepositoryState other) => Head == other.Head && Branch == other.Branch && Refs.SequenceEqual(other.Refs);
}

/// <summary>How a file differs.</summary>
enum ChangeKind : byte
{
    Modified,
    Added,
    Deleted,
    Renamed,
    Copied,
    TypeChanged,
    Conflicted,
    Untracked,
}

/// <summary>A file that differs, by its path now and, when it was moved, the one before.</summary>
sealed record FileChange(string Path, string? OldPath, ChangeKind Kind)
{
    public string Name => Path[(Path.LastIndexOf('/') + 1)..];

    public string Folder => Path.LastIndexOf('/') is >= 0 and var slash ? Path[..slash] : "";

    /// <summary>
    /// Whether the name stays in the repository. Git checks out no other, but lists what an index made by hand has in it, and on
    /// Windows a name such as <c>\\server\share</c> would have the system sign in to that server.
    /// </summary>
    public bool IsInside(bool onWindows)
    {
        if (onWindows && Path.AsSpan().ContainsAny('\\', ':'))
        {
            return false;
        }

        // a folder's name ends in a slash
        foreach (var part in Path.AsSpan().TrimEnd('/').Split('/'))
        {
            if (Path.AsSpan()[part] is "" or "." or "..")
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>What the working copy holds that the last commit doesn't.</summary>
sealed record WorkingCopy(IReadOnlyList<FileChange> Staged, IReadOnlyList<FileChange> Unstaged)
{
    public static readonly WorkingCopy Clean = new([], []);

    public bool SameAs(WorkingCopy other) => Staged.SequenceEqual(other.Staged) && Unstaged.SequenceEqual(other.Unstaged);
}

/// <summary>Who made a commit, when, and everything they wrote about it.</summary>
sealed record CommitDetails(string Hash, string Author, string AuthorAddress, DateTimeOffset AuthorTime, string Committer, DateTimeOffset CommitTime, string Message, IReadOnlyList<FileChange> Files);

/// <summary>Where a diff comes from: a commit, or either half of the working copy.</summary>
enum DiffSource : byte
{
    Commit,
    Staged,
    Unstaged,
}

/// <summary>A repository, asked and changed by running git. Every call blocks, so callers are on a background thread.</summary>
sealed class Repository
{
    readonly GitProcess _git;

    Repository(string root, string gitDirectory)
    {
        Root = root;
        GitDirectory = gitDirectory;
        _git = new GitProcess(root);
    }

    /// <summary>The working copy's folder.</summary>
    public string Root { get; }

    /// <summary>The folder git keeps its own files in.</summary>
    public string GitDirectory { get; }

    public string Name => Path.GetFileName(Root.TrimEnd(Path.DirectorySeparatorChar));

    /// <summary>Opens the repository a folder is in.</summary>
    public static Repository Open(string folder, CancellationToken cancel = default)
    {
        if (!Directory.Exists(folder))
        {
            throw new GitException(folder + " isn't a folder");
        }

        string[] said = new GitProcess(folder).Text(["rev-parse", "--path-format=absolute", "--show-toplevel", "--git-common-dir"], cancel).Split('\n');
        return new Repository(said[0], said[1]);
    }

    public RepositoryState ReadState(CancellationToken cancel = default)
    {
        string branch = _git.Text(["symbolic-ref", "--quiet", "--short", "HEAD"], cancel, mayFail: true);
        string head = _git.Text(["rev-parse", "--verify", "--quiet", "HEAD^{commit}"], cancel, mayFail: true);
        var refs = new List<Ref>();
        string names = _git.Text(["for-each-ref", "--format=%(objectname)%00%(*objectname)%00%(refname)%00%(symref)", "refs/heads", "refs/remotes", "refs/tags"], cancel);
        foreach (string line in names.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = line.Split('\0');
            // a remote's HEAD is another name for one of its branches
            if (f.Length < 4 || f[3].Length > 0)
            {
                continue;
            }

            var (kind, prefix) = f[2] switch
            {
                var n when n.StartsWith("refs/heads/", StringComparison.Ordinal) => (RefKind.Branch, "refs/heads/"),
                var n when n.StartsWith("refs/remotes/", StringComparison.Ordinal) => (RefKind.Remote, "refs/remotes/"),
                _ => (RefKind.Tag, "refs/tags/"),
            };
            refs.Add(new Ref(f[2], f[2][prefix.Length..], kind, f[1].Length > 0 ? f[1] : f[0]));
        }

        return new RepositoryState(branch.Length > 0 ? branch : null, head.Length > 0 ? head : null, refs);
    }

    /// <summary>Lists every commit a name leads to.</summary>
    /// <param name="state">The repository's names, from <see cref="ReadState"/>.</param>
    /// <param name="read">Takes what git writes, in <see cref="CommitLog.Format"/>.</param>
    /// <param name="inOrder">Whether children must come before their parents, as the graph needs.</param>
    /// <param name="most">The most commits to list, or 0 for all.</param>
    /// <param name="cancel">Ends the listing.</param>
    public void ReadLog(RepositoryState state, ReadBytes read, bool inOrder = true, int most = 0, CancellationToken cancel = default)
    {
        if (state.Head is null && state.Refs.Count == 0)
        {
            return;
        }

        List<string> args = ["log", CommitLog.Format, "--branches", "--tags", "--remotes"];
        if (inOrder)
        {
            args.Add("--topo-order");
        }

        if (most > 0)
        {
            args.Add("--max-count=" + most.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (state.Head is not null)
        {
            args.Add("HEAD");
        }

        args.Add("--");
        _git.Read([.. args], read, cancel);
    }

    /// <summary>Reads who made a commit and which files it changed, against its first parent.</summary>
    public CommitDetails ReadCommit(string hash, CancellationToken cancel = default)
    {
        string[] f = _git.Text(["show", "--no-patch", "--format=%an%x00%ae%x00%aI%x00%cn%x00%cI%x00%B", hash, "--"], cancel).Split('\0', 6);
        var files = ParseFiles(_git.Bytes(["diff-tree", "--root", "-r", "-m", "--first-parent", "--no-commit-id", "--name-status", "--find-renames", "-z", hash, "--"], cancel));
        return new CommitDetails(hash, f[0], f[1], Time(f[2]), f[3], Time(f[4]), f[5].Trim(), files);
    }

    static DateTimeOffset Time(string text) => DateTimeOffset.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var time) ? time : default;

    static List<FileChange> ParseFiles(ReadOnlySpan<byte> bytes)
    {
        var files = new List<FileChange>();
        while (Next(ref bytes) is { Length: > 0 } status)
        {
            string path = Next(ref bytes)!;
            var kind = KindOf(status[0]);
            files.Add(kind is ChangeKind.Renamed or ChangeKind.Copied ? new FileChange(Next(ref bytes)!, path, kind) : new FileChange(path, null, kind));
        }

        return files;
    }

    static string? Next(ref ReadOnlySpan<byte> bytes)
    {
        int end = bytes.IndexOf((byte)0);
        if (end < 0)
        {
            return null;
        }

        string text = Encoding.UTF8.GetString(bytes[..end]);
        bytes = bytes[(end + 1)..];
        return text;
    }

    static ChangeKind KindOf(char letter) => letter switch
    {
        'A' => ChangeKind.Added,
        'D' => ChangeKind.Deleted,
        'R' => ChangeKind.Renamed,
        'C' => ChangeKind.Copied,
        'T' => ChangeKind.TypeChanged,
        'U' => ChangeKind.Conflicted,
        _ => ChangeKind.Modified,
    };

    public WorkingCopy ReadWorkingCopy(CancellationToken cancel = default)
    {
        ReadOnlySpan<byte> bytes = _git.Bytes(["status", "--porcelain=v2", "-z", "--untracked-files=all", "--find-renames", "--ignore-submodules=dirty"], cancel);
        // a submodule is looked at only for the commit it is on: git would read inside it by that one's settings
        List<FileChange> staged = [], unstaged = [];
        while (Next(ref bytes) is { } line)
        {
            switch (line[0])
            {
                case '1':
                    Both(line[2], line[3], Rest(line, 8), null);
                    break;
                case '2':
                    Both(line[2], line[3], Rest(line, 9), Next(ref bytes));
                    break;
                case 'u':
                    unstaged.Add(new FileChange(Rest(line, 10), null, ChangeKind.Conflicted));
                    break;
                case '?':
                    unstaged.Add(new FileChange(line[2..], null, ChangeKind.Untracked));
                    break;
            }
        }

        return new WorkingCopy(staged, unstaged);

        void Both(char index, char tree, string path, string? old)
        {
            if (index != '.')
            {
                staged.Add(new FileChange(path, index is 'R' or 'C' ? old : null, KindOf(index)));
            }

            if (tree != '.')
            {
                unstaged.Add(new FileChange(path, tree is 'R' or 'C' ? old : null, KindOf(tree)));
            }
        }

        // a path can hold spaces, and it comes last
        static string Rest(string line, int fields)
        {
            int at = 0;
            for (int i = 0; i < fields; i++)
            {
                at = line.IndexOf(' ', at) + 1;
            }

            return line[at..];
        }
    }

    /// <summary>Reads one file's diff, as git writes it.</summary>
    public void ReadDiff(DiffSource source, string? commit, FileChange file, ReadBytes read, CancellationToken cancel = default)
    {
        List<string> args = [];
        switch (source)
        {
            case DiffSource.Commit:
                args.AddRange(["diff-tree", "--root", "-r", "-m", "--first-parent", "--no-commit-id"]);
                break;
            case DiffSource.Staged:
                args.AddRange(["diff", "--cached", "--ignore-submodules=dirty"]);
                break;
            case DiffSource.Unstaged:
                args.AddRange(["diff", "--ignore-submodules=dirty"]);
                break;
        }

        if (file.Kind == ChangeKind.Untracked)
        {
            args.Add("--no-index");
        }

        args.AddRange(["--patch", "--submodule=short", "--no-color", "--no-ext-diff", "--no-textconv", "--find-renames"]);
        if (source == DiffSource.Commit)
        {
            args.Add(commit!);
        }

        args.Add("--");
        if (file.Kind == ChangeKind.Untracked)
        {
            args.AddRange([OperatingSystem.IsWindows() ? "NUL" : "/dev/null", file.Path]);
        }
        else
        {
            if (file.OldPath is not null)
            {
                args.Add(Exactly(file.OldPath));
            }

            args.Add(Exactly(file.Path));
        }

        // comparing with nothing ends with 1 when there is a difference
        _git.Read([.. args], read, cancel, mayFail: file.Kind == ChangeKind.Untracked);
    }

    /// <summary>A path as git takes it: from the top of the working copy, with nothing in it read as a pattern.</summary>
    static string Exactly(string path) => ":(top,literal)" + path;

    public void Stage(IEnumerable<FileChange> files, CancellationToken cancel = default) =>
        _git.Bytes(["add", "--all", .. s_pathsFromInput], cancel, to => WritePaths(to, files), writes: true);

    public void Unstage(IEnumerable<FileChange> files, bool hasCommits, CancellationToken cancel = default) =>
        _git.Bytes([.. hasCommits ? (ReadOnlySpan<string>)["reset", "--quiet"] : ["rm", "--quiet", "--cached", "-r"], .. s_pathsFromInput], cancel, to => WritePaths(to, files), writes: true);

    /// <summary>Paths are written to git, not given as arguments, since there can be more than a command line holds.</summary>
    static readonly string[] s_pathsFromInput = ["--pathspec-from-file=-", "--pathspec-file-nul"];

    static void WritePaths(Stream to, IEnumerable<FileChange> files)
    {
        using var writer = new StreamWriter(to, new UTF8Encoding(false), leaveOpen: true);
        foreach (var file in files)
        {
            if (file.OldPath is { } old)
            {
                writer.Write(Exactly(old) + '\0');
            }

            writer.Write(Exactly(file.Path) + '\0');
        }
    }

    /// <summary>Puts part of a diff in the index, or with <paramref name="reverse"/> takes it out.</summary>
    public void ApplyToIndex(byte[] patch, bool reverse, CancellationToken cancel = default) =>
        _git.Bytes(["apply", "--cached", "--whitespace=nowarn", .. reverse ? new[] { "--reverse" } : [], "-"], cancel, to => to.Write(patch), writes: true);

    /// <summary>Puts a file git knows back as the index has it. What was changed in it is lost.</summary>
    /// <remarks>The index takes the file's new time too: reading never writes it, so git would compare the file's text at every look.</remarks>
    public void Discard(FileChange file, CancellationToken cancel = default) => _git.Bytes(["checkout-index", "--force", "--index", "--", file.Path], cancel, writes: true);

    /// <summary>Commits what is staged.</summary>
    /// <returns>What git said, when a hook or a setting stopped it; <see langword="null"/> when it is done.</returns>
    public string? Commit(string message, CancellationToken cancel = default)
    {
        try
        {
            _git.Bytes(["commit", "--quiet", "--file=-", "--cleanup=strip"], cancel, to => to.Write(Encoding.UTF8.GetBytes(message)), writes: true);
            return null;
        }
        catch (GitException e)
        {
            return e.Message;
        }
    }
}
