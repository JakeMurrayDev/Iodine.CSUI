using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class DragDropPage
{
    sealed record Card(int Id, string Title);
    sealed record Chore(int Id, string Title);
    sealed record Fruit(string Name, string Emoji, bool Red);
    sealed record Tool(string Name, string Emoji);
    sealed record Arrival(int Id, string Kind, string Title, string Detail);
    sealed record Outgoing(string Title, string Detail, DragData Data);
    sealed record Sample(string Title);

    public static Node Build(PlaygroundApp app) => Kit.Page("Drag and drop",
        "A press on a draggable node that moves 4 px picks up its payload, a value of a type of your own. The innermost " +
        "node under the pointer that takes that type, and accepts this value, is in DragOver, and letting go drops it " +
        "there. Esc cancels. Drags also come in from other apps, and go out to them.",
        Board(), Reorder(), Types(), FromApps(), ToApps(), Previews());

    // ---------------------------------------------------------------- a board

    static Node Board()
    {
        string[] names = ["To do", "Doing", "Done"];
        var columns = new Signal<IReadOnlyList<Card>>[3];
        int next = 0;
        string[] starts = ["Sketch the settings page", "Write release notes", "Profile startup", "Review the grid PR", "Fix the focus ring"];
        for (int c = 0; c < 3; c++)
        {
            columns[c] = Signal<IReadOnlyList<Card>>([]);
        }

        for (int i = 0; i < starts.Length; i++)
        {
            columns[i % 3].Value = [.. columns[i % 3].Peek(), new Card(next++, starts[i])];
        }

        void Move(Card card, int to)
        {
            using var _ = BatchScope();
            for (int c = 0; c < 3; c++)
            {
                columns[c].Value = columns[c].Peek().Where(x => x.Id != card.Id).ToArray();
            }

            columns[to].Value = [.. columns[to].Peek(), card];
        }

        void Add(int to, string title)
        {
            title = title.Trim().Split('\n')[0];
            if (title.Length > 60)
            {
                title = title[..60] + "…";
            }

            if (title.Length > 0)
            {
                columns[to].Value = [.. columns[to].Peek(), new Card(next++, title)];
            }
        }

        Node CardView(Card card) =>
            Div().Px(10).Py(8).Rounded(8).Border(1).Cursor(CursorStyle.Grab).TextSm()
                .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
                .Hover(static s => s.BorderColor(static t => t.BorderStrong))
                .Draggable(() => card, static c => Lifted(c.Title, 220))
                .DragOut(static (Card c) => DragData.Text(c.Title))
                .Role(Role.ListItem)
                .Child(Text(card.Title));

        Node Column(int n) =>
            Div().Flex1().FlexCol().Gap(8).P(10).MinH(220).Rounded(10).Border(2).Role(Role.List).Label(names[n])
                .Bg(static t => t.Background).BorderColor(static t => t.Border)
                .OnDrop<Card>((card, at) => Move(card, n), accept: card => !columns[n].Peek().Contains(card))
                .OnDrop<DroppedText>((text, at) => Add(n, text.Text))
                .OnDrop<DroppedFile>((file, at) => Add(n, Path.GetFileName(file.Path)))
                .DragOver(Lit)
                .Child(Text(t => t.Append($"{names[n]} · {columns[n].Value.Count}")).TextXs().SemiBold().TextColor(static t => t.TextMuted))
                .For(columns[n], CardView);

        return Kit.Section("A board",
            "Drag cards between columns. A column doesn't take a card it already holds, so the card's own column never " +
            "lights up. Text or files dropped on a column from another app become cards, and a card dragged out of the " +
            "window carries its title to any app that takes text.",
            Div().Flex().Gap(12).Children(Column(0), Column(1), Column(2)));
    }

    // ---------------------------------------------------------------- reordering a list

    static Node Reorder()
    {
        string[] titles = ["Make coffee", "Read the news", "Answer email", "Write the report", "Lunch", "Review a pull request", "Go for a walk"];
        Chore[] start = titles.Select(static (t, i) => new Chore(i, t)).ToArray();
        var chores = Signal<IReadOnlyList<Chore>>(start);

        // The row dropped on gives up its place: the moved row lands after it going down, before it going up.
        void Move(Chore moved, Chore onto)
        {
            var list = chores.Peek().ToList();
            int from = list.IndexOf(moved), to = list.IndexOf(onto);
            if (from < 0 || to < 0 || from == to)
            {
                return;
            }

            list.RemoveAt(from);
            list.Insert(to, moved);
            chores.Value = list.ToArray();
        }

        Node Row(Chore chore) =>
            Div().Flex().ItemsCenter().Gap(10).Px(10).Py(8).Rounded(6).Border(1).TextSm().Cursor(CursorStyle.Grab)
                .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
                .Hover(static s => s.BorderColor(static t => t.BorderStrong))
                .Draggable(() => chore, static c => Lifted(c.Title, 280))
                .OnDrop<Chore>((moved, at) => Move(moved, chore), accept: moved => moved != chore)
                .DragOver(Lit)
                .Role(Role.ListItem)
                .Children(Text("⠿").TextColor(static t => t.TextMuted), Text(chore.Title));

        return Kit.Section("Reordering a list",
            "Each row is both something to drag and somewhere to drop: drop a row on another and it takes that row's " +
            "place. The list is a keyed For, so the rows' nodes move; none is built again.",
            Kit.Split(
                Div().FlexCol().Gap(6).W(320).Role(Role.List).Label("Today").For(chores, Row),
                Kit.Column(
                    Kit.Heading("AS THE APP HOLDS IT"),
                    Text(() => string.Join("\n", chores.Value.Select(static (c, i) => $"{i + 1}. {c.Title}"))).TextSm().FontMono().Leading(1.6f),
                    Kit.Row(Kit.Button("Put back", () => chores.Value = start)))));
    }

    // ---------------------------------------------------------------- types, filters and nesting

    static Node Types()
    {
        Fruit[] fruits = [new("Apple", "🍎", true), new("Banana", "🍌", false), new("Cherry", "🍒", true), new("Lemon", "🍋", false)];
        Tool[] tools = [new("Hammer", "🔨"), new("Wrench", "🔧")];
        var last = Signal("Nothing dropped yet.");
        var basket = Signal(0);
        var bowl = Signal(0);
        var toolbox = Signal(0);
        var anything = Signal(0);

        void Dropped(Signal<int> count, string what, string where, Point at)
        {
            count.Value = count.Peek() + 1;
            last.Value = $"{what} into {where}, let go at {at.X:0}, {at.Y:0}";
        }

        Node Bin(string title, Signal<int> count, string note) =>
            Div().FlexCol().Gap(6).P(12).MinH(120).Rounded(10).Border(2)
                .Bg(static t => t.Background).BorderColor(static t => t.Border)
                .DragOver(Lit)
                .Children(
                    Text(t => t.Append($"{title} · {count.Value}")).TextSm().SemiBold(),
                    Kit.Note(note));

        return Kit.Section("Types, filters and nesting",
            "A payload is a value of any class, and a target takes the types it names. Fruit and tools are two types: " +
            "the toolbox never lights for fruit. The red bowl sits inside the basket and accepts red fruit only, so a " +
            "banana over the bowl lights the basket around it instead: the innermost target that takes the drop wins.",
            Kit.Column(
                Kit.Row([.. fruits.Select(static f => Chip(f.Emoji + " " + f.Name).Draggable(() => f, static x => Lifted(x.Emoji + " " + x.Name, 0))),
                         .. tools.Select(static t => Chip(t.Emoji + " " + t.Name).Draggable(() => t, static x => Lifted(x.Emoji + " " + x.Name, 0)))]),
                Div().GridCols(3).Gap(12).Children(
                    Bin("Basket", basket, "Takes any fruit.")
                        .OnDrop<Fruit>((f, at) => Dropped(basket, f.Name, "the basket", at))
                        .Child(Bin("Red bowl", bowl, "Takes fruit, and accepts red fruit only.").MinH(70)
                            .OnDrop<Fruit>((f, at) => Dropped(bowl, f.Name, "the red bowl", at), accept: static f => f.Red)),
                    Bin("Toolbox", toolbox, "Takes tools.")
                        .OnDrop<Tool>((t, at) => Dropped(toolbox, t.Name, "the toolbox", at)),
                    Bin("Anything", anything, "Takes fruit and tools: one OnDrop for each type.")
                        .OnDrop<Fruit>((f, at) => Dropped(anything, f.Name, "anything", at))
                        .OnDrop<Tool>((t, at) => Dropped(anything, t.Name, "anything", at))),
                Kit.Row(
                    Text(() => last.Value).TextSm().TextColor(static t => t.TextMuted).Flex1(),
                    Kit.Button("Empty them", () =>
                    {
                        using var _ = BatchScope();
                        basket.Value = bowl.Value = toolbox.Value = anything.Value = 0;
                        last.Value = "Nothing dropped yet.";
                    }))));
    }

    // ---------------------------------------------------------------- from other apps

    static Node FromApps()
    {
        var arrived = Signal<IReadOnlyList<Arrival>>([]);
        int next = 0;

        void Add(string kind, string title, string detail) => arrived.Value = [new Arrival(next++, kind, title, detail), .. arrived.Peek().Take(7)];

        void File_(DroppedFile file)
        {
            string path = file.Path.TrimEnd('/', '\\');
            string detail;
            try
            {
                detail = Directory.Exists(path) ? "a folder" : $"{Size(new FileInfo(path).Length)}";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                detail = "can't be read";
            }
            Add("File", Path.GetFileName(path), detail + " · " + path);
        }

        void Text_(DroppedText text)
        {
            string first = text.Text.Trim().Split('\n')[0];
            if (first.Length > 80)
            {
                first = first[..80] + "…";
            }

            Add("Text", first.Length > 0 ? first : "(white space)", $"{text.Text.Length:N0} characters");
        }

        Node Row(Arrival a) =>
            Div().Flex().ItemsStart().Gap(10).Px(10).Py(6).Rounded(6).Bg(static t => t.SurfaceRaised).Children(
                Kit.Tag(a.Kind),
                Div().FlexCol().Gap(2).Flex1().Children(
                    Text(a.Title).TextSm().Medium(),
                    Text(a.Detail).TextXs().TextColor(static t => t.TextMuted)));

        return Kit.Section("From other apps",
            "Drop files from the Finder, or text selected in any app, on the box. The OS says what a drag holds only as it " +
            "is dropped, so while it is held over the window the box lights for files and text alike.",
            Div().FlexCol().Gap(8).P(14).MinH(160).Rounded(10).Border(2)
                .Bg(static t => t.Background).BorderColor(static t => t.Border)
                .OnDrop<DroppedFile>((file, at) => File_(file))
                .OnDrop<DroppedText>((text, at) => Text_(text))
                .DragOver(Lit)
                .Children(
                    Text(() => arrived.Value.Count == 0 ? "Drop files or text here." : "What arrived, newest first:")
                        .TextSm().TextColor(static t => t.TextMuted),
                    Div().FlexCol().Gap(6).For(arrived, Row)),
            Kit.Row(Kit.Button("Clear", () => arrived.Value = [])));
    }

    static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024):0.#} MB",
    };

    // ---------------------------------------------------------------- to other apps

    static Node ToApps()
    {
        string file = Path.Combine(Path.GetTempPath(), "Iodine Playground", "Notes from the playground.txt");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "Dragged out of the Iodine playground.\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        const string sentence = "Dragged out of the Iodine playground.";
        Outgoing[] items =
        [
            new("A sentence", "Drop it in TextEdit, Notes, or a search box.", DragData.Text(sentence)),
            new(Path.GetFileName(file), "A file: drop it in a Finder window to copy it there. It lives in " + Path.GetDirectoryName(file) + ".", DragData.Files(file)),
        ];

        Node Item(Outgoing o) =>
            Div().Flex().ItemsCenter().Gap(12).Px(12).Py(10).Rounded(8).Border(1).Cursor(CursorStyle.Grab)
                .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
                .Hover(static s => s.BorderColor(static t => t.BorderStrong))
                .Draggable(() => o, static o => Lifted(o.Title, 0))
                .DragOut(static (Outgoing o) => o.Data)
                .Children(
                    Text(o.Data.FilePaths != null ? "📄" : "✏️").TextSize(20),
                    Div().Flex1().MinW(0).FlexCol().Gap(2).Children(
                        Text(o.Title).TextSm().Medium(),
                        Text(o.Detail).TextXs().TextColor(static t => t.TextMuted)));

        return Kit.Section("To other apps",
            "Inside the window these are the app's own drags. Leave the window with the button still held and the OS " +
            "takes over, carrying the text or the file, with the system's icon for it. Drag the file out to the Finder, " +
            "then back onto the box above. (macOS and Windows; on Linux the drag stays in the app.)",
            Div().FlexCol().Gap(8).W(460).Children([.. items.Select(Item)]));
    }

    // ---------------------------------------------------------------- previews

    static Node Previews()
    {
        var opacity = Signal((double)SignalWindow.DragPreviewOpacity);
        Effect(() => SignalWindow.DragPreviewOpacity = (float)opacity.Value);
        var landed = Signal("Drop one here.");

        return Kit.Section("Previews",
            "A preview is a node built when the drag starts, drawn under the pointer where it was grabbed, above " +
            "everything, at the opacity below. It is never hit, and it is freed when the drag ends. A drag without one " +
            "shows only where it would land.",
            Kit.Split(
                Div().Flex().Gap(12).ItemsStart().Children(
                    Div().FlexCol().Gap(8).Children(
                        Chip("No preview").Draggable(static () => new Sample("No preview")),
                        Chip("A plain preview").Draggable(static () => new Sample("A plain preview"), static s => Lifted(s.Title, 0)),
                        Chip("A card for a preview").Draggable(static () => new Sample("A card for a preview"), static s =>
                            Div().W(200).FlexCol().Gap(6).P(12).Rounded(10).ShadowLg().Bg(static t => t.SurfaceRaised)
                                .Border(1).BorderColor(static t => t.Accent).Children(
                                    Div().H(60).Rounded(6).Bg(Gradient.Linear(135, Rgba.Hex(0x6E56CF), Rgba.Hex(0x3E63DD))),
                                    Text(s.Title).TextSm().SemiBold(),
                                    Kit.Note("Built when the drag starts.")))),
                    Div().W(200).MinH(140).P(12).Rounded(10).Border(2).FlexCol().JustifyCenter().ItemsCenter()
                        .Bg(static t => t.Background).BorderColor(static t => t.Border)
                        .OnDrop<Sample>((s, at) => landed.Value = s.Title + " landed.")
                        .DragOver(Lit)
                        .Child(Text(() => landed.Value).TextSm().TextColor(static t => t.TextMuted).TextCenter())),
                Kit.Column(Kit.Slider("Preview opacity", opacity, 0.2, 1, 0.05, "0.00"))));
    }

    // ---------------------------------------------------------------- shared looks

    static void Lit(StyleScope s) => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection);

    static Node Chip(string label) =>
        Div().Flex().ItemsCenter().Px(12).Py(6).Rounded(16).Border(1).TextSm().Cursor(CursorStyle.Grab)
            .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
            .Hover(static s => s.BorderColor(static t => t.BorderStrong))
            .Child(Text(label));

    /// <summary>What follows the pointer: the item lifted off the page, in the accent colour.</summary>
    static Node Lifted(string title, float width)
    {
        var node = Div().Px(10).Py(8).Rounded(8).ShadowLg().Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
            .Child(Text(title).TextSm());
        return width > 0 ? node.W(width) : node;
    }
}
