using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static partial class MacPage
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
        return Kit.Section("Segments, tabs, disclosure, lists and tables",
            "A segmented control is a radio group: one Tab stop, the arrows choosing. A selected row is blue while its list " +
            "has focus and gray once focus leaves. Press Title or Time to sort the table. The last list is its pane, without a box " +
            "of its own: a right press on a song has a menu to take it out, and the list says so once none are left.",
            Both(() => Div().FlexCol().Gap(18).Children(
                Row(
                    Mac.Segmented(span, [(Span.Day, "Day"), (Span.Week, "Week"), (Span.Month, "Month"), (Span.Year, "Year")]),
                    Mac.Segmented(span, [(Span.Day, "D"), (Span.Week, "W"), (Span.Month, "M")], MacControlSize.Small)),
                Mac.TabView(pane, [
                    (Pane.General, "General", static () => Text("General settings go here.")),
                    (Pane.Appearance, "Appearance", static () => Text("Light, dark, or as the system.")),
                    (Pane.Advanced, "Advanced", static () => Text("Only if you know what you are doing.")),
                ]).W(420),
                Mac.Disclosure("Details", () => Div().FlexCol().Gap(6).Children(
                    Text("Shown under the title, indented."),
                    Mac.Checkbox("And as interactive as anything else", details))),
                Row(
                    Mac.List(songs, static x => Text(x.Title), choice, "Songs").W(200).H(180),
                    Mac.Table(rows, [
                        new MacColumn<Song>("Title", static x => Text(x.Title), 170, "title"),
                        new MacColumn<Song>("Artist", static x => Text(x.Artist), 140),
                        new MacColumn<Song>("Time", static x => Text(t => t.Append(x.Seconds / 60).Append(':').Append(x.Seconds % 60, "00")), 60, "time"),
                    ], picked, sort, "Songs by time").W(400).H(180)),
                Div().FlexRow().W(420).H(150).Border(1).BorderColor(static t => t.Border).Children(
                    Div().W(140).P(12).BorderR(1).BorderColor(static t => t.Border).Child(Text("Up next")),
                    Queue()))));
    }

    static Node Queue()
    {
        var queue = Signal<IReadOnlyList<Song>>(Songs);
        var songs = new ListCollection<Song, int>(() => queue.Value, static x => x.Id, static x => x.Title);
        var list = new ListBox<int>(songs)
        {
            SelectOnRemoval = true,
            RowMenu = id => new NativeMenu("", NativeMenuItem.Run("Remove from Up Next", () => queue.Value = [.. queue.Peek().Where(x => x.Id != id)])),
        };
        return Mac.List(list, songs, static x => Text(x.Title), new MacListOptions { Label = "Up next", Fills = true, Empty = static () => Text("Nothing is up next") });
    }
}
