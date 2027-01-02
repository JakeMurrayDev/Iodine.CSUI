using System.Reflection;

using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Every control of the iPhone skin where the tree reads from right to left: drawn as the mirror image of itself, as UIKit's are.</summary>
public partial class IosMirrorTests
{
    static readonly Size Size = new(600, 500);

    /// <summary>A control, or several, with what is done to it before it is looked at.</summary>
    sealed record Case(string Covers, Func<Node> Build, Action<TestWindow>? Then = null);

    sealed record NewCard;

    static SvgDocument Icon() => SvgDocument.Parse("<svg viewBox='0 0 16 16'><path d='M3 8 L13 8' stroke='currentColor'/></svg>");

    static ListCollection<string, string> Titles(params string[] titles) => new(() => titles, static t => t, static t => t);

    static SelectionModel<string> Chosen(string key)
    {
        var selection = new SelectionModel<string>();
        var start = new ChangeDetails(ChangeReason.None);
        selection.Set([key], ref start);
        return selection;
    }

    static readonly Case[] All = [.. Controls, .. Screens];

    static Case[] Controls =>
    [
        new($"{nameof(Ios.Label)} {nameof(Ios.Font)}", static () => Ios.Font(Div().FlexCol(), IosTextStyle.Title1).Child(Ios.Label("Settings", IosTextStyle.Title2))),
        new(nameof(Ios.Button), static () => Div().FlexRow().Gap(8).Children(Ios.Button("Save", IosButtonStyle.Filled), Ios.Button("Add", IosButtonStyle.Glass, icon: Icon()), Ios.Button("Cancel"))),
        new(nameof(Ios.IconButton), static () => Div().FlexRow().Gap(8).Children(Ios.IconButton(Icon(), "Add", IosButtonStyle.Glass), Ios.IconButton(Icon(), "Remove", IosButtonStyle.Gray))),
        new(nameof(Ios.Switch), static () => Div().FlexCol().W(300).Children(Ios.Switch(Signal(true), "Wi-Fi"), Ios.Switch(Signal(false)).Label("Alone"))),
        new(nameof(Ios.Slider), static () => Div().W(300).Child(Ios.Slider(Signal(30.0)).Label("Volume"))),
        new(nameof(Ios.Stepper), static () => Ios.Stepper(Signal(2.0)).Label("Guests")),
        new(nameof(Ios.Segmented), static () => Div().W(300).Child(Ios.Segmented(Signal("Day"), [("Day", "Day"), ("Week", "Week"), ("Month", "Month")]).Label("View"))),
        new(nameof(Ios.ProgressBar), static () => Div().W(300).Child(Ios.ProgressBar(static () => 30).Label("Loading"))),
        new($"{nameof(Ios.ActivityIndicator)} {nameof(Ios.Badge)}", static () => Div().FlexRow().Gap(8).Children(Ios.ActivityIndicator(), Ios.Badge(static () => "12"))),
        new(nameof(Ios.PageControl), static () => Ios.PageControl(Signal(1), static () => 5, background: true).Label("Page")),
        new($"{nameof(Ios.TextField)} {nameof(Ios.SecureField)}", static () => Div().FlexCol().Gap(8).W(300).Children(Ios.TextField(Signal("Ana"), "Name"), Ios.TextField(Signal(""), "City"), Ios.SecureField(Signal("abc"), "Password"))),
        new($"{nameof(Ios.TextArea)} {nameof(Ios.SearchField)}", static () => Div().FlexCol().Gap(8).W(300).Children(Ios.TextArea(Signal("One"), "Notes"), Ios.SearchField(Signal("milk")))),
        new(nameof(Ios.Picker), static () => Ios.Picker(Signal("Cherry"), [("Apple", "Apple"), ("Cherry", "Cherry"), ("Fig", "Fig")], "Fruit")),
        new($"{nameof(Ios.Wheels)} {nameof(Ios.Wheel)}", static () => Div().W(320).Child(Ios.Wheels(
            Ios.Wheel(Signal(2), static () => 5, static _ => "Hour", "Hours"), Ios.Wheel(Signal(3), static () => 60, static _ => "Minute", "Minutes", loops: true)))),
        new(nameof(Ios.DatePicker), static () => Div().FlexCol().ItemsStart().W(340).Children(
            Ios.DatePicker(Signal(new DateTime(2026, 12, 30, 9, 30, 0)), IosDatePickerMode.DateAndTime))),
        new(nameof(Ios.DatePicker), static () => Ios.DatePicker(Signal(new DateTime(2026, 12, 30, 9, 30, 0)), style: IosDatePickerStyle.Inline)),
        new($"{nameof(Ios.PullDownButton)} {nameof(Ios.MenuItem)} {nameof(Ios.MenuSeparator)} {nameof(Ios.MenuCheckboxItem)} {nameof(Ios.MenuRadioItem)} {nameof(Ios.MenuSection)} {nameof(Ios.Submenu)}", static () =>
        {
            var menu = new Menu<string>(Titles("Cut", "Bold", "Left", "Share"));
            var share = new Menu<string>(Titles("Email", "Messages")) { Parent = menu };
            return Ios.PullDownButton("Edit", menu, () =>
            [
                Ios.MenuItem(menu, "Cut", Icon(), subtitle: "One line"),
                Ios.MenuSeparator(menu),
                Ios.MenuSection(menu, "Style", Ios.MenuCheckboxItem(menu, "Bold", Signal(true)), Ios.MenuRadioItem(menu, menu.RadioGroup(Signal(1)), "Left", 1)),
                Ios.Submenu(menu, "Share", share, () => [Ios.MenuItem(share, "Email"), Ios.MenuItem(share, "Messages")]),
            ]);
        }, static w =>
        {
            w.Click(w.Get(Role.Button, "Edit")).Advance(TimeSpan.FromSeconds(1));
            w.Click(w.Get(Role.MenuItem, "Share")).Advance(TimeSpan.FromSeconds(1));
            w.Get(Role.MenuItem, "Email").Should().NotBeNull();
        }),
        new(nameof(Ios.MenuButton), static () =>
        {
            var menu = new Menu<string>(Titles("Cut", "Copy"));
            return Ios.MenuButton(Ios.Button("Edit", IosButtonStyle.Gray), menu, () => [Ios.MenuItem(menu, "Cut"), Ios.MenuItem(menu, "Copy")]);
        }, static w =>
        {
            w.Click(w.Get(Role.Button, "Edit")).Advance(TimeSpan.FromSeconds(1));
            w.Get(Role.MenuItem, "Cut").Should().NotBeNull();
        }),
        new(nameof(Ios.PopUpButton), static () => Ios.PopUpButton(Titles("Small", "Extra large"), Chosen("Small"), label: "Size"),
            static w => w.Click(w.Get(Role.Button)).Advance(TimeSpan.FromSeconds(1)).Get(Role.Option, "Extra large").Should().NotBeNull()),
        new(nameof(Ios.ContextMenu), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Ios.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), menu, () => [Ios.MenuItem(menu, "New card"), Ios.MenuItem(menu, "Paste")]);
        }, static w =>
        {
            w.Click(w.Get(Role.Group, "Board"), MouseButton.Right).Advance(TimeSpan.FromSeconds(1));
            w.Get(Role.MenuItem, "Paste").Should().NotBeNull();
        }),
        new(nameof(Ios.MenuActionItem), static () =>
        {
            var menu = new ContextMenu<string>(Titles("New card", "Paste"));
            return Ios.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group).OnAction<NewCard>(static _ => { }), menu,
                () => [Ios.MenuActionItem(menu, "New card", new NewCard()), Ios.MenuItem(menu, "Paste")]);
        }, static w =>
        {
            w.Window.Keymap = new Keymap().Bind("secondary-n", new NewCard());
            w.Click(w.Get(Role.Group, "Board"), MouseButton.Right).Advance(TimeSpan.FromSeconds(1));
        }),
        new(nameof(Ios.ContextMenu), static () => Ios.ContextMenu(Div().W(200).H(120).Label("Board").Role(Role.Group), new NativeMenu("",
            NativeMenuItem.Run("New card", static () => { }).Shortcut("secondary-n"), NativeMenuItem.Separator(),
            NativeMenuItem.Run("Pinned", static () => { }).Checked(static () => true),
            NativeMenuItem.Of("Move to", static () => new NativeMenu("", NativeMenuItem.Run("Top", static () => { }))))),
            static w => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right).Advance(TimeSpan.FromSeconds(1))),
        new(nameof(Ios.Popover), static () => Ios.Popover(Ios.Button("Rename"), static () => Div().P(20).Child(Text("Popover content")), open: Signal(true))),
        new(nameof(Ios.Popover), static () => Ios.Popover(Ios.Button("Rename"), static () => Div().P(20).Child(Text("Popover content")), Side.InlineEnd, open: Signal(true))),
        new(nameof(Ios.Tooltip), static () => Ios.Tooltip(Ios.Button("Rename"), "Gives it another name"),
            static w => w.Hover(w.Get(Role.Button, "Rename")).Advance(TimeSpan.FromSeconds(2)).Get(Role.Label, "Gives it another name").Should().NotBeNull()),
        new($"{nameof(Ios.Alert)} {nameof(Ios.AlertField)}", static () => Ios.Alert(Signal(true), "New Folder", static () => "Enter a name for it.",
            [new IosAlertButton("Cancel", IosButtonRole.Cancel), new IosAlertButton("Save", IosButtonRole.Primary)], static () => Ios.AlertField(Signal(""), "Name"))),
        new(nameof(Ios.ActionSheet), static () => Ios.ActionSheet(Signal(true), "Delete it?", "It is deleted everywhere.",
            [new IosAlertButton("Delete", IosButtonRole.Destructive), new IosAlertButton("Cancel", IosButtonRole.Cancel)])),
        new(nameof(Ios.ActionSheet), static () => Ios.ActionSheet(Ios.Button("Delete"), null, null,
            [new IosAlertButton("Delete Photo", IosButtonRole.Destructive), new IosAlertButton("Cancel", IosButtonRole.Cancel)]),
            static w => w.Click(w.Get(Role.Button, "Delete")).Advance(TimeSpan.FromSeconds(1)).Get(Role.Button, "Delete Photo").Should().NotBeNull()),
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
            Ios.Root(Div().SizeFull().FlexCol().ItemsStart().Px(60).Py(40).Child(build()))), Size);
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
            if (AccessKit.Available)
            {
                w.Window.AccessKitUpdate(full: true).Should().Contain("role: Window", "a screen reader is told of it");
            }
        }

        Compare(leftRoot.Store.Tree, leftRoot, rightRoot, covers);
    });

    [Fact]
    public void Every_control_has_a_case_here() =>
        typeof(Ios).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(static m => m.ReturnType == typeof(Node) && m.Name != nameof(Ios.Root)).Select(static m => m.Name).Distinct()
            .Except(All.SelectMany(static c => c.Covers.Split(' '))).Should().BeEmpty();
}

file static class Close
{
    /// <summary>The expected box, or the one found where they differ by less than a fiftieth of a pixel, so that a failure prints both.</summary>
    public static (float, float, float, float) Near(this (float X, float Y, float Width, float Height) want, Bounds found) =>
        MathF.Abs(want.X - found.X) < 0.02f && MathF.Abs(want.Y - found.Y) < 0.02f && MathF.Abs(want.Width - found.Width) < 0.02f && MathF.Abs(want.Height - found.Height) < 0.02f
            ? (found.X, found.Y, found.Width, found.Height) : want;
}
