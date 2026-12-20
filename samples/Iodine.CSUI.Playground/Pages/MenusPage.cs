using Iodine.CSUI;
using Iodine.Headless.CSUI.Components;

using ToastOptions = Iodine.Headless.CSUI.ToastOptions;
using Menu = Iodine.Headless.CSUI.Components.Menu<string>;
using ContextMenu = Iodine.Headless.CSUI.Components.ContextMenu<string>;
using ZoomGroup = Iodine.Headless.CSUI.Components.MenuRadioGroup<string, int>;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class MenusPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Menus",
        "Menu, Context Menu, Menubar and Navigation Menu, drawn in the window (the OS's own menus are on the Native " +
        "shell page). Their items come from data by key. The highlighted item holds focus: the arrows, typing a " +
        "label's first letters and the pointer all move it.",
        Menus(), Contexts(), Bars(), Navigation());

    sealed record Entry(string Key, string Label, string? Keys = null);

    static ListCollection<Entry, string> Entries(Func<Entry, bool>? disabled, params Entry[] entries) =>
        new(() => entries, static e => e.Key, static e => e.Label, disabled);

    static string LabelOf(ListCollection<Entry, string> entries, string key) => entries.TextAt(entries.IndexOf(key)) ?? key;

    static Node Row(string label, string? keys = null) =>
        Kit.Item(Div()).Flex().ItemsCenter().Gap(16).Children(
            Text(label).Flex1(),
            keys is null ? Div().Hidden(true) : Text(keys).TextXs().Opacity(0.6f));

    static Node Line() => Div().H(1).My(4).Bg(static t => t.Border);

    static Node Panel(params ReadOnlySpan<Node> items) =>
        Kit.Surface(Div()).W(220).Children(items)
            .Opacity(static () => (Menu.Current?.Status ?? ContextMenu.Current!.Status) is TransitionStatus.None ? 1 : 0)
            .Transition(StyleProps.Opacity, 100);

    static ToastOptions Chosen(string what) => new() { Title = what, Description = "Chosen from a menu." };

    static Node Menus()
    {
        var toasts = Toast.Manager!;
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

        Node Share()
        {
            var trigger = Menu.Item(Row("Share", "›"), "share");
            return Menu.Root(shareTo, () => Div().FlexCol().Children(
                Menu.Trigger(trigger),
                Menu.Popover(static () => Panel(
                    Menu.Item(Row("Email"), "email"),
                    Menu.Item(Row("Messages"), "messages"),
                    Menu.Item(Row("Copy link"), "link")))),
                parent: Menu.Current, onAction: (k, _) => toasts.Add(Chosen("Share › " + LabelOf(shareTo, k))));
        }

        static Node Size(int z) => ZoomGroup.Item(Kit.Item(Div()).Flex().Gap(8).Children(
            Menu.Indicator(Div().W(12), () => ZoomGroup.Current!.IsChosen(z), static () => Text("•")),
            Text($"{z}%")), $"zoom{z}", z);
        static Node Check(string key, string label, Signal<bool> value) => Menu.CheckboxItem(Kit.Item(Div()).Flex().Gap(8).Children(
            Menu.Indicator(Div().W(12), () => value.Value, static () => Text("✓")), Text(label)), key, value);

        return Kit.Section("Menu",
            "It opens as the button goes down: hold, move to an item and let go to choose it in one gesture. Down on " +
            "the trigger opens it on its first item, Up on its last. Check and radio items stay open as they change. " +
            "Share opens a submenu beside its item; the pointer can cross the corner toward it. The items come from " +
            "data by key; Paste, disabled, is passed by.",
            Kit.Split(
                Kit.Rebuild(() => hover.Value, h => Menu.Root(edit, () => Div().Children(
                    Menu.Trigger(Kit.ButtonBox(Div()).SelfStart().Children(Text("Edit"), Text("▾").TextXs()), openOnHover: h),
                    Menu.Popover(() => Panel(
                        Menu.Item(Row("Cut", Kit.Keys("secondary-x")), "cut"),
                        Menu.Item(Row("Copy", Kit.Keys("secondary-c")), "copy"),
                        Menu.Item(Row("Paste", Kit.Keys("secondary-v")), "paste"),
                        Menu.Separator(Line()),
                        Check("wrap", "Word wrap", wrap),
                        Check("ruler", "Show ruler", ruler),
                        Menu.Separator(Line()),
                        Menu.Group(Menu.RadioGroup(zoom, () => Div().FlexCol().Children(sizes.Select(Size).ToArray()))),
                        Menu.Separator(Line()),
                        Share()), new() { SideOffset = 6, Align = Alignment.Start })),
                    onAction: (k, _) => toasts.Add(Chosen(LabelOf(edit, k))))),
                Kit.Column(
                    Kit.Switch("Paste disabled", clipboardEmpty),
                    Kit.Switch("Open on hover", hover),
                    Text(() => $"wrap = {(wrap.Value ? "on" : "off")}, ruler = {(ruler.Value ? "on" : "off")}, zoom = {zoom.Value}%").TextSm().FontMono())));
    }

    static Node Contexts()
    {
        var board = Entries(null, new("new", "New card", Kit.Keys("secondary-n")), new("paste", "Paste"), new("all", "Select all", Kit.Keys("secondary-a")));
        var last = Signal("Right-click, press and hold with a finger, or focus the area and press Shift+F10.");
        return Kit.Section("Context Menu",
            "Opens at the pointer as the secondary button goes down (on macOS; as it comes up on Windows). Let go over " +
            "an item to choose it in one gesture.",
            ContextMenu.Root(board, () => Div().Children(
                ContextMenu.Trigger(Div().H(160).Rounded(10).Border(2).Flex().ItemsCenter().JustifyCenter().Focusable()
                    .BorderColor(static t => t.Border).Bg(static t => t.Background).Label("Board")
                    .When(NodeStates.Open, static s => s.BorderColor(static t => t.Accent))
                    .Child(Text(last).TextSm().TextColor(static t => t.TextMuted))),
                ContextMenu.Popover(static () => Panel(
                    ContextMenu.Item(Row("New card", Kit.Keys("secondary-n")), "new"),
                    ContextMenu.Item(Row("Paste"), "paste"),
                    ContextMenu.Separator(Line()),
                    ContextMenu.Item(Row("Select all", Kit.Keys("secondary-a")), "all")))),
                onAction: (k, _) => last.Value = LabelOf(board, k) + " chosen."));
    }

    static Node Bars()
    {
        var toasts = Toast.Manager!;
        Node Title(string title, params (string Label, string? Keys)[] items)
        {
            var entries = Entries(null, items.Where(static i => i.Label != "-").Select(static i => new Entry(i.Label, i.Label, i.Keys)).ToArray());
            return Menu.Root(entries, () => Div().Children(
                Menu.Trigger(Div().Px(10).MinH(28).Flex().ItemsCenter().Rounded(5).TextSm().Cursor(CursorStyle.Pointer)
                    .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                    .When(NodeStates.Open, static s => s.Bg(static t => t.Selection))
                    .Child(Text(title))),
                Menu.Popover(() => Kit.Surface(Div()).W(220).Children(items.Select(i => i.Label == "-" ? Menu.Separator(Line())
                    : Menu.Item(Row(i.Label, i.Keys), i.Label)).ToArray()), new() { Align = Alignment.Start, SideOffset = 4 })),
                bar: Menubar.Current, onAction: (k, _) => toasts.Add(Chosen($"{title} › {k}")));
        }
        return Kit.Section("Menubar",
            "One Tab stop whose arrows move between the menus' titles. While one menu is open, the pointer onto " +
            "another title, or Left and Right inside a menu, switches to it at once.",
            Menubar.Root(() => Div().Flex().Gap(2).P(4).Rounded(8).Bg(static t => t.Background).Children(
                Title("File", ("New", Kit.Keys("secondary-n")), ("Open…", Kit.Keys("secondary-o")), ("-", null), ("Save", Kit.Keys("secondary-s")), ("Save As…", Kit.Keys("secondary-shift-s"))),
                Title("Edit", ("Undo", Kit.Keys("secondary-z")), ("Redo", Kit.Keys("secondary-shift-z")), ("-", null), ("Find…", Kit.Keys("secondary-f"))),
                Title("View", ("Zoom In", Kit.Keys("secondary-=")), ("Zoom Out", Kit.Keys("secondary--")), ("-", null), ("Full Screen", Kit.Keys(OperatingSystem.IsMacOS() ? "ctrl-secondary-f" : "f11"))),
                Title("Help", ("Search", null), ("Keyboard Shortcuts", null)))));
    }

    static Node Navigation()
    {
        var toasts = Toast.Manager!;
        Node Link(string text, string hint) =>
            NavigationMenu.Link(Div().FlexCol().Gap(2).Px(10).Py(8).Rounded(6).Cursor(CursorStyle.Pointer)
                    .Hover(static s => s.Bg(static t => t.Background))
                    .Children(Text(text).TextSm().SemiBold(), Text(hint).TextXs().TextColor(static t => t.TextMuted)),
                _ => toasts.Add(Chosen("Go to " + text)), closeOnClick: true);
        Node Products() => Div().P(8).W(420).GridCols(2).Gap(4).Children(
            Link("Phones", "Every model, compared"), Link("Laptops", "For work and play"),
            Link("Tablets", "Draw, read, watch"), Link("Watches", "Health on your wrist"));
        Node Docs() => Div().P(8).W(260).FlexCol().Gap(2).Children(
            Link("Guides", "Start here"), Link("API", "Every type and member"), Link("Changelog", "What's new"));
        static Node Trigger(string text) =>
            Div().Child(NavigationMenuItem.Trigger(Div().Px(12).MinH(32).Flex().ItemsCenter().Gap(6).Rounded(6).TextSm().Cursor(CursorStyle.Pointer)
                .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                .When(NodeStates.Open, static s => s.Bg(static t => t.SurfaceRaised))
                .Children(Text(text), Text("▾").TextXs())));
        return Kit.Section("Navigation Menu",
            "A site's main navigation. Panels open on rest, a click or the arrow keys; once one shows, moving to " +
            "another trigger moves it at once, and the popup's size moves between the panels through a transition.",
            NavigationMenu.Root(() => Div().Children(
                NavigationMenu.List(Div().Flex().Gap(2).P(4).Rounded(8).Bg(static t => t.Background).Children(
                    NavigationMenu.Item(static () => Trigger("Products"), Products),
                    NavigationMenu.Item(static () => Trigger("Docs"), Docs),
                    NavigationMenu.Item(() => Div().Child(NavigationMenu.Link(Div().Px(12).MinH(32).Flex().ItemsCenter().Rounded(6).TextSm().Cursor(CursorStyle.Pointer)
                        .Hover(static s => s.Bg(static t => t.SurfaceRaised)).Child(Text("Blog")), _ => toasts.Add(Chosen("Go to Blog"))))))),
                NavigationMenu.Portal(() => NavigationMenu.Positioner(Div(), new() { SideOffset = 6, Align = Alignment.Start }).Child(
                    NavigationMenu.Popup(Kit.Surface(Div()).P(0).OverflowHidden()
                        .Transition(StyleProps.Width | StyleProps.Height, 200, Easing.EaseOut)
                        .Child(NavigationMenu.Viewport(Div()))))))));
    }
}
