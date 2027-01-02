using System.Reflection;

using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Every control of the Windows skin where the tree reads from right to left: drawn as the mirror image of itself, as WinUI's are.</summary>
public class WinMirrorTests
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

    static Calendar Dates() => new(Signal<DayRange?>(new DayRange(new DateOnly(2027, 1, 7), new DateOnly(2027, 1, 20))))
    {
        Today = static () => new DateOnly(2027, 1, 13), Unavailable = static d => d.Day == 26 ? "Closed" : null,
    };

    static SvgDocument Icon() => SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");

    static Node Navigation(bool open)
    {
        string[] places = ["Inbox", "Folders"], inside = ["Work", "Home"];
        var items = new TreeCollection<string, string>(() => places, s => s == "Folders" ? inside : null, static s => s, static s => s);
        items.Expanded.Add("Folders");
        var icon = Icon();
        return Div().W(480).H(300).Child(Win.NavigationView(Win.NavigationPane(new Tree<string, string>(items, Chosen("Work")), _ => icon, Signal(open)), Text("Page")));
    }

    static readonly Case[] All =
    [
        new(nameof(Win.TextBlock), static () => Win.TextBlock("Settings", WinTextStyle.Subtitle)),
        new(nameof(Win.Button), static () => Div().FlexRow().Gap(8).Children(Win.Button("Save", WinButtonStyle.Accent), Win.Button("Add", icon: Icon()), Win.Button("Cancel"))),
        new($"{nameof(Win.ToggleButton)} {nameof(Win.HyperlinkButton)}", static () => Div().FlexRow().Gap(8).Children(Win.ToggleButton("Bold", Signal(true)), Win.HyperlinkButton("More"))),
        new(nameof(Win.CheckBox), static () => Win.CheckBox("Checked", Signal(true))),
        new(nameof(Win.RadioButtons), static () => Win.RadioButtons(Signal(1), [(1, "One"), (2, "Twenty two")], "Count", Orientation.Horizontal)),
        new(nameof(Win.ToggleSwitch), static () => Div().FlexCol().Gap(6).Children(Win.ToggleSwitch(Signal(true), "Wi-Fi"), Win.ToggleSwitch(Signal(false)))),
        new(nameof(Win.ToggleSwitch), static () => Win.ToggleSwitch(Signal(false), "Wi-Fi"), static w => w.Click(w.Get(Role.Switch)).Advance(TimeSpan.FromSeconds(1))),
        new(nameof(Win.TextBox), static () => Win.TextBox(Signal("Ada"), "Name", "Name")),
        new(nameof(Win.TextBox), static () => Win.TextBox(Signal("Ada"), header: "Notes", rows: 3)),
        new(nameof(Win.SearchBox), static () => Win.SearchBox(Signal("Ada"))),
        new(nameof(Win.NumberBox), static () => Win.NumberBox(Signal<double?>(4), header: "Count")),
        new(nameof(Win.Slider), static () => Win.Slider(Signal(30.0), tickMarks: 5, header: "Volume")),
        new(nameof(Win.ProgressBar), static () => Win.ProgressBar(static () => 30)),
        new(nameof(Win.ProgressBar), static () => Win.ProgressBar(static () => null), static w => w.Advance(TimeSpan.FromMilliseconds(400))),
        new(nameof(Win.ProgressRing), static () => Div().FlexRow().Gap(8).Children(Win.ProgressRing(), Win.ProgressRing(static () => 40, 20))),
        new(nameof(Win.SelectorBar), static () => Win.SelectorBar(Signal(2), [(1, "Day"), (2, "Fortnight"), (3, "Year")])),
        new(nameof(Win.SelectorBar), static () => Win.SelectorBar(Signal(1), [(1, "General", static () => Text("General page")), (2, "More", static () => Text("More"))])),
        new(nameof(Win.Expander), static () => Win.Expander("Details", static () => Text("What it holds"), Signal(false)).W(300)),
        new(nameof(Win.Expander), static () => Win.Expander("Details", static () => Text("What it holds"), Signal(true)).W(300)),
        new(nameof(Win.ListView), static () => Win.ListView(Titles("Naima", "Giant Steps"), static s => Text(s), Chosen("Naima"), "Songs")),
        new(nameof(Win.Table), static () => Win.Table(Titles("Naima", "Giant Steps"),
            [new WinColumn<string>("Title", static s => Text(s), 160, "title"), new WinColumn<string>("Again", static s => Text(s))], label: "Songs"),
            static w => w.Click(w.Get(Role.ColumnHeader, "Title"))),
        new($"{nameof(Win.CommandBar)} {nameof(Win.AppBarButton)} {nameof(Win.AppBarSeparator)}", static () =>
        {
            var bar = new Toolbar();
            return Div().W(400).Child(Win.CommandBar(bar, Win.AppBarButton(bar, Icon(), "Add", static () => { }, showsName: true),
                Win.AppBarSeparator(bar), Win.AppBarButton(bar, Icon(), "Delete", static () => { }, disabled: static () => true)));
        }),
        new(nameof(Win.Splitter), static () => Div().W(400).H(200).Child(Win.Splitter(Text("Folders"), Text("Files"), Signal(120f), 80, 200, "Folders' width")),
            static w => w.Hover(w.Get(Role.Separator))),
        new($"{nameof(Win.NavigationView)} {nameof(Win.NavigationPane)}", static () => Navigation(true)),
        new($"{nameof(Win.NavigationView)} {nameof(Win.NavigationPane)}", static () => Navigation(false)),
        new(nameof(Win.ComboBox), static () => Win.ComboBox(Titles("Small", "Extra large"), Chosen("Small"), header: "Size"),
            static w => w.Click(w.Get(Role.ComboBox))),
        new(nameof(Win.EditableComboBox), static () => Win.EditableComboBox(Titles("Berlin", "Lisbon"), Signal(""), "City"),
            static w => w.Click(w.Get(Role.ComboBox, "City").Node.NextSibling)),
        new(nameof(Win.AutoSuggestBox), static () => Win.AutoSuggestBox(Titles("Berlin", "Lisbon"), Signal(""), "Find a city"),
            static w => w.Click(w.Get(Role.ComboBox, "Find a city")).Type("li")),
        new($"{nameof(Win.DropDownButton)} {nameof(Win.MenuFlyoutItem)} {nameof(Win.MenuFlyoutSeparator)} {nameof(Win.ToggleMenuFlyoutItem)} {nameof(Win.RadioMenuFlyoutItem)} {nameof(Win.MenuFlyoutSubItem)}", static () =>
        {
            var menu = new Menu<string>(Titles("Cut", "Bold", "Left", "Share"));
            var share = new Menu<string>(Titles("Email", "Chat")) { Parent = menu };
            return Win.DropDownButton("Edit", menu, () =>
            [
                Win.MenuFlyoutItem(menu, "Cut", "secondary-x", Icon()),
                Win.MenuFlyoutSeparator(menu),
                Win.ToggleMenuFlyoutItem(menu, "Bold", Signal(true)),
                Win.RadioMenuFlyoutItem(menu, menu.RadioGroup(Signal(1)), "Left", 1),
                Win.MenuFlyoutSubItem(menu, "Share", share, () => [Win.MenuFlyoutItem(share, "Email"), Win.MenuFlyoutItem(share, "Chat")]),
            ]);
        }, static w =>
        {
            w.Click(w.Get(Role.Button, "Edit"));
            w.Hover(w.Get(Role.MenuItem, "Share")).Advance(TimeSpan.FromMilliseconds(600));
            w.Get(Role.MenuItem, "Email").Should().NotBeNull();
        }),
        new($"{nameof(Win.MenuBar)} {nameof(Win.MenuBarItem)}", static () =>
        {
            var bar = new Menubar();
            Menu<string> file = new(Titles("Open")) { Bar = bar }, view = new(Titles("Zoom in")) { Bar = bar };
            return Win.MenuBar(bar, Win.MenuBarItem(file, "File", () => [Win.MenuFlyoutItem(file, "Open")]), Win.MenuBarItem(view, "View", () => [Win.MenuFlyoutItem(view, "Zoom in")]));
        }, static w => w.Click(w.Get(Role.MenuItem, "View"))),
        new(nameof(Win.ContextMenu), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Win.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), menu, () => [Win.MenuFlyoutItem(menu, "New card"), Win.MenuFlyoutItem(menu, "Paste")]);
        }, static w => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right)),
        new(nameof(Win.ActionMenuFlyoutItem), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Win.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group).OnAction<NewCard>(static _ => { }), menu,
                () => [Win.ActionMenuFlyoutItem(menu, "New card", new NewCard()), Win.MenuFlyoutItem(menu, "Paste")]);
        }, static w =>
        {
            w.Window.Keymap = new Keymap().Bind("secondary-n", new NewCard());
            w.Click(w.Get(Role.Group, "Board"), MouseButton.Right);
        }),
        new(nameof(Win.ContextMenu), static () => Win.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), new NativeMenu("",
            NativeMenuItem.Run("New card", static () => { }).Shortcut("secondary-n"), NativeMenuItem.Separator(),
            NativeMenuItem.Run("Pinned", static () => { }).Checked(static () => true),
            NativeMenuItem.Of("Move to", static () => new NativeMenu("", NativeMenuItem.Run("Top", static () => { }))))),
            static w => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right)),
        new(nameof(Win.ToolTip), static () => Win.ToolTip(Win.Button("Help"), "What it does"), static w => w.Hover(w.Get(Role.Button, "Help")).Advance(TimeSpan.FromSeconds(2))),
        new(nameof(Win.Flyout), static () => Win.Flyout(Win.Button("Sound"), static () => Text("Flyout content"), Side.InlineEnd, Signal(true))),
        new(nameof(Win.ContentDialog), static () => Win.ContentDialog(Signal(true), "Replace it?", "A file of that name exists.",
            [new WinDialogButton("Replace", IsDefault: true), new WinDialogButton("Cancel")])),
        new(nameof(Win.InfoBar), static () => Div().W(420).Child(Win.InfoBar(Signal(true), "Update", "A new version is ready.", action: static () => Win.HyperlinkButton("See more")))),
        new(nameof(Win.CalendarView), static () => Win.CalendarView(Dates(), weekNumbers: true)),
        new(nameof(Win.CalendarDatePicker), static () => Win.CalendarDatePicker(Dates(), header: "Stay", beside: static _ => Text("Beside it"), open: Signal(true))),
        new(nameof(Win.PopupSurface), static () => Win.PopupSurface(static () => TransitionStatus.None).W(200).P(16).ItemsStart().Child(Text("Panel"))),
        new(nameof(Win.Toasts), static () =>
        {
            var toasts = new Toasts();
            toasts.Add(new ToastOptions { Title = "Saved", Description = "Board.txt is in Documents", Type = "success", Action = new ToastAction("Undo", static () => { }) });
            return Div().Child(Win.Toasts(toasts));
        }, static w => w.Advance(TimeSpan.FromMilliseconds(600))),
        new(nameof(Win.TitleBar), static () => Div().W(480).Child(Win.Captioned(Win.Bar(static () => "Notes", Icon(), null), static () => false, static () => { }, static () => { }, static () => { }))),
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
            Win.Root(Div().SizeFull().FlexCol().ItemsStart().Px(60).Py(40).Child(build()))), Size);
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
        typeof(Win).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(static m => m.ReturnType == typeof(Node) && m.Name != nameof(Win.Root)).Select(static m => m.Name).Distinct()
            .Except(All.SelectMany(static c => c.Covers.Split(' '))).Should().BeEmpty();
}

file static class Close
{
    /// <summary>The expected box, or the one found where they differ by less than a fiftieth of a pixel, so that a failure prints both.</summary>
    public static (float, float, float, float) Near(this (float X, float Y, float Width, float Height) want, Bounds found) =>
        MathF.Abs(want.X - found.X) < 0.02f && MathF.Abs(want.Y - found.Y) < 0.02f && MathF.Abs(want.Width - found.Width) < 0.02f && MathF.Abs(want.Height - found.Height) < 0.02f
            ? (found.X, found.Y, found.Width, found.Height) : want;
}
