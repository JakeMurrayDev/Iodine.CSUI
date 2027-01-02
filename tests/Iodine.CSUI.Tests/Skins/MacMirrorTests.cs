using System.Reflection;

using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Every control of the Mac skin where the tree reads from right to left: drawn as the mirror image of itself, as AppKit's are.</summary>
public class MacMirrorTests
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

    static bool ReadsRight(TestWindow w) => !w.Get(Role.Separator).Node.Store.Tree.IsRightToLeft(w.Get(Role.Separator).Node.Id);

    static readonly Case[] All =
    [
        new(nameof(Mac.Button), static () => Div().FlexRow().Gap(5).Children(Mac.Button("Cancel", MacButtonRole.Cancel), Mac.Button("Continue", MacButtonRole.Default))),
        new(nameof(Mac.Checkbox), static () => Mac.Checkbox("Checked", Signal(true))),
        new(nameof(Mac.RadioGroup), static () => Mac.RadioGroup(Signal(1), [(1, "One"), (2, "Twenty two")], Orientation.Horizontal)),
        new(nameof(Mac.Switch), static () => Div().FlexCol().Gap(6).Children(Mac.Switch(Signal(true), "On"), Mac.Switch(Signal(false), "Off"), Mac.Switch(Signal(true)))),
        new(nameof(Mac.Switch), static () => Mac.Switch(Signal(false), "Wi-Fi"), static w => w.Click(w.Get(Role.Switch)).Advance(TimeSpan.FromSeconds(1))),
        new(nameof(Mac.TextField), static () => Mac.TextField(Signal("Ada"), "Name")),
        new(nameof(Mac.TextArea), static () => Mac.TextArea(Signal("Ada"), "Notes")),
        new(nameof(Mac.SearchField), static () => Mac.SearchField(Signal("Ada"))),
        new(nameof(Mac.NumberField), static () => Mac.NumberField(Signal<double?>(4))),
        new(nameof(Mac.Slider), static () => Mac.Slider(Signal(30.0), tickMarks: 5)),
        new(nameof(Mac.ProgressBar), static () => Mac.ProgressBar(static () => 30)),
        new(nameof(Mac.ProgressBar), static () => Mac.ProgressBar(static () => null), static w => w.Advance(TimeSpan.FromMilliseconds(400))),
        new(nameof(Mac.Spinner), static () => Mac.Spinner()),
        new(nameof(Mac.Segmented), static () => Mac.Segmented(Signal(2), [(1, "Day"), (2, "Fortnight"), (3, "Year")])),
        new(nameof(Mac.TabView), static () => Mac.TabView(Signal(1), [(1, "General", static () => Text("General pane")), (2, "More", static () => Text("More"))])),
        new(nameof(Mac.Disclosure), static () => Mac.Disclosure("Details", static () => Text("What it holds"), Signal(false))),
        new(nameof(Mac.Disclosure), static () => Mac.Disclosure("Details", static () => Text("What it holds"), Signal(true))),
        new(nameof(Mac.List), static () => Mac.List(Titles("Naima", "Giant Steps"), static s => Text(s), label: "Songs")),
        new(nameof(Mac.Table), static () => Mac.Table(Titles("Naima", "Giant Steps"),
            [new MacColumn<string>("Title", static s => Text(s), 160, "title"), new MacColumn<string>("Again", static s => Text(s))], label: "Songs"),
            static w => w.Click(w.Get(Role.ColumnHeader, "Title"))),
        new(nameof(Mac.SplitView), static () => Div().W(400).H(200).Child(
            Mac.SplitView(Text("Folders"), Text("Files"), Signal(120f), 80, 200, "Folders' width")),
            static w =>
            {
                w.Get(Role.Separator).Node.Focus();
                w.Key(ReadsRight(w) ? Key.Right : Key.Left);
            }),
        new($"{nameof(Mac.Toolbar)} {nameof(Mac.ToolbarButton)}", static () =>
        {
            var bar = new Toolbar();
            var icon = SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");
            return Div().W(400).Child(Mac.Toolbar(bar, Text("Notes"), Div().Flex1(), Mac.ToolbarButton(bar, icon, "Add", static () => { }), Mac.ToolbarButton(bar, icon, "Delete", static () => { }, static () => true)));
        }),
        new(nameof(Mac.TitleBar), static () => Div().W(400).FlexCol().Children(
            Mac.TitleBar(null, Text("Notes")), Mac.Lit(Mac.Lights(static () => { }, static () => { }, static () => { }), [Text("Notes")]))),
        new(nameof(Mac.Sidebar), static () =>
        {
            string[] folders = ["Inbox", "Folders"], inside = ["Work", "Home"], deeper = ["Taxes"];
            var items = new TreeCollection<string, string>(() => folders, s => s == "Folders" ? inside : s == "Home" ? deeper : null, static s => s, static s => s);
            items.Expanded.Add("Folders");
            items.Expanded.Add("Home");
            var tree = new Tree<string, string>(items, Chosen("Work"));
            return Div().W(200).H(220).Child(Mac.Sidebar(tree, static row => Text(() => row.Item)).Label("Mailboxes"));
        }),
        new(nameof(Mac.PopUpButton), static () => Mac.PopUpButton(Titles("Small", "Extra large"), Chosen("Small")),
            static w => w.Click(w.Get(Role.ComboBox))),
        new(nameof(Mac.ComboBox), static () => Mac.ComboBox(Titles("Berlin", "Lisbon"), Signal(""), "City"),
            static w => w.Click(w.Get(Role.ComboBox, "City").Node.NextSibling)),
        new($"{nameof(Mac.PullDownButton)} {nameof(Mac.MenuItem)} {nameof(Mac.MenuSeparator)} {nameof(Mac.MenuCheckboxItem)} {nameof(Mac.MenuRadioItem)} {nameof(Mac.MenuSection)} {nameof(Mac.Submenu)}", static () =>
        {
            var menu = new Menu<string>(Titles("Cut", "Bold", "Left", "Share"));
            var share = new Menu<string>(Titles("Email", "Messages")) { Parent = menu };
            return Mac.PullDownButton("Edit", menu, () =>
            [
                Mac.MenuItem(menu, "Cut", "secondary-x"),
                Mac.MenuSeparator(menu),
                Mac.MenuSection(menu, "Style", Mac.MenuCheckboxItem(menu, "Bold", Signal(true)), Mac.MenuRadioItem(menu, menu.RadioGroup(Signal(1)), "Left", 1)),
                Mac.Submenu(menu, "Share", share, () => [Mac.MenuItem(share, "Email"), Mac.MenuItem(share, "Messages")]),
            ]);
        }, static w =>
        {
            w.Click(w.Get(Role.Button, "Edit"));
            w.Hover(w.Get(Role.MenuItem, "Share")).Advance(TimeSpan.FromMilliseconds(400));
            w.Get(Role.MenuItem, "Email").Should().NotBeNull();
        }),
        new(nameof(Mac.ContextMenu), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Mac.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), menu, () => [Mac.MenuItem(menu, "New card"), Mac.MenuItem(menu, "Paste")]);
        }, static w => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right)),
        new(nameof(Mac.MenuActionItem), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Mac.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group).OnAction<NewCard>(static _ => { }), menu,
                () => [Mac.MenuActionItem(menu, "New card", new NewCard()), Mac.MenuItem(menu, "Paste")]);
        }, static w =>
        {
            w.Window.Keymap = new Keymap().Bind("secondary-n", new NewCard());
            w.Click(w.Get(Role.Group, "Board"), MouseButton.Right);
        }),
        new(nameof(Mac.ContextMenu), static () => Mac.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), new NativeMenu("",
            NativeMenuItem.Run("New card", static () => { }).Shortcut("secondary-n"), NativeMenuItem.Separator(),
            NativeMenuItem.Run("Pinned", static () => { }).Checked(static () => true),
            NativeMenuItem.Of("Move to", static () => new NativeMenu("", NativeMenuItem.Run("Top", static () => { }))))),
            static w => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right)),
        new(nameof(Mac.Tooltip), static () => Mac.Tooltip(Mac.Button("Help"), "What it does"), static w => w.Hover(w.Get(Role.Button, "Help")).Advance(TimeSpan.FromSeconds(2))),
        new(nameof(Mac.Popover), static () => Mac.Popover(Mac.Button("Rename…"), static () => Text("Popover content"), open: Signal(true))),
        new(nameof(Mac.Popover), static () => Mac.Popover(Mac.Button("Rename…"), static () => Text("Popover content"), Side.InlineEnd, open: Signal(true))),
        new(nameof(Mac.Alert), static () => Mac.Alert(Signal(true), "Replace it?", "A file of that name exists.",
            [new MacAlertButton("Replace", MacButtonRole.Default), new MacAlertButton("Cancel", MacButtonRole.Cancel)])),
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
            Mac.Root(Div().SizeFull().FlexCol().ItemsStart().Px(60).Py(40).Child(build()))), Size);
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
        typeof(Mac).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(static m => m.ReturnType == typeof(Node) && m.Name != nameof(Mac.Root)).Select(static m => m.Name).Distinct()
            .Except(All.SelectMany(static c => c.Covers.Split(' '))).Should().BeEmpty();
}

file static class Close
{
    /// <summary>The expected box, or the one found where they differ by less than a fiftieth of a pixel, so that a failure prints both.</summary>
    public static (float, float, float, float) Near(this (float X, float Y, float Width, float Height) want, Bounds found) =>
        MathF.Abs(want.X - found.X) < 0.02f && MathF.Abs(want.Y - found.Y) < 0.02f && MathF.Abs(want.Width - found.Width) < 0.02f && MathF.Abs(want.Height - found.Height) < 0.02f
            ? (found.X, found.Y, found.Width, found.Height) : want;
}
