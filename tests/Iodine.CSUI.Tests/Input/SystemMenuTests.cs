using System.Runtime.InteropServices;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

using Drawn = Iodine.Headless.CSUI.Components.ContextMenu<string>;

namespace Iodine.CSUI.Tests;

/// <summary>The native menus of nodes: what the system is given to show, when, and what choosing an item does.</summary>
public class SystemMenuTests
{
    sealed record Rename;

    static Node Box(float x, float y, float width = 100, float height = 40) => Div().Absolute().Left(x).Top(y).W(width).H(height);

    static NativeMenu Menu(string title, Action? run = null) => new(title, NativeMenuItem.Run("Open", run ?? (() => { })));

    static TestWindow Pad(Func<Node> view)
    {
        var w = new TestWindow(view);
        w.Host.TakesHolds = true;
        return w;
    }

    static SystemMenu? At(TestWindow w, float x, float y) => ((IWindowContent)w.Window).MenuAt(new Point(x, y));

    [Fact]
    public void A_nodes_menu_has_the_state_of_its_items_as_it_opens()
    {
        var pinned = new Signal<bool>(false);
        using var w = Pad(() => Div().SizeFull().Child(Box(10, 20).Rounded(8).NativeContextMenu(new NativeMenu("Photo",
            NativeMenuItem.Separator(),
            NativeMenuItem.Run("Pin", () => { }).Checked(() => pinned.Value).Symbol("pin"),
            NativeMenuItem.Standard(MenuRole.Quit),
            NativeMenuItem.Separator(),
            NativeMenuItem.Separator(),
            NativeMenuItem.Of(new NativeMenu("Share", NativeMenuItem.Run("Mail", () => { }).Enabled(() => false))),
            NativeMenuItem.Of(new NativeMenu("Empty")),
            NativeMenuItem.Run("Delete", () => { }).Destructive().Label(() => pinned.Value ? "Unpin and Delete" : "Delete"),
            NativeMenuItem.Separator()))));

        pinned.Value = true;
        var menu = At(w, 15, 25)!;
        (menu.Title, menu.Region, menu.Radius).Should().Be(("Photo", new Bounds(10, 20, 100, 40), 8f));
        menu.Items.Select(static i => i.Separator ? "-" : i.Label).Should().Equal("Pin", "-", "Share", "Unpin and Delete");
        (menu.Items[0].Checked, menu.Items[0].Symbol, menu.Items[0].Destructive).Should().Be((true, "pin", false));
        menu.Items[2].Items!.Single().Enabled.Should().BeFalse();
        menu.Items[3].Destructive.Should().BeTrue();
        At(w, 300, 300).Should().BeNull();
    }

    [Fact]
    public void An_action_goes_from_the_node_and_not_from_the_focused_one()
    {
        var renamed = new List<string>();
        Node first = default;
        using var w = Pad(() => Div().SizeFull().Children(
            first = Box(0, 0).Focusable().OnAction<Rename>(_ => renamed.Add("first")),
            Box(0, 50).OnAction<Rename>(_ => renamed.Add("second")).Child(
                Div().SizeFull().NativeContextMenu(new NativeMenu("", NativeMenuItem.For("Rename", new Rename())))),
            Box(0, 100).NativeContextMenu(new NativeMenu("", NativeMenuItem.For("Rename", new Rename())))));
        first.Focus();

        var item = At(w, 5, 55)!.Items.Single();
        item.Enabled.Should().BeTrue();
        item.Run!();
        renamed.Should().Equal("second");
        At(w, 5, 105)!.Items.Single().Enabled.Should().BeFalse("nothing at the node takes the action");
    }

    [Fact]
    public void An_item_does_nothing_once_its_node_is_gone()
    {
        var done = new List<string>();
        var rows = Signal<IReadOnlyList<string>>(["a", "b"]);
        var made = new Dictionary<string, Node>();
        using var w = Pad(() => Div().SizeFull().FlexCol().For(rows, row => made[row] = Div().H(40).Focusable()
            .OnAction<Rename>(_ => done.Add("rename " + row))
            .OnKeyDown(k => { done.Add($"{k.Key} {row}"); return true; })
            .NativeContextMenu(new NativeMenu("", NativeMenuItem.For("Rename", new Rename()), NativeMenuItem.Run("Open", () => done.Add("open " + row)),
                NativeMenuItem.Press("Delete", "delete")))));
        made["b"].Focus();

        var items = At(w, 5, 5)!.Items;
        items[0].Run!();
        items[1].Run!();
        done.Should().Equal("rename a", "open a");
        done.Clear();
        rows.Value = ["b"];
        w.Draw();
        w.Focused.Should().Be(made["b"]);
        foreach (var item in items)
        {
            item.Run!();
        }

        done.Should().BeEmpty();
        w.Window.CanDispatch(TypeKey<Rename>.Id, made["a"]).Should().BeFalse();
        w.Window.CanDispatch(TypeKey<Rename>.Id, default).Should().BeTrue("the focused row takes it");
    }

    [Fact]
    public void The_innermost_node_that_does_something_with_a_hold_decides()
    {
        using var w = Pad(() => Div().SizeFull().NativeContextMenu(Menu("Page")).Children(
            Box(0, 0).NativeContextMenu(Menu("Photo")).Child(Div().W(20).H(20).OnClick(_ => { })),
            Box(0, 50).OnLongPress(_ => true),
            Box(0, 100).NativeContextMenu(() => null),
            Box(0, 150).NativeContextMenu(Menu("Off")).Disabled(),
            Box(0, 200).Draggable(() => "own"),
            Box(0, 250).Draggable(() => "out").DragOut((string s) => DragData.Text(s)).NativeContextMenu(Menu("Both")),
            TextField("Text").Absolute().Left(0).Top(300).W(100).H(30)));

        At(w, 5, 5)!.Title.Should().Be("Photo");
        At(w, 5, 55).Should().BeNull();
        At(w, 5, 105).Should().BeNull();
        At(w, 5, 155)!.Title.Should().Be("Page");
        At(w, 5, 205).Should().BeNull("holding it picks it up");
        At(w, 5, 255)!.Title.Should().Be("Both");
        ((IWindowContent)w.Window).DragAt(new Point(5, 255)).Should().NotBeNull();
        At(w, 5, 310).Should().BeNull("a hold in a field is for its text");
        At(w, 300, 300)!.Title.Should().Be("Page");
    }

    [Fact]
    public void Where_the_system_opens_menus_nothing_around_the_node_hears_the_hold_and_a_right_click_shows_none() => TestWindow.Run(() =>
    {
        int held = 0;
        using var w = Pad(() => Div().SizeFull().OnLongPress(_ => { held++; return true; }).Child(Box(0, 0).NativeContextMenu(Menu("Photo"))));

        w.Window.Dispatch(new MouseDownEvent(new Point(5, 5), MouseButton.Left, Pointer: PointerKind.Touch) { PointerId = 1 });
        w.Advance(TimeSpan.FromSeconds(1));
        held.Should().Be(0);
        w.Window.Dispatch(new MouseUpEvent(new Point(5, 5), MouseButton.Left, Pointer: PointerKind.Touch) { PointerId = 1 });
        w.Window.Dispatch(new MouseDownEvent(new Point(5, 5), MouseButton.Right));
        w.Window.Dispatch(new MouseUpEvent(new Point(5, 5), MouseButton.Right));
        w.Host.Menus.Should().BeEmpty();
    });

    [Fact]
    public void Elsewhere_a_right_click_shows_it_once_and_so_does_the_menu_key()
    {
        int run = 0;
        Node photo = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(photo = Box(10, 20).Focusable().NativeContextMenu(Menu("Photo", () => run++))));

        w.Window.Dispatch(new MouseDownEvent(new Point(15, 25), MouseButton.Right));
        w.Window.Dispatch(new MouseUpEvent(new Point(15, 25), MouseButton.Right));
        var (menu, at) = w.Host.Menus.Single();
        (menu.Title, at).Should().Be(("Photo", new Point(15, 25)));
        menu.Items.Single().Run!();
        run.Should().Be(1);

        w.Window.Dispatch(new MouseDownEvent(new Point(300, 300), MouseButton.Right));
        w.Window.Dispatch(new MouseUpEvent(new Point(300, 300), MouseButton.Right));
        w.Host.Menus.Should().ContainSingle();

        photo.Focus();
        w.Window.Dispatch(new KeyDownEvent(Key.Menu, Modifiers.None)).Should().BeTrue();
        w.Host.Menus[1].At.Should().Be(new Point(10, 60));
        w.Window.Dispatch(new KeyDownEvent(Key.F10, Modifiers.Shift)).Should().BeTrue();
        w.Host.Menus.Should().HaveCount(3);
    }

    [Theory]
    [InlineData(PlatformKind.Windows)]
    [InlineData(PlatformKind.MacOS)]
    public void A_right_click_opens_it_whatever_a_finger_would_do_there(PlatformKind platform) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        using var w = new TestWindow(() => Div().SizeFull().NativeContextMenu(Menu("Page")).Children(
            Box(0, 0).OnLongPress(_ => true).NativeContextMenu(Menu("Held")),
            Box(0, 50).Draggable(() => "own"),
            Box(0, 100).OnLongPress(_ => true),
            Box(0, 150).OnLongPress(_ => true).OnMouseDown(_ => { }),
            TextField("Text").Absolute().Left(0).Top(200).W(100).H(30)));

        string Opened(float y, PointerKind by = PointerKind.Mouse)
        {
            w.Host.Menus.Clear();
            w.Window.Dispatch(new MouseDownEvent(new Point(5, y), MouseButton.Right, Pointer: by));
            w.Window.Dispatch(new MouseUpEvent(new Point(5, y), MouseButton.Right, Pointer: by));
            return string.Join(" ", w.Host.Menus.Select(static m => m.Menu.Title));
        }

        Opened(5).Should().Be("Held");
        Opened(55).Should().Be("Page");
        Opened(105).Should().Be("Page");
        Opened(155).Should().BeEmpty("a node that hears the button too may have a menu of its own");
        Opened(210).Should().BeEmpty();
        Opened(5, PointerKind.Touch).Should().BeEmpty("the hold is the node's");

        w.Window.Dispatch(new MouseDownEvent(new Point(5, 250), MouseButton.Left, Pointer: PointerKind.Touch) { PointerId = 1 });
        Opened(5).Should().Be("Held", "a finger elsewhere has nothing to do with it");
    });

    [Fact]
    public void An_error_in_an_item_goes_to_the_boundary_around_the_node()
    {
        using var w = Pad(() => Div().SizeFull().ErrorBoundary(
            () => Box(0, 0).NativeContextMenu(Menu("", () => throw new InvalidOperationException("broken"))),
            (error, _) => Text(error.Message)));

        At(w, 5, 5)!.Items.Single().Run!();
        w.Draw();
        w.GetByText("broken").Should().NotBeNull();
    }

    [Theory]
    [InlineData(PlatformKind.IOS, PointerKind.Touch, true)]
    [InlineData(PlatformKind.IOS, PointerKind.Pen, true)]
    [InlineData(PlatformKind.IOS, PointerKind.Mouse, false)]
    [InlineData(PlatformKind.MacOS, PointerKind.Pen, false)]
    public void A_menu_the_app_draws_opens_for_a_hold_by_what_touches_and_the_system_shows_none(PlatformKind platform, PointerKind by, bool opens) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        string[] all = ["Copy"];
        using var w = Pad(() => Div().SizeFull().NativeContextMenu(Menu("Page")).Child(
            Drawn.Root(new ListCollection<string, string>(() => all, static s => s, static s => s), () => Div().Children(
                Drawn.Trigger(Box(0, 0)),
                Drawn.Popover(() => Div().W(100).Child(Drawn.Item(Div().H(30).Child(Text("Copy")), "Copy")))))));

        w.Window.Dispatch(new MouseDownEvent(new Point(5, 5), MouseButton.Left, Pointer: by));
        At(w, 5, 5).Should().BeNull("the app's own menu is inside");
        w.Advance(TimeSpan.FromSeconds(1));
        w.Draw();
        (w.Query(Role.MenuItem, "Copy") is not null).Should().Be(opens);
    });

    static readonly SystemMenuItem[] s_items =
    [
        new() { Label = "Pin && hold", Checked = true, Symbol = "pin", Run = static () => { } },
        new() { Separator = true },
        new() { Label = "Share", Items = [new() { Label = "Mail", Enabled = false, Run = static () => { } }] },
        new() { Label = "Delete", Destructive = true, Run = static () => { } },
    ];

    [Fact]
    public void On_macOS_it_is_an_NSMenu()
    {
        if (!OperatingSystem.IsMacOS() || !ObjC.LoadAppKit())
        {
            throw Xunit.Sdk.SkipException.ForSkip("NSMenu is macOS's");
        }

        var pool = ObjC.PoolPush();
        var runs = new List<SystemMenuItem>();
        var menu = MacPopup.Build(s_items, runs);
        try
        {
            runs.Select(static i => i.Label).Should().Equal("Pin && hold", "Mail", "Delete");
            ObjC.GetInt(menu, ObjC.Selector("numberOfItems")).Should().Be(4);
            var pin = Item(menu, 0);
            Title(pin).Should().Be("Pin && hold");
            (ObjC.GetInt(pin, ObjC.Selector("state")), ObjC.GetInt(pin, ObjC.Selector("tag"))).Should().Be((1, 1));
            ObjC.Send(pin, "image").Should().NotBe(0);
            ObjC.GetBool(Item(menu, 1), ObjC.Selector("isSeparatorItem")).Should().Be(1);
            var mail = Item(ObjC.Send(Item(menu, 2), "submenu"), 0);
            (Title(mail), ObjC.GetBool(mail, ObjC.Selector("isEnabled"))).Should().Be(("Mail", 0));
            ObjC.GetInt(Item(menu, 3), ObjC.Selector("tag")).Should().Be(3);
        }
        finally
        {
            ObjC.Release(menu);
            ObjC.PoolPop(pool);
        }

        static IntPtr Item(IntPtr menu, nint i) => ObjC.SendInt(menu, ObjC.Selector("itemAtIndex:"), i);
        static string Title(IntPtr item) => Marshal.PtrToStringUTF8(ObjC.Send(ObjC.Send(item, "title"), "UTF8String"))!;
    }

    [Fact]
    public void On_Windows_it_is_a_popup_menu()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw Xunit.Sdk.SkipException.ForSkip("popup menus are Windows'");
        }

        var runs = new List<SystemMenuItem>();
        var menu = WinPopup.Build(s_items, runs);
        menu.Should().NotBe(0);
        runs.Select(static i => i.Label).Should().Equal("Pin && hold", "Mail", "Delete");
        WinPopup.DestroyMenu(menu).Should().BeTrue();
    }
}
