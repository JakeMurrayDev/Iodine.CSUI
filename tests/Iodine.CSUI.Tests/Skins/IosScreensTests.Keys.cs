using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Pages, sheets and tabs with a keyboard, and with VoiceOver's scrub, which is an Escape.</summary>
public partial class IosScreensTests
{
    /// <summary>What fills a window, with a phone's bars around it.</summary>
    static TestWindow Whole(Func<Node> build, Size? size = null) =>
        Settle(new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(build())), size ?? s_phone, 3).SetInsets(s_bars));

    static Node NewLetter(Action send, Signal<string>? search = null) => Ios.Page(new() { Title = static () => "Letter", Trailing = () => [Ios.BarDone("Send", send)], Search = search is null ? null : new(search) },
        static () => Div().FlexCol().Children(Ios.TextField(Signal(""), "To"), Ios.TextArea(Signal(""), "Text"), Ios.List(IosListStyle.Plain, static () => Ios.Section(null, null, Ios.Row("Ana").OnClick(static _ => { })))));

    [Theory]
    [InlineData(Role.TextField)]
    [InlineData(Role.SearchBox)]
    [InlineData(Role.TextArea)]
    [InlineData(Role.Button)]
    [InlineData(Role.Unknown)]
    public void Return_never_presses_the_main_button_and_Command_Return_does(Role focus) => OnPhone(() =>
    {
        int sent = 0;
        using var w = Whole(() => NewLetter(() => sent++, Signal("")));
        if (focus != Role.Unknown)
        {
            (focus == Role.Button ? w.Get(focus, "Ana") : w.Get(focus)).Node.Focus();
        }

        w.Draw().Key(Key.Enter);
        sent.Should().Be(0);
        w.Key(Key.Enter, ModifierKeys.Primary);
        sent.Should().Be(1);
    });

    [Fact]
    public void Keys_are_the_pages_that_can_be_reached() => OnPhone(() =>
    {
        List<string> done = [];
        Signal<bool> sheet = Signal(false), ready = Signal(true);
        var chosen = Signal(0);
        var path = new ScreenPath<string>("Mail");
        Node Of(string name) => Ios.Page(new()
        {
            Title = () => name,
            Refresh = () => { done.Add("load " + name); return Task.CompletedTask; },
            Trailing = () => [Ios.BarDone("Done", () => done.Add("done " + name), disabled: () => !ready.Value)],
        }, () => Tall(name));
        using var w = Whole(() => Div().SizeFull().Children(
            Ios.Tabs(new(chosen, [new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(path, s => Of(s.Value)))), new(static () => "Files", s_dot, () => Of("Files"))])),
            Ios.Sheet(sheet, () => Of("Sheet"))));
        List<string> Press()
        {
            done.Clear();
            Settle(w).Key(Key.R, ModifierKeys.Primary).Key(Key.Enter, ModifierKeys.Primary);
            return done;
        }

        w.Focused.IsAlive.Should().BeFalse();
        Press().Should().Equal("load Mail", "done Mail");
        path.Push("Letter");
        Press().Should().Equal("load Letter", "done Letter");
        chosen.Value = 1;
        Press().Should().Equal("load Files", "done Files");
        sheet.Value = true;
        Press().Should().Equal("load Sheet", "done Sheet");
        ready.Value = false;
        Press().Should().Equal("load Sheet");
        (ready.Value, sheet.Value, chosen.Value) = (true, false, 0);
        path.Pop();
        Press().Should().Equal("load Mail", "done Mail");
    });

    [Fact]
    public void A_bar_is_met_before_its_page_with_Back_first_though_it_lies_over_it() => OnPhone(() =>
    {
        var path = new ScreenPath<string>("Inbox", "Letter");
        using var w = Settle(Stack(path, static s => Ios.Page(new() { Trailing = static () => [Ios.BarButton("Reply", static () => { })], Toolbar = static () => [Ios.BarButton("File", static () => { })] },
            static () => Div().FlexCol().Children(Div().H(700).FlexNone().Role(Role.Button).Label("First").Focusable(), Div().H(700).FlexNone()))));
        string[] read = [.. w.Tree.All.Where(static n => n.Role is Role.Button or Role.Heading).Select(static n => n.Name)];
        read.Should().Equal("Inbox", "Letter", "Reply", "First", "File");
        var met = new List<string?>();
        for (int i = 0; i < 4; i++)
        {
            w.Key(Key.Tab).Draw();
            met.Add(w.Tree.Focus?.Name);
        }

        met.Should().Equal("Inbox", "Reply", "First", "File");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_has_one_heading_with_its_name_and_it_is_in_sight(bool refreshes) => OnPhone(() =>
    {
        using var w = Settle(Stack(new("Mail"), s => Ios.Page(new() { Large = true, Refresh = refreshes ? static () => Task.CompletedTask : null }, () => Tall(s))));
        float large = w.Get(Role.Heading, "Mail").Bounds.Y;
        Finger(w, new(200, 700), 0, -500, rests: true);
        Settle(w);
        var small = w.Get(Role.Heading, "Mail");
        small.Bounds.Y.Should().BeInRange(62, large);
        small.Actions.Should().HaveCount(refreshes ? 1 : 0);
        Finger(w, new(200, 300), 0, 500, rests: true);
        Settle(w);
        w.Get(Role.Heading, "Mail").Bounds.Y.Should().Be(large);
    });

    [Fact]
    public void A_button_that_another_takes_the_place_of_leaves_it_the_focus() => OnPhone(() =>
    {
        var editing = Signal(false);
        using var w = Whole(() => Ios.Page(new()
        {
            Title = static () => "Boxes",
            Trailing = () => [Div().Show(() => editing.Value, () => Ios.BarDone("Done", () => editing.Value = false), () => Ios.BarButton("Edit", () => editing.Value = true))],
        }, static () => Tall("Boxes")));
        w.Get(Role.Button, "Edit").Node.Focus();
        foreach (string next in new[] { "Done", "Edit", "Done" })
        {
            Settle(w.Key(Key.Enter));
            w.Tree.Focus?.Name.Should().Be(next);
        }
    });

    /// <summary>A page with a search in each of the places it can have one, and what is around it.</summary>
    static Node Searched(string where, Signal<bool> open, ScreenPath<string> path, Signal<string> words)
    {
        Node Of(string name) => Ios.Page(new()
        {
            Title = () => name, Large = true, Search = where.Contains("tab", StringComparison.Ordinal) ? null : new(words) { Stacked = where.Contains("title", StringComparison.Ordinal) },
            Leading = where.Contains("sheet", StringComparison.Ordinal) ? () => [Ios.BarClose("Close", () => open.Value = false)] : null,
            Toolbar = where.Contains("toolbar", StringComparison.Ordinal) ? static () => [Ios.BarButton("File", static () => { }), Ios.BarSpacer(), Ios.BarButton("Bin", static () => { })] : null,
        }, static () => Ios.List(IosListStyle.Plain, static () => Ios.Section(null, null, Ios.Row("One").OnClick(static _ => { }), Ios.Row("Two").OnClick(static _ => { }))));
        Node Pages() => Ios.NavigationStack(new ScreenStack<string>(path, s => Of(s.Value)) { Title = static s => s });
        return where.Contains("tab", StringComparison.Ordinal) ? Ios.Tabs(new(Signal(1), [new(static () => "Mail", s_dot, () => Of("Mail"))]) { Search = new(words, Pages) })
            : where.Contains("sheet", StringComparison.Ordinal) ? Ios.Sheet(open, Pages) : Pages();
    }

    [Theory]
    [InlineData("in a page", 402, 874)]
    [InlineData("in a page's toolbar", 402, 874)]
    [InlineData("in a sheet", 402, 874)]
    [InlineData("under a sheet's title", 402, 874)]
    [InlineData("under a page's title", 402, 874)]
    [InlineData("in a phone's tabs", 402, 874)]
    [InlineData("in an iPad's tabs", 834, 1210)]
    public void Escape_in_a_search_clears_it_then_ends_it_and_only_then_goes_on(string where, float width, float height) => OnPhone(() =>
    {
        bool sheet = where.Contains("sheet", StringComparison.Ordinal);
        var open = Signal(true);
        var path = sheet || where.Contains("tab", StringComparison.Ordinal) ? new ScreenPath<string>("Boxes") : new ScreenPath<string>("Boxes", "Inbox");
        var words = Signal("");
        using var w = Whole(() => Searched(where, open, path, words), new(width, height));
        string was = path.Current;
        w.Click(w.Get(Role.SearchBox));
        w.Type("sun");
        Settle(w);
        w.Key(Key.Escape);
        Settle(w);
        (words.Value, w.Host.TextInput, path.Current, open.Value).Should().Be(("", true, was, true), "it clears the words");
        w.Key(Key.Escape);
        Settle(w);
        (w.Host.TextInput, path.Current, open.Value).Should().Be((false, was, true), "it ends the search, and the keyboard goes");
        w.Focused.IsAlive.Should().BeTrue("the page has the focus");
        w.Key(Key.Escape);
        Settle(w);
        (path.Current, open.Value).Should().Be(("Boxes", !sheet), "now it is for the page");
    });

    [Theory]
    [InlineData("in a page", 402, 874)]
    [InlineData("in a page's toolbar", 402, 874)]
    [InlineData("in a sheet", 402, 874)]
    [InlineData("in a phone's tabs", 402, 874)]
    [InlineData("in an iPad's tabs", 834, 1210)]
    public void Tab_goes_on_from_a_search_with_words_and_without(string where, float width, float height) => OnPhone(() =>
    {
        var words = Signal("");
        using var w = Whole(() => Searched(where, Signal(true), new ScreenPath<string>("Boxes"), words), new(width, height));
        foreach (string text in (string[])["", "sun"])
        {
            foreach (bool back in (bool[])[false, true])
            {
                words.Value = text;
                w.Get(Role.SearchBox).Node.Focus();
                Settle(w);
                w.Key(Key.Tab, back ? Modifiers.Shift : Modifiers.None);
                Settle(w);
                var next = w.Tree.Focus;
                next.Should().NotBeNull($"from \"{text}\", back {back}");
                next!.Role.Should().NotBe(Role.SearchBox);
                w.Focused.IsInReach().Should().BeTrue();
            }
        }
    });

    [Theory]
    [InlineData(834, 1210)]
    [InlineData(1210, 834)]
    public void A_sidebar_takes_the_focus_along_and_nothing_under_it_can_be_reached(float width, float height) => OnPhone(() =>
    {
        bool covers = width < 1000;
        var side = Signal(false);
        using var w = Whole(() => Ios.Tabs(new(Signal(0),
            [new(static () => "Mail", s_dot, static () => Ios.Page(new() { Title = static () => "Mail", Trailing = static () => [Ios.BarButton("Write", static () => { })] }, static () => Tall("Mail"))), new(static () => "Files", s_dot, static () => Tall("Files"))])
        { Sidebar = true, SidebarOpen = side }), new(width, height));
        w.Get(Role.Button, IosStrings.Sidebar).Node.Focus();
        Settle(w.Key(Key.Enter));
        side.Value.Should().BeTrue();
        (w.Tree.Focus?.Name, w.Tree.Focus?.States.HasFlag(AccessStates.Expanded)).Should().Be((IosStrings.Sidebar, true));
        (w.Query(Role.Button, "Write") is null).Should().Be(covers);
        w.QueryAll(Role.Tab).Should().HaveCount(2, "the bar's are the sidebar's now");
        Settle(w.Key(Key.Escape));
        side.Value.Should().Be(!covers, "one beside the page is a part of the window");
        if (!covers)
        {
            Settle(w.Key(Key.Enter));
        }

        (w.Tree.Focus?.Name, w.Tree.Focus?.States.HasFlag(AccessStates.Expanded)).Should().Be((IosStrings.Sidebar, false));

        w.Get(Role.Button, "Write").Node.Focus();
        side.Value = true;
        Settle(w);
        (w.Tree.Focus?.Name).Should().Be(covers ? IosStrings.Sidebar : "Write", "what is covered can't keep it");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Escape_closes_a_sheet_or_a_cover_as_its_page_does(bool cover) => OnPhone(() =>
    {
        int closes = 0;
        var open = Signal(true);
        var path = new ScreenPath<string>("Letter");
        var closing = Signal(true);
        Node Pages() => Ios.NavigationStack(new ScreenStack<string>(path, s => Ios.Page(new()
        {
            Leading = s.Value == "Letter" ? () => [Div().Show(() => closing.Value, () => Ios.BarClose("Close", () => closes++))] : null,
        }, () => Tall(s.Value))) { Title = static s => s });
        using var w = Whole(() => cover ? Ios.FullScreenCover(open, Pages) : Ios.Sheet(open, Pages));
        w.Key(Key.Escape);
        (closes, open.Value).Should().Be((1, true), "the app decides what closing does");

        path.Push("Picture");
        Settle(w).Key(Key.Escape);
        Settle(w);
        (path.Current, closes, open.Value).Should().Be(("Letter", 1, true), "it goes back first");

        closing.Value = false;
        w.Draw().Key(Key.Escape);
        open.Value.Should().Be(cover, "a cover has no way out but its own buttons");
    });

    [Fact]
    public void Escape_is_for_what_lies_on_top() => OnPhone(() =>
    {
        Signal<bool> upper = Signal(false), lower = Signal(true), ask = Signal(false);
        using var w = Whole(() => Div().SizeFull().Children(
            Ios.FullScreenCover(upper, static () => Ios.Page(new() { Title = static () => "Tour" }, static () => Tall("Tour"))),
            Ios.Sheet(lower, () => Div().SizeFull().Children(Ios.Page(new() { Title = static () => "Letter" }, static () => Tall("Letter")),
                Ios.Alert(ask, "Discard?", null, [new("Keep", IosButtonRole.Cancel), new("Discard", IosButtonRole.Destructive)])))));
        upper.Value = true;
        Settle(w).Key(Key.Escape);
        Settle(w);
        (upper.Value, lower.Value).Should().Be((true, true), "the cover keeps it from the sheet beneath, though that was built last");
        upper.Value = false;
        ask.Value = true;
        Settle(w).Key(Key.Escape);
        Settle(w);
        (ask.Value, lower.Value).Should().Be((false, true));
        w.Key(Key.Escape);
        lower.Value.Should().BeFalse();
    });

    [Fact]
    public void Escape_in_a_sheet_with_tabs_goes_back_in_the_one_that_shows() => OnPhone(() =>
    {
        var open = Signal(true);
        var path = new ScreenPath<string>("Boxes", "Inbox");
        using var w = Whole(() => Ios.Sheet(open, () => Ios.Tabs(new(Signal(1), [new(static () => "Files", s_dot, static () => Tall("Files")),
            new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(path, static s => Ios.Page(new(), () => Tall(s.Value))) { Title = static s => s }))]))));
        w.Get(Role.Dialog, "Inbox");
        w.Key(Key.Escape);
        Settle(w);
        (path.Current, open.Value).Should().Be(("Boxes", true));
        w.Key(Key.Escape);
        open.Value.Should().BeFalse();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_pushed_from_a_search_takes_the_keyboard_away(bool tab) => OnPhone(() =>
    {
        var words = Signal("");
        var path = new ScreenPath<string>("Mail");
        Node Pages() => Ios.NavigationStack(new ScreenStack<string>(path, s => s.Value == "Mail"
            ? Ios.Page(new() { Search = tab ? null : new(words) }, () => Ios.List(IosListStyle.Plain, () => Ios.Section(null, null, Ios.Row("Ana").OnClick(_ => path.Push("Ana")))))
            : Ios.Page(new() { Toolbar = static () => [Ios.BarButton("Reply", static () => { })] }, () => Tall(s.Value))) { Title = static s => s });
        using var w = Whole(() => tab ? Ios.Tabs(new(Signal(0), [new(static () => "Files", s_dot, static () => Tall("Files"))]) { Search = new(words, Pages) }) : Pages());
        if (tab)
        {
            w.Click(w.Get(Role.Tab, IosStrings.Search));
            Settle(w);
        }

        w.Click(w.Get(Role.SearchBox));
        w.SetInsets(s_bars with { Keyboard = 336 }).Type("sun");
        Settle(w);
        w.Host.TextInput.Should().BeTrue();
        Tap(w, Middle(w.QueryAll(Role.Button, "Ana") is [var row] ? row : w.Get(Role.ListItem, "Ana")));
        Settle(w);
        path.Current.Should().Be("Ana");
        w.Host.TextInput.Should().BeFalse("the field isn't there any more");
        w.Type("x");
        words.Value.Should().Be("sun");
    });

    [Theory]
    [InlineData("a sheet", 402, 874)]
    [InlineData("a low sheet", 402, 874)]
    [InlineData("a sheet that rises", 402, 874)]
    [InlineData("a cover", 402, 874)]
    [InlineData("a screen", 402, 874)]
    [InlineData("a sheet", 834, 1210)]
    [InlineData("a low sheet", 834, 1210)]
    [InlineData("a sidebar", 834, 1210)]
    [InlineData("a screen", 834, 1210)]
    public void What_opens_is_outlined_where_it_will_be_from_its_first_frame(string what, float width, float height) => OnPhone(() =>
    {
        Signal<bool> sheet = Signal(false), low = Signal(false), cover = Signal(false), sidebar = Signal(false);
        var detent = Signal(IosDetent.Medium);
        var path = new ScreenPath<string>("Mail");
        static Node Letter() => Ios.Page(new() { Title = static () => "Letter", Leading = static () => [Ios.BarClose("Close", static () => { })], Trailing = static () => [Ios.BarDone("Send", static () => { })],
            Toolbar = static () => [Ios.BarButton("Attach", static () => { })] }, static () => Tall("Letter"));
        using var w = Whole(() => Div().SizeFull().Children(
            Ios.Tabs(new(Signal(0), [new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(path, static s => s.Value == "Letter"
                ? Ios.Page(new() { Large = true, Trailing = static () => [Ios.BarButton("Reply", static () => { })], Toolbar = static () => [Ios.BarButton("Move", static () => { })] }, static () => Tall("Letter"))
                : Ios.Page(new() { Large = true }, static () => Tall("Mail"))) { Title = static s => s }))]) { Sidebar = true, SidebarOpen = sidebar }),
            Ios.Sheet(sheet, Letter), Ios.Sheet(low, Letter, new() { Detents = [IosDetent.Medium, IosDetent.Large], Detent = detent }), Ios.FullScreenCover(cover, Letter)), new(width, height));
        if (what == "a sheet that rises")
        {
            low.Value = true;
            Settle(w);
        }

        switch (what)
        {
            case "a sheet":
                sheet.Value = true;
                break;
            case "a low sheet":
                low.Value = true;
                break;
            case "a sheet that rises":
                detent.Value = IosDetent.Large;
                break;
            case "a cover":
                cover.Value = true;
                break;
            case "a sidebar":
                sidebar.Value = true;
                break;
            default:
                path.Push("Letter");
                break;
        }

        List<(Node Node, Bounds Told)> told = [];
        bool moved = false;
        for (int i = 0; i < 90; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
            foreach (var node in w.Tree.All.Where(static n => n.Name.Length > 0 && n.Role is Role.Button or Role.Heading or Role.Tab))
            {
                told.Add((node.Node, node.Bounds));
                moved |= Math.Abs(node.Bounds.X - node.Node.WindowBounds().Box.X) + Math.Abs(node.Bounds.Y - node.Node.WindowBounds().Box.Y) > 20;
            }
        }

        moved.Should().BeTrue("it is drawn on its way there");
        const float Widens = 8.1f;
        var wrong = w.Tree.All.SelectMany(n => told.Where(t => t.Node == n.Node && (Math.Abs(t.Told.X - n.Bounds.X) > Widens || Math.Abs(t.Told.Y - n.Bounds.Y) > 0.6f)).Take(1)
            .Select(t => $"{n.Role} {n.Name} is at {n.Bounds}, told {t.Told}"));
        string.Join("; ", wrong).Should().BeEmpty();
    });
}
