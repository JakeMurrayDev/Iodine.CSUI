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
