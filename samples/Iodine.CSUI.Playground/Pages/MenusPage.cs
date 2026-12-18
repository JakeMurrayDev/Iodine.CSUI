using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class MenusPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Menus",
        "Menu, Context Menu, Menubar and Navigation Menu, drawn in the window (the OS's own menus are on the Native " +
        "shell page). Their items come from data by key. The highlighted item holds focus: the arrows, typing a " +
        "label's first letters and the pointer all move it.",
        Menus(app), Contexts(app), Bars(app), Navigation(app));

    sealed record Entry(string Key, string Label, string? Keys = null);

    static ListCollection<Entry, string> Entries(Func<Entry, bool>? disabled, params Entry[] entries) =>
        new(() => entries, static e => e.Key, static e => e.Label, disabled);

    static string LabelOf(ListCollection<Entry, string> entries, string key) => entries.TextAt(entries.IndexOf(key)) ?? key;

    static Node Row(string label, string? keys = null) =>
        Kit.Item(Div()).Flex().ItemsCenter().Gap(16).Children(
            Text(label).Flex1(),
            keys is null ? Div().Hidden(true) : Text(keys).TextXs().Opacity(0.6f));

    static Node Item(MenuBase<string> m, Entry e) => m.Item(Row(e.Label, e.Keys), e.Key);

    static Node Line(Menu m) => m.Separator(Div().H(1).My(4).Bg(static t => t.Border));

    static Node Panel(Menu m, params ReadOnlySpan<Node> items) =>
        Kit.Surface(Div()).W(220).Children(items)
            .Opacity(() => m.Status is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, 100);

    static void Say(PlaygroundApp app, string what) => app.Toasts.Add(new ToastOptions { Title = what, Description = "Chosen from a menu." });

    static Node Menus(PlaygroundApp app)
    {
        var clipboardEmpty = Signal(false);
        var hover = Signal(false);
        var wrap = Signal(true);
        var ruler = Signal(false);
        var zoom = Signal(100);
        int[] sizes = [75, 100, 150, 200];
        var edit = Entries(e => e.Key == "paste" && clipboardEmpty.Value,
            [new("cut", "Cut", Kit.Keys("secondary-x")), new("copy", "Copy", Kit.Keys("secondary-c")), new("paste", "Paste", Kit.Keys("secondary-v")), new("wrap", "Word wrap"),
                new("ruler", "Show ruler"), .. sizes.Select(static z => new Entry($"zoom{z}", $"{z}%")), new("share", "Share", "›")]);
        var shareTo = Entries(null, new("email", "Email"), new("messages", "Messages"), new("link", "Copy link"));

        return Kit.Section("Menu",
            "It opens as the button goes down: hold, move to an item and let go to choose it in one gesture. Down on " +
            "the trigger opens it on its first item, Up on its last. Check and radio items stay open as they change. " +
            "Share opens a submenu beside its item; the pointer can cross the corner toward it. The items come from " +
            "data by key; Paste, disabled, is passed by.",
            Kit.Split(
                Kit.Rebuild(() => hover.Value, h =>
                {
                    var menu = new Menu<string>(edit) { OnAction = (k, _) => Say(app, LabelOf(edit, k)) };
                    var share = new Menu<string>(shareTo) { Parent = menu, OnAction = (k, _) => Say(app, "Share › " + LabelOf(shareTo, k)) };
                    var zooms = menu.RadioGroup(zoom);
                    Node Size(int z) => zooms.Item(Kit.Item(Div()).Flex().Gap(8).Children(
                        menu.Indicator(Div().W(12), () => zooms.IsChosen(z), () => Text("•")),
                        Text($"{z}%")), $"zoom{z}", z);
                    Node Check(string key, string label, Signal<bool> value) => menu.CheckboxItem(Kit.Item(Div()).Flex().Gap(8).Children(
                        menu.Indicator(Div().W(12), () => value.Value, () => Text("✓")), Text(label)), key, value);
                    return Div().Children(
                        menu.Trigger(Kit.ButtonBox(Div()).SelfStart().Children(Text("Edit"), Text("▾").TextXs()), openOnHover: h),
                        menu.Popover(() => Panel(menu,
                            menu.Item(Row("Cut", Kit.Keys("secondary-x")), "cut"),
                            menu.Item(Row("Copy", Kit.Keys("secondary-c")), "copy"),
                            menu.Item(Row("Paste", Kit.Keys("secondary-v")), "paste"),
                            Line(menu),
                            Check("wrap", "Word wrap", wrap),
                            Check("ruler", "Show ruler", ruler),
                            Line(menu),
                            menu.Group(zooms.Root(Div().FlexCol().Children(sizes.Select(Size).ToArray()))),
                            Line(menu),
                            share.Trigger(menu.Item(Row("Share", "›"), "share")),
                            share.Popover(() => Panel(share,
                                share.Item(Row("Email"), "email"),
                                share.Item(Row("Messages"), "messages"),
                                share.Item(Row("Copy link"), "link")))), new() { SideOffset = 6, Align = Alignment.Start }));
                }),
                Kit.Column(
                    Kit.Switch("Paste disabled", clipboardEmpty),
                    Kit.Switch("Open on hover", hover),
                    Text(() => $"wrap = {(wrap.Value ? "on" : "off")}, ruler = {(ruler.Value ? "on" : "off")}, zoom = {zoom.Value}%").TextSm().FontMono())));
    }

    static Node Contexts(PlaygroundApp app)
    {
        var board = Entries(null, new("new", "New card", Kit.Keys("secondary-n")), new("paste", "Paste"), new("all", "Select all", Kit.Keys("secondary-a")));
        var last = Signal("Right-click, press and hold with a finger, or focus the area and press Shift+F10.");
        var menu = new ContextMenu<string>(board) { OnAction = (k, _) => last.Value = LabelOf(board, k) + " chosen." };
        return Kit.Section("Context Menu",
            "Opens at the pointer as the secondary button goes down (on macOS; as it comes up on Windows). Let go over " +
            "an item to choose it in one gesture.",
            Div().Children(
                menu.Trigger(Div().H(160).Rounded(10).Border(2).Flex().ItemsCenter().JustifyCenter().Focusable()
                    .BorderColor(static t => t.Border).Bg(static t => t.Background).Label("Board")
                    .When(NodeStates.Open, static s => s.BorderColor(static t => t.Accent))
                    .Child(Text(last).TextSm().TextColor(static t => t.TextMuted))),
                menu.Popover(() => Panel(menu,
                    menu.Item(Row("New card", Kit.Keys("secondary-n")), "new"),
                    menu.Item(Row("Paste"), "paste"),
                    Line(menu),
                    menu.Item(Row("Select all", Kit.Keys("secondary-a")), "all")))));
    }

    static Node Bars(PlaygroundApp app)
    {
        var bar = new Menubar();
        Node Title(string title, params (string Label, string? Keys)[] items)
        {
            var entries = Entries(null, items.Where(static i => i.Label != "-").Select(static i => new Entry(i.Label, i.Label, i.Keys)).ToArray());
            var menu = new Menu<string>(entries) { Bar = bar, OnAction = (k, _) => Say(app, $"{title} › {k}") };
            return Div().Children(
                menu.Trigger(Div().Px(10).MinH(28).Flex().ItemsCenter().Rounded(5).TextSm().Cursor(CursorStyle.Pointer)
                    .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                    .When(NodeStates.Open, static s => s.Bg(static t => t.Selection))
                    .Child(Text(title))),
                menu.Popover(() => Kit.Surface(Div()).W(220).Children(items.Select(i => i.Label == "-" ? Line(menu)
                    : menu.Item(Row(i.Label, i.Keys), i.Label)).ToArray()), new() { Align = Alignment.Start, SideOffset = 4 }));
        }
        return Kit.Section("Menubar",
            "One Tab stop whose arrows move between the menus' titles. While one menu is open, the pointer onto " +
            "another title, or Left and Right inside a menu, switches to it at once.",
            bar.Root(Div().Flex().Gap(2).P(4).Rounded(8).Bg(static t => t.Background).Children(
                Title("File", ("New", Kit.Keys("secondary-n")), ("Open…", Kit.Keys("secondary-o")), ("-", null), ("Save", Kit.Keys("secondary-s")), ("Save As…", Kit.Keys("secondary-shift-s"))),
                Title("Edit", ("Undo", Kit.Keys("secondary-z")), ("Redo", Kit.Keys("secondary-shift-z")), ("-", null), ("Find…", Kit.Keys("secondary-f"))),
                Title("View", ("Zoom In", Kit.Keys("secondary-=")), ("Zoom Out", Kit.Keys("secondary--")), ("-", null), ("Full Screen", Kit.Keys(OperatingSystem.IsMacOS() ? "ctrl-secondary-f" : "f11"))),
                Title("Help", ("Search", null), ("Keyboard Shortcuts", null)))));
    }

    static Node Navigation(PlaygroundApp app)
    {
        var nav = new NavigationMenu();
        Node Link(string text, string hint) =>
            nav.Link(Div().FlexCol().Gap(2).Px(10).Py(8).Rounded(6).Cursor(CursorStyle.Pointer)
                    .Hover(static s => s.Bg(static t => t.Background))
                    .Children(Text(text).TextSm().SemiBold(), Text(hint).TextXs().TextColor(static t => t.TextMuted)),
                _ => Say(app, "Go to " + text), closeOnClick: true);
        var products = nav.Item(() => Div().P(8).W(420).GridCols(2).Gap(4).Children(
            Link("Phones", "Every model, compared"), Link("Laptops", "For work and play"),
            Link("Tablets", "Draw, read, watch"), Link("Watches", "Health on your wrist")));
        var docs = nav.Item(() => Div().P(8).W(260).FlexCol().Gap(2).Children(
            Link("Guides", "Start here"), Link("API", "Every type and member"), Link("Changelog", "What's new")));
        Node Trigger(NavigationMenuItem item, string text) =>
            item.Root(Div().Child(item.Trigger(Div().Px(12).MinH(32).Flex().ItemsCenter().Gap(6).Rounded(6).TextSm().Cursor(CursorStyle.Pointer)
                .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                .When(NodeStates.Open, static s => s.Bg(static t => t.SurfaceRaised))
                .Children(Text(text), Text("▾").TextXs()))));
        return Kit.Section("Navigation Menu",
            "A site's main navigation. Panels open on rest, a click or the arrow keys; once one shows, moving to " +
            "another trigger moves it at once, and the popup's size moves between the panels through a transition.",
            nav.Root(Div().Children(
                nav.List(Div().Flex().Gap(2).P(4).Rounded(8).Bg(static t => t.Background).Children(
                    Trigger(products, "Products"),
                    Trigger(docs, "Docs"),
                    nav.Item().Root(Div().Child(nav.Link(Div().Px(12).MinH(32).Flex().ItemsCenter().Rounded(6).TextSm().Cursor(CursorStyle.Pointer)
                        .Hover(static s => s.Bg(static t => t.SurfaceRaised)).Child(Text("Blog")), _ => Say(app, "Go to Blog")))))),
                nav.Portal(() => nav.Positioner(Div(), new() { SideOffset = 6, Align = Alignment.Start }).Child(
                    nav.Popup(Kit.Surface(Div()).P(0).OverflowHidden()
                        .Transition(StyleProps.Width | StyleProps.Height, 200, Easing.EaseOut)
                        .Child(nav.Viewport(Div()))))))));
    }
}
