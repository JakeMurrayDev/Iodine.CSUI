using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>Drags the system carries: cards to other nodes and other apps, files and text from them, and a drag that stays in the app.</summary>
static class DragPage
{
    sealed record Person(string Name);

    static readonly Signal<string> s_last = Signal("Hold a card until it lifts, then drag it");
    static readonly Signal<IReadOnlyList<string>> s_board = Signal<IReadOnlyList<string>>([]);

    public static Node Build() =>
        Div().SizeFull().FlexCol().Gap(16).Px(20).Pb(20).OverflowYScroll().Children(
            Text("Drags").TextSize(28).SemiBold().Heading(),
            Text(static () => s_last.Value).Label("Last"),
            Text("Out, to the boxes below or another app").SemiBold(),
            Div().FlexRow().FlexWrap().Gap(12).Children(
                Name("Ada"), Name("Grace"), Name("Edsger"),
                Card("Report.txt, once wanted").Draggable(static () => "report")
                    .DragOut(static (string _) => DragData.Promise("Report.txt", static path => File.WriteAllText(path, $"Written {DateTime.Now:T}, as the drag was dropped."))),
                Card("Two files").Draggable(static () => "files").DragOut(static (string _) => DragData.Files(Note("One"), Note("Two"))),
                Card("Stays in the app").Draggable(static () => new Person("Someone from here"), static _ => Card("Stays in the app"))),
            Text("In, from above or another app").SemiBold(),
            Div().FlexRow().FlexWrap().Gap(12).Children(
                Box("People", static () => s_board.Value.Count == 0 ? "Drop a person here" : string.Join(", ", s_board.Value))
                    .OnDrop<Person>(static (p, _) => { s_board.Value = [.. s_board.Peek(), p.Name]; s_last.Value = p.Name + " joined the people"; }),
                Box("Files", static () => "Drop files here").OnDrop<DroppedFile>(static (f, _) => s_last.Value = Describe(f.Path)),
                Box("Text", static () => "Drop text here").OnDrop<DroppedText>(static (t, _) => s_last.Value = $"The text \"{t.Text}\"")));

    static Node Name(string name) => Card(name).Draggable(() => new Person(name)).DragOut(static (Person p) => DragData.Text(p.Name));

    static Node Card(string name) =>
        Div().FlexRow().FlexNone().ItemsCenter().H(56).Px(16).Rounded(12).Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
            .Cursor(CursorStyle.Grab).PointerEffect(PointerEffect.Lift).Label(name).Child(Text(name).SemiBold());

    static Node Box(string name, Func<string> says) =>
        Div().FlexCol().FlexNone().Gap(6).W(220).H(120).P(14).Rounded(12).Border(2).BorderColor(static t => t.Border).Label(name)
            .DragOver(static s => s.BorderColor(static t => t.Accent))
            .Children(Text(name).SemiBold(), Text(says));

    /// <summary>A small file of the sample's own, written where it can be dragged from.</summary>
    static string Note(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), name + ".txt");
        File.WriteAllText(path, "This is note " + name + ".");
        return path;
    }

    static string Describe(string path) =>
        Directory.Exists(path) ? $"The folder {Path.GetFileName(path)}" : $"The file {Path.GetFileName(path)}, {new FileInfo(path).Length} bytes";
}
