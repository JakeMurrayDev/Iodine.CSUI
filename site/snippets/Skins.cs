using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Skins;

enum Span { Day, Week, Month }

sealed record Song(int Id, string Title, string Artist, int Seconds);

static class Skins_
{
    static void Save() { }

    static void Close() { }

    static void Play(int id) { }

    static void App(IRenderHost host, Signal<string> name, Signal<bool> remember, Signal<Span> span)
    {
        #region mac-app
        Mac.UseThemes();                                       // AppKit's light and dark, following the OS
        SignalWindow.Mount(host, () => Mac.Root(Div().FlexCol().Gap(12).P(20).Children(
            Mac.TextField(name, "Name"),
            Mac.Checkbox("Remember me", remember),
            Mac.Segmented(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month")]),
            Div().FlexRow().Gap(8).Children(
                Mac.Button("Cancel", MacButtonRole.Cancel).OnClick(_ => Close()),   // Escape
                Mac.Button("Save", MacButtonRole.Default).OnClick(_ => Save())))));  // Return
        #endregion
    }

    static Node Songs(Signal<Song[]> songs)
    {
        #region mac-table
        var rows = new ListCollection<Song, int>(() => songs.Value, s => s.Id, s => s.Title);
        var sort = Signal<SortDescriptor?>(null);              // the app sorts its rows by it
        return Mac.Table(rows, [
            new MacColumn<Song>("Title", s => Text(s.Title), 180, SortId: "title"),
            new MacColumn<Song>("Artist", s => Text(s.Artist), 140, SortId: "artist"),
            new MacColumn<Song>("Time", s => Text(s.Seconds), 60),
        ], sort: sort, label: "Songs", onAction: Play);
        #endregion
    }

    static Node Pane(ListBox<string> box, Func<IReadOnlyList<string>> files)
    {
        #region mac-list-pane
        return Mac.List(box, files, static f => f, static row => Text(() => row.Item), new MacListOptions
        {
            Label = "Files", Fills = true, Empty = static () => Text("Drop a file here"),
        });
        #endregion
    }

    static Node Menus(Signal<bool> bold, Signal<string> city)
    {
        #region mac-menus
        string[] sizes = ["Small", "Medium", "Large"];
        var size = new SelectionModel<string>();
        string[] cities = ["Berlin", "Lisbon", "Osaka"];
        string[] edit = ["Cut", "Copy", "Bold", "Share"];
        var menu = new Menu<string>(new ListCollection<string, string>(() => edit, e => e, e => e));
        var sharing = new ListCollection<string, string>(() => ["Mail", "Messages"], m => m, m => m);
        var share = new Menu<string>(sharing) { Parent = menu };
        return Div().FlexRow().Gap(8).Children(
            Mac.PopUpButton(new ListCollection<string, string>(() => sizes, t => t, t => t), size),
            Mac.PullDownButton("Edit", menu, () => [
                Mac.MenuItem(menu, "Cut", "secondary-x"),           // ⌘X on a Mac
                Mac.MenuItem(menu, "Copy", "secondary-c"),
                Mac.MenuSeparator(menu),
                Mac.MenuCheckboxItem(menu, "Bold", bold, "secondary-b"),
                Mac.Submenu(menu, "Share", share, () => [
                    Mac.MenuItem(share, "Mail"), Mac.MenuItem(share, "Messages")]),
            ]),
            Mac.ComboBox(new ListCollection<string, string>(() => cities, c => c, c => c), city, "City"));
        #endregion
    }

    static void Accent()
    {
        #region mac-accent
        Mac.UseThemes();                         // follows the accent chosen in System Settings
        Mac.UseThemes(MacAccent.Green);          // or one of AppKit's eight, with its own shades
        var sidebar = ProvideTheme(() => Mac.ThemeFor(MacAccent.Graphite, dark: true), () => Div());
        #endregion
    }

    static Node About(Action<string> delete)
    {
        #region mac-alert-about
        var deleting = Signal<string?>(null);                       // the file to ask about
        return Div().Children(
            Mac.Button("Delete…").OnClick(_ => deleting.Value = "Report.pdf"),
            Mac.Alert(deleting, file => $"Delete “{file}”?", _ => "You can’t undo this.",
            [
                new MacAlertButton<string>("Delete", MacButtonRole.Destructive, delete),
                new MacAlertButton<string>("Cancel", MacButtonRole.Cancel),
            ]));
        #endregion
    }

    static Node Popups(Signal<bool> replacing)
    {
        #region mac-popups
        return Div().FlexRow().Gap(8).Children(
            Mac.Tooltip(Mac.Button("Info"), "Shows the file's details"),
            Mac.Popover(Mac.Button("Rename…"), () => Mac.TextField(Signal("Untitled"))),
            Mac.Alert(replacing, "Replace “Notes.txt”?", "A file with that name already exists.", [
                new MacAlertButton("Replace", MacButtonRole.Default, () => Save()),
                new MacAlertButton("Cancel", MacButtonRole.Cancel),
            ]));
        #endregion
    }
}
