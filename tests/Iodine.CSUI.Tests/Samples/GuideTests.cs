using System.Collections.Immutable;

using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What the guide says of the examples in <c>GuideExamples.cs</c>, and of what an app needn't write around the framework.
/// The guide shows the examples' regions, and its snippets project compiles that file with the public API alone.
/// </summary>
public partial class GuideTests
{
    static readonly FileItem[] s_files = [new("/a", "Anchors", 1_200), new("/b", "Buoys", 34_000), new("/c", "Charts", 5)];

    static readonly ListCollection<FileItem, string> s_all = new(() => s_files, static f => f.Path, static f => f.Name);

    static IReadOnlyList<string> Lines(int count, string of = "line") => [.. Enumerable.Range(0, count).Select(i => $"{of} {i}")];

    static SvgDocument Icon() => SvgDocument.Parse("<svg viewBox=\"0 0 16 16\"><path d=\"M2 2h12v12H2z\"/></svg>");

    static bool Shows(TestWindow w, string text) => w.Query(Role.Label, text) is not null;

    static void Choose<TKey>(SelectionModel<TKey> selection, TKey key)
        where TKey : notnull
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        selection.Replace(key, ref details);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_field_about_to_show_takes_focus_in_the_handler_that_shows_it(bool skin) => TestWindow.Run(() =>
    {
        var (query, searching) = (Signal(""), Signal(false));
        Node field = default;
        using var w = new TestWindow(() => skin
            ? Mac.Root(Div()).OnAction<Find>(_ => { searching.Value = true; field.Focus(); })
                .Child(Div().Hidden(() => !searching.Value).Child(field = Mac.SearchField(query)))
            : Page(query, searching));
        w.Draw();
        w.Window.DispatchAction(new Find());
        w.Draw();
        w.Type("buoy");
        query.Value.Should().Be("buoy");
    });

    [Fact]
    public void Lines_are_selected_and_copied_with_no_binding_for_it_and_their_view_is_a_scroll_view_from_the_start() => TestWindow.Run(() =>
    {
        var lines = Signal(Lines(1_000));
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Child(Log(lines)));
        w.Window.Keymap = new Keymap();
        w.Draw();
        var view = w.Get(Role.ScrollView, "Log");
        w.Click(w.GetByText("line 2"));
        view.Node.IsFocused.Should().BeTrue();

        w.Key("secondary-a secondary-c");
        w.Window.Clipboard.GetText().Should().Be(string.Join('\n', lines.Peek()));

        w.Window.DispatchAction(new Edit.SelectAll()).Should().BeTrue();
        w.Window.CanDispatch<Edit.Copy>().Should().BeTrue();
        w.Key("home").Key("shift-end");
        w.Wheel(view, -400);
        w.Get(Role.ScrollView, "Log").Node.Should().Be(view.Node, "scrolling changes nothing a screen reader has said");
    });

    [Fact]
    public void Selectable_text_is_copied_with_no_binding_for_it() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().Child(Text("one two three").Selectable()));
        w.Window.Keymap = new Keymap();
        w.Draw();
        w.Click(w.GetByText("one two three")).Key("secondary-a secondary-c");
        w.Window.Clipboard.GetText().Should().Be("one two three");
    });

    [Fact]
    public void A_condition_given_to_the_action_turns_its_menu_item_off_and_lets_the_action_go_on() => TestWindow.Run(() =>
    {
        var chosen = new SelectionModel<string>(SelectionMode.Multiple);
        var renamed = new List<string>();
        int outer = 0;
        using var w = new TestWindow(() => Div().OnAction<RenameFile>(_ => outer++, when: () => outer > 0)
            .Child(Files(chosen, renamed.Add).Focusable().Size(100).Label("Files")));
        w.Draw();
        w.Get(Role.Group, "Files").Node.Focus();
        var item = FileMenu().Items[0];
        item.StateIn(w.Window).Enabled.Should().BeFalse();
        item.Invoke(w.Window).Should().BeFalse();

        Choose(chosen, "/a");
        item.StateIn(w.Window).Enabled.Should().BeTrue();
        item.Invoke(w.Window).Should().BeTrue();
        renamed.Should().Equal("/a");

        outer = 1;
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        chosen.Set(["/a", "/b"], ref details);
        item.Invoke(w.Window).Should().BeTrue();
        (renamed.Count, outer).Should().Be((1, 2), "the handler around it takes the action");
    });

    [Fact]
    public void Scrolling_to_an_item_finds_it_among_the_rows_the_same_handler_brought_back() => TestWindow.Run(() =>
    {
        string[] lines = [.. Lines(1_000)];
        var query = Signal("line 99");
        Action<int> reveal = null!;
        using var w = new TestWindow(() =>
        {
            Node list;
            (list, reveal) = Filtered(lines, query);
            return Div().W(300).H(200).FlexCol().Child(list.Flex1());
        });
        w.Draw();
        Shows(w, "line 500").Should().BeFalse();
        Batch(() => reveal(500));
        w.Draw();
        w.GetByText("line 500").Node.IsInReach().Should().BeTrue();
    });

    [Fact]
    public void Other_items_keep_the_old_offset_until_the_list_is_told_to_start_over() => TestWindow.Run(() =>
    {
        var document = Signal(new Document("a", Lines(1_000, "a")));
        (VirtualList<string> List, Action<Document> Open) reader = (null!, null!);
        using var w = new TestWindow(() =>
        {
            reader = Reader(document);
            Node list = reader.List;
            return Div().W(300).H(200).FlexCol().Child(list.Flex1());
        });
        w.Draw();
        reader.List.ScrollToIndex(400, ScrollAlign.Start);
        w.Draw();
        float at = reader.List.Node.ScrollOffset.Y;
        at.Should().BeGreaterThan(0);

        document.Value = new Document("b", Lines(1_000, "b"));
        w.Draw();
        reader.List.Node.ScrollOffset.Y.Should().Be(at);

        reader.Open(new Document("c", Lines(1_000, "c")));
        w.Draw();
        reader.List.Node.ScrollOffset.Y.Should().Be(0);
        w.GetByText("c 0").Should().NotBeNull();
    });

    [Fact]
    public void A_pane_that_follows_a_value_checks_it_for_null_once() => TestWindow.Run(() =>
    {
        var selected = Signal<FileItem?>(null);
        using var w = new TestWindow(() => Details(selected));
        w.GetByText("Nothing selected").Should().NotBeNull();
        selected.Value = s_files[0];
        w.Draw();
        var name = w.GetByText("Anchors").Node;
        w.GetByText("1,200 bytes").Should().NotBeNull();
        selected.Value = s_files[1];
        w.Draw();
        w.GetByText("Buoys").Node.Should().Be(name, "the pane is built once");
        selected.Value = null;
        w.Draw();
        w.GetByText("Nothing selected").Should().NotBeNull();
    });

    [Fact]
    public void A_menu_over_a_list_acts_on_the_row_pressed_or_on_all_that_are_chosen() => TestWindow.Run(() =>
    {
        var chosen = new SelectionModel<string>(SelectionMode.Multiple);
        using var w = new TestWindow(() => Div().SizeFull().OnAction<RenameFile>(_ => { }, when: () => chosen.Count == 1)
            .OnAction<DeleteFiles>(_ => { }, when: () => chosen.Count > 0)
            .Child(FileList(s_all, chosen)));
        w.Draw();

        string[] Open(string name)
        {
            w.Host.Menus.Clear();
            w.Click(w.Get(Role.Option, name), MouseButton.Right);
            return [.. w.Host.Menus.Single().Menu.Items.Where(static i => !i.Separator && i.Enabled).Select(static i => i.Label)];
        }

        Open("Buoys").Should().Equal("Rename…", "Delete");
        chosen.ToImmutableArray().Should().Equal("/b");
        Open("Charts").Should().Equal("Rename…", "Delete");
        chosen.ToImmutableArray().Should().Equal("/c");

        w.Click(w.Get(Role.Option, "Anchors"), modifiers: PlatformConventions.Current.ToggleModifier);
        Open("Anchors").Should().Equal("Delete");
        chosen.ToImmutableArray().Should().Equal("/c", "/a");
    });

    [Theory]
    [InlineData(MouseButton.Left)]
    [InlineData(MouseButton.Right)]
    [InlineData(MouseButton.Middle)]
    public void The_row_pressed_is_known_for_any_button_on_the_skins_lists_and_tables(MouseButton button) => TestWindow.Run(() =>
    {
        var (box, table) = (new ListBox<string>(s_all), new Table<string>(s_all));
        var pressed = new List<string>();
        void Note(SelectableList<string> list)
        {
            if (list.TryGetPressed(out string key, out _))
            {
                pressed.Add(key);
            }
        }

        using var w = new TestWindow(() => Mac.Root(Div().SizeFull().FlexRow()).Children(
            Mac.List(box, () => s_files, static f => f.Path, 24, static row => Text(() => row.Item.Name)).OnMouseDown(_ => Note(box.List)),
            Mac.Table(table, () => s_files, static f => f.Path, 24, [new MacRowColumn<FileItem>("Name", static row => Text(() => row.Item.Name), 100)]).W(200)
                .OnMouseDown(_ => Note(table.List))));
        w.Draw();
        w.Click(w.Get(Role.Option, "Buoys"), button);
        w.Click(w.Get(Role.Row, "Charts"), button);
        pressed.Should().Equal("/b", "/c");
    });

    [Fact]
    public void A_rows_own_menu_is_made_for_the_item_it_shows() => TestWindow.Run(() =>
    {
        int made = 0;
        var list = new SelectableList<string>(s_all, new SelectionModel<string>());
        using var w = new TestWindow(() => list.Root(VirtualList<FileItem>(() => s_files, 24, row => list.Row(Div().H(24).Child(Text(() => row.Item.Name)), row, static f => f.Path)
            .NativeContextMenu(() =>
            {
                made++;
                return new NativeMenu(row.Item.Name, NativeMenuItem.Run("Open", () => { }));
            }))).H(200));
        w.Draw();
        made.Should().Be(0);
        w.Click(w.Get(Role.Option, "Charts"), MouseButton.Right);
        (w.Host.Menus.Single().Menu.Title, made).Should().Be(("Charts", 1));
    });

    [Fact]
    public void The_selected_items_come_in_the_lists_order_without_those_that_went() => TestWindow.Run(() =>
    {
        var all = Signal<IReadOnlyList<FileItem>>(s_files);
        var chosen = new SelectionModel<string>(SelectionMode.Multiple);
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        chosen.Set(["/c", "/a"], ref details);
        ImmutableArray<FileItem> deleted = [];
        using var w = new TestWindow(() => Chosen(all, chosen, items => deleted = items));
        w.GetByText("2 selected").Should().NotBeNull();
        w.Click(w.Get(Role.Button, "Delete"));
        deleted.Should().Equal(s_files[0], s_files[2]);

        all.Value = s_files[..2];
        w.Draw();
        w.GetByText("1 selected").Should().NotBeNull();
        chosen.Count.Should().Be(2, "the selection keeps the key of an item that may come back");
    });

    [Fact]
    public void Lists_that_share_a_selection_clear_each_other() => TestWindow.Run(() =>
    {
        var chosen = new SelectionModel<(bool, string)>(SelectionMode.Multiple);
        using var w = new TestWindow(() => Staging(Signal<string[]>(["a", "b"]), Signal<string[]>(["a", "c"]), chosen));
        w.Draw();
        w.Click(w.Get(Role.Option, "b"));
        chosen.ToImmutableArray().Should().Equal((true, "b"));
        w.Click(w.Get(Role.Option, "c"));
        chosen.ToImmutableArray().Should().Equal((false, "c"));
        w.Key(Key.A, PlatformConventions.Current.ToggleModifier);
        chosen.ToImmutableArray().Should().Equal((false, "a"), (false, "c"));
        w.Click(w.Get(Role.Option, "b"), modifiers: PlatformConventions.Current.ToggleModifier);
        chosen.ToImmutableArray().Should().Equal((false, "a"), (false, "c"), (true, "b"));
    });

    [Fact]
    public void A_handler_tells_a_persons_choice_from_the_apps() => TestWindow.Run(() =>
    {
        var visited = new Stack<string>();
        var (page, back) = Visits(visited);
        var list = new SelectableList<string>(s_all, page);
        using var w = new TestWindow(() => list.Root(Div().FlexCol()).For(() => s_files, f => list.Row(Div().H(24).Child(Text(f.Name)), f.Path)));
        w.Draw();
        w.Click(w.Get(Role.Option, "Anchors")).Key("down");
        visited.Should().Equal("/b", "/a");
        back();
        visited.Should().Equal("/a");
        page.IsSelected("/a").Should().BeTrue();
    });

    [Fact]
    public void A_list_says_how_a_person_changed_its_selection() => TestWindow.Run(() =>
    {
        var reasons = new List<ChangeReason>();
        var boxes = new List<Node>();
        var chosen = new SelectionModel<string>(SelectionMode.Multiple) { OnChange = (_, ref details) => reasons.Add(details.Reason) };
        var list = new SelectableList<string>(s_all, chosen);
        using var w = new TestWindow(() => list.Root(Div().FlexCol()).For(() => s_files, f =>
        {
            boxes.Add(list.SelectionBox(Div().Size(12), f.Path));
            return list.Row(Div().H(24).FlexRow().Children(boxes[^1], Text(f.Name)), f.Path).Label(f.Name);
        }));
        w.Draw();
        w.Click(w.Get(Role.Option, "Anchors")).Key("down").Key(Key.A, PlatformConventions.Current.ToggleModifier).Key("escape").Type("c");
        reasons.Should().Equal(ChangeReason.ItemPress, ChangeReason.Keyboard, ChangeReason.Keyboard, ChangeReason.EscapeKey, ChangeReason.Keyboard);

        reasons.Clear();
        w.Click(boxes[1]).Do(w.Get(Role.Option, "Anchors"), AccessAction.Click);
        reasons.Should().Equal(ChangeReason.ItemPress, ChangeReason.ItemPress);
    });

    [Fact]
    public void A_sidebars_selection_is_the_page_for_a_press_and_for_a_command() => TestWindow.Run(() =>
    {
        Place[] places = [new("changes", "Changes"), new("history", "History")];
        var tree = new TreeCollection<Place, string>(() => places, static p => p.Children, static p => p.Key, static p => p.Title);
        using var w = new TestWindow(() => Places(tree, static () => Text("What changed"), static () => Text("What was")));
        w.Draw();
        (Shows(w, "What changed"), Shows(w, "What was")).Should().Be((true, false));
        w.Click(w.Get(Role.TreeItem, "History"));
        w.GetByText("What was").Should().NotBeNull();
        w.Window.DispatchAction(new ShowPage("changes"));
        w.Draw();
        w.GetByText("What changed").Should().NotBeNull();
        w.Get(Role.TreeItem, "Changes").States.HasFlag(AccessStates.Selected).Should().BeTrue();
    });

    [Fact]
    public void A_mac_windows_parts_fill_it_and_the_page_keeps_its_least() => TestWindow.Run(() =>
    {
        Place[] places = [new("mail", "Mail", [new("inbox", "Inbox"), new("sent", "Sent")])];
        var tree = new Tree<Place, string>(new TreeCollection<Place, string>(() => places, static p => p.Children, static p => p.Key, static p => p.Title));
        int refreshed = 0;
        Node messages = default;
        using var w = new TestWindow(() => MailWindow(tree, messages = Div(), Icon(), () => refreshed++), new Size(900, 600));
        w.Draw();
        (messages.Layout.Width, messages.Layout.Height).Should().Be((900 - 220 - 1, 600 - 52));
        w.Click(w.Get(Role.Button, "Get Mail"));
        refreshed.Should().Be(1);
        w.Resize(new Size(600, 600)).Draw();
        messages.Layout.Width.Should().Be(400);
    });

    [Fact]
    public void Typing_on_searches_once_for_what_was_typed_last() => TestWindow.Run(() =>
    {
        var query = Signal("");
        var asked = new List<string>();
        using var w = new TestWindow(() => Search(query, (words, _) =>
        {
            asked.Add(words);
            return Task.FromResult(new[] { "about " + words });
        }));
        w.Click(w.Get(Role.TextField));
        w.Type("b").Type("u").Type("oy");
        w.Advance(TimeSpan.FromMilliseconds(199));
        asked.Should().BeEmpty();
        w.Advance(TimeSpan.FromMilliseconds(1));

        w.GetByText("about buoy").Should().NotBeNull();
        asked.Should().Equal("buoy");
    });

    [Fact]
    public void A_watch_follows_its_source_alone_and_progress_is_told_before_what_follows_the_work() => TestWindow.Run(() =>
    {
        var (chosen, size) = (Signal<string?>(null), Signal(1));
        var opened = new List<string>();
        using var w = TestWindow.Deterministic(() => Reader(chosen, path => opened.Add($"{path} {size.Value}"), static (count, _) =>
        {
            count.Report(1);
            count.Report(2);
            return ["one", "two"];
        }), seed: 1);
        w.RunAsyncUntilIdle();
        w.GetByText("2 lines").Should().NotBeNull();

        chosen.Value = "/a";
        size.Value = 2;
        chosen.Value = "/b";
        opened.Should().Equal("/a 1", "/b 2");
    });

    [Fact]
    public void A_value_changed_in_place_reaches_its_readers_through_one_notification() => TestWindow.Run(() =>
    {
        var samples = new Samples();
        int runs = 0;
        float loudest = 0;
        var effect = Effect(() => (runs, loudest) = (runs + 1, samples.Loudest));
        samples.Add([0.25f, 0.5f, 0.125f]);
        (runs, loudest).Should().Be((2, 0.5f));

        int before = runs;
        Allocation.Steady(_ => samples.Add([0.25f, 0.5f, 0.125f]), warmUp: 100, steps: 100).Should().Be(0);
        runs.Should().BeGreaterThan(before + 100);
        effect.Dispose();
    });

    [Fact]
    public void A_property_that_reads_a_signal_is_followed_through_the_property() => TestWindow.Run(() =>
    {
        var library = new Library();
        using var w = new TestWindow(() => Total(library));
        library.Files.Value = s_files;
        w.Draw();
        w.GetByText("35,205 bytes").Should().NotBeNull();
    });

    [Theory]
    [InlineData(60)]
    [InlineData(600)]
    public void Truncate_alone_gives_the_box_that_no_wrap_and_no_least_width_give_with_it(float room) => TestWindow.Run(() =>
    {
        const string Long = "A title longer than the room there is for it";
        Node one = default, other = default;
        using var w = new TestWindow(() => Div().Children(
            Div().W(room).FlexRow().Children(one = Text(Long).Truncate(), Div().Size(20).FlexNone()),
            Div().W(room).FlexRow().Children(other = Text(Long).NoWrap().Truncate().MinW(0), Div().Size(20).FlexNone())));
        w.Draw();
        (one.Layout.Width, one.Layout.Height).Should().Be((other.Layout.Width, other.Layout.Height));
        one.Layout.Width.Should().BeLessThanOrEqualTo(room - 20);
    });

    [Fact]
    public void Reading_a_signal_in_a_handler_subscribes_nothing() => TestWindow.Run(() =>
    {
        var count = Signal(0);
        int built = 0;
        using var w = new TestWindow(() => Div().Show(() => built++ >= 0, () => Div().Size(20).Label("Add").OnClick(_ => count.Value = count.Value + 1)));
        w.Draw();
        w.Click(w.Get(Role.Button, "Add")).Click(w.Get(Role.Button, "Add"));
        (count.Value, built).Should().Be((2, 1));
    });

    [Fact]
    public void What_the_second_function_of_a_binding_reads_is_followed_too() => TestWindow.Run(() =>
    {
        var (source, read) = (Signal(0), Signal(0));
        int node = 0, target = 0;
        using var w = new TestWindow(() =>
        {
            Reactive.Bind(source, () => source.Value, (_, _) => { target++; _ = read.Value; });
            return Div().Bind(() => source.Value, (_, _) => { node++; _ = read.Value; });
        });
        w.Draw();
        read.Value = 1;
        w.Draw();
        (node, target).Should().Be((2, 2));
    });
}
