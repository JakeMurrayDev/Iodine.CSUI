using System.Reflection;

using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Every control of the Linux skin where the tree reads from right to left: drawn as the mirror image of itself, as GTK's are.</summary>
public class AdwMirrorTests
{
    static readonly Size Size = new(600, 500);

    /// <summary>A control, or several, with what is done to it before it is looked at.</summary>
    sealed record Case(string Covers, Func<Node> Build, Action<TestWindow>? Then = null);

    sealed record NewCard;

    static ListCollection<string, string> Titles(params string[] titles) => new(() => titles, static t => t, static t => t);

    static SelectionModel<string> Chosen(string key)
    {
        var model = new SelectionModel<string>();
        var details = new ChangeDetails(ChangeReason.None);
        model.Set([key], ref details);
        return model;
    }

    static SvgDocument Icon() => SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");

    static readonly Case[] All =
    [
        new(nameof(Adw.Label), static () => Adw.Label("Settings", AdwTextStyle.Title2)),
        new(nameof(Adw.Button), static () => Div().FlexRow().Gap(8).Children(
            Adw.Button("Save", AdwButtonStyle.Suggested), Adw.Button("Add", icon: Icon()), Adw.Button(Svg(Icon()).Size(16), AdwButtonStyle.Flat, null), Adw.Button("Cancel"))),
        new($"{nameof(Adw.ToggleButton)} {nameof(Adw.LinkButton)}", static () => Div().FlexRow().Gap(8).Children(Adw.ToggleButton("Bold", Signal(true)), Adw.LinkButton("More"))),
        new(nameof(Adw.CheckButton), static () => Adw.CheckButton("Checked", Signal(true))),
        new(nameof(Adw.RadioButtons), static () => Adw.RadioButtons(Signal(1), [(1, "One"), (2, "Twenty two")], "Count", Orientation.Horizontal)),
        new(nameof(Adw.Switch), static () => Div().FlexCol().Gap(6).Children(Adw.Switch(Signal(true), "Wi-Fi"), Adw.Switch(Signal(false)))),
        new(nameof(Adw.Switch), static () => Adw.Switch(Signal(false), "Wi-Fi"), static w => w.Click(w.Get(Role.Switch))),
        new(nameof(Adw.Entry), static () => Adw.Entry(Signal("Ada"), "Name", "Name")),
        new(nameof(Adw.TextView), static () => Adw.TextView(Signal("Ada"), label: "Notes", rows: 3)),
        new(nameof(Adw.SearchEntry), static () => Adw.SearchEntry(Signal("Ada"))),
        new(nameof(Adw.SpinButton), static () => Adw.SpinButton(Signal<double?>(4), label: "Count")),
        new(nameof(Adw.Scale), static () => Adw.Scale(Signal(30.0), label: "Volume")),
        new(nameof(Adw.Scale), static () => Adw.Scale(Signal(1.0), 0, 4, 1, marks: 5, label: "Steps")),
        new(nameof(Adw.ProgressBar), static () => Adw.ProgressBar(static () => 30)),
        new(nameof(Adw.ProgressBar), static () => Adw.ProgressBar(static () => null), static w => w.Advance(TimeSpan.FromMilliseconds(400))),
        new(nameof(Adw.Spinner), static () => Adw.Spinner()),
        new(nameof(Adw.ToggleGroup), static () => Adw.ToggleGroup(Signal(2), [(1, "Day"), (2, "Fortnight"), (3, "Year")])),
        new(nameof(Adw.ViewSwitcher), static () => Adw.ViewSwitcher(Signal(1), [(1, "General", Icon(), static () => Text("General page")), (2, "More", null, static () => Text("More"))])),
        new($"{nameof(Adw.PreferencesGroup)} {nameof(Adw.BoxedList)} {nameof(Adw.ActionRow)} {nameof(Adw.SwitchRow)} {nameof(Adw.EntryRow)} {nameof(Adw.ExpanderRow)}", static () =>
            Div().W(400).FlexCol().Child(Adw.PreferencesGroup("Account", "Shown to others",
                Adw.ActionRow("Storage", "12 GB used", Text("Open"), static () => { }, Icon()),
                Adw.SwitchRow("Night light", Signal(true), "After sunset"),
                Adw.EntryRow("Display name", Signal("Ada")),
                Adw.EntryRow("Nickname", Signal("")),
                Adw.ExpanderRow("Advanced", static () => [Adw.BoxedList(Adw.ActionRow("Version", end: Text("1.0")))], "One more", Signal(true))))),
        new(nameof(Adw.ListView), static () => Adw.ListView(Titles("Naima", "Giant Steps"), static s => Text(s), Chosen("Naima"), "Songs")),
        new(nameof(Adw.ColumnView), static () => Adw.ColumnView(Titles("Naima", "Giant Steps"),
            [new AdwColumn<string>("Title", static s => Text(s), 160, "title"), new AdwColumn<string>("Again", static s => Text(s))], label: "Songs"),
            static w => w.Click(w.Get(Role.ColumnHeader, "Title"))),
        new($"{nameof(Adw.Toolbar)} {nameof(Adw.ToolbarButton)} {nameof(Adw.ToolbarSeparator)}", static () =>
        {
            var bar = new Toolbar();
            return Div().W(400).Child(Adw.Toolbar(bar, Adw.ToolbarButton(bar, Icon(), "Add", static () => { }, showsName: true),
                Adw.ToolbarSeparator(bar), Adw.ToolbarButton(bar, Icon(), "Delete", static () => { }, disabled: static () => true)));
        }),
        new($"{nameof(Adw.NavigationSplitView)} {nameof(Adw.Sidebar)}", static () =>
        {
            var icon = Icon();
            return Div().W(480).H(300).Child(Adw.NavigationSplitView(
                Adw.Sidebar(Titles("Inbox", "Drafts"), Chosen("Inbox"), _ => icon, static s => Text("4"), "Places"), Text("Page")));
        }),
        new(nameof(Adw.DropDown), static () => Adw.DropDown(Titles("Small", "Extra large"), Chosen("Small"), label: "Size"),
            static w => w.Click(w.Get(Role.ComboBox))),
        new(nameof(Adw.SuggestionEntry), static () => Adw.SuggestionEntry(Titles("Berlin", "Lisbon"), Signal(""), "City", arrow: true),
            static w => w.Click(w.Get(Role.ComboBox, "City").Node.NextSibling)),
        new(nameof(Adw.SuggestionEntry), static () => Adw.SuggestionEntry(Titles("Berlin", "Lisbon"), Signal(""), "Find a city"),
            static w => w.Click(w.Get(Role.ComboBox, "Find a city")).Type("li")),
        new($"{nameof(Adw.MenuButton)} {nameof(Adw.MenuItem)} {nameof(Adw.MenuSeparator)} {nameof(Adw.MenuCheckItem)} {nameof(Adw.MenuRadioItem)} {nameof(Adw.MenuSubmenu)}", static () =>
        {
            var menu = new Menu<string>(Titles("Cut", "Bold", "Left", "Share"));
            var share = new Menu<string>(Titles("Email", "Chat")) { Parent = menu };
            return Adw.MenuButton("Edit", menu, () =>
            [
                Adw.MenuItem(menu, "Cut", "secondary-x", Icon()),
                Adw.MenuSeparator(menu),
                Adw.MenuCheckItem(menu, "Bold", Signal(true)),
                Adw.MenuRadioItem(menu, menu.RadioGroup(Signal(1)), "Left", 1),
                Adw.MenuSubmenu(menu, "Share", share, () => [Adw.MenuItem(share, "Email"), Adw.MenuItem(share, "Chat")]),
            ]);
        }, static w =>
        {
            w.Click(w.Get(Role.Button, "Edit"));
            w.Hover(w.Get(Role.MenuItem, "Share")).Advance(TimeSpan.FromMilliseconds(600));
            w.Get(Role.MenuItem, "Email").Should().NotBeNull();
        }),
        new($"{nameof(Adw.MenuBar)} {nameof(Adw.MenuBarItem)}", static () =>
        {
            var bar = new Menubar();
            Menu<string> file = new(Titles("Open")) { Bar = bar }, view = new(Titles("Zoom in")) { Bar = bar };
            return Adw.MenuBar(bar, Adw.MenuBarItem(file, "File", () => [Adw.MenuItem(file, "Open")]), Adw.MenuBarItem(view, "View", () => [Adw.MenuItem(view, "Zoom in")]));
        }, static w => w.Click(w.Get(Role.MenuItem, "View"))),
        new(nameof(Adw.ContextMenu), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Adw.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), menu, () => [Adw.MenuItem(menu, "New card"), Adw.MenuItem(menu, "Paste")]);
        }, static w => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right)),
        new(nameof(Adw.MenuActionItem), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Adw.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group).OnAction<NewCard>(static _ => { }), menu,
                () => [Adw.MenuActionItem(menu, "New card", new NewCard()), Adw.MenuItem(menu, "Paste")]);
        }, static w =>
        {
            w.Window.Keymap = new Keymap().Bind("secondary-n", new NewCard());
            w.Click(w.Get(Role.Group, "Board"), MouseButton.Right);
        }),
        new(nameof(Adw.ContextMenu), static () => Adw.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), new NativeMenu("",
            NativeMenuItem.Run("New card", static () => { }).Shortcut("secondary-n"), NativeMenuItem.Separator(),
            NativeMenuItem.Run("Pinned", static () => { }).Checked(static () => true),
            NativeMenuItem.Of("Move to", static () => new NativeMenu("", NativeMenuItem.Run("Top", static () => { }))))),
            static w => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right)),
        new(nameof(Adw.Tooltip), static () => Adw.Tooltip(Adw.Button("Help"), "What it does"), static w => w.Hover(w.Get(Role.Button, "Help")).Advance(TimeSpan.FromSeconds(2))),
        new(nameof(Adw.Popover), static () => Adw.Popover(Adw.Button("Sound"), static () => Text("Popover content"), Side.InlineEnd, Signal(true))),
        new(nameof(Adw.AlertDialog), static () => Adw.AlertDialog(Signal(true), "Replace it?", "A file of that name exists.",
            [new AdwResponse("Cancel"), new AdwResponse("Replace", Style: AdwButtonStyle.Destructive, IsDefault: true)])),
        new(nameof(Adw.Banner), static () => Div().W(420).FlexCol().Child(Adw.Banner(Signal(true), "Updates wait", "Update anyway"))),
        new(nameof(Adw.HeaderBar), static () => Div().W(480).FlexCol().Child(Adw.HeaderBar(null, static () => "Notes", static () => Adw.Button("New"), static () => Adw.Button("Share", AdwButtonStyle.Flat)))),
        new(nameof(Adw.HeaderBar), static () =>
        {
            var bar = Adw.Bar(static () => "Notes", static () => Adw.Button("New"), null, out var after);
            Adw.Controls(after, static () => false, static () => { }, static () => { }, static () => { });
            return Div().W(480).FlexCol().Child(bar);
        }),
    ];

    public static TheoryData<int, string> Cases()
    {
        var data = new TheoryData<int, string>();
        for (int i = 0; i < All.Length; i++)
        {
            data.Add(i, All[i].Covers);
        }

        return data;
    }

    static TestWindow Window(Func<Node> build, TextDirection direction, out Node root)
    {
        Node made = default;
        var window = new TestWindow(() => made = Provide(ReadingDirection, direction, () =>
            Adw.Root(Div().SizeFull().FlexCol().ItemsStart().Px(60).Py(40).Child(build()))), Size);
        root = made;
        return window;
    }

    static void Compare(LayoutTree tree, Node left, Node right, string path)
    {
        left.Style.Hidden.Should().Be(right.Style.Hidden, path);
        if (left.Style.Hidden)
        {
            return;
        }

        Bounds l = left.WindowBounds().Box, r = right.WindowBounds().Box;
        (r.X, r.Y, r.Width, r.Height).Should().Be((Size.Width - l.Right, l.Y, l.Width, l.Height).Near(r), path);
        if (tree.IsRightToLeft(left.Id) == tree.IsRightToLeft(right.Id))
        {
            return;
        }

        int a = tree.FirstChild(left.Id), b = tree.FirstChild(right.Id);
        for (int i = 0; a != 0 || b != 0; i++)
        {
            (a != 0, b != 0).Should().Be((true, true), $"{path} has the same parts");
            Compare(tree, left.Store.NodeOf(a), right.Store.NodeOf(b), $"{path}/{i}");
            (a, b) = (tree.NextSibling(a), tree.NextSibling(b));
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_control_is_the_mirror_image_of_itself(int index, string covers) => TestWindow.Run(() =>
    {
        var one = All[index];
        one.Covers.Should().Be(covers);
        using var left = Window(one.Build, TextDirection.LeftToRight, out var leftRoot);
        using var right = Window(one.Build, TextDirection.RightToLeft, out var rightRoot);
        foreach (var w in new[] { left, right })
        {
            w.Draw();
            one.Then?.Invoke(w);
            w.Advance(TimeSpan.FromSeconds(1));
        }

        Compare(leftRoot.Store.Tree, leftRoot, rightRoot, covers);
    });

    [Fact]
    public void Every_control_has_a_case_here() =>
        typeof(Adw).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(static m => m.ReturnType == typeof(Node) && m.Name != nameof(Adw.Root)).Select(static m => m.Name).Distinct()
            .Except(All.SelectMany(static c => c.Covers.Split(' '))).Should().BeEmpty();
}

file static class Close
{
    /// <summary>The expected box, or the one found where they differ by less than a fiftieth of a pixel, so that a failure prints both.</summary>
    public static (float, float, float, float) Near(this (float X, float Y, float Width, float Height) want, Bounds found) =>
        MathF.Abs(want.X - found.X) < 0.02f && MathF.Abs(want.Y - found.Y) < 0.02f && MathF.Abs(want.Width - found.Width) < 0.02f && MathF.Abs(want.Height - found.Height) < 0.02f
            ? (found.X, found.Y, found.Width, found.Height) : want;
}
