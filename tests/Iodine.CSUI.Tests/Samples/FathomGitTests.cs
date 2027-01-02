using System.Text;

using Iodine.CSUI.Fathom;

namespace Iodine.CSUI.Tests;

/// <summary>What Fathom reads from git and has git do, checked against what git itself says of the same repository.</summary>
public sealed class FathomGitTests(FathomGitTests.Shared shared) : IClassFixture<FathomGitTests.Shared>
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    /// <summary>One generated repository for the tests that only read.</summary>
    public sealed class Shared : IDisposable
    {
        public Shared() => TestRepository.Make(Folder.Path, 600, seed: 3, bigLines: 500, cancel: Stop);

        internal Folder Folder { get; } = new();

        public void Dispose() => Folder.Dispose();
    }

    /// <param name="under">The folder to be made in, or <see langword="null"/> for the temporary one.</param>
    internal sealed class Folder(string? under = null) : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(under ?? System.IO.Path.GetTempPath(), "fathom-test-" + Guid.NewGuid().ToString("N"));

        public GitProcess Git => new(Path);

        public void Dispose()
        {
            if (!Directory.Exists(Path))
            {
                return;
            }

            MakeWritable();
            Directory.Delete(Path, recursive: true);
        }

        /// <summary>Git makes its objects read-only, which stops Windows from deleting them.</summary>
        void MakeWritable()
        {
            foreach (string file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }
    }

    static CommitLog Read(Repository repository, int pieces = 0)
    {
        var log = new CommitLog();
        var random = new Random(pieces);
        repository.ReadLog(repository.ReadState(cancel: Stop), bytes =>
        {
            while (bytes.Length > 0)
            {
                int n = pieces == 0 ? bytes.Length : Math.Min(bytes.Length, random.Next(1, pieces));
                log.Parse(bytes[..n]);
                bytes = bytes[n..];
            }
        }, cancel: Stop);
        return log;
    }

    [Theory]
    [InlineData(0), InlineData(3), InlineData(90), InlineData(5000)]
    public void Commits_are_read_as_git_lists_them_wherever_its_output_is_cut(int pieces)
    {
        var log = Read(Repository.Open(shared.Folder.Path, cancel: Stop), pieces);
        string[] lines = shared.Folder.Git.Text(["log", "--branches", "--tags", "--remotes", "--topo-order", "--format=%H|%P|%at|%an|%ae|%s", "HEAD"], cancel: Stop).Split('\n');
        log.Read.Should().Be(lines.Length).And.BeGreaterThan(600);
        for (int row = 0; row < lines.Length; row++)
        {
            var (name, address) = log.AuthorOf(row);
            var parents = Enumerable.Range(0, log.ParentCountOf(row)).Select(p => log.HashOf(log.ParentOf(row, p)));
            long seconds = new DateTimeOffset(log.TimeOf(row), TimeSpan.Zero).ToUnixTimeSeconds();
            $"{log.HashOf(row)}|{string.Join(' ', parents)}|{seconds}|{name}|{address}|{Encoding.UTF8.GetString(log.SubjectOf(row))}".Should().Be(lines[row]);
            log.Find(log.HashOf(row)).Should().Be(row);
        }

        log.Find(new string('0', 40)).Should().Be(-1);
        log.Find("not a hash").Should().Be(-1);
    }

    [Theory]
    [InlineData("src/a.cs", true, true)]
    [InlineData("made/", true, true)]
    [InlineData("a..b/...", true, true)]
    [InlineData("", false, false)]
    [InlineData("/", false, false)]
    [InlineData("/etc/passwd", false, false)]
    [InlineData("../other/a.cs", false, false)]
    [InlineData("src/../../a.cs", false, false)]
    [InlineData("src//a.cs", false, false)]
    [InlineData("//server/share/a.cs", false, false)]
    [InlineData(@"\\server\share\a.cs", true, false)]
    [InlineData(@"src\..\..\a.cs", true, false)]
    [InlineData("C:/a.cs", true, false)]
    [InlineData("a.cs:hidden", true, false)]
    public void A_name_that_leads_out_of_the_repository_is_told(string path, bool elsewhere, bool onWindows)
    {
        var file = new FileChange(path, null, ChangeKind.Added);
        file.IsInside(onWindows: false).Should().Be(elsewhere);
        file.IsInside(onWindows: true).Should().Be(onWindows);
    }

    [Fact]
    public void Every_line_of_the_graph_leads_from_a_commit_to_its_parent()
    {
        var log = Read(Repository.Open(shared.Folder.Path, cancel: Stop));
        var pages = new GraphPages(log);
        List<GraphEdge> Edges(int row)
        {
            var (page, at) = pages.At(row, log.Read);
            return [.. page.EdgesOf(at)];
        }

        int Lane(int row)
        {
            var (page, at) = pages.At(row, log.Read);
            return page.LaneOf(at);
        }

        for (int row = 0; row < log.Read; row++)
        {
            var leaving = Edges(row).Where(static e => e.Kind != EdgeKind.In).Select(static e => e.To).Distinct().Order();
            var arriving = row + 1 < log.Read ? Edges(row + 1).Where(static e => e.Kind != EdgeKind.Out).Select(static e => e.From).Order() : Enumerable.Empty<int>().Order();
            leaving.Should().Equal(arriving, "the lines leaving row {0} arrive at the next", row);

            var outs = Edges(row).Where(static e => e.Kind == EdgeKind.Out).ToList();
            outs.Should().HaveCount(log.ParentCountOf(row));
            for (int p = 0; p < outs.Count; p++)
            {
                int parent = log.ParentOf(row, p), lane = outs[p].To, at = row + 1;
                while (Edges(at).Single(e => e.Kind != EdgeKind.Out && e.From == lane).Kind == EdgeKind.Pass)
                {
                    at++;
                }

                at.Should().Be(parent, "parent {0} of row {1} is where its line ends", p, row);
                Lane(at).Should().Be(Edges(at).Single(e => e.Kind == EdgeKind.In && e.From == lane).To);
            }
        }
    }

    [Fact]
    public void The_same_seed_makes_the_same_repository()
    {
        using var again = new Folder();
        TestRepository.Make(again.Path, 600, seed: 3, bigLines: 500, cancel: Stop);
        again.Git.Text(["rev-parse", "--all"], cancel: Stop).Should().Be(shared.Folder.Git.Text(["rev-parse", "--all"], cancel: Stop));
    }

    [Fact]
    public void Names_changes_and_a_commit_are_read_from_a_made_repository()
    {
        var repository = Repository.Open(Path.Combine(shared.Folder.Path, "src"), cancel: Stop);
        var state = repository.ReadState(cancel: Stop);
        (state.Branch, state.Refs.Count(static r => r.Kind == RefKind.Tag)).Should().Be(("main", 12));
        state.Refs.Should().Contain(static r => r.Kind == RefKind.Remote && r.Name == "origin/main");
        var copy = repository.ReadWorkingCopy(cancel: Stop);
        copy.Staged.Select(static f => f.Kind).Should().BeEquivalentTo([ChangeKind.Modified, ChangeKind.Renamed]);
        copy.Staged.Single(static f => f.Kind == ChangeKind.Renamed).OldPath.Should().NotBeNull();
        copy.Unstaged.Select(static f => f.Kind).Should().BeEquivalentTo([ChangeKind.Modified, ChangeKind.Deleted, ChangeKind.Untracked]);
        var commit = repository.ReadCommit(state.Head!, cancel: Stop);
        commit.Message.Should().StartWith("Change every other line").And.Contain("caught it");
        commit.Files.Should().ContainSingle().Which.Should().Be(new FileChange("src/Generated/Big.cs", null, ChangeKind.Modified));
        foreach (var file in copy.Staged.Concat(copy.Unstaged))
        {
            var diff = new DiffDocument(file.Path);
            repository.ReadDiff(copy.Staged.Contains(file) ? DiffSource.Staged : DiffSource.Unstaged, null, file, diff.Parse, cancel: Stop);
            diff.Finish();
            diff.Read.Should().BeGreaterThan(0, "{0} differs", file);
        }
    }

    [Fact]
    public void A_repository_without_a_commit_has_no_history_and_takes_a_first_one()
    {
        using var folder = new Folder();
        Directory.CreateDirectory(folder.Path);
        folder.Git.Text(["init", "-q", "-b", "main"], cancel: Stop);
        folder.Git.Text(["config", "user.name", "T"], cancel: Stop);
        folder.Git.Text(["config", "user.email", "t@example.invalid"], cancel: Stop);
        folder.Git.Text(["config", "commit.gpgsign", "false"], cancel: Stop);
        File.WriteAllText(Path.Combine(folder.Path, "a [1] name.txt"), "one\n");
        var repository = Repository.Open(folder.Path, cancel: Stop);
        var state = repository.ReadState(cancel: Stop);
        (state.Branch, state.Head).Should().Be(("main", null));
        Read(repository).Read.Should().Be(0);
        var file = repository.ReadWorkingCopy(cancel: Stop).Unstaged.Single();
        repository.Stage([file], cancel: Stop);
        repository.ReadWorkingCopy(cancel: Stop).Staged.Should().Equal([file with { Kind = ChangeKind.Added }]);
        repository.Unstage([file], hasCommits: false, cancel: Stop);
        repository.ReadWorkingCopy(cancel: Stop).Staged.Should().BeEmpty();
        repository.Stage([file], cancel: Stop);
        repository.Commit("First\n\nBody", cancel: Stop).Should().BeNull();
        repository.ReadWorkingCopy(cancel: Stop).SameAs(WorkingCopy.Clean).Should().BeTrue();
        repository.Commit("Nothing", cancel: Stop).Should().NotBeNull("git refuses a commit without changes");
        Encoding.UTF8.GetString(Read(repository).SubjectOf(0)).Should().Be("First");
    }

    /// <summary>
    /// A repository's settings can name programs: looking at its history, its changes and its diffs runs none of them, and
    /// staging runs its filter, as git would.
    /// </summary>
    [Fact]
    public void Looking_at_a_repository_runs_nothing_it_names()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var folder = new Folder();
        TestRepository.Make(folder.Path, 20, bigLines: 20, cancel: Stop);
        string ran = Path.Combine(folder.Path, ".git", "ran");
        string run = $"touch '{ran}'; cat";
        foreach (var (key, value) in new[]
        {
            ("filter.a=b.clean", run), ("filter.a=b.smudge", run), ("filter.a=b.required", "true"), ("filter.p.process", run),
            ("core.fsmonitor", run), ("diff.external", run), ("diff.t.textconv", run), ("diff.t.command", run), ("core.pager", run),
            ("log.showSignature", "true"), ("gpg.program", run),
        })
        {
            folder.Git.Text(["config", key, value], cancel: Stop);
        }

        File.WriteAllText(Path.Combine(folder.Path, ".git", "info", "attributes"), "*.cs filter=a=b diff=t\n*.md filter=p diff=t\n");
        File.WriteAllText(Path.Combine(folder.Path, ".git", "info", "exclude"), "none\n");
        var repository = Repository.Open(folder.Path, cancel: Stop);
        var state = repository.ReadState(cancel: Stop);
        Read(repository).Read.Should().BeGreaterThan(20);
        repository.ReadCommit(state.Head!, cancel: Stop);
        var copy = repository.ReadWorkingCopy(cancel: Stop);
        copy.Unstaged.Should().HaveCount(3);
        foreach (var file in copy.Unstaged)
        {
            var diff = new DiffDocument(file.Path);
            repository.ReadDiff(DiffSource.Unstaged, null, file, diff.Parse, cancel: Stop);
            diff.Finish();
            diff.Read.Should().BeGreaterThan(0);
        }

        File.Exists(ran).Should().BeFalse();
        repository.Stage([copy.Unstaged.Single(static f => f.Kind == ChangeKind.Modified)], cancel: Stop);
        File.Exists(ran).Should().BeTrue();
    }

    /// <summary>
    /// Git writes its index again when a diff finds a file whose time changed and whose text didn't, and then runs the
    /// repository's hook for that. A hook is a file of the repository or, since git 2.54, a program its settings name.
    /// </summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void Looking_at_a_repository_runs_none_of_its_hooks(bool named)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var folder = new Folder();
        TestRepository.Make(folder.Path, 20, bigLines: 20, cancel: Stop);
        string ran = Path.Combine(folder.Path, ".git", "ran");
        foreach (string hook in new[] { "post-index-change", "reference-transaction", "pre-auto-gc" })
        {
            if (named)
            {
                folder.Git.Text(["config", $"hook.on.{hook}=x.event", hook], cancel: Stop, writes: true);
                folder.Git.Text(["config", $"hook.on.{hook}=x.command", $"touch '{ran}'"], cancel: Stop, writes: true);
            }
            else
            {
                string file = Path.Combine(Directory.CreateDirectory(Path.Combine(folder.Path, ".git", "hooks")).FullName, hook);
                File.WriteAllText(file, $"#!/bin/sh\ntouch '{ran}'\n");
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        const string Same = "src/Generated/Big.cs";
        File.SetLastWriteTimeUtc(Path.Combine(folder.Path, Same), DateTime.UtcNow.AddMinutes(-5));
        var repository = Repository.Open(folder.Path, cancel: Stop);
        var state = repository.ReadState(cancel: Stop);
        Read(repository).Read.Should().BeGreaterThan(20);
        repository.ReadCommit(state.Head!, cancel: Stop);
        repository.ReadWorkingCopy(cancel: Stop).Unstaged.Should().NotContain(static f => f.Path == Same);
        foreach (var source in new[] { DiffSource.Unstaged, DiffSource.Staged })
        {
            var diff = new DiffDocument(Same);
            repository.ReadDiff(source, null, new FileChange(Same, null, ChangeKind.Modified), diff.Parse, cancel: Stop);
            diff.Finish();
            diff.Read.Should().Be(0);
        }

        File.Exists(ran).Should().BeFalse();

        var version = Version.Parse(folder.Git.Text(["version"], cancel: Stop).Split(' ')[2]);
        folder.Git.Text(["diff", "--", Same], cancel: Stop, writes: true);
        File.Exists(ran).Should().Be(!named || version >= new Version(2, 54), "the same diff does run it where hooks aren't turned off");
    }

    /// <summary>A submodule has settings of its own: its changes show as the commits it moved between, and nothing it names runs.</summary>
    [Fact]
    public void Looking_at_a_submodule_that_moved_runs_nothing_it_names()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var inner = new Folder();
        using var folder = new Folder();
        TestRepository.Make(inner.Path, 5, bigLines: 20, cancel: Stop);
        TestRepository.Make(folder.Path, 5, bigLines: 20, cancel: Stop);
        folder.Git.Text(["-c", "protocol.file.allow=always", "submodule", "--quiet", "add", inner.Path, "inside"], cancel: Stop, writes: true);
        folder.Git.Text(["-c", "user.name=T", "-c", "user.email=t@example.com", "commit", "--quiet", "-am", "Add it"], cancel: Stop, writes: true);
        var inside = new GitProcess(Path.Combine(folder.Path, "inside"));
        string ran = Path.Combine(folder.Path, ".git", "ran");
        inside.Text(["checkout", "--quiet", "HEAD~1"], cancel: Stop, writes: true);
        inside.Text(["config", "diff.external", $"touch '{ran}'; cat"], cancel: Stop);
        inside.Text(["config", "core.fsmonitor", $"touch '{ran}'; cat"], cancel: Stop);
        folder.Git.Text(["config", "diff.submodule", "diff"], cancel: Stop);
        var repository = Repository.Open(folder.Path, cancel: Stop);
        var moved = repository.ReadWorkingCopy(cancel: Stop).Unstaged.Single(static f => f.Path == "inside");
        var diff = new DiffDocument(moved.Path);
        repository.ReadDiff(DiffSource.Unstaged, null, moved, diff.Parse, cancel: Stop);
        diff.Finish();
        (diff.Added, diff.Removed).Should().Be((1, 1));
        File.Exists(ran).Should().BeFalse();
    }

    /// <summary>The settings are asked for again each time, and a repository whose settings can't be read, or name a filter that can't be turned off, isn't read.</summary>
    [Fact]
    public void Filters_that_come_later_are_off_too_and_ones_that_cannot_be_turned_off_stop_the_reading()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var folder = new Folder();
        TestRepository.Make(folder.Path, 5, bigLines: 20, cancel: Stop);
        var repository = Repository.Open(folder.Path, cancel: Stop);
        repository.ReadWorkingCopy(cancel: Stop);
        string ran = Path.Combine(folder.Path, ".git", "ran"), config = Path.Combine(folder.Path, ".git", "config");
        File.WriteAllText(Path.Combine(folder.Path, ".git", "info", "attributes"), "*.cs filter=late\n");
        folder.Git.Text(["config", "filter.late.clean", $"touch '{ran}'; cat"], cancel: Stop);
        repository.ReadWorkingCopy(cancel: Stop).Unstaged.Should().HaveCount(3);
        File.Exists(ran).Should().BeFalse();
        byte[] good = File.ReadAllBytes(config);
        File.WriteAllBytes(config, [.. good, .. "[filter \"a"u8, 0xFF, .. "\"]\n\tclean = cat\n"u8]);
        FluentActions.Invoking(() => repository.ReadWorkingCopy(cancel: Stop)).Should().Throw<GitException>();
        File.WriteAllBytes(config, [.. good, .. "[filter \"broken\n"u8]);
        FluentActions.Invoking(() => repository.ReadWorkingCopy(cancel: Stop)).Should().Throw<GitException>();
    }

    [Fact]
    public void Git_is_found_only_in_the_whole_folders_of_the_path()
    {
        using var folder = new Folder(Directory.GetCurrentDirectory());
        Directory.CreateDirectory(folder.Path);
        string git = Path.Combine(folder.Path, OperatingSystem.IsWindows() ? "git.exe" : "git");
        File.WriteAllText(git, "");
        string here = Path.GetFileName(folder.Path);
        File.Exists(Path.Combine(here, Path.GetFileName(git))).Should().BeTrue();
        GitProcess.Find(string.Join(Path.PathSeparator, "", ".", here)).Should().BeNull();
        GitProcess.Find(string.Join(Path.PathSeparator, "", here, folder.Path)).Should().Be(git);
        GitProcess.Find(null).Should().BeNull();
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 12)];

    /// <summary>
    /// Any lines of a diff can be staged, and any staged lines taken back, leaving in the index what those lines say: checked
    /// for files of random lines and edits, with and without a line break at their ends.
    /// </summary>
    [Theory]
    [MemberData(nameof(Seeds))]
    public void Any_lines_can_be_staged_and_unstaged(int seed)
    {
        var random = new Random(seed);
        using var folder = new Folder();
        Directory.CreateDirectory(folder.Path);
        var git = folder.Git;
        git.Text(["init", "-q", "-b", "main"], cancel: Stop);
        git.Text(["config", "user.name", "T"], cancel: Stop);
        git.Text(["config", "user.email", "t@example.invalid"], cancel: Stop);
        git.Text(["config", "commit.gpgsign", "false"], cancel: Stop);
        git.Text(["config", "core.autocrlf", "false"], cancel: Stop);
        string path = Path.Combine(folder.Path, "ünï file.txt");
        List<string> Lines(int n) => [.. Enumerable.Range(0, n).Select(_ => random.Next(8) == 0 ? "" : "line " + random.Next(12) + (random.Next(9) == 0 ? "\r" : ""))];
        var before = Lines(60);
        File.WriteAllText(path, string.Join('\n', before) + "\n");
        git.Text(["add", "-A"], cancel: Stop);
        git.Text(["commit", "-qm", "one"], cancel: Stop);
        var after = new List<string>(before);
        for (int edit = 0; edit < 9; edit++)
        {
            int at = random.Next(after.Count);
            switch (random.Next(3))
            {
                case 0: after.InsertRange(at, Lines(random.Next(1, 4))); break;
                case 1: after.RemoveRange(at, Math.Min(after.Count - at, random.Next(1, 4))); break;
                default: after[at] += " changed"; break;
            }
        }

        File.WriteAllText(path, string.Join('\n', after) + (seed % 3 == 0 && after[^1].Length > 0 ? "" : "\n"));
        var repository = Repository.Open(folder.Path, cancel: Stop);
        foreach (bool reverse in new[] { false, true })
        {
            var source = reverse ? DiffSource.Staged : DiffSource.Unstaged;
            var copy = repository.ReadWorkingCopy(cancel: Stop);
            var file = (reverse ? copy.Staged : copy.Unstaged).Single();
            var diff = new DiffDocument(file.Path);
            repository.ReadDiff(source, null, file, diff.Parse, cancel: Stop);
            diff.Finish();
            var chosen = Enumerable.Range(0, diff.Read).Where(i => diff[i].Kind is DiffLineKind.Added or DiffLineKind.Removed && random.Next(2) == 0).ToHashSet();
            int last = Enumerable.Range(0, diff.Read).FirstOrDefault(i => diff[i].Kind == DiffLineKind.NoNewline, -1);
            LeaveOutLinesAroundAMissingLastBreak(diff, last, chosen);

            byte[] index = git.Bytes(["cat-file", "blob", ":ünï file.txt"], cancel: Stop);
            byte[]? patch = diff.MakePatch(chosen.Contains, reverse);
            (patch is null).Should().Be(chosen.Count == 0);
            if (patch is null)
            {
                continue;
            }

            repository.ApplyToIndex(patch, reverse, cancel: Stop);
            string wanted = Expected(Encoding.UTF8.GetString(index), diff, chosen, reverse);
            Encoding.UTF8.GetString(git.Bytes(["cat-file", "blob", ":ünï file.txt"], cancel: Stop)).Should().Be(wanted);
        }
    }

    /// <summary>A last line whose line break comes or goes is staged with what replaces it, or not at all.</summary>
    static void LeaveOutLinesAroundAMissingLastBreak(DiffDocument diff, int last, HashSet<int> chosen)
    {
        if (last >= 0)
        {
            chosen.RemoveWhere(i => i >= diff.HunkOf(last, diff.Read).First);
        }
    }

    /// <summary>The index after some lines of a diff are put in it, or taken out: the file it had, walked along the diff.</summary>
    static string Expected(string index, DiffDocument diff, HashSet<int> chosen, bool reverse)
    {
        string[] had = index.Split('\n');
        var now = new List<string>();
        int at = 0;
        for (int i = 0; i < diff.Read; i++)
        {
            var line = diff[i];
            if (line.Kind == DiffLineKind.Hunk)
            {
                int start = Math.Max(0, (reverse ? line.New : line.Old) - 1);
                now.AddRange(had[at..start]);
                at = start;
                continue;
            }

            if (line.Kind is not (DiffLineKind.Context or DiffLineKind.Added or DiffLineKind.Removed))
            {
                continue;
            }

            bool inIndex = line.Kind == DiffLineKind.Context || line.Kind == (reverse ? DiffLineKind.Added : DiffLineKind.Removed);
            if (inIndex)
            {
                at++;
            }

            if (inIndex != chosen.Contains(i))
            {
                now.Add(diff.TextOf(i));
            }
        }

        now.AddRange(had[at..]);
        return string.Join('\n', now);
    }

    [Fact]
    public void A_diff_is_read_the_same_wherever_gits_output_is_cut_and_across_its_blocks()
    {
        string[] lines = [.. Enumerable.Range(0, 9000).Select(static i => (i % 7) switch { 0 => "-", 1 => "+", _ => " " } + "line number " + i + new string('x', i % 50))];
        int old = lines.Count(static l => l[0] != '+'), now = lines.Count(static l => l[0] != '-');
        byte[] bytes = Encoding.UTF8.GetBytes($"diff --git a/a.cs b/a.cs\nindex 1..2 100644\n--- a/a.cs\n+++ b/a.cs\n@@ -1,{old} +1,{now} @@ class A\n" + string.Join('\n', lines) + "\n");
        var random = new Random(5);
        var diff = new DiffDocument("a.cs");
        for (int at = 0; at < bytes.Length;)
        {
            int n = Math.Min(bytes.Length - at, random.Next(1, 3000));
            diff.Parse(bytes.AsSpan(at, n));
            at += n;
        }

        diff.Finish();
        diff.Read.Should().Be(lines.Length + 1);
        diff.Hunks.Should().Equal(0);
        (diff.Added, diff.Removed).Should().Be((lines.Count(static l => l[0] == '+'), lines.Count(static l => l[0] == '-')));
        Enumerable.Range(0, lines.Length).Select(i => diff.TextOf(i + 1)).Should().Equal(lines.Select(static l => l[1..]));
        diff.MakePatch(static _ => true, reverse: false).Should().Equal(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace(" @@ class A", " @@")));
    }

    [Fact]
    public void Code_is_cut_into_runs_that_cover_the_line_and_a_comment_goes_on_to_the_next()
    {
        var language = Language.Of("src/A.cs");
        const string Line = "    return new Row(\"a \\\" b\", 0x1F); /* and";
        var runs = new CodeRun[32];
        var state = language.Runs(Line, LexState.Code, runs, out int count);
        state.Should().Be(LexState.BlockComment);
        language.Skip(Line, LexState.Code).Should().Be(state);
        string.Concat(runs[..count].Select(r => Line.Substring(r.Start, r.Length))).Should().Be(Line);
        runs[..count].Select(r => (r.Kind, Line.Substring(r.Start, r.Length).Trim())).Should().Contain([(CodeKind.Keyword, "return new"), (CodeKind.Type, "Row"), (CodeKind.String, "\"a \\\" b\""), (CodeKind.Number, "0x1F"), (CodeKind.Comment, "/* and")]);
        language.Runs("so on */ int x", state, runs, out count).Should().Be(LexState.Code);
        runs[0].Kind.Should().Be(CodeKind.Comment);
        runs[1].Kind.Should().Be(CodeKind.Keyword);
        language.Runs(Line, LexState.Code, runs.AsSpan(0, 3), out count);
        (count, runs[2].Start + runs[2].Length).Should().Be((3, Line.Length));
    }
}
