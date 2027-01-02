using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class LinuxPage
{
    enum Span { Day, Week, Month, Year }

    enum Pane { General, Appearance, Advanced }

    sealed record Song(int Id, string Title, string Artist, int Seconds);

    static readonly Song[] Songs =
    [
        new(1, "Blue in Green", "Miles Davis", 337), new(2, "Naima", "John Coltrane", 261),
        new(3, "Peace Piece", "Bill Evans", 402), new(4, "Moanin'", "Art Blakey", 575),
        new(5, "Goodbye Pork Pie Hat", "Charles Mingus", 344), new(6, "Footprints", "Wayne Shorter", 449),
        new(7, "Cantaloupe Island", "Herbie Hancock", 330), new(8, "Round Midnight", "Thelonious Monk", 191),
    ];

    static Node RowsSection()
    {
        var name = Signal("Ada Lovelace");
        var night = Signal(true);
        var details = Signal(false);
        var presses = Signal(0);
        return Kit.Section("Boxed lists",
            "Rows of a settings page. A click anywhere on the switch's row turns it over, and one anywhere on the entry's row " +
            "puts the caret in it. The last row shows others under itself.",
            Both(() => Div().W(420).FlexCol().Child(Adw.PreferencesGroup("Account", "Shown to people you share with.",
                Adw.EntryRow("Display name", name),
                Adw.SwitchRow("Night light", night, "Warmer colors after sunset"),
                Adw.ActionRow("Storage", "12 GB of 50 GB used", Text(t => t.Append(presses.Value)).TextColor(static t => t.TextMuted), () => presses.Value++, s_open),
                Adw.ActionRow("Disabled", pressed: static () => { }, disabled: static () => true),
                Adw.ExpanderRow("Advanced", () =>
                [
                    Adw.SwitchRow("Keep history", details),
                    Adw.ActionRow("Version", end: Text("1.0")),
                ], "Two more rows")))));
    }

    static Node ListsSection()
    {
        var span = Signal(Span.Week);
        var pane = Signal(Pane.General);
        var sort = Signal<SortDescriptor?>(null);
        var sorted = Memo<IReadOnlyList<Song>>(() => sort.Value switch
        {
            { Column: "title" } s => s.Direction == SortDirection.Ascending
                ? Songs.OrderBy(x => x.Title).ToArray() : Songs.OrderByDescending(x => x.Title).ToArray(),
            { Column: "time" } s => s.Direction == SortDirection.Ascending
                ? Songs.OrderBy(x => x.Seconds).ToArray() : Songs.OrderByDescending(x => x.Seconds).ToArray(),
            _ => Songs,
        });
        var songs = new ListCollection<Song, int>(() => Songs, static x => x.Id, static x => x.Title);
        var rows = new ListCollection<Song, int>(() => sorted.Value, static x => x.Id, static x => x.Title);
        var choice = new SelectionModel<int>(SelectionMode.Single);
        var picked = new SelectionModel<int>(SelectionMode.Multiple);
        return Kit.Section("Toggle groups, view switchers, lists and column views",
            "A toggle group is a radio group: one Tab stop, the arrows choosing. A view switcher shows a page for each of its " +
            "toggles. Press Title or Time to sort the column view. The last list fills its pane: a double click or Enter takes a " +
            "song out, and the list says so once none are left.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Adw.ToggleGroup(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month"), (Span.Year, "Year")], "Span"),
                Adw.ViewSwitcher(pane, [
                    (Pane.General, "General", s_home, static () => Text("General settings go here.")),
                    (Pane.Appearance, "Appearance", s_edit, static () => Text("Light, dark, or as the system.")),
                    (Pane.Advanced, "Advanced", null, static () => Text("Only if you know what you are doing.")),
                ]).W(440),
                Row(
                    Adw.ListView(songs, static x => Text(x.Title).Flex1().MinW(0).Truncate(), choice, "Songs").W(160).H(212),
                    Adw.ColumnView(rows, [
                        new AdwColumn<Song>("Title", static x => Text(x.Title).Flex1().MinW(0).Truncate(), 100, "title", Fills: true),
                        new AdwColumn<Song>("Time", static x => Text(t => t.Append(x.Seconds / 60).Append(':').Append(x.Seconds % 60, "00")), 70, "time"),
                    ], picked, sort, "Songs by time").W(280).H(212)),
                Div().FlexRow().W(440).H(200).Border(1).BorderColor(static t => t.Border).Children(
                    Div().W(140).P(12).BorderR(1).BorderColor(static t => t.Border).Child(Text("Up next")),
                    Queue()))));
    }

    static Node Queue()
    {
        var queue = Signal<IReadOnlyList<Song>>(Songs);
        var songs = new ListCollection<Song, int>(() => queue.Value, static x => x.Id, static x => x.Title);
        var list = new ListBox<int>(songs) { SelectOnRemoval = true, OnAction = id => queue.Value = [.. queue.Peek().Where(x => x.Id != id)] };
        return Adw.ListView(list, songs, static x => Text(x.Title).Flex1().MinW(0).Truncate(),
            new AdwListOptions { Label = "Up next", Fills = true, Empty = static () => Text("Nothing is up next") });
    }
}
