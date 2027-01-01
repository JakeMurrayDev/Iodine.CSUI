using AwesomeAssertions;

using Iodine.CSUI.Purser;
using Iodine.CSUI.Purser.Model;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;

using Page = Iodine.CSUI.Purser.Page;

namespace Iodine.CSUI.Tests;

/// <summary>Purser as a person uses it, by the pointer and the keyboard, with Windows's conventions on every platform.</summary>
public sealed class PurserTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly DateOnly Today = new(2026, 12, 18);

    sealed class Session : IDisposable
    {
        public Session(Page page = Page.Transactions, Size? size = null, string? exportTo = null, Func<string, Task<string?>>? choosePath = null)
        {
            PlatformConventions.Current = PlatformConventions.Windows;
            Win.UseThemes();
            PurserApp? app = null;
            W = new TestWindow(() => (app = new PurserApp(Seed.Make(Today), Today, choosePath ?? (_ => Task.FromResult(exportTo)))).Build(), size ?? new Size(1280, 800));
            App = app!;
            W.Window.Keymap = PurserApp.Keys;
            W.Draw().Key("secondary-" + ((int)page + 1));
            Settle();
        }

        public PurserApp App { get; }

        public TestWindow W { get; }

        public int Count => App.Ledger.Visible.Count;

        public string Focused => W.Focused.IsAlive && W.Tree.Find(W.Focused) is { } node ? $"{node.Role} {node.Name}" : "nothing";

        /// <summary>The ids of the transactions chosen, in the order chosen.</summary>
        public IEnumerable<int> Chosen => App.Ledger.Chosen.Select(static t => t.Id);

        public Transaction At(int row) => App.Ledger.Visible[row];

        public Transaction Of(int id) => App.Book.ById.TryGet(id, out var t) ? t : throw new InvalidOperationException($"There is no transaction {id}");

        public AccessNode Row(int row) => W.QueryAll(Role.Row)[row + 1];

        public AccessNode Box(int row) => Row(row).Below().Single(static n => n.Role == Role.CheckBox);

        /// <summary>A cell by its column: 3 is the category, 4 the memo and 5 the amount.</summary>
        public AccessNode CellAt(int row, int column) => Row(row).Children[column];

        public bool Shows(string text) => W.Tree.Root.Below().Any(n => n.Name?.Contains(text, StringComparison.Ordinal) == true);

        /// <summary>Whether a cell's editor, a dialog or a flyout is open. A message is a dialog too, and doesn't count.</summary>
        public bool IsAsking => App.Ledger.Table.EditedCell is not null || W.QueryAll(Role.Dialog).Any(n => n.Name is { } name && !App.Toasts.List.Any(t => t.Title == name));

        public Session Settle()
        {
            W.Advance(TimeSpan.FromSeconds(1)).Draw();
            return this;
        }

        public Session Press(string name, Role role = Role.Button)
        {
            W.Click(W.Get(role, name));
            return Settle();
        }

        public Session Edit(int row, int column, string text, Key end = Key.Enter)
        {
            W.DoubleClick(CellAt(row, column));
            Settle();
            W.Key("secondary-a").Type(text).Key(end);
            return Settle();
        }

        public void Dispose() => W.Dispose();
    }

    [Fact]
    public void A_window_closed_before_its_other_pages_open_leaves_nothing_behind() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        Win.UseThemes();
        int live = Reactive.LiveCounts.Nodes;
        for (int pages = 0; pages <= 3; pages++)
        {
            Open(pages);
            UI.LiveCounts.Nodes.Should().Be(0, $"{pages} pages were opened");
            Reactive.LiveCounts.Nodes.Should().BeLessThanOrEqualTo(live, $"{pages} pages were opened");
        }

        static void Open(int pages)
        {
            using var w = new TestWindow(() => new PurserApp(Seed.Make(Today), Today, static _ => Task.FromResult<string?>(null)).Build(), new Size(1280, 800));
            w.Window.Keymap = PurserApp.Keys;
            w.Draw();
            for (int page = 1; page <= pages; page++)
            {
                w.Key("secondary-" + page).Draw();
            }
        }
    });

    [Fact]
    public void A_page_keeps_its_filter_its_place_and_what_was_half_typed_while_others_show() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("Kestrel");
        s.Settle();
        s.W.Click(s.Row(1));
        s.Press("Split it");
        s.W.Wheel(s.W.Get(Role.Grid, "Transactions"), 600);
        s.Settle();
        var (count, chosen, first) = (s.Count, s.Chosen.Single(), s.Row(3).Name);
        foreach (string key in new[] { "secondary-1", "secondary-3", "secondary-4", "secondary-2" })
        {
            s.W.Key(key);
            s.Settle();
        }

        s.Count.Should().Be(count);
        s.Chosen.Should().Equal(chosen);
        s.Row(3).Name.Should().Be(first, "the table is scrolled as it was");
        s.W.QueryAll(Role.TextField).Count(static f => f.Name == "Amount").Should().Be(2, "the split is still being written");
    });

    [Fact]
    public void The_shortcut_to_the_search_works_before_the_ledger_was_ever_shown() => TestWindow.Run(() =>
    {
        using var s = new Session(Page.Overview);
        s.W.Key("secondary-f").Draw().Type("Kestrel");
        s.Settle();
        s.App.Page.Value.Should().Be(Page.Transactions);
        s.Focused.Should().Be("SearchBox Search transactions");
        s.App.Ledger.Visible.Should().NotBeEmpty().And.OnlyContain(static t => t.Payee.Contains("Kestrel"));
    });

    [Fact]
    public void Typing_after_a_change_of_page_reaches_nothing_on_the_page_left() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("rail").Key("secondary-3");
        s.Settle();
        s.Focused.Should().Be("Tab Holdings");
        s.W.Type("zzz").Key("secondary-2");
        s.Settle();
        s.App.Ledger.Filter.Search.Value.Should().Be("rail");
    });

    [Fact]
    public void Rows_are_chosen_as_Windows_chooses_them_and_by_their_boxes() => TestWindow.Run(() =>
    {
        using var s = new Session();
        int[] ids = [.. s.App.Ledger.Visible.Take(8).Select(static t => t.Id)];
        s.W.Click(s.Row(1));
        s.Chosen.Should().Equal(ids[1]);
        s.W.Click(s.Row(3), modifiers: Modifiers.Control);
        s.Chosen.Should().BeEquivalentTo([ids[1], ids[3]]);
        s.W.Click(s.Row(3)).Click(s.Row(5), modifiers: Modifiers.Shift);
        s.Chosen.Should().BeEquivalentTo([ids[3], ids[4], ids[5]]);
        s.W.Click(s.Box(0));
        s.Chosen.Should().BeEquivalentTo([ids[0], ids[3], ids[4], ids[5]], "a box leaves the other rows as they are");
        s.W.Click(s.Box(4));
        s.Chosen.Should().BeEquivalentTo([ids[0], ids[3], ids[5]]);
        s.W.Click(s.Row(6));
        s.Chosen.Should().Equal(ids[6]);
    });

    [Fact]
    public void The_bulk_actions_follow_how_many_rows_are_chosen_and_show() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Shows("selected").Should().BeFalse();
        s.Press("Select all", Role.CheckBox);
        s.Shows($"{s.Count:N0} selected").Should().BeTrue();
        s.W.Key("secondary-f").Type("Harbour");
        s.Settle();
        s.Count.Should().BeInRange(1, 400);
        s.Shows($"{s.Count:N0} selected").Should().BeTrue("a row filtered out is no longer acted on");
        s.Press("Select all", Role.CheckBox);
        s.Shows("selected").Should().BeFalse();
    });

    [Fact]
    public void Many_are_categorized_at_once_and_it_is_undone_from_the_message() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("Kestrel");
        s.Settle();
        s.W.Click(s.Row(0)).Click(s.Row(2), modifiers: Modifiers.Shift);
        int[] ids = [.. s.Chosen];
        string[] were = [.. ids.Select(id => s.Of(id).Category)];
        s.Press("Categorize").Press("Travel", Role.MenuItem);
        ids.Select(id => s.Of(id).Category).Should().AllBe("Travel");
        s.Shows("3 transactions are now Travel").Should().BeTrue();
        s.Press("Undo");
        ids.Select(id => s.Of(id).Category).Should().Equal(were);
        s.Press("Redo");
        ids.Select(id => s.Of(id).Category).Should().AllBe("Travel");
    });

    /// <summary>The press takes focus from the note, which is kept as it does: a newer change than the one the button was about.</summary>
    [Fact]
    public void A_messages_Undo_doesnt_take_back_the_note_its_press_kept() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var was = s.At(0);
        s.Edit(0, 4, "Changed");
        s.W.Click(s.Row(0));
        s.Settle();
        s.W.Get(Role.TextArea, "Notes").Node.Focus();
        s.W.Type("Ask Sam");
        s.Press("Undo");
        s.Of(was.Id).Should().Be(was with { Memo = "Changed", Notes = was.Notes + "Ask Sam" });
        s.Press("Undo");
        s.Of(was.Id).Should().Be(was with { Memo = "Changed" }, "the message is about the note by now");
    });

    [Fact]
    public void A_change_is_undone_and_redone_by_the_keys_from_any_page_but_a_field_has_its_own() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var was = s.At(0);
        s.Edit(0, 4, "Changed");
        s.W.Key("secondary-3");
        s.Settle().W.Key("secondary-z");
        s.Settle().Of(was.Id).Should().Be(was);
        s.Shows("Undone").Should().BeTrue();
        s.W.Key("secondary-shift-z");
        s.Settle().Of(was.Id).Memo.Should().Be("Changed");
        s.W.Key("secondary-f").Type("rail").Key("secondary-z");
        s.Settle().Of(was.Id).Memo.Should().Be("Changed", "the search box undoes what was typed in it");
        s.App.Ledger.Filter.Search.Value.Should().BeEmpty();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_chosen_is_exported_and_a_message_says_how_it_went(bool works) => TestWindow.Run(() =>
    {
        string folder = Directory.CreateTempSubdirectory("purser").FullName;
        try
        {
            string path = Path.Combine(works ? folder : Path.Combine(folder, "missing"), "Transactions.csv");
            using var s = new Session(exportTo: path);
            s.W.Click(s.Row(0)).Click(s.Row(1), modifiers: Modifiers.Shift);
            s.Press("Export");
            string says = works ? "2 transactions exported" : "The export failed";
            SpinWait.SpinUntil(() => s.Settle().Shows(says), TimeSpan.FromSeconds(10)).Should().BeTrue($"a message says \"{says}\"");
            File.Exists(path).Should().Be(works);
            if (works)
            {
                File.ReadAllLines(path).Should().HaveCount(3).And.Contain(l => l.Contains(s.At(1).Payee, StringComparison.Ordinal));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void A_file_dialog_that_fails_is_said_and_ends_nothing() => TestWindow.Run(() =>
    {
        using var s = new Session(choosePath: static _ => Task.FromException<string?>(new InvalidOperationException("No dialog here")));
        s.W.Click(s.Row(0));
        s.Press("Export");
        (s.Shows("The export failed"), s.Shows("No dialog here")).Should().Be((true, true));
    });

    [Fact]
    public void A_split_transaction_is_found_by_the_categories_of_its_parts() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var t = s.App.Ledger.Visible.First(static t => t.Category == Categories.None);
        s.App.Ledger.Filter.OnlyUncategorised.Value = true;
        s.Settle();
        int before = s.Count;
        s.App.Book.Edit("split", t with { Splits = [new("Travel", t.Amount, "a cabin"), new("Health", 0, "")] });
        s.Settle().Count.Should().Be(before - 1, "its parts have a category each");
        s.App.Ledger.Filter.Clear();
        s.App.Ledger.Filter.Search.Value = "cabin";
        s.Settle();
        s.App.Ledger.Visible.Should().Contain(shown => shown.Id == t.Id);
        s.App.Ledger.Filter.Search.Value = Categories.None;
        s.Settle();
        s.App.Ledger.Visible.Should().NotContain(shown => shown.Id == t.Id);
    });

    /// <summary>The bars kept the largest amount there was when each was made.</summary>
    [Fact]
    public void The_overviews_bars_are_shares_of_the_largest_one_there_is_now() => TestWindow.Run(() =>
    {
        using var s = new Session(Page.Overview);
        double Share(string category) => s.W.Get(Role.ProgressBar, category).Range!.Value.Value;
        Share("Rent").Should().Be(100);
        s.App.Book.Add(s.App.Book.All[0] with { Id = s.App.Book.NextId, Date = Today, Category = "Travel", Amount = -5_000, Splits = [] });
        s.Settle();
        Share("Travel").Should().Be(100);
        Share("Rent").Should().BeInRange(20, 30);
    });

    [Fact]
    public void Deleting_gives_focus_to_the_row_that_takes_their_place() => TestWindow.Run(() =>
    {
        using var s = new Session();
        int before = s.Count;
        var (gone, next) = (s.At(2).Id, s.At(3).Id);
        s.W.Click(s.Row(2));
        s.Press("Delete");
        s.Count.Should().Be(before - 1);
        s.At(2).Id.Should().Be(next);
        s.W.Focused.Should().Be(s.Row(2).Node);
        s.W.Key("secondary-z");
        s.Settle();
        s.At(2).Id.Should().Be(gone);
        s.W.Click(s.Row(2)).Key(Key.Delete);
        s.Settle();
        s.Count.Should().Be(before - 1);
        s.W.Key("secondary-f").Type("a").Key(Key.Delete);
        s.Settle();
        s.App.Book.All.Count.Should().Be(before - 1, "Delete in the search box is the box's own");
    });

    [Theory]
    [InlineData("Clear")]
    [InlineData("Delete")]
    public void The_bulk_actions_work_on_a_row_scrolled_out_of_sight(string action) => TestWindow.Run(() =>
    {
        using var s = new Session();
        int place = s.At(2).Id, next = s.At(3).Id;
        s.W.Click(s.Row(2)).Wheel(s.W.Get(Role.Grid, "Transactions"), 9000);
        s.Settle().Press(action);
        s.App.Ledger.Chosen.Should().BeEmpty();
        s.Focused.Should().Contain(s.Of(action == "Clear" ? place : next).Payee, "focus and the table go back to where the row was");
    });

    [Theory]
    [InlineData(3, "Trans", "Transport")]
    [InlineData(4, "  Shared with Ada ", "Shared with Ada")]
    [InlineData(5, "-1,234.5", "-1234.50")]
    public void A_cell_is_edited_in_its_place_and_Enter_keeps_it(int column, string typed, string kept) => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("Fairwind");
        s.Settle();
        int id = s.At(0).Id;
        s.Edit(0, column, typed);
        Written(s.Of(id), column).Should().Be(kept);
        s.IsAsking.Should().BeFalse();
        s.W.Focused.Should().Be(s.Row(0).Node);
        s.Shows("changed").Should().BeTrue("a message says so");
    });

    [Theory]
    [InlineData(3, "Trx", "There is no category")]
    [InlineData(4, null, "characters at most")]
    [InlineData(5, "-", "Enter a number")]
    public void A_cell_refuses_what_it_cannot_be_and_Escape_leaves_it_as_it_was(int column, string? typed, string why) => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("Fairwind");
        s.Settle();
        var was = s.At(0);
        s.Edit(0, column, typed ?? new string('a', Categories.LongestMemo + 1));
        s.IsAsking.Should().BeTrue("it stays open to be put right");
        s.W.Tree.Find(s.W.Focused)!.States.Should().HaveFlag(AccessStates.Invalid);
        s.Shows(why).Should().BeTrue();
        s.W.Key(Key.Escape);
        s.Settle();
        s.IsAsking.Should().BeFalse("one Escape is enough, whatever the field does with its own");
        s.Of(was.Id).Should().Be(was);
        s.W.Focused.Should().Be(s.Row(0).Node);
    });

    [Fact]
    public void A_cell_left_by_a_press_elsewhere_or_scrolled_away_keeps_what_was_typed() => TestWindow.Run(() =>
    {
        using var s = new Session();
        var (first, second) = (s.At(1).Id, s.At(6).Id);
        s.W.DoubleClick(s.CellAt(1, 4));
        s.Settle().W.Key("secondary-a").Type("By a press").Click(s.Row(3));
        s.Settle().Of(first).Memo.Should().Be("By a press");
        s.W.DoubleClick(s.CellAt(6, 4));
        s.Settle().W.Key("secondary-a").Type("By the wheel").Wheel(s.W.Get(Role.Grid, "Transactions"), 1500);
        s.Settle().Of(second).Memo.Should().Be("By the wheel");
        s.IsAsking.Should().BeFalse("its row is another transaction's by now");
    });

    [Fact]
    public void The_keyboard_edits_a_row_too() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("Fairwind");
        s.Settle();
        int id = s.At(0).Id;
        s.W.Click(s.Row(0)).Key(Key.F2);
        s.Settle().W.Key("secondary-a").Type("Travel").Key(Key.Enter);
        s.Settle().Of(id).Category.Should().Be("Travel");
    });

    [Fact]
    public void The_tags_list_stays_with_its_button_in_the_scrolled_pane_and_Escape_keeps_what_was_picked() => TestWindow.Run(() =>
    {
        using var s = new Session(size: new Size(1060, 560));
        var pane = s.W.Get(Role.TextField, "At least");
        s.W.Wheel(pane, 200);
        s.Settle().Press("Any tag");
        s.Focused.Should().Be("Option holiday");
        s.W.Key(Key.Space).Key(Key.Down).Key(Key.Down).Key(Key.Space);
        s.Settle();
        s.App.Ledger.Visible.Should().NotBeEmpty().And.OnlyContain(static t => t.Tags.Contains("holiday") || t.Tags.Contains("reimburse"));
        var list = s.W.Get(Role.Dialog).Bounds;
        list.Y.Should().BeGreaterThanOrEqualTo(0);
        list.Bottom.Should().BeLessThanOrEqualTo(560);
        s.W.Key(Key.Escape);
        s.Settle();
        s.IsAsking.Should().BeFalse();
        s.Focused.Should().Be("Button holiday, reimburse");
    });

    [Fact]
    public void Two_days_picked_by_the_keyboard_are_the_range_shown() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.Press("Dates");
        s.W.Key(Key.PageUp);
        s.Settle().W.Key(Key.Enter).Key(Key.Down).Key(Key.Enter);
        s.Settle();
        s.App.Ledger.Visible.Should().NotBeEmpty()
            .And.OnlyContain(static t => t.Date >= new DateOnly(2026, 11, 18) && t.Date <= new DateOnly(2026, 11, 25));
    });

    [Fact]
    public void A_transaction_is_entered_by_the_keyboard_alone_and_focus_goes_back() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Click(s.Row(4));
        string from = s.Focused;
        int before = s.App.Book.All.Count;
        s.W.Key("secondary-n");
        s.Settle().Shows("New transaction").Should().BeTrue();
        s.W.Key(Key.Escape);
        s.Settle().Focused.Should().Be(from, "closed without a word, it gives focus back");

        s.W.Key("secondary-n");
        s.Settle().W.Key(Key.Enter);
        s.Settle().IsAsking.Should().BeTrue("there is nothing to add yet");
        s.Shows("Enter an amount").Should().BeTrue();
        s.W.Tree.Find(s.W.Focused)!.States.Should().HaveFlag(AccessStates.Invalid, "focus is at the first thing to put right");
        s.W.Type("Chart room").Key(Key.Escape).Key(Key.Tab).Type("12.40").Key(Key.Enter);
        s.Settle();
        s.IsAsking.Should().BeFalse();
        s.App.Book.All.Count.Should().Be(before + 1);
        var (made, chosen) = (s.App.Ledger.Chosen.Single(), s.W.Get(Role.Button, "Split it"));
        (made.Payee, made.Amount, made.Date).Should().Be(("Chart room", -12.40m, Today));
        chosen.Bounds.Width.Should().BePositive("the one made is chosen, with its details beside the table");
        s.Focused.Should().Be(from);
    });

    [Fact]
    public void A_dialog_opened_by_its_button_gives_focus_back_to_the_button() => TestWindow.Run(() =>
    {
        using var s = new Session(Page.Overview);
        s.Press("New transaction");
        s.IsAsking.Should().BeTrue();
        s.Press("Cancel");
        s.IsAsking.Should().BeFalse();
        s.Focused.Should().Be("Button New transaction");
    });

    [Fact]
    public void A_split_has_to_add_up() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("Marlow");
        s.Settle().W.Click(s.Row(0));
        var t = s.At(0);
        s.Press("Split it");
        void Amount(int line, decimal amount) =>
            s.W.Click(s.W.QueryAll(Role.TextField).Where(static f => f.Name == "Amount").ElementAt(line)).Key("secondary-a").Type(Money.Typed(amount));
        decimal all = Math.Abs(t.Amount);
        Amount(0, 10);
        Amount(1, all - 11);
        s.Settle().Press("Save the split");
        s.Of(t.Id).IsSplit.Should().BeFalse("a dollar is missing");
        Amount(1, all - 10);
        s.Settle().Press("Save the split");
        s.Of(t.Id).Splits.Sum(static l => l.Amount).Should().Be(t.Amount);
        s.Focused.Should().Be("Button Change");
    });

    [Fact]
    public void Notes_are_kept_by_going_elsewhere() => TestWindow.Run(() =>
    {
        using var s = new Session();
        int id = s.At(1).Id;
        s.W.Click(s.Row(1)).Click(s.W.Get(Role.TextArea, "Notes")).Type("Ask for a receipt").Click(s.Row(3));
        s.Settle().Of(id).Notes.Should().Be("Ask for a receipt");
        id = s.At(3).Id;
        s.Of(id).Notes.Should().BeEmpty("they were typed for the other");
        var notes = s.W.Get(Role.TextArea, "Notes");
        s.W.Click(notes).Key("secondary-z");
        notes.Value.Should().BeEmpty("what the field undoes is its own typing for this one");
        s.W.Click(notes).Type("Paid twice").Key("secondary-1");
        s.Settle().Of(id).Notes.Should().Be("Paid twice");
    });

    [Fact]
    public void A_table_saved_is_read_as_text_by_a_spreadsheet() => TestWindow.Run(() =>
    {
        var t = Seed.Make(Today).All[0] with { Payee = "=1+1", Memo = "one, \"two\"", Amount = -3.5m, Category = "Travel", Splits = [], Tags = [] };
        string[] lines = PurserApp.Csv([t]).Split("\r\n");
        lines[0].Should().Be("Date,Payee,Category,Account,Amount,Memo,Tags");
        lines[1].Should().Contain(",'=1+1,Travel,").And.Contain(",-3.50,\"one, \"\"two\"\"\",");
    });

    [Theory]
    [InlineData("Overview")]
    [InlineData("Transactions")]
    [InlineData("Holdings")]
    [InlineData("Rules")]
    public void Every_page_says_what_its_controls_are_stands_out_and_fits_large_text(string page) => TestWindow.Run(() =>
    {
        using var s = new Session(Enum.Parse<Page>(page));
        foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            Themes.Mode = mode;
            s.Settle();
            s.W.Controls(5).ShouldHaveRoom();
            s.W.ShouldStandOut(gpu);
        }

        s.W.ShouldFitLargeText(page);
    });

    [Theory]
    [InlineData(1, 1280)]
    [InlineData(1, 1060)]
    [InlineData(2.25f, 1280)]
    public void Amounts_show_whole_however_narrow_the_table_is(float scale, int width) => TestWindow.Run(() =>
    {
        float asked = Preferences.TextScale;
        try
        {
            Preferences.TextScale = scale;
            using var s = new Session(size: new Size(width, 800));
            var (table, amount) = (s.W.Get(Role.Grid, "Transactions").Bounds, s.Row(1).Children[^1]);
            amount.Bounds.Right.Should().BeLessThanOrEqualTo(table.Right);
            s.W.Get(Role.ColumnHeader, "Amount").Bounds.Right.Should().BeLessThanOrEqualTo(table.Right);
        }
        finally
        {
            Preferences.TextScale = asked;
        }
    });

    /// <remarks>
    /// Something is searched for first, so that the button that clears the filters isn't disabled: behind a dialog that is
    /// no longer known of it, and its faint text would count.
    /// </remarks>
    [Fact]
    public void The_dialog_and_the_chosen_transaction_stand_out_and_fit_large_text() => TestWindow.Run(() =>
    {
        using var s = new Session();
        s.W.Key("secondary-f").Type("Kestrel");
        s.Settle().W.Click(s.Row(2));
        s.Settle();
        foreach (var mode in new[] { ThemeMode.Light, ThemeMode.Dark })
        {
            Themes.Mode = mode;
            s.Settle().W.ShouldStandOut(gpu);
        }

        s.W.ShouldFitLargeText("a transaction chosen");
        s.Press("Split it");
        s.W.ShouldStandOut(gpu);
        s.W.ShouldFitLargeText("its split being written");
        s.W.Key("secondary-n");
        s.Settle().W.Key(Key.Enter);
        s.Settle().W.ShouldStandOut(gpu);
        s.W.ShouldFitLargeText("the dialog, with its problems");
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>Scrolling the ledger, moving the pointer over its rows, and going to another row, whose details show beside it, allocate nothing, frames included. (A tag makes a node where the row before had none, so the rows gone between have none.)</summary>
        [Theory]
        [InlineData("wheel"), InlineData("hover"), InlineData("arrows"), InlineData("idle")]
        public void Moving_over_the_ledger_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            using var s = new Session();
            s.W.Click(s.Row(Enumerable.Range(0, 20).First(i => s.At(i).Tags.Count + s.At(i + 1).Tags.Count == 0)));
            s.Settle();
            var grid = s.W.Get(Role.Grid, "Transactions");
            Target[] rows = [s.Row(5), s.Row(6), s.Row(7)];
            Action<int> step = scenario switch
            {
                "wheel" => i => s.W.Wheel(grid, i / 40 % 2 == 0 ? 37 : -37),
                "hover" => i => s.W.Hover(rows[i % rows.Length]),
                "arrows" => i => s.W.Key(i % 2 == 0 ? Key.Down : Key.Up),
                _ => _ => s.W.Draw(),
            };
            long bytes = Allocation.Steady(step, 400, 400);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 400 steps");
        });
    }

    static string Written(Transaction t, int column) => column switch { 3 => t.Category, 4 => t.Memo, _ => Money.Typed(t.Amount) };
}
