using System.Diagnostics;
using System.Text;

using AwesomeAssertions;

using Iodine.CSUI.Fathom;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Testing;

using Page = Iodine.CSUI.Fathom.Page;

namespace Iodine.CSUI.Tests;

/// <summary>Fathom as a person uses it: its window over a generated repository, checked against what git says afterwards.</summary>
public sealed class FathomTests
{
    static CancellationToken Stop => TestContext.Current.CancellationToken;

    static readonly Lock s_making = new();
    static readonly Dictionary<(int, int), List<(string Path, byte[] Bytes)>> s_made = [];

    /// <summary>Puts a generated repository in a folder. Each kind is generated once and then copied, which is far faster.</summary>
    static void CopyOf(int commits, int bigLines, string folder)
    {
        List<(string Path, byte[] Bytes)>? files;
        lock (s_making)
        {
            if (!s_made.TryGetValue((commits, bigLines), out files))
            {
                using var made = new FathomGitTests.Folder();
                TestRepository.Make(made.Path, commits, seed: 5, bigLines: bigLines, cancel: Stop);
                files = [.. Directory.EnumerateFiles(made.Path, "*", SearchOption.AllDirectories).Select(f => (Path.GetRelativePath(made.Path, f), File.ReadAllBytes(f)))];
                s_made.Add((commits, bigLines), files);
            }
        }

        foreach (var (path, bytes) in files)
        {
            string to = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.WriteAllBytes(to, bytes);
        }
    }

    sealed class Fixture : IDisposable
    {
        readonly FathomGitTests.Folder _folder = new();

        public Fixture(int commits = 120, int bigLines = 400, Action<Fixture>? before = null)
        {
            CopyOf(commits, bigLines, _folder.Path);
            before?.Invoke(this);
            Mac.UseThemes(MacAccent.Blue);
            var opening = new Opening(_folder.Path);
            opening.First.Wait(Stop);
            Workspace = new Workspace(opening);
            W = TestWindow.Deterministic(() => new RepositoryView(Workspace).Build(), 1, new Size(1200, 800));
            W.Window.Keymap = RepositoryView.Keys();
            Workspace.Start(W.Window, watch: false);
            Settle();
        }

        public TestWindow W { get; }

        public Workspace Workspace { get; }

        public History History => Workspace.History;

        public Changes Changes => Workspace.Changes;

        /// <summary>Runs what is under way to its end, the waits of the app's own included.</summary>
        public Fixture Settle()
        {
            for (int i = 0; i < 6; i++)
            {
                W.RunAsyncUntilIdle();
                W.Advance(TimeSpan.FromMilliseconds(60));
            }

            W.Draw();
            return this;
        }

        public Fixture ShowChanges()
        {
            W.Key("secondary-1");
            return Settle();
        }

        public string Git(params string[] arguments) => _folder.Git.Text(arguments, cancel: Stop).TrimEnd('\n');

        public string PathOf(string file) => Path.Combine(_folder.Path, file);

        public AccessNode File(string name) => W.QueryAll(Role.Option).First(n => n.Name.Contains(name, StringComparison.Ordinal));

        /// <summary>An item of the menu the system was last asked to show.</summary>
        public SystemMenuItem MenuItem(string label) => W.Host.Menus[^1].Menu.Items.Single(i => i.Label == label);

        /// <summary>Where a character of a line of the diff shown is, in the window.</summary>
        public Point At(DiffModel diff, int line, int column)
        {
            var list = (VirtualList<int>)diff.Selection.Layout!;
            Node view = list;
            var origin = view.WindowPosition;
            return new Point(origin.X + 110 + (column * 7.2f) + 1, origin.Y + list.OffsetOf(line) - view.ScrollOffset.Y + 9);
        }

        public void Dispose()
        {
            W.Dispose();
            Workspace.Dispose();
            _folder.Dispose();
        }
    }

    static void Run(Action<Fixture> test, int commits = 120, int bigLines = 400, Action<Fixture>? before = null) => TestWindow.Run(() =>
    {
        using var s = new Fixture(commits, bigLines, before: before);
        test(s);
    });

    [Fact]
    public void The_history_lists_every_commit_and_shows_the_newest() => Run(s =>
    {
        s.History.Read.Should().Be(int.Parse(s.Git("rev-list", "--count", "--all"), System.Globalization.CultureInfo.InvariantCulture));
        s.History.Selected.Should().Be(s.Git("rev-parse", "HEAD"));
        s.History.Details!.Message.Should().StartWith("Change every other line of a very long file");
        s.History.Files.Files.Should().ContainSingle().Which.Path.Should().Be("src/Generated/Big.cs");
        s.History.Diff.Document!.Added.Should().Be(200);
        s.W.Get(Role.Grid, "Commits").Should().NotBeNull();
        s.W.GetByText("+200").Should().NotBeNull();
        s.Workspace.Problem.Value.Should().BeNull();
        s.Workspace.History.Reading.Value.Should().BeFalse();
    });

    [Fact]
    public void Moving_through_the_history_shows_each_commit_it_rests_on() => Run(s =>
    {
        s.W.Click(s.W.QueryAll(Role.Row).First(r => r.Name.Contains("Add a very long file", StringComparison.Ordinal)));
        s.Settle();
        s.History.Selected.Should().Be(s.Git("rev-parse", "HEAD~1"));
        s.History.Diff.File.Value!.Kind.Should().Be(ChangeKind.Added);

        for (int i = 0; i < 9; i++)
        {
            s.W.Key(Key.Down);
        }

        s.History.Details!.Hash.Should().Be(s.Git("rev-parse", "HEAD~1"), "a commit passed over isn't read");
        s.Settle();
        s.History.Details!.Hash.Should().Be(s.History.Log.HashOf(10));
    });

    [Fact]
    public void A_search_lists_what_matches_and_clearing_it_keeps_the_commit_chosen() => Run(s =>
    {
        s.W.Key("secondary-f");
        s.Settle();
        s.W.Type("scroll");
        s.Settle();
        int found = s.History.Rows.Count;
        found.Should().BeInRange(1, 119);
        string[] subjects = s.Git("log", "--all", "--format=%s").Split('\n');
        found.Should().Be(subjects.Count(t => t.Contains("scroll", StringComparison.OrdinalIgnoreCase)));

        s.W.Click(s.W.QueryAll(Role.Row)[^1]);
        s.Settle();
        string chosen = s.History.Selected!;
        s.W.Key("secondary-f");
        s.Settle();
        s.W.Key(Key.Escape);
        s.Settle();
        s.History.Rows.Count.Should().Be(s.History.Read);
        s.History.Selected.Should().Be(chosen);
        s.History.Selection.IsSelected(s.History.Log.Find(chosen)).Should().BeTrue();
    });

    [Fact]
    public void A_search_finds_an_author_and_the_start_of_a_hash() => Run(s =>
    {
        s.History.Query.Value = "émile";
        s.Settle();
        s.History.Rows.Count.Should().Be(s.Git("log", "--all", "--format=%an").Split('\n').Count(static n => n.Contains("Émile", StringComparison.Ordinal))).And.BePositive();

        string hash = s.History.Log.HashOf(40);
        s.History.Query.Value = hash[..10].ToUpperInvariant();
        s.Settle();
        s.History.Rows.Should().Equal(40);

        s.History.Query.Value = "no commit says this";
        s.Settle();
        s.W.GetByText("No commits match").Should().NotBeNull();
    });

    [Fact]
    public void A_branch_in_the_sidebar_leads_to_its_commit_and_a_heading_only_opens() => Run(s =>
    {
        s.W.Click(s.W.Get(Role.TreeItem, "Tags"));
        s.Settle();
        s.Workspace.Page.Should().Be(Page.History);
        s.W.Click(s.W.Get(Role.TreeItem, "Changes 5"));
        s.Settle();
        s.Workspace.Page.Should().Be(Page.Changes);

        string branch = s.Git("for-each-ref", "--format=%(refname:short)", "refs/heads").Split('\n').First(static b => b != "main");
        s.W.Click(s.W.Get(Role.TreeItem, branch));
        s.Settle();
        s.Workspace.Page.Should().Be(Page.History);
        s.History.Selected.Should().Be(s.Git("rev-parse", branch));
        s.W.QueryAll(Role.Row).Should().Contain(r => r.Name.Contains(branch, StringComparison.Ordinal), "the table scrolls to the commit");
    });

    [Fact]
    public void Text_dragged_over_in_a_diff_is_copied_as_the_file_has_it() => Run(s =>
    {
        var diff = s.History.Diff;
        int first = Enumerable.Range(0, diff.Read).First(i => diff.Document![i].Kind == DiffLineKind.Added);
        s.W.Drag(s.At(diff, first, 0), s.At(diff, first + 2, 200));
        s.W.Key("secondary-c");
        string copied = s.W.Host.ClipboardText!.ReplaceLineEndings("\n");
        string[] lines = copied.Split('\n');
        lines.Should().HaveCount(3);
        s.Git("show", "HEAD:src/Generated/Big.cs").Should().Contain(lines[0]).And.Contain(lines[1]);
        lines[0].Should().StartWith("    int Value1 = ").And.NotContain("+");
    });

    [Fact]
    public void Choosing_more_files_does_not_read_the_first_ones_diff_again() => Run(s =>
    {
        s.ShowChanges();
        s.W.Click(s.File("modified "));
        s.Settle();
        var shown = s.Changes.Diff.Document;
        File.AppendAllText(s.PathOf(s.Changes.Diff.File.Value!.Path), "one more line\n");
        s.W.Key(Key.Down, Modifiers.Shift);
        s.Settle();
        s.Changes.Unstaged.AllChosen.Should().HaveCount(2);
        s.Changes.Diff.Document.Should().BeSameAs(shown, "read again, it would have the line added since and be another one");

        s.W.Key(Key.Up, Modifiers.Shift);
        s.Settle();
        s.Changes.Unstaged.AllChosen.Should().ContainSingle();
        s.Changes.Diff.Document.Should().BeSameAs(shown);
    });

    [Fact]
    public void Lines_chosen_in_a_diff_are_staged_without_the_rest() => Run(s =>
    {
        s.ShowChanges();
        var diff = s.Changes.Diff;
        s.W.Click(s.File("modified "));
        s.Settle();
        string path = diff.File.Value!.Path;
        int added = Enumerable.Range(0, diff.Read).First(i => diff.Document![i].Kind == DiffLineKind.Added);
        s.W.Drag(s.At(diff, added, 0), s.At(diff, added, 5));
        s.W.Click(s.W.Get(Role.Button, "Stage Selected Lines"));
        s.Settle();

        s.Workspace.Problem.Value.Should().BeNull();
        string[] staged = [.. s.Git("diff", "--cached", "--unified=0", "--", path).Split('\n').Where(static l => l.Length > 1 && l[0] is '+' or '-' && !l.StartsWith("+++", StringComparison.Ordinal) && !l.StartsWith("---", StringComparison.Ordinal))];
        staged.Should().ContainSingle().Which.Should().StartWith("+");
        s.Changes.Staged.Files.Should().Contain(f => f.Path == path);
        s.Changes.Unstaged.Files.Should().Contain(f => f.Path == path, "the rest of the file isn't staged");
    });

    [Fact]
    public void Lines_chosen_with_the_keyboard_are_staged_by_their_keys() => Run(s =>
    {
        s.ShowChanges();
        var diff = s.Changes.Diff;
        s.W.Click(s.File("modified "));
        s.Settle();
        string path = diff.File.Value!.Path;
        s.W.Key("secondary-shift-l");
        s.Settle();
        s.Git("diff", "--cached", "--", path).Should().BeEmpty("no lines are chosen");

        int added = Enumerable.Range(0, diff.Read).First(i => diff.Document![i].Kind == DiffLineKind.Added);
        s.W.Click(s.At(diff, added, 0));
        s.W.Key(Key.Down, Modifiers.Shift).Key("secondary-shift-l");
        s.Settle();
        s.Workspace.Problem.Value.Should().BeNull();
        s.Git("diff", "--cached", "--numstat", "--", path).Should().StartWith("1\t0\t");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Asking_twice_stages_lines_once_where_a_file_repeats_itself(bool hunk) => Run(s =>
    {
        const string Name = "repeats.txt";
        File.WriteAllText(s.PathOf(Name), string.Concat(Enumerable.Repeat("begin\n  one\n  two\n  three\nend\n\n", 12)));
        s.Git("add", Name);
        s.Git("-c", "user.name=Test", "-c", "user.email=test@example.com", "commit", "-qm", "repeats", "--", Name);
        var lines = File.ReadAllLines(s.PathOf(Name)).ToList();
        lines.Insert(8, "  ADDED");
        File.WriteAllText(s.PathOf(Name), string.Join('\n', lines) + "\n");
        s.Workspace.Refresh();
        s.Settle().ShowChanges();
        s.W.Click(s.File(Name));
        s.Settle();
        var diff = s.Changes.Diff;
        if (hunk)
        {
            var button = s.W.Get(Role.Button, "Stage Hunk at Line", exact: false);
            s.W.Click(button).Click(button).Click(button);
        }
        else
        {
            int added = Enumerable.Range(0, diff.Read).First(i => diff.Document![i].Kind == DiffLineKind.Added);
            s.W.Drag(s.At(diff, added, 0), s.At(diff, added, 5));
            s.W.Key("secondary-shift-l").Key("secondary-shift-l");
        }

        s.Settle();
        s.Workspace.Problem.Value.Should().BeNull();
        s.Git("diff", "--cached", "--numstat", "--", Name).Should().StartWith("1\t0\t");
        s.Git("diff", "--", Name).Should().BeEmpty("what is staged is what the file has");
    });

    [Fact]
    public void Lines_that_git_refused_to_stage_can_be_staged_again() => Run(s =>
    {
        s.ShowChanges();
        var diff = s.Changes.Diff;
        s.W.Click(s.File("modified "));
        s.Settle();
        string path = diff.File.Value!.Path;
        int added = Enumerable.Range(0, diff.Read).First(i => diff.Document![i].Kind == DiffLineKind.Added);
        s.W.Drag(s.At(diff, added, 0), s.At(diff, added, 5));
        string held = s.PathOf(Path.Combine(".git", "index.lock"));
        File.WriteAllText(held, "");
        s.W.Key("secondary-shift-l");
        s.Settle();
        s.Workspace.Problem.Value.Should().NotBeNull("another git holds the index");
        File.Delete(held);
        s.W.Click(s.W.Get(Role.Button, "OK"));
        s.Settle();
        s.W.Key("secondary-shift-l");
        s.Settle();
        s.Git("diff", "--cached", "--numstat", "--", path).Should().StartWith("1\t0\t");
    });

    [Fact]
    public void Chosen_lines_are_staged_by_their_keys_wherever_focus_is_on_the_page_and_not_from_another() => Run(s =>
    {
        s.ShowChanges();
        var diff = s.Changes.Diff;
        s.W.Click(s.File("modified "));
        s.Settle();
        string path = diff.File.Value!.Path;
        int added = Enumerable.Range(0, diff.Read).First(i => diff.Document![i].Kind == DiffLineKind.Added);
        s.W.Drag(s.At(diff, added, 0), s.At(diff, added, 5));
        string before = s.Git("diff", "--cached", "--name-only");
        s.W.Key("secondary-2");
        s.Settle();
        s.W.Key("secondary-shift-l").Key("secondary-shift-s").Key("secondary-backspace");
        s.Settle();
        s.Git("diff", "--cached", "--name-only").Should().Be(before, "the files and lines chosen don't show");
        s.Changes.Discarding.Value.Should().BeNull();

        s.ShowChanges();
        s.W.Click(s.W.Get(Role.TextArea, "Commit message"));
        s.W.Get(Role.Button, "Stage Selected Lines").Should().NotBeNull();
        s.W.Key("secondary-shift-l");
        s.Settle();
        s.Git("diff", "--cached", "--numstat", "--", path).Should().StartWith("1\t0\t");
    });

    [Fact]
    public void A_hunk_is_staged_and_unstaged_by_its_button() => Run(s =>
    {
        s.ShowChanges();
        s.W.Click(s.File("modified "));
        s.Settle();
        string path = s.Changes.Diff.File.Value!.Path;
        int hunks = s.W.QueryAll(Role.Button, "Stage Hunk at Line", exact: false).Count;
        hunks.Should().BeGreaterThan(1);
        s.W.QueryAll(Role.Button, "Stage Hunk at Line", exact: false).Select(static b => b.Name).Should().OnlyHaveUniqueItems();
        s.W.Click(s.W.QueryAll(Role.Button, "Stage Hunk at Line", exact: false)[0]);
        s.Settle();
        s.W.QueryAll(Role.Button, "Stage Hunk at Line", exact: false).Should().HaveCount(hunks - 1);
        s.Git("diff", "--cached", "--unified=3", "--", path).Split("\n@@ ").Should().HaveCount(2);

        s.W.Click(s.W.Get(Role.ListBox, "Staged").QueryAll(Role.Option).First(n => n.Name.Contains(Path.GetFileName(path), StringComparison.Ordinal)));
        s.Settle();
        s.Changes.Diff.Source.Should().Be(DiffSource.Staged);
        s.W.QueryAll(Role.Button, "Unstage Hunk at Line", exact: false).Should().ContainSingle("the same file is in both lists, and this is the staged one");
        s.W.Click(s.W.QueryAll(Role.Button, "Unstage Hunk at Line", exact: false)[0]);
        s.Settle();
        s.Git("diff", "--cached", "--", path).Should().BeEmpty();
    });

    [Fact]
    public void A_double_click_stages_a_file_and_one_in_the_other_list_takes_it_back() => Run(s =>
    {
        s.ShowChanges();
        s.W.DoubleClick(s.File("NOTES.md"));
        s.Settle();
        s.Changes.Staged.Files.Should().Contain(static f => f.Path == "NOTES.md" && f.Kind == ChangeKind.Added);
        s.W.DoubleClick(s.File("NOTES.md"));
        s.Settle();
        s.Changes.Unstaged.Files.Should().Contain(static f => f.Path == "NOTES.md" && f.Kind == ChangeKind.Untracked);
    });

    [Fact]
    public void A_commit_takes_what_is_staged_and_shows_first_in_the_history() => Run(s =>
    {
        s.ShowChanges();
        s.W.Get(Role.Button, "Commit 2 Files").Has(AccessStates.Disabled).Should().BeTrue("there is no message yet");
        s.W.Click(s.W.Get(Role.Button, "Stage All"));
        s.Settle();
        s.W.Click(s.W.Get(Role.TextArea, "Commit message"));
        s.W.Type("Try Fathom");
        s.W.Key("secondary-enter");
        s.Settle();

        s.Workspace.Problem.Value.Should().BeNull();
        s.Git("log", "-1", "--format=%s").Should().Be("Try Fathom");
        s.Git("status", "--porcelain").Should().BeEmpty();
        s.Changes.Message.Value.Should().BeEmpty();
        s.Changes.Count.Should().Be(0);
        s.W.GetByText("Everything is staged or committed").Should().NotBeNull();
        s.W.Key("secondary-2");
        s.Settle();
        s.W.QueryAll(Role.Row).Should().Contain(static r => r.Name.Contains("Try Fathom", StringComparison.Ordinal));
        s.History.Selected.Should().Be(s.Git("rev-parse", "HEAD~1"), "the commit that was chosen stays so");
    }, before: static s => s.Git("config", "commit.gpgsign", "false"));

    [Fact]
    public void A_commit_that_git_refuses_keeps_its_message_and_says_why() => Run(s =>
    {
        s.ShowChanges();
        s.Changes.Message.Value = "Never made";
        s.W.Draw();
        File.WriteAllText(s.PathOf(".git/index.lock"), "");
        s.W.Click(s.W.Get(Role.Button, "Commit 2 Files"));
        s.Settle();
        s.W.Get(Role.AlertDialog, "Git couldn't do that").Description.Should().Contain("index.lock");
        s.W.Key(Key.Enter);
        s.Settle();
        s.Workspace.Problem.Value.Should().BeNull();
        s.Changes.Message.Value.Should().Be("Never made");
        s.Changes.Committing.Value.Should().BeFalse();
        s.Git("log", "-1", "--format=%s").Should().NotBe("Never made");
    });

    [Fact]
    public void Discarding_asks_first_and_puts_back_only_what_was_asked_about() => Run(s =>
    {
        s.ShowChanges();
        s.W.Click(s.File("modified "));
        s.Settle();
        string path = s.Changes.Unstaged.Chosen!.Path, changed = File.ReadAllText(s.PathOf(path));
        s.W.Key("secondary-backspace");
        s.Settle();
        s.W.Get(Role.AlertDialog, "Discard the changes?").Description.Should().Contain(Path.GetFileName(path));
        s.W.Click(s.W.Get(Role.Button, "Cancel"));
        s.Settle();
        File.ReadAllText(s.PathOf(path)).Should().Be(changed);

        s.W.Key("secondary-backspace");
        s.Settle();
        s.W.Click(s.W.Get(Role.Button, "Discard"));
        s.Settle();
        File.ReadAllText(s.PathOf(path)).Should().NotBe(changed);
        s.Git("diff", "--name-only", "--", path).Should().BeEmpty();
        s.Changes.Unstaged.Files.Should().HaveCount(2, "the deleted and the new file weren't asked about");
        File.Exists(s.PathOf("NOTES.md")).Should().BeTrue();
    });

    [Fact]
    public void A_new_file_is_never_offered_for_discarding() => Run(s =>
    {
        s.ShowChanges();
        s.W.Click(s.File("NOTES.md"));
        s.Settle();
        s.W.Key("secondary-backspace");
        s.Settle();
        s.W.Query(Role.AlertDialog).Should().BeNull();
        s.W.Click(s.File("NOTES.md"), MouseButton.Right);
        s.Settle();
        s.MenuItem("Stage").Enabled.Should().BeTrue();
        s.MenuItem("Discard Changes…").Enabled.Should().BeFalse();
        s.MenuItem("Copy Path").Run!();
        s.W.Host.ClipboardText.Should().Be("NOTES.md");
    });

    [Fact]
    public void A_menu_acts_on_the_row_under_the_pointer() => Run(s =>
    {
        var row = s.W.QueryAll(Role.Row).First(static r => r.Name.Contains("Add a very long file", StringComparison.Ordinal));
        s.W.Click(row, MouseButton.Right);
        s.Settle();
        s.History.Selected.Should().Be(s.Git("rev-parse", "HEAD~1"));
        s.MenuItem("Copy Commit Hash").Run!();
        s.W.Host.ClipboardText.Should().Be(s.Git("rev-parse", "HEAD~1"));
        s.MenuItem("Copy Description").Run!();
        s.W.Host.ClipboardText.Should().Be("Add a very long file");

        s.W.Click(s.W.Get(Role.ListBox, "Files changed").QueryAll(Role.Option).Single(), MouseButton.Right);
        s.MenuItem("Copy Path").Run!();
        s.W.Host.ClipboardText.Should().Be("src/Generated/Big.cs");
    });

    [Fact]
    public void A_menu_over_one_of_several_files_chosen_acts_on_them_all() => Run(s =>
    {
        s.ShowChanges();
        s.W.Click(s.W.Get(Role.ListBox, "Not Staged").QueryAll(Role.Option)[0]);
        s.W.Key(Key.Down, Modifiers.Shift);
        s.Settle();
        string[] chosen = [.. s.Changes.Unstaged.AllChosen.Select(static f => f.Path)];
        chosen.Should().HaveCount(2);
        s.W.Click(s.File(Path.GetFileName(chosen[1])), MouseButton.Right);
        s.MenuItem("Copy Path").Run!();
        s.W.Host.ClipboardText.Should().Be(chosen[1], "it is the file pressed, not the first one chosen");
        s.MenuItem("Stage").Run!();
        s.Settle();
        s.Changes.Staged.Files.Select(static f => f.Path).Should().Contain(chosen);
    });

    [Fact]
    public void The_two_lists_have_one_choice_and_the_next_file_is_chosen_as_one_is_staged() => Run(s =>
    {
        s.ShowChanges();
        string[] unstaged = [.. s.Changes.Unstaged.Files.Select(static f => f.Path)];
        unstaged.Length.Should().BeGreaterThan(2);
        s.Changes.Unstaged.Chosen!.Path.Should().Be(unstaged[0], "the first file is chosen as the page first shows");

        s.W.Click(s.W.Get(Role.ListBox, "Staged").QueryAll(Role.Option)[0]);
        s.Settle();
        s.Changes.Unstaged.AllChosen.Should().BeEmpty();
        (s.Changes.Diff.Source, s.Changes.Diff.File.Value).Should().Be((DiffSource.Staged, s.Changes.Staged.Files[0]));

        var shown = new List<FileChange?>();
        UI.Effect(() => shown.Add(s.Changes.Diff.File.Value));
        s.W.Click(s.File(Path.GetFileName(unstaged[1])));
        s.Settle();
        s.Changes.Staged.AllChosen.Should().BeEmpty();
        s.W.Key("secondary-shift-s");
        s.Settle();
        s.Changes.Unstaged.AllChosen.Should().ContainSingle().Which.Path.Should().Be(unstaged[2], "it is in the place of the one staged");
        s.Changes.Diff.File.Value!.Path.Should().Be(unstaged[2]);
        shown.Should().NotContainNulls("the diff goes from one file to the next, and not through none");

        s.Changes.StageAll();
        s.Settle();
        s.Changes.Staged.Chosen.Should().Be(s.Changes.Staged.Files[0], "the other list has the only files there are");
        s.W.GetByText("Everything is staged or committed").Should().NotBeNull();
    });

    [Fact]
    public void A_file_is_chosen_when_every_file_about_the_chosen_one_went_at_once() => Run(s =>
    {
        s.Git("stash", "-u", "-q");
        File.WriteAllText(s.PathOf("first.txt"), "x\n");
        s.Workspace.Refresh();
        s.Settle().ShowChanges();
        s.Changes.Unstaged.Chosen!.Path.Should().Be("first.txt");

        File.Move(s.PathOf("first.txt"), s.PathOf("second.txt"));
        s.Workspace.Refresh();
        s.Settle();
        s.Changes.Unstaged.Chosen!.Path.Should().Be("second.txt");
        s.Changes.Diff.File.Value!.Path.Should().Be("second.txt");
        s.W.Key("secondary-shift-s");
        s.Settle();
        s.Git("diff", "--cached", "--name-only").Should().Be("second.txt");
        s.Changes.Staged.Chosen!.Path.Should().Be("second.txt", "the other list has the only file there is");
    });

    [Fact]
    public void A_list_that_empties_leaves_what_is_chosen_in_the_other() => Run(s =>
    {
        s.ShowChanges();
        string kept = s.Changes.Unstaged.Files[2].Path;
        s.W.Click(s.W.Get(Role.ListBox, "Staged").QueryAll(Role.Option)[0]);
        s.W.Click(s.W.Get(Role.ListBox, "Not Staged").QueryAll(Role.Option)[2], MouseButton.Left, PlatformConventions.Current.ToggleModifier);
        s.Settle();
        s.Changes.Staged.AllChosen.Count.Should().Be(1);
        s.Git("-c", "user.name=Test", "-c", "user.email=test@example.com", "commit", "-qm", "all of it");
        s.Workspace.Refresh();
        s.Settle();
        s.Changes.Staged.Files.Should().BeEmpty();
        s.Changes.Unstaged.AllChosen.Should().ContainSingle().Which.Path.Should().Be(kept);
        s.Changes.Diff.File.Value!.Path.Should().Be(kept);
    });

    [Fact]
    public void A_commit_shows_nothing_of_the_one_before_once_none_was_chosen() => Run(s =>
    {
        var rows = s.W.QueryAll(Role.Row).Where(static r => r.Name.Length > 0).ToArray();
        s.W.Click(rows[3]);
        s.Settle();
        string first = s.History.Selected!;
        s.History.Details!.Hash.Should().Be(first);
        s.W.Click(rows[3], MouseButton.Left, PlatformConventions.Current.ToggleModifier);
        s.Settle();
        s.History.Selected.Should().BeNull();
        s.History.Details.Should().BeNull();

        s.W.Click(rows[4]);
        s.W.Draw();
        s.History.Selected.Should().NotBe(first);
        s.History.Details.Should().BeNull("the commit chosen isn't read yet");
        s.History.Files.Files.Should().BeEmpty();
        s.Settle();
        s.History.Details!.Hash.Should().Be(s.History.Selected);

        s.W.Click(rows[3]);
        s.W.Draw();
        s.History.Details!.Hash.Should().NotBe(s.History.Selected, "the one before shows until then, so that the pane doesn't flicker");
    });

    [Fact]
    public void The_dividers_say_how_far_they_go() => Run(s =>
    {
        foreach (string name in new[] { "Commits' height", "Unstaged files' height" })
        {
            var divider = s.W.Get(Role.Separator, name);
            double most = divider.Range!.Value.Max;
            divider.Node.Focus();
            s.W.Key(Key.End).Draw();
            s.W.Get(Role.Separator, name).Range!.Value.Value.Should().Be(most);
            s.ShowChanges();
        }
    });

    [Fact]
    public void Another_files_diff_starts_at_its_top() => Run(s =>
    {
        var diff = s.History.Diff;
        s.W.Wheel(s.At(diff, 3, 10), 2_000);
        s.Settle();
        diff.Selection.Layout!.Rendered.First.Should().BeGreaterThan(0);
        var document = diff.Document;
        s.W.Click(s.W.QueryAll(Role.Row).First(static r => r.Name.Contains("Add a very long file", StringComparison.Ordinal)));
        s.Settle();
        diff.Document.Should().NotBeSameAs(document);
        ((VirtualList<int>)diff.Selection.Layout!).Node.ScrollOffset.Should().Be(Point.Zero);
    });

    [Fact]
    public void A_search_that_finds_nothing_says_so_in_place_of_the_rows() => Run(s =>
    {
        s.W.Tree.All.Should().NotContain(static n => n.Name == "No commits match");
        s.History.Query.Value = "nobody wrote this";
        s.Settle();
        s.W.GetByText("No commits match").Should().NotBeNull();
        s.History.Query.Value = "";
        s.Settle();
        s.W.Tree.All.Should().NotContain(static n => n.Name == "No commits match");
        s.W.QueryAll(Role.Row).Should().NotBeEmpty();
    });

    [Fact]
    public void Open_Recent_lists_what_was_opened_since_the_menus_were_made() => TestWindow.Run(() =>
    {
        using var folder = new FathomGitTests.Folder();
        var app = new App(TextSystem.CreateDefault(), null);
        var recent = app.Menus(null).Menus.SelectMany(static m => m.Items).Single(static i => i.Text == "Open Recent");
        recent.SubmenuNow()!.Items.Should().BeEmpty();
        app.Recent.Add(folder.Path);
        recent.SubmenuNow()!.Items.Should().ContainSingle().Which.Text.Should().Be(Recent.Short(folder.Path));
    });

    [Fact]
    public void The_same_change_read_again_keeps_the_diffs_place_and_selection() => Run(s =>
    {
        s.ShowChanges();
        s.W.Click(s.File("modified "));
        s.Settle();
        var diff = s.Changes.Diff;
        var document = diff.Document;
        s.W.Drag(s.At(diff, 2, 0), s.At(diff, 4, 3));
        s.Workspace.Refresh();
        s.Settle();
        diff.Document.Should().BeSameAs(document);
        diff.Selection.IsEmpty.Should().BeFalse();

        File.AppendAllText(s.PathOf(diff.File.Value!.Path), "// one more\n");
        s.Workspace.Refresh();
        s.Settle();
        diff.Document.Should().NotBeSameAs(document);
        diff.Read.Should().BeGreaterThan(document!.Read);
    });

    [Fact]
    public void Pages_fit_their_window_and_say_what_their_parts_are() => Run(s =>
    {
        foreach (var page in new[] { Page.History, Page.Changes })
        {
            s.Workspace.Show(page);
            s.Settle();
            s.W.Boxes().Should().NotBeEmpty();
            s.W.QueryAll(Role.Button).Should().OnlyContain(static b => b.Name.Length > 0);
        }
    });

    [Fact]
    public void At_its_smallest_a_window_keeps_every_pane_in_view_whatever_the_sidebar_takes() => Run(s =>
    {
        s.W.Resize(new Size(760, 420));
        foreach (var (page, files) in new[] { (Page.History, "Files changed"), (Page.Changes, "Not Staged") })
        {
            s.Workspace.Show(page);
            s.Settle();
            s.W.Get(Role.Separator, "Sidebar's width").Node.Focus();
            foreach (string key in new[] { "end", "home" })
            {
                s.W.Key(key);
                s.Settle();
                var diff = s.W.Get(Role.ScrollView, "Diff").Node.BoundsIn();
                diff.X.Should().BeGreaterThan(s.W.Get(Role.ListBox, files).Node.BoundsIn().X + 150, $"{page} {key}");
                (diff.X + diff.Width).Should().BeApproximately(760, 0.5f, $"{page} {key}");
            }
        }
    });

    [Fact]
    public void A_change_of_the_same_length_shows_in_the_diff() => Run(s =>
    {
        string path = s.PathOf("same.cs");
        File.WriteAllText(path, "var one = 1;\n");
        s.Workspace.Refresh();
        s.ShowChanges();
        s.W.Click(s.File("same.cs"));
        s.Settle();
        s.W.GetByText("var one = 1;").Should().NotBeNull();
        var (document, line) = (s.Changes.Diff.Document!, s.Changes.Diff.Document![1]);

        File.WriteAllText(path, "var two = 2;\n");
        s.Workspace.Refresh();
        s.Settle();
        s.Changes.Diff.Document.Should().NotBeSameAs(document);
        s.Changes.Diff.Document![1].Should().Be(line);
        s.W.GetByText("var two = 2;").Should().NotBeNull();
    });

    /// <summary>
    /// The repository is read while its window is made, so the first frame has commits in it; and what happened to the
    /// repository in between shows as soon as it is read again.
    /// </summary>
    [Fact]
    public void The_first_frame_lists_the_newest_commits_and_what_came_since_follows() => TestWindow.Run(() =>
    {
        using var folder = new FathomGitTests.Folder();
        CopyOf(120, 400, folder.Path);
        var opening = new Opening(folder.Path);
        opening.First.Wait(Stop);
        folder.Git.Text(["-c", "user.name=T", "-c", "user.email=t@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "--allow-empty", "-m", "Made meanwhile"], cancel: Stop, writes: true);

        using var workspace = new Workspace(opening);
        using var w = TestWindow.Deterministic(() => new RepositoryView(workspace).Build(), 1, new Size(1200, 800));
        workspace.Start(w.Window, watch: false);
        w.Draw();
        int first = workspace.History.Read;
        first.Should().BeGreaterThan(100);
        w.QueryAll(Role.Row).Should().HaveCountGreaterThan(10);
        w.QueryAll(Role.Row).Should().NotContain(static r => r.Name.Contains("Made meanwhile", StringComparison.Ordinal));

        w.RunAsyncUntilIdle();
        w.Draw();
        workspace.History.Read.Should().Be(first + 1);
        w.QueryAll(Role.Row).Should().Contain(static r => r.Name.Contains("Made meanwhile", StringComparison.Ordinal));
    });

    [Fact]
    public void A_folder_is_no_longer_watched_by_a_window_that_closed_before_the_watching_began()
    {
        using var folder = new FathomGitTests.Folder();
        Directory.CreateDirectory(Path.Combine(folder.Path, ".git"));
        int told = 0;
        var watcher = new FolderWatcher(folder.Path, Path.Combine(folder.Path, ".git"), () => Interlocked.Increment(ref told));
        watcher.Dispose();
        watcher.Start();
        File.WriteAllText(Path.Combine(folder.Path, "new.txt"), "new");
        Thread.Sleep(400);
        told.Should().Be(0);
    }

    [Fact]
    public void A_window_at_rest_draws_nothing() => Run(s =>
    {
        foreach (var page in new[] { Page.History, Page.Changes })
        {
            s.Workspace.Show(page);
            s.Settle();
            s.W.Advance(TimeSpan.FromSeconds(1));
            long drawn = UI.FramesDrawn;
            s.W.Advance(TimeSpan.FromSeconds(3));
            (UI.FramesDrawn - drawn).Should().Be(0, $"nothing on {page} moves");
        }
    });

    [Fact]
    public async Task What_changes_on_disk_shows_by_itself()
    {
        using var folder = new FathomGitTests.Folder();
        TestRepository.Make(folder.Path, 20, seed: 5, bigLines: 20, cancel: Stop);
        var repository = Repository.Open(folder.Path, cancel: Stop);
        using var changed = new SemaphoreSlim(0);
        using var watcher = new FolderWatcher(repository.Root, repository.GitDirectory, () => changed.Release());
        watcher.Start();
        await Quiet();

        await File.WriteAllTextAsync(Path.Combine(folder.Path, "Fresh.cs"), "class Fresh;\n", Stop);
        (await changed.WaitAsync(10_000, Stop)).Should().BeTrue("a new file is a change");
        await Quiet();

        repository.ReadState(cancel: Stop);
        repository.ReadWorkingCopy(cancel: Stop);
        (await changed.WaitAsync(1200, Stop)).Should().BeFalse("looking at the repository must not lead to looking again");

        repository.Stage([new FileChange("Fresh.cs", null, ChangeKind.Untracked)], cancel: Stop);
        (await changed.WaitAsync(10_000, Stop)).Should().BeTrue("staging changes git's index");

        async Task Quiet()
        {
            while (await changed.WaitAsync(600, Stop))
            {
            }
        }
    }

    /// <summary>Scrolling the history and a long diff, their rows reused, allocates nothing, frames included.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Theory]
        [InlineData("history"), InlineData("diff"), InlineData("diff sideways")]
        public void Scrolling_allocates_nothing(string what) => Run(
            s =>
            {
                Node view = what == "history" ? (VirtualList<int>)s.History.Table.Layout! : (VirtualList<int>)s.History.Diff.Selection.Layout!;
                void Step(int i)
                {
                    float by = i % 400 < 200 ? 33 : -33;
                    if (what == "diff sideways")
                    {
                        s.W.Wheel(view, 0, i % 20 < 10 ? 9 : -9);
                    }
                    else
                    {
                        s.W.Wheel(view, -by);
                    }
                }

                s.W.CheckAllocations(Step, steps: 800);
            },
            commits: 3000,
            bigLines: 6000);
    }
}
