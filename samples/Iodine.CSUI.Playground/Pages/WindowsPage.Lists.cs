using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class WindowsPage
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

    static Node ListsSection()
    {
        var span = Signal(Span.Week);
        var pane = Signal(Pane.General);
        var details = Signal(false);
        var sort = Signal<SortDescriptor?>(null);
        var named = Signal<IReadOnlyList<Song>>(Songs);
        var sorted = Memo<IReadOnlyList<Song>>(() => sort.Value switch
        {
            { Column: "title" } s => s.Direction == SortDirection.Ascending
                ? named.Value.OrderBy(x => x.Title).ToArray() : named.Value.OrderByDescending(x => x.Title).ToArray(),
            { Column: "time" } s => s.Direction == SortDirection.Ascending
                ? named.Value.OrderBy(x => x.Seconds).ToArray() : named.Value.OrderByDescending(x => x.Seconds).ToArray(),
            _ => named.Value,
        });
        var songs = new ListCollection<Song, int>(() => Songs, static x => x.Id, static x => x.Title);
        var rows = new ListCollection<Song, int>(() => sorted.Value, static x => x.Id, static x => x.Title);
        var choice = new SelectionModel<int>(SelectionMode.Single);
        var table = new Table<int>(rows, new SelectionModel<int>(SelectionMode.Multiple), sort);
        return Kit.Section("Selector bars, expanders, lists and tables",
            "A selector bar alone is a radio group: one Tab stop, the arrows choosing. A selected row has a line in the accent " +
            "color at its start. Press Title or Time to sort the table, and its boxes to pick rows. A double click on a title, or " +
            "F2 on its row, edits it; an empty one is refused. The last list fills its pane: a right press on a song has a menu to take it " +
            "out, and the list says so once none are left.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Win.SelectorBar(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month"), (Span.Year, "Year")]),
                Win.SelectorBar(pane, [
                    (Pane.General, "General", static () => Text("General settings go here.")),
                    (Pane.Appearance, "Appearance", static () => Text("Light, dark, or as the system.")),
                    (Pane.Advanced, "Advanced", static () => Text("Only if you know what you are doing.")),
                ]).W(440),
                Win.Expander("Details", () => Div().FlexCol().Gap(6).Children(
                    Text("Shown under the header, on a card of its own."),
                    Win.CheckBox("And as interactive as anything else", details))),
                Row(
                    Win.ListView(songs, static x => Text(x.Title).Flex1().MinW(0).Truncate(), choice, "Songs").W(160).H(212),
                    Win.Table(table, rows, [
                        new WinColumn<Song>("Title", static x => Text(x.Title).Flex1().MinW(0).Truncate(), 100, "title", Fills: true) { Editor = TitleEditor },
                        new WinColumn<Song>("Time", static x => Text(t => t.Append(x.Seconds / 60).Append(':').Append(x.Seconds % 60, "00")), 72, "time")
                            { Align = Alignment.End },
                    ], new WinTableOptions<Song> { Label = "Songs by time", SelectionBoxes = true }).W(300).H(212)),
                Div().FlexRow().W(440).H(170).Border(1).BorderColor(static t => t.Border).Children(
                    Div().W(140).P(12).BorderR(1).BorderColor(static t => t.Border).Child(Text("Up next")),
                    Queue()))));

        static Node Queue()
        {
            var queue = Signal<IReadOnlyList<Song>>(Songs);
            var songs = new ListCollection<Song, int>(() => queue.Value, static x => x.Id, static x => x.Title);
            var list = new ListBox<int>(songs)
            {
                SelectOnRemoval = true,
                RowMenu = id => new NativeMenu("", NativeMenuItem.Run("Remove from Up next", () => queue.Value = [.. queue.Peek().Where(x => x.Id != id)])),
            };
            return Win.ListView(list, songs, static x => Text(x.Title).Flex1().MinW(0).Truncate(),
                new WinListOptions { Label = "Up next", Fills = true, Empty = static () => Text("Nothing is up next") });
        }

        TableCellEditor TitleEditor(Song song)
        {
            var title = Signal(song.Title);
            return new TableCellEditor(Win.TextBox(title, "Title"), () =>
            {
                if (title.Value.Trim().Length == 0)
                {
                    return "A song needs a title";
                }

                named.Value = [.. named.Value.Select(x => x.Id == song.Id ? x with { Title = title.Value.Trim() } : x)];
                return null;
            });
        }
    }
}
