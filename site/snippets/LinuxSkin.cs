using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.LinuxSkin;

enum Span { Day, Week, Month }

sealed record Song(int Id, string Title, string Artist, int Seconds);

sealed record Place(string Id, string Title, SvgDocument? Icon = null);

static class LinuxSkin_
{
    static void Save() { }

    static void Close() { }

    static void Play(int id) { }

    static void App(IRenderHost host, Signal<string> name, Signal<bool> remember, Signal<Span> span)
    {
        #region adw-app
        Adw.UseThemes();                        // GNOME's light and dark, and the person's accent
        SignalWindow.Mount(host, () => Adw.Root(Div().FlexCol().Gap(12).P(24).Children(
            Adw.PreferencesGroup("Account", null,
                Adw.EntryRow("Name", name),
                Adw.SwitchRow("Remember me", remember)),
            Adw.ToggleGroup(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
            Div().FlexRow().Gap(8).Children(
                Adw.Button("Cancel").OnClick(_ => Close()),
                Adw.Button("Save", AdwButtonStyle.Suggested).OnClick(_ => Save())))));
        #endregion
    }

    static Node Rows(Signal<string> name, Signal<bool> night, Signal<bool> history, Action storage)
    {
        #region adw-rows
        return Adw.PreferencesGroup("Account", "Shown to people you share with.",
            Adw.EntryRow("Display name", name),
            Adw.SwitchRow("Night light", night, "Warmer colors after sunset"),
            Adw.ActionRow("Storage", "12 GB of 50 GB used", pressed: storage),
            Adw.ExpanderRow("Advanced", () => [
                Adw.SwitchRow("Keep history", history),
                Adw.ActionRow("Version", end: Text("1.0")),
            ]));
        #endregion
    }

    static Node Songs(Signal<Song[]> songs)
    {
        #region adw-columns
        var rows = new ListCollection<Song, int>(() => songs.Value, s => s.Id, s => s.Title);
        var sort = Signal<SortDescriptor?>(null);              // the app sorts its rows by it
        return Adw.ColumnView(rows, [
            new AdwColumn<Song>("Title", s => Text(s.Title), 180, "title"),
            new AdwColumn<Song>("Artist", s => Text(s.Artist), 140, "artist"),
            new AdwColumn<Song>("Time", s => Text(s.Seconds), 60),
        ], sort: sort, label: "Songs", onAction: Play);
        #endregion
    }

    static Node Menus(Signal<bool> bold, Signal<string> city)
    {
        #region adw-menus
        string[] sizes = ["Small", "Medium", "Large"];
        var size = new SelectionModel<string>();
        string[] cities = ["Berlin", "Lisbon", "Osaka"];
        string[] edit = ["Cut", "Copy", "Bold", "Share"];
        var menu = new Menu<string>(new ListCollection<string, string>(() => edit, e => e, e => e));
        var sharing = new ListCollection<string, string>(() => ["Mail", "Chat"], m => m, m => m);
        var share = new Menu<string>(sharing) { Parent = menu };
        return Div().FlexRow().Gap(8).Children(
            Adw.DropDown(new ListCollection<string, string>(() => sizes, t => t, t => t), size),
            Adw.MenuButton("Edit", menu, () => [
                Adw.MenuItem(menu, "Cut", "secondary-x"),           // Ctrl+X on Linux
                Adw.MenuItem(menu, "Copy", "secondary-c"),
                Adw.MenuSeparator(menu),
                Adw.MenuCheckItem(menu, "Bold", bold, "secondary-b"),
                Adw.MenuSubmenu(menu, "Share", share, () => [
                    Adw.MenuItem(share, "Mail"), Adw.MenuItem(share, "Chat")]),
            ]),
            Adw.SuggestionEntry(
                new ListCollection<string, string>(() => cities, c => c, c => c), city, "City"));
        #endregion
    }

    static void Accent()
    {
        #region adw-accent
        Adw.UseThemes();                         // follows the accent picked in the desktop's settings
        Adw.UseThemes(AdwAccent.Green);          // or one of GNOME's nine, whatever is picked there
        var sidebar = ProvideTheme(() => Adw.ThemeFor(AdwAccent.Purple, dark: true), () => Div());
        #endregion
    }

    static Node About(Action<string> delete)
    {
        #region adw-alert-about
        var deleting = Signal<string?>(null);                       // the file to ask about
        return Div().Children(
            Adw.Button("Delete…").OnClick(_ => deleting.Value = "Report.pdf"),
            Adw.AlertDialog(deleting, file => $"Delete “{file}”?", _ => "You can’t undo this.",
            [
                new AdwResponse<string>("Cancel"),                  // the first is also Escape's
                new AdwResponse<string>("Delete", delete, AdwButtonStyle.Destructive),
            ]));
        #endregion
    }

    static Node Popups(Signal<bool> replacing, Signal<bool> metered)
    {
        #region adw-popups
        return Div().FlexCol().Gap(8).Children(
            Adw.Banner(metered, "Updates wait: the connection is metered", "Update anyway"),
            Adw.Tooltip(Adw.Button("Info"), "Shows the file's details"),
            Adw.Popover(Adw.Button("Rename…"), () => Adw.Entry(Signal("Untitled"), label: "Name")),
            Adw.AlertDialog(replacing, "Replace “Notes.txt”?", "A file with that name already exists.", [
                new AdwResponse("Cancel"),                          // the first is also Escape's
                new AdwResponse("Replace", () => Save(), AdwButtonStyle.Destructive, IsDefault: true),
            ]));
        #endregion
    }

    static Node Shell(PlatformWindow window, Place[] all, Func<Node> page)
    {
        #region adw-window
        var places = new ListCollection<Place, string>(() => all, p => p.Id, p => p.Title);
        var chosen = new SelectionModel<string>();
        return Adw.Root(Adw.NavigationSplitView(
            Div().Flex1().MinH(0).FlexCol().Children(
                Adw.HeaderBar(null, () => "Notes"),                 // no window, so no buttons
                Adw.Sidebar(places, chosen, p => p.Icon, label: "Places")),
            Div().Flex1().MinH(0).FlexCol().Children(
                Adw.HeaderBar(window, () => "Inbox"),               // for one with TitleBarStyle.Hidden
                page())));
        #endregion
    }
}
