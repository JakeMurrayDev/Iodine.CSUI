using System.Text;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class EditingPage
{
    sealed record Contact(int Id, string Name, string Email);

    public static Node Build(PlaygroundApp app) => Kit.Page("Editing",
        "Text fields and areas edit text kept in the same arenas as labels: typing, moving the caret and selecting " +
        $"allocate nothing. Undo with {Kit.Keys("secondary-z")}, redo with {Kit.Keys(OperatingSystem.IsMacOS() ? "secondary-shift-z" : "secondary-y")}; " +
        (OperatingSystem.IsMacOS() ? "⌥ moves by word, ⌘ by line." : "Ctrl moves by word, Home and End by line."),
        Fields(), Filtered(), Options(), Area(), Rich());

    static Node Fields()
    {
        var name = Signal("");
        var email = Signal("");
        var contacts = Signal<IReadOnlyList<Contact>>([new Contact(0, "Ada Lovelace", "ada@example.com")]);
        var length = Signal(0);
        int next = 1;

        void Add()
        {
            if (name.Peek().Trim().Length == 0)
            {
                return;
            }

            contacts.Value = [.. contacts.Peek(), new Contact(next++, name.Peek().Trim(), email.Peek().Trim())];
            name.Value = "";
            email.Value = "";
        }

        bool AddOnEnter(KeyDownEvent key)
        {
            if (key.Key != Key.Enter)
            {
                return false;
            }

            Add();
            return true;
        }

        var note = Kit.Field(TextField(placeholder: "Type anything", changed: chars => length.Value = chars.Length)).W(300);
        return Kit.Section("Fields",
            "Two fields bound both ways to signals, and Enter in either adds a contact. Tab moves between them. The " +
            "third field reports each edit as a span of its own characters, so counting them makes no string.",
            Kit.Split(
                Div().FlexCol().Gap(10).Children(
                    Kit.Labelled("Name", Kit.Field(TextField(name, "Ada Lovelace")).W(300).OnKeyDown(AddOnEnter)),
                    Kit.Labelled("Email", Kit.Field(TextField(email, "ada@example.com")).W(300).OnKeyDown(AddOnEnter)),
                    Text(() => name.Value.Length == 0 ? "Hello, whoever you are." : $"Hello, {name.Value}.").TextSm(),
                    Kit.Labelled("A note (counted from spans)", Div().Flex().ItemsCenter().Gap(10).Children(
                        note,
                        Text(t => t.Append($"{length.Value} characters")).TextSm().TextColor(static t => t.TextMuted)), note)),
                Kit.Column(
                    Kit.Primary("Add contact", Add, () => name.Value.Trim().Length == 0),
                    Div().FlexCol().Gap(4).For(contacts, c => Div().FlexCol().P(8).Rounded(6).Bg(static t => t.Surface).Children(
                        Text(c.Name).TextSm().SemiBold(),
                        Text(c.Email.Length == 0 ? "no email" : c.Email).TextXs().TextColor(static t => t.TextMuted))))));
    }

    static Node Filtered()
    {
        var hex = Signal("3B82F6");
        var digits = Signal("");
        static Rgba Parse(string s) => s.Length == 6 && uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? Rgba.Hex(v) : Rgba.Transparent;

        var hexField = Kit.Field(TextField(hex)).TextW(120).FontMono()
            .FilterEdits(static (text, start, end, insert, source) =>
                insert.IndexOfAnyExcept("0123456789abcdefABCDEF") < 0
                && text.Length - (end - start) + insert.Length <= 6);
        return Kit.Section("Fields that refuse edits",
            "An edit filter is asked before each edit, with the text, the range and what would go in. A refused edit " +
            "never happens: the field never shows what its filter would not take, not even for a frame, and undo has " +
            "nothing to take back. Paste is asked too.",
            Kit.Row(
                Kit.Labelled("Hex colour (six hex digits)", Div().Flex().ItemsCenter().Gap(10).Children(
                    hexField,
                    Div().Size(32).Rounded(6).Border(1).BorderColor(static t => t.Border).Bg(() => Parse(hex.Value))), hexField),
                Kit.Labelled("Digits only, at most 8", Kit.Field(TextField(digits, "12345678")).TextW(160).FontMono()
                    .FilterEdits(static (text, start, end, insert, source) =>
                        insert.IndexOfAnyExcept("0123456789") < 0 && text.Length - (end - start) + insert.Length <= 8))));
    }

    static Node Options()
    {
        var locked = Signal(true);
        var shown = Signal(false);
        var handle = Signal("ada.lovelace");
        var password = Signal("");
        return Kit.Section("Read-only, a limit and a password",
            "A read-only field keeps its caret, selection and copy and refuses every edit. A limit counts graphemes, " +
            "so 👩‍👩‍👧 is one; typing past it is refused and a paste is cut to fit. A password field shows a mask a " +
            "grapheme, refuses copy and cut, and asks the OS for password input, so no input method opens over it.",
            Kit.Split(Kit.Row(
                Kit.Labelled("Handle, at most 12", Kit.Field(TextField(handle)).W(200).MaxLength(12).ReadOnly(() => locked.Value)),
                Kit.Labelled("Password", Kit.Field(SecureField(password, "Password")).W(200).Revealed(() => shown.Value)),
                Kit.Captioned("Typed", Text(() => $"{password.Value.Length} characters").TextColor(static t => t.TextMuted))),
                Kit.Column(Kit.Switch("Handle read-only", locked), Kit.Switch("Show the password", shown))));
    }

    static Node Area()
    {
        var body = Signal("A text area wraps at its width and scrolls.\n\nEnter starts a new line. Up and Down keep " +
            "the caret's column across shorter lines; Page Up and Page Down move by what shows; " +
            $"{new Keystroke(Key.Up, ModifierKeys.Word)} and {new Keystroke(Key.Down, ModifierKeys.Word)} move by " +
            "paragraph. A triple click selects a paragraph.\n\nEdits reshape only the paragraphs they touch.");
        return Kit.Section("Text areas", null,
            Kit.Split(
                Kit.Field(TextArea(body, "Write something long", rows: 9)).H(220).Py(8).WFull().Label("Text area"),
                Kit.Column(
                    Kit.Stat("characters", t => t.Append(body.Value.Length)),
                    Kit.Stat("words", t => t.Append(body.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length)),
                    Kit.Stat("paragraphs", t => t.Append(body.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length)))));
    }

    static Node Rich()
    {
        var doc = RichTextArea(rows: 12);
        doc.Label("Rich text");
        string bold = Kit.Keys("secondary-b"), italic = Kit.Keys("secondary-i"), underline = Kit.Keys("secondary-u");
        string sample =
            $"Rich text\nSelect some words and press the buttons, or {bold}, {italic} and {underline}. With nothing selected, a " +
            "command sets what is typed next. Typed text takes the format of the text before it.\n" +
            "Undo puts formats back with the text. Copy and paste within the app keeps them.";
        FormatRun At(string part, TextFormat format) => new(sample.IndexOf(part, StringComparison.Ordinal), part.Length, format);
        doc.Formatting.SetText(sample,
            [
                At("Rich text", new TextFormat(FormatFlags.Bold, Size: 26)),
                At("some words", new TextFormat(FormatFlags.Italic, Color: Rgba.Hex(0x8B5CF6))),
                At(bold, new TextFormat(FormatFlags.Bold)),
                At(italic, new TextFormat(FormatFlags.Italic)),
                At(underline, new TextFormat(FormatFlags.Underline)),
            ]);
        var runs = Signal("");

        Node Command(string label, Action<TextFormatting> apply) =>
            Kit.Button(label, () => { apply(doc.Formatting); doc.Focus(); });

        void ShowRuns()
        {
            var sb = new StringBuilder();
            foreach (var run in doc.Formatting.Runs)
            {
                sb.Append($"{run.Start,4} +{run.Length,-4} {run.Format}\n");
            }

            runs.Value = sb.Length == 0 ? "(plain text: no runs)" : sb.ToString();
        }

        var toolbar = Div().Flex().FlexWrap().Gap(6).Children(
            Command("B", static f => f.Toggle(FormatFlags.Bold)).Bold(),
            Command("I", static f => f.Toggle(FormatFlags.Italic)).Italic(),
            Command("U", static f => f.Toggle(FormatFlags.Underline)),
            Command("S", static f => f.Toggle(FormatFlags.Strikethrough)),
            Command("Title", static f => f.Change(static was => was with { Size = 26, Flags = was.Flags | FormatFlags.Bold })),
            Command("Small", static f => f.SetSize(12)),
            Command("Large", static f => f.SetSize(24)),
            Command("Serif", static f => f.SetFamily(FontFamily.Serif)),
            Command("Mono", static f => f.SetFamily(FontFamily.Monospace)),
            Command("Red", static f => f.SetColor(Rgba.Hex(0xEF4444))),
            Command("Green", static f => f.SetColor(Rgba.Hex(0x22C55E))),
            Command("Blue", static f => f.SetColor(Rgba.Hex(0x3B82F6))),
            Command("Plain", static f => f.Clear()));

        return Kit.Section("Rich text",
            "Formats are differences from the area's own style, kept as runs beside the characters. An edit rewrites a " +
            "few numbers and makes no objects; a command that changes the font reshapes only the paragraphs it touches.",
            toolbar,
            Kit.Field(doc).H(260).Py(8).WFull(),
            Kit.Row(Kit.Button("Show the runs", ShowRuns)),
            Text(runs).FontMono().TextXs().Selectable().TextColor(static t => t.TextMuted));
    }
}
