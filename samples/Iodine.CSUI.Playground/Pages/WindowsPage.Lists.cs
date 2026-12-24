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
        return Kit.Section("Selector bars, expanders, lists and tables",
            "A selector bar alone is a radio group: one Tab stop, the arrows choosing. A selected row has a line in the accent " +
            "color at its start. Press Title or Time to sort the table.",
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
                    Win.Table(rows, [
                        new WinColumn<Song>("Title", static x => Text(x.Title).Flex1().MinW(0).Truncate(), 100, "title", Fills: true),
                        new WinColumn<Song>("Time", static x => Text(t => t.Append(x.Seconds / 60).Append(':').Append(x.Seconds % 60, "00")), 60, "time"),
                    ], picked, sort, "Songs by time").W(280).H(212)))));
    }
}
