using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class MenusPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Menus",
        "Menu, Context Menu, Menubar and Navigation Menu, drawn in the window (the OS's own menus are on the Native " +
        "shell page). The highlighted item holds focus: the arrows, typing a label's first letters and the pointer " +
        "all move it.",
        Menus(app), Contexts(app), Bars(app), Navigation(app));

    static Node Row(string label, string? keys = null) =>
        Kit.Item(Div()).Flex().ItemsCenter().Gap(16).Children(
            Text(label).Flex1(),
            keys is null ? Div().Hidden(true) : Text(keys).TextXs().Opacity(0.6f));

    static Node Line(Menu m) => m.Separator(Div().H(1).My(4).Bg(static t => t.Border));

    static Node Popup(Menu m, params ReadOnlySpan<Node> items) =>
        m.Popup(Kit.Surface(Div()).W(220).Children(items))
            .Opacity(() => m.Status is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, 100);

    static void Say(PlaygroundApp app, string what) => app.Toasts.Add(new ToastOptions { Title = what, Description = "Chosen from a menu." });

    static Node Menus(PlaygroundApp app)
    {
        var clipboardEmpty = Signal(false);
        var hover = Signal(false);
        var wrap = Signal(true);
        var ruler = Signal(false);
        var zoom = Signal(100);

        return Kit.Section("Menu",
            "It opens as the button goes down: hold, move to an item and let go to choose it in one gesture. Down on " +
            "the trigger opens it on its first item, Up on its last. Check and radio items stay open as they change. " +
            "Share opens a submenu beside its item; the pointer can cross the corner toward it.",
            Kit.Split(
                Kit.Rebuild(() => hover.Value, h =>
                {
                    var menu = new Menu();
                    var share = new Menu { Parent = menu };
                    var sizes = menu.RadioGroup(zoom);
                    Node Size(int z) => sizes.Item(Kit.Item(Div()).Flex().Gap(8).Children(
                        menu.Indicator(Div().W(12), () => sizes.IsChosen(z), () => Text("•")),
                        Text($"{z}%")), z);
                    Node Check(string label, Signal<bool> value) => menu.CheckboxItem(Kit.Item(Div()).Flex().Gap(8).Children(
                        menu.Indicator(Div().W(12), () => value.Value, () => Text("✓")), Text(label)), value);
                    return Div().Children(
                        menu.Trigger(Kit.ButtonBox(Div()).SelfStart().Children(Text("Edit"), Text("▾").TextXs()), openOnHover: h),
                        menu.Portal(() => menu.Positioner(Div(), new() { SideOffset = 6, Align = Alignment.Start }).Child(Popup(menu,
                            menu.Item(Row("Cut", "⌘X"), _ => Say(app, "Cut")),
                            menu.Item(Row("Copy", "⌘C"), _ => Say(app, "Copy")),
                            menu.Item(Row("Paste", "⌘V"), _ => Say(app, "Paste"), disabled: () => clipboardEmpty.Value),
                            Line(menu),
                            Check("Word wrap", wrap),
                            Check("Show ruler", ruler),
                            Line(menu),
                            menu.Group(sizes.Root(Div().FlexCol().Children(Size(75), Size(100), Size(150), Size(200)))),
                            Line(menu),
                            share.Trigger(Row("Share", "›")),
                            share.Portal(() => share.Positioner(Div()).Child(Popup(share,
                                share.Item(Row("Email"), _ => Say(app, "Share by email")),
                                share.Item(Row("Messages"), _ => Say(app, "Share in Messages")),
                                share.Item(Row("Copy link"), _ => Say(app, "Link copied")))))))));
                }),
                Kit.Column(
                    Kit.Switch("Paste disabled", clipboardEmpty),
                    Kit.Switch("Open on hover", hover),
                    Text(() => $"wrap = {(wrap.Value ? "on" : "off")}, ruler = {(ruler.Value ? "on" : "off")}, zoom = {zoom.Value}%").TextSm().FontMono())));
    }

    static Node Contexts(PlaygroundApp app)
    {
        var menu = new ContextMenu();
        var last = Signal("Right-click, press and hold with a finger, or focus the area and press Shift+F10.");
        return Kit.Section("Context Menu",
            "Opens at the pointer as the secondary button goes down (on macOS; as it comes up on Windows). Let go over " +
            "an item to choose it in one gesture.",
            Div().Children(
                menu.Trigger(Div().H(160).Rounded(10).Border(2).Flex().ItemsCenter().JustifyCenter().Focusable()
                    .BorderColor(static t => t.Border).Bg(static t => t.Background).Label("Board")
                    .When(NodeStates.Open, static s => s.BorderColor(static t => t.Accent))
                    .Child(Text(last).TextSm().TextColor(static t => t.TextMuted))),
                menu.Portal(() => menu.Positioner(Div()).Child(Popup(menu,
                    menu.Item(Row("New card", "⌘N"), _ => last.Value = "New card chosen."),
                    menu.Item(Row("Paste"), _ => last.Value = "Paste chosen."),
                    Line(menu),
                    menu.Item(Row("Select all", "⌘A"), _ => last.Value = "Select all chosen.")
                )))));
    }

    static Node Bars(PlaygroundApp app)
    {
        var bar = new Menubar();
        Node Entry(string title, params (string Label, string? Keys)[] items)
        {
            var menu = new Menu { Bar = bar };
            var popup = Kit.Surface(Div()).W(220);
            foreach (var (label, keys) in items)
            {
                popup.Child(label == "-" ? Line(menu) : menu.Item(Row(label, keys), _ => Say(app, $"{title} › {label}")));
            }

            return Div().Children(
                menu.Trigger(Div().Px(10).H(28).Flex().ItemsCenter().Rounded(5).TextSm().Cursor(CursorStyle.Pointer)
                    .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                    .When(NodeStates.Open, static s => s.Bg(static t => t.Selection))
                    .Child(Text(title))),
                menu.Portal(() => menu.Positioner(Div(), new() { Align = Alignment.Start, SideOffset = 4 }).Child(menu.Popup(popup))));
        }
        return Kit.Section("Menubar",
            "One Tab stop whose arrows move between the menus' titles. While one menu is open, the pointer onto " +
            "another title, or Left and Right inside a menu, switches to it at once.",
            bar.Root(Div().Flex().Gap(2).P(4).Rounded(8).Bg(static t => t.Background).Children(
                Entry("File", ("New", "⌘N"), ("Open…", "⌘O"), ("-", null), ("Save", "⌘S"), ("Save As…", "⇧⌘S")),
                Entry("Edit", ("Undo", "⌘Z"), ("Redo", "⇧⌘Z"), ("-", null), ("Find…", "⌘F")),
                Entry("View", ("Zoom In", "⌘+"), ("Zoom Out", "⌘−"), ("-", null), ("Full Screen", "⌃⌘F")),
                Entry("Help", ("Search", null), ("Keyboard Shortcuts", null)))));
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
            item.Root(Div().Child(item.Trigger(Div().Px(12).H(32).Flex().ItemsCenter().Gap(6).Rounded(6).TextSm().Cursor(CursorStyle.Pointer)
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
                    nav.Item().Root(Div().Child(nav.Link(Div().Px(12).H(32).Flex().ItemsCenter().Rounded(6).TextSm().Cursor(CursorStyle.Pointer)
                        .Hover(static s => s.Bg(static t => t.SurfaceRaised)).Child(Text("Blog")), _ => Say(app, "Go to Blog")))))),
                nav.Portal(() => nav.Positioner(Div(), new() { SideOffset = 6, Align = Alignment.Start }).Child(
                    nav.Popup(Kit.Surface(Div()).P(0).OverflowHidden()
                        .Transition(StyleProps.Width | StyleProps.Height, 200, Easing.EaseOut)
                        .Child(nav.Viewport(Div()))))))));
    }
}
