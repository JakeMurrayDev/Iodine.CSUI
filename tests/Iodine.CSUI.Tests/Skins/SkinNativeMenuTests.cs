using System.Text;

using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The menus of the four skins whose items dispatch actions, or are those of a native menu.</summary>
public class SkinNativeMenuTests
{
    static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(400);

    sealed record Copy;
    sealed record Rename;
    sealed record Open(string Name);

    sealed record Skin(
        Func<Node, NativeMenu, Node> Over,
        Func<Node, Func<NativeMenu?>, Node> OverMade,
        Func<string, NativeMenu, Node> Button,
        Func<string, Func<NativeMenu?>, Node> ButtonMade,
        Func<Node, ContextMenu<string>, Func<Node[]>, Node> Written,
        Func<ContextMenu<string>, string, string?, Node> Item,
        Func<ContextMenu<string>, string, Signal<bool>, Node> Checkable,
        Func<ContextMenu<string>, Node> Line,
        Func<MenuBase<string>, string, Copy, Node> Action,
        Func<MenuBase<NativeMenuItem>, Node[]> Items,
        string CtrlJ);

    static readonly Dictionary<string, Skin> s_skins = new()
    {
        ["Mac"] = new(Mac.ContextMenu, Mac.ContextMenu, Mac.PullDownButton, Mac.PullDownButton, Mac.ContextMenu, static (m, k, keys) => Mac.MenuItem(m, k, keys),
            static (m, k, on) => Mac.MenuCheckboxItem(m, k, on), static m => Mac.MenuSeparator(m), static (m, k, a) => Mac.MenuActionItem(m, k, a), Mac.MenuItems, "⌃J"),
        ["Win"] = new(Win.ContextMenu, Win.ContextMenu, Win.DropDownButton, Win.DropDownButton, Win.ContextMenu, static (m, k, keys) => Win.MenuFlyoutItem(m, k, keys),
            static (m, k, on) => Win.ToggleMenuFlyoutItem(m, k, on), static m => Win.MenuFlyoutSeparator(m), static (m, k, a) => Win.ActionMenuFlyoutItem(m, k, a), Win.MenuFlyoutItems, "Ctrl+J"),
        ["Adw"] = new(Adw.ContextMenu, Adw.ContextMenu, Adw.MenuButton, Adw.MenuButton, Adw.ContextMenu, static (m, k, keys) => Adw.MenuItem(m, k, keys),
            static (m, k, on) => Adw.MenuCheckItem(m, k, on), static m => Adw.MenuSeparator(m), static (m, k, a) => Adw.MenuActionItem(m, k, a), Adw.MenuItems, "Ctrl+J"),
        ["Ios"] = new(Ios.ContextMenu, Ios.ContextMenu, Ios.PullDownButton, Ios.PullDownButton, Ios.ContextMenu, static (m, k, _) => Ios.MenuItem(m, k),
            static (m, k, on) => Ios.MenuCheckboxItem(m, k, on), static m => Ios.MenuSeparator(m), static (m, k, a) => Ios.MenuActionItem(m, k, a), Ios.MenuItems, ""),
    };

    public static TheoryData<string> Skins() => [.. s_skins.Keys];

    static ListCollection<string, string> Titles(params string[] titles) => new(() => titles, static t => t, static t => t);

    static Node Area() => Div().W(300).H(200).FlexNone().Label("Board").Role(Role.Group);

    static TestWindow Window(Func<Node> app) => new(() => Div().SizeFull().FlexCol().ItemsStart().P(20).Child(app()));

    static void OpenMenu(TestWindow w) => w.Click(w.Get(Role.Group, "Board"), MouseButton.Right).Advance(Settled);

    static string Drawn(Node node)
    {
        var text = new StringBuilder();
        void Walk(Node n)
        {
            if ((n.Store.Ui[n.Id].Flags & UiFlags.Text) != 0)
            {
                text.Append(n.Text);
            }

            for (var c = n.FirstChild; c.IsAlive; c = c.NextSibling)
            {
                Walk(c);
            }
        }

        Walk(node);
        return text.ToString();
    }

    [Theory]
    [MemberData(nameof(Skins))]
    public void An_item_with_an_action_shows_the_keys_bound_to_it_dispatches_it_and_is_disabled_without_a_handler(string name) => TestWindow.Run(() =>
    {
        var skin = s_skins[name];
        var can = new Signal<bool>(true);
        int copied = 0;
        var menu = new ContextMenu<string>(Titles("Copy"));
        using var w = Window(() => skin.Written(Area().OnAction<Copy>(_ => copied++, () => can.Value), menu, () => [skin.Action(menu, "Copy", new Copy())]));
        w.Window.Keymap = new Keymap().Bind("ctrl-j", new Copy());

        OpenMenu(w);
        var item = w.Get(Role.MenuItem, "Copy");
        Drawn(item.Node).Should().Be("Copy" + skin.CtrlJ);
        can.Value = false;
        w.Draw();
        w.Get(Role.MenuItem, "Copy").Has(AccessStates.Disabled).Should().BeTrue();
        w.Click(item);
        copied.Should().Be(0);
        can.Value = true;
        w.Draw().Click(item).Advance(Settled);
        copied.Should().Be(1);
        w.Query(Role.MenuItem, "Copy").Should().BeNull();

        w.Window.Keymap = new Keymap().Bind("ctrl-k ctrl-j", new Copy());
        OpenMenu(w);
        Drawn(w.Get(Role.MenuItem, "Copy").Node).Should().Be(skin.CtrlJ.Length == 0 ? "Copy" : "Copy" + skin.CtrlJ.Replace("J", "K", StringComparison.Ordinal) + " " + skin.CtrlJ);
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_menu_of_native_items_is_drawn_as_one_written_by_hand(string name) => TestWindow.Run(() =>
    {
        var skin = s_skins[name];
        var on = new Signal<bool>(true);
        var menu = new ContextMenu<string>(Titles("Copy", "Word Wrap", "Delete"));
        var written = Rows(() => skin.Written(Area(), menu, () =>
            [skin.Item(menu, "Copy", "ctrl-j"), skin.Checkable(menu, "Word Wrap", on), skin.Line(menu), skin.Item(menu, "Delete", null)]));
        var native = Rows(() => skin.Over(Area(), new NativeMenu("Board",
            NativeMenuItem.Run("Copy", static () => { }).Shortcut("ctrl-j"), NativeMenuItem.Run("Word Wrap", static () => { }).Checked(static () => true),
            NativeMenuItem.Separator(), NativeMenuItem.Run("Delete", static () => { }))));
        native.Should().Equal(written);

        static List<(string, Bounds)> Rows(Func<Node> app)
        {
            using var w = Window(app);
            OpenMenu(w);
            var rows = new List<(string, Bounds)> { ("menu", w.Get(Role.Menu).Bounds) };
            foreach (var (role, title) in new[] { (Role.MenuItem, "Copy"), (Role.MenuItemCheckBox, "Word Wrap"), (Role.MenuItem, "Delete") })
            {
                var row = w.Get(role, title);
                row.Has(AccessStates.Checked).Should().Be(title == "Word Wrap");
                rows.Add((Drawn(row.Node), row.Bounds));
            }

            return rows;
        }
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_menu_of_native_items_shows_keys_state_and_submenus_and_does_what_they_do(string name) => TestWindow.Run(() =>
    {
        var skin = s_skins[name];
        var log = new List<string>();
        var wrap = new Signal<bool>(false);
        int made = 0;
        var menu = new NativeMenu("Board",
            NativeMenuItem.For("Copy", new Copy()),
            NativeMenuItem.For("Rename", new Rename()),
            NativeMenuItem.Separator(),
            NativeMenuItem.Run("Wrap", () => wrap.Value = !wrap.Value).Checked(() => wrap.Value),
            NativeMenuItem.Of("Open Recent", () => new NativeMenu("", NativeMenuItem.For("Repo " + ++made, new Open("repo " + made)))));
        using var w = Window(() => skin.Over(Area().OnAction<Copy>(_ => log.Add("copy")).OnAction<Open>(o => log.Add(o.Name)), menu));
        w.Window.Keymap = new Keymap().Bind("ctrl-j", new Copy());

        OpenMenu(w);
        var copy = w.Get(Role.MenuItem, "Copy");
        Drawn(copy.Node).Should().Be("Copy" + skin.CtrlJ);
        w.Get(Role.MenuItem, "Rename").Has(AccessStates.Disabled).Should().BeTrue();
        w.Click(copy).Advance(Settled);
        OpenMenu(w);
        w.Click(w.Get(Role.MenuItemCheckBox, "Wrap")).Advance(Settled);
        wrap.Value.Should().BeTrue();
        OpenMenu(w);
        w.Get(Role.MenuItemCheckBox, "Wrap").Has(AccessStates.Checked).Should().BeTrue();
        for (int i = 1; i <= 2; i++)
        {
            if (i > 1)
            {
                OpenMenu(w);
            }

            made.Should().Be(i - 1);
            w.Click(w.Get(Role.MenuItem, "Open Recent")).Advance(Settled);
            w.Click(w.Get(Role.MenuItem, "Repo " + i)).Advance(Settled);
            w.Query(Role.Menu).Should().BeNull();
        }

        log.Should().Equal("copy", "repo 1", "repo 2");
    });

    [Theory]
    [MemberData(nameof(Skins))]
    public void A_button_opens_a_menu_of_native_items_which_act_from_the_button(string name) => TestWindow.Run(() =>
    {
        var skin = s_skins[name];
        int copied = 0;
        Node field = default;
        NativeMenu? menu = new("", NativeMenuItem.For("Copy", new Copy()));
        var given = new Menu<NativeMenuItem>(new NativeMenuItems(menu));
        using var w = Window(() => Div().FlexCol().ItemsStart().Gap(8).OnAction<Copy>(_ => copied++).Children(
            Div().OnAction<Copy>(_ => copied += 100).Child(field = Div().Size(40).Focusable().Label("Field").Role(Role.Group)),
            skin.Button("Fixed", menu), skin.ButtonMade("Made", () => menu),
            name switch
            {
                "Mac" => Mac.PullDownButton("Small", given, () => skin.Items(given), MacControlSize.Small),
                "Win" => Win.DropDownButton("Small", given, () => skin.Items(given), WinButtonStyle.Accent),
                "Adw" => Adw.MenuButton("Small", given, () => skin.Items(given), AdwButtonStyle.Flat),
                _ => Ios.PullDownButton("Small", given, () => skin.Items(given), IosButtonStyle.Gray),
            }));

        foreach (string button in new[] { "Fixed", "Made", "Small" })
        {
            field.Focus();
            w.Click(w.Get(Role.Button, button)).Advance(Settled);
            w.Click(w.Get(Role.MenuItem, "Copy")).Advance(Settled);
        }

        copied.Should().Be(3);
        menu = null;
        w.Click(w.Get(Role.Button, "Made")).Advance(Settled);
        w.Query(Role.Menu).Should().BeNull();
        FluentActions.Invoking(() => skin.Items(new Menu<NativeMenuItem>(new ListCollection<NativeMenuItem, NativeMenuItem>(static () => [], static i => i, static i => ""))))
            .Should().Throw<ArgumentException>().WithMessage("Iodine: *");
    });

    [Fact]
    public void Nodes_of_the_apps_own_open_menus_of_native_items() => TestWindow.Run(() =>
    {
        int copied = 0;
        var menu = new NativeMenu("", NativeMenuItem.For("Copy", new Copy()));
        using var w = Window(() => Div().FlexCol().ItemsStart().Gap(8).OnAction<Copy>(_ => copied++).Children(
            Ios.MenuButton(Div().Size(40).Label("Phone"), menu), Ios.MenuButton(Div().Size(40).Label("Phone, made"), () => menu),
            Adw.MenuButton(Div().Size(20), "Linux", menu), Adw.MenuButton(Div().Size(20), "Linux, made", () => menu)));
        foreach (string button in new[] { "Phone", "Phone, made", "Linux", "Linux, made" })
        {
            w.Click(w.Get(Role.Button, button)).Advance(Settled);
            w.Click(w.Get(Role.MenuItem, "Copy")).Advance(Settled);
        }

        copied.Should().Be(4);
    });

    [Theory]
    [InlineData("Win")]
    [InlineData("Adw")]
    public void A_bar_drawn_in_the_window_takes_the_menus_of_the_native_bar(string name) => TestWindow.Run(() =>
    {
        var log = new List<string>();
        Node field = default;
        var menus = new NativeMenuBar(
            new NativeMenu("File", NativeMenuItem.For("Open", new Open("file"))),
            new NativeMenu("Edit", NativeMenuItem.For("Copy", new Copy()), NativeMenuItem.Separator(), NativeMenuItem.Standard(MenuRole.Services)));
        using var w = Window(() => Div().FlexCol().ItemsStart().Children(
            name == "Win" ? Win.MenuBar(menus) : Adw.MenuBar(menus),
            Div().OnAction<Copy>(_ => log.Add("copy")).Child(field = Div().Size(40).Focusable().Label("Field").Role(Role.Group))));
        w.Window.Keymap = new Keymap().Bind("ctrl-j", new Copy());

        field.Focus();
        w.Click(w.Get(Role.MenuItem, "File")).Advance(Settled);
        w.Get(Role.MenuItem, "Open").Has(AccessStates.Disabled).Should().BeTrue();
        w.Hover(w.Get(Role.MenuItem, "Edit")).Advance(Settled);
        var copy = w.Get(Role.MenuItem, "Copy");
        Drawn(copy.Node).Should().Be("CopyCtrl+J");
        w.Click(copy).Advance(Settled);
        log.Should().Equal("copy");
    });

    [Fact]
    public void A_Mac_tooltip_ends_with_the_keys_bound_to_its_action_now() => TestWindow.Run(() =>
    {
        var rested = TimeSpan.FromSeconds(2);
        using var w = Window(() => Div().FlexRow().Gap(20).Children(
            Mac.Tooltip(Mac.Button("Copy"), "Copy it", new Copy()), Mac.Tooltip(Mac.Button("Keys"), "", new Copy()), Mac.Tooltip(Mac.Button("None"), "Rename it", new Rename())));
        var keymap = w.Window.Keymap = new Keymap().Bind("cmd-shift-j", new Copy());
        w.Hover(w.Get(Role.Button, "Copy")).Advance(rested);
        w.Window.Tips!.Said.Should().Be("Copy it (⇧⌘J)");
        keymap.Bind("ctrl-k cmd-j", new Copy());
        w.Draw();
        w.Window.Tips!.Said.Should().Be("Copy it (⌃K ⌘J)", "it follows the keymap while it shows");
        w.Hover(w.Get(Role.Button, "Keys")).Advance(rested);
        w.Window.Tips!.Said.Should().Be("⌃K ⌘J");
        w.Hover(w.Get(Role.Button, "None")).Advance(rested);
        w.Window.Tips!.Said.Should().Be("Rename it");
    });
}
