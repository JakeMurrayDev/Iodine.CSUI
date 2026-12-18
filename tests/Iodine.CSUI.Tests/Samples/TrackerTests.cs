using System.Text;

using Iodine.CSUI.Testing;
using Iodine.CSUI.Tracker;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The reference app's acceptance: an issue tracker over a local journal, driven the way a person drives it, with the
/// store reopened at the end to check exactly what was kept.
/// </summary>
public class TrackerTests
{
    const int Issues = 2_000;
    const int Seed = 3;

    sealed class Folder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("iodine-tracker-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    sealed class SecondWindow : IIssueWindow
    {
        readonly TrackerApp _app;
        readonly int _id;

        public SecondWindow(TrackerApp app, int id)
        {
            _app = app;
            _id = id;
            W = TestWindow.Attach(h =>
            {
                var window = SignalWindow.Mount(h, () => IssueEditor.Window(app, id));
                window.Keymap = TrackerApp.Keys(new Keymap());
                return window;
            }, new Size(560, 760));
        }

        public TestWindow W { get; }

        public int Raised { get; private set; }

        public void Focus() => Raised++;

        public void Close()
        {
            W.Dispose();
            _app.WindowClosed(_id);
        }
    }

    sealed class Session : IDisposable
    {
        public Session(IssueStore store)
        {
            Store = store;
            TrackerApp app = null!;
            W = TestWindow.Attach(h => (app = new TrackerApp(h, store, () => CloseCalls++, (a, id) => Windows[id] = new SecondWindow(a, id))).Window,
                new Size(1320, 860));
            App = app;
        }

        public IssueStore Store { get; }

        public TrackerApp App { get; }

        public TestWindow W { get; }

        public Dictionary<int, SecondWindow> Windows { get; } = [];

        public int CloseCalls { get; private set; }

        public string DescriptionText => W.Get(Role.TextArea, "Description").Value ?? "";

        public int Pick(int index)
        {
            W.Click(W.QueryAll(Role.Option)[index]);
            W.Key(Key.Down).Key(Key.Up);
            return App.Shown;
        }

        public void Rename(string typed)
        {
            W.Key(Key.F2).Advance(TimeSpan.FromMilliseconds(20));
            W.Type(typed).Key(Key.Enter);
        }

        public void Dispose()
        {
            App.Dispose();
            W.Dispose();
        }
    }

    static Modifiers Toggle => PlatformConventions.Current.ToggleModifier;

    static string Count(int shown, int of) => shown.ToString("N0") + " of " + of.ToString("N0") + " issues";

    [Fact]
    public void The_scripted_session_keeps_exactly_what_was_saved() => TestWindow.Run(() =>
    {
        using var folder = new Folder();
        int id;
        string description;
        Issue untouched;
        using (var store = IssueStore.Open(folder.Path, Issues, Seed))
        using (var s = new Session(store))
        {
            var (app, w) = (s.App, s.W);
            id = s.Pick(4);
            id.Should().NotBe(0, "the arrow keys pick one issue and the detail shows it");
            var original = store.Peek(id)!;
            untouched = store.Peek(id + 1)!;

            s.Rename(" (draft)");
            app.Drafts.IsDirty(id).Should().BeTrue("a rename typed in its row is a draft");
            store.Peek(id)!.Title.Should().Be(original.Title, "and nothing is saved yet");
            w.Get(Role.Option, original.Key + ",", exact: false).Name.Should().EndWith("not saved", "a screen reader hears which rows have unsaved changes");

            w.Click(w.Get(Role.TextArea, "Description")).Type(" Typed.");
            w.Window.Dispatch(new CompositionEvent("かな", 2, 0));
            w.Draw();
            w.Window.Dispatch(new TextInputEvent(new Rune('仮')));
            w.Window.Dispatch(new TextInputEvent(new Rune('名')));
            w.Draw();
            string composed = s.DescriptionText;
            composed.Should().Contain(" Typed.仮名", "composition ends in the text the input method commits");
            w.Key("secondary-z");
            s.DescriptionText.Should().NotBe(composed, "undo takes the last edit back");
            w.Key("secondary-shift-z");
            s.DescriptionText.Should().Be(composed, "and redo puts it back");
            w.Key("secondary-a").Click(w.Get(Role.Button, "Bold"));
            app.Drafts.Find(id)!.Formats.Peek().Should().NotBeEmpty("a format applied is part of the draft");

            app.Sort.Value = SortBy.Title;
            w.Draw();
            app.Filter.Value = "no issue is called this";
            w.Draw();
            app.Visible.Peek().Should().BeEmpty();
            app.Filter.Value = "";
            app.Sort.Value = SortBy.Updated;
            w.Draw();
            app.Rows.ScrollToIndex(Issues - 1);
            w.Draw();
            app.Rows.ScrollToIndex(0);
            w.Draw();
            app.Drafts.Find(id)!.Title.Peek().Should().Be(original.Title + " (draft)", "a draft outlives sorting, filtering and scrolling away and back");
            app.Drafts.Find(id)!.Description.Peek().Should().Be(composed);

            app.OpenWindow(id);
            app.Elsewhere.Should().Contain(id);
            w.Draw();
            w.Get(Role.Button, "Show its window");
            var second = s.Windows[id].W;
            second.Get(Role.TextField, "Title").Value.Should().Be(original.Title + " (draft)", "the second window edits the same draft");
            second.Click(second.Get(Role.TextField, "Title")).Key("secondary-a").Type("Renamed in its window");
            app.Drafts.Find(id)!.Title.Peek().Should().Be("Renamed in its window");
            app.OpenWindow(id);
            s.Windows[id].Raised.Should().Be(1, "opening it again brings its window forward rather than opening another");
            app.CloseWindowOf(id);
            app.Elsewhere.Should().NotContain(id);
            w.Draw();
            w.Get(Role.TextField, "Title").Value.Should().Be("Renamed in its window", "the main window shows the issue again, draft and all");

            int saves = store.Saves;
            w.Click(w.Get(Role.Button, "Save"));
            app.Drafts.Find(id)!.Saving.Peek().Should().BeTrue();
            w.Click(w.Get(Role.Button, "Cancel save"));
            w.Advance(TimeSpan.FromSeconds(1));
            store.Saves.Should().Be(saves, "a cancelled save writes nothing");
            store.Peek(id)!.Title.Should().Be(original.Title);
            app.Drafts.IsDirty(id).Should().BeTrue("and the draft keeps its changes");

            app.RequestClose();
            w.Draw();
            app.AskingToClose.Should().BeTrue("closing over a draft asks first");
            w.Get(Role.AlertDialog);
            w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(300));
            app.AskingToClose.Should().BeFalse();
            app.Closed.Should().BeFalse("Escape vetoes the close");
            app.Drafts.IsDirty(id).Should().BeTrue();

            w.Key("secondary-s").Advance(TimeSpan.FromSeconds(1));
            store.Saves.Should().Be(saves + 1);
            store.Peek(id)!.Title.Should().Be("Renamed in its window");
            app.Drafts.IsDirty(id).Should().BeFalse();
            description = store.Peek(id)!.Description;
            description.Should().Be(composed);

            w.Click(w.Get(Role.TextArea, "Description")).Type(" Not kept.");
            app.Drafts.IsDirty(id).Should().BeTrue();
            app.RequestClose();
            w.Draw();
            w.Click(w.Get(Role.Button, "Don't Save"));
            app.Closed.Should().BeTrue();
            s.CloseCalls.Should().Be(1);
        }

        using var reopened = IssueStore.Open(folder.Path, Issues, Seed);
        var kept = reopened.Peek(id)!;
        kept.Title.Should().Be("Renamed in its window");
        kept.Description.Should().Be(description, "what was saved is kept, and the change discarded at close is not");
        kept.Formats.Should().Contain(r => (r.Format.Flags & FormatFlags.Bold) != 0, "the format was saved with the text");
        reopened.Peek(id + 1).Should().Be(untouched, "nothing else changed");
        reopened.Live.Should().Be(Issues);
    });

    [Fact]
    public void The_inbox_names_its_rows_and_selects_by_keys() => TestWindow.Run(() =>
    {
        using var store = IssueStore.Open(null, Issues, Seed);
        using var s = new Session(store);
        var w = s.W;
        w.Get(Role.ListBox, "Issues");
        w.QueryAll(Role.Option, "TRK-", exact: false).Should().NotBeEmpty("a screen reader hears each row by its key and title");
        w.Get(Role.SearchBox, "Filter");
        w.Get(Role.Status);
        w.GetByText(Count(Issues, Issues));

        s.Pick(0);
        w.Key(Key.Down, Modifiers.Shift).Key(Key.Down, Modifiers.Shift);
        s.App.Selection.Count.Should().Be(3, "Shift and the arrows extend the selection");
        w.QueryAll(Role.Option).Count(o => o.States.HasFlag(AccessStates.Selected)).Should().Be(3);
        w.Get(Role.Button, "Delete…");
        w.Key(Key.Down);
        s.App.Selection.Count.Should().Be(1, "an arrow alone picks one again");

        s.App.Filter.Value = "TRK-7";
        w.Draw();
        s.App.Visible.Peek().Select(i => i.Id).Should().Equal(7);
        w.GetByText(Count(1, Issues));
    });

    [Fact]
    public void A_new_issue_checks_its_title_against_the_store_and_closing_cancels_its_save() => TestWindow.Run(() =>
    {
        using var store = IssueStore.Open(null, Issues, Seed);
        using var s = new Session(store);
        var w = s.W;
        string taken = store.Peek(12)!.Title;

        w.Key("secondary-n").Advance(TimeSpan.FromMilliseconds(300));
        w.Get(Role.Dialog, "New issue");
        w.Type(taken).Advance(TimeSpan.FromMilliseconds(400));
        w.GetByText("An issue is already called", exact: false);
        w.Key("secondary-a").Type("Something nobody filed").Advance(TimeSpan.FromMilliseconds(400));
        w.Snapshot().Should().NotContain("An issue is already called");

        w.Click(w.Get(Role.Button, "Create issue"));
        s.App.NewIssueForm!.IsSubmitting.Should().BeTrue();
        w.Click(w.Get(Role.Button, "Cancel")).Advance(TimeSpan.FromSeconds(1));
        store.Live.Should().Be(Issues, "closing the dialog cancels the save under way");

        w.Key("secondary-n").Advance(TimeSpan.FromMilliseconds(300));
        w.Key("secondary-a").Type("Something nobody filed").Advance(TimeSpan.FromMilliseconds(400));
        w.Key(Key.Enter).Advance(TimeSpan.FromSeconds(1));
        store.Live.Should().Be(Issues + 1);
        var made = store.Peek(store.LastId)!;
        made.Title.Should().Be("Something nobody filed");
        s.App.Shown.Should().Be(made.Id, "the new issue is selected");
        w.Query(Role.Dialog, "New issue").Should().BeNull();
    });

    [Theory]
    [InlineData(TrackerView.Inbox)]
    [InlineData(TrackerView.Board)]
    public void There_is_room_for_text_as_large_as_a_person_can_ask_for(TrackerView view) => TestWindow.Run(() =>
    {
        using var store = IssueStore.Open(null, Issues, Seed);
        using var s = new Session(store);
        s.Pick(4);
        s.App.View.Value = view;
        s.W.Advance(TimeSpan.FromSeconds(1)).ShouldFitLargeText(view.ToString());
    });

    [Fact]
    public void Dragging_a_card_to_another_column_moves_and_saves_it() => TestWindow.Run(() =>
    {
        using var store = IssueStore.Open(null, Issues, Seed);
        using var s = new Session(store);
        var w = s.W;
        w.Key("secondary-2");
        s.App.View.Peek().Should().Be(TrackerView.Board);
        var todo = s.App.Column(IssueStatus.Todo);
        todo.Should().NotBeEmpty();
        var card = todo[0];
        int saves = store.Saves;

        w.Drag(w.Get(Role.ListItem, card.Key + ",", exact: false), w.Get(Role.List, "Done"));
        store.Peek(card.Id)!.Status.Should().Be(IssueStatus.Done);
        store.Saves.Should().Be(saves + 1, "a move is saved at once");
        s.App.Column(IssueStatus.Done).Should().Contain(i => i.Id == card.Id);

        var done = s.App.Column(IssueStatus.Done);
        var target = done.First(i => i.Id != card.Id);
        w.Draw();
        w.Drag(w.Get(Role.ListItem, card.Key + ",", exact: false), w.Get(Role.ListItem, target.Key + ",", exact: false));
        var after = s.App.Column(IssueStatus.Done).Select(i => i.Id).ToList();
        after.IndexOf(card.Id).Should().Be(after.IndexOf(target.Id) - 1, "dropped on a card above it, it goes before it");
    });

    [Fact]
    public void Copy_gives_text_and_html_paste_makes_issues_and_deleting_asks_first() => TestWindow.Run(() =>
    {
        using var store = IssueStore.Open(null, Issues, Seed);
        using var s = new Session(store);
        var w = s.W;
        s.Pick(0);
        w.Key(Key.Down, Modifiers.Shift);
        var picked = s.App.Selection.ToImmutableArray();
        w.Key("secondary-c");
        w.Host.ClipboardItems.Select(i => i.MimeType).Should().Contain(m => m.StartsWith("text/html", StringComparison.Ordinal));
        w.Host.ClipboardText.Should().Contain(store.Peek(picked[0])!.Key + "\t" + store.Peek(picked[0])!.Title);

        w.Host.ClipboardText = "TRK-9\tA line pasted\nAnother line pasted\n";
        w.Key("secondary-v");
        store.Live.Should().Be(Issues + 2, "each line pasted is a new issue");
        var made = s.App.Selection.ToImmutableArray();
        made.Select(i => store.Peek(i)!.Title).Should().BeEquivalentTo(["A line pasted", "Another line pasted"]);

        w.Key(Key.Backspace, Toggle).Advance(TimeSpan.FromMilliseconds(300));
        s.App.AskingToDelete.Should().BeTrue("deleting asks first");
        w.Key(Key.Escape).Advance(TimeSpan.FromMilliseconds(300));
        store.Live.Should().Be(Issues + 2);

        w.Key(Key.Backspace, Toggle).Advance(TimeSpan.FromMilliseconds(300));
        w.Click(w.Get(Role.Button, "Delete")).Advance(TimeSpan.FromMilliseconds(300));
        store.Live.Should().Be(Issues);
        made.Should().OnlyContain(i => store.Peek(i) == null);
    });

    [Fact]
    public void Labels_come_from_a_combobox_and_are_part_of_the_draft() => TestWindow.Run(() =>
    {
        using var store = IssueStore.Open(null, Issues, Seed);
        using var s = new Session(store);
        var w = s.W;
        int id = s.Pick(2);
        var before = store.Peek(id)!.Labels;
        string label = Names.Labels.First(l => !before.Contains(l));

        w.Click(w.Get(Role.ComboBox, "Labels")).Type(label);
        w.Get(Role.Option, label);
        w.Key(Key.Down).Key(Key.Enter);
        s.App.Drafts.Find(id)!.Labels.IsSelected(label).Should().BeTrue();
        s.App.Drafts.IsDirty(id).Should().BeTrue();
        w.Get(Role.Button, "Remove " + label);
    });

    [Fact]
    public void The_seeded_store_is_the_same_every_time_and_a_hundred_thousand_issues_open_in_the_inbox() => TestWindow.Run(() =>
    {
        using var a = IssueStore.Open(null, 100_000, 1);
        using var b = IssueStore.Open(null, 100_000, 1);
        a.Live.Should().Be(100_000);
        for (int id = 1; id <= 100_000; id += 9_973)
        {
            a.Peek(id).Should().Be(b.Peek(id));
        }

        using var s = new Session(a);
        s.App.Visible.Peek().Count.Should().Be(100_000);
        s.W.QueryAll(Role.Option).Count.Should().BeLessThan(60, "the inbox builds the rows on screen, not 100,000");
    });
}
