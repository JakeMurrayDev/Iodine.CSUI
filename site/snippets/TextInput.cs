using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.TextInput;

static class Texts
{
    static readonly Rgba Muted = Rgba.Hex(0x8B93A1);

    static Node Kinds(Signal<string> status, Signal<int> unread, double price)
    {
        #region text-kinds
        return Div().Children(
            Text("Inbox"),                                       // fixed
            Text(42),                                            // a number, formatted into the node
            Text(price, "C2"),                                   // with a format
            Text(status),                                        // a Signal<string>, bound
            Text(() => status.Value.ToUpperInvariant()),         // a function returning a string, bound
            Text(t => t.Append($"{unread.Value:N0} unread")));   // written in place when unread changes
        #endregion
    }

    static Node Styles()
    {
        #region text-colours
        Text(t =>
        {
            var theme = Themes.Current;                     // the colours follow light and dark
            t.Append("return", theme.Accent).Append(" count; ").Append("// so far", theme.TextMuted);
        }).FontMono();
        #endregion

        #region text-style
        return Div().TextSm().TextColor(Muted).Children(            // set here, inherited below
            Text("Release notes").TextXl().Bold(),                  // its own size and weight win
            Text("Version 0.9").Weight(FontWeight.Medium),
            Text("dotnet build -c Release").FontMono(),
            Text("A quieter paragraph in a serif face.").FontSerif().Italic().Leading(1.5f),
            Text("Right-aligned").TextEnd().TextColor(Rgba.White));
        #endregion
    }

    static Node Details()
    {
        #region text-details
        return Div().Children(
            Text("HARBOUR NOTICE").TextXs().Tracking(0.08f),        // 8% of the font size after each letter
            Text("Moorings").TextSize(40).Tracking(-0.02f),         // large text reads better a little closer
            Text("£42").Strikethrough(),
            Text("£35").Bold());
        #endregion
    }

    static Node Features(Signal<string> clock)
    {
        #region text-features
        return Div().Children(
            Text(clock).TabularNums(),      // nothing moves as the time changes
            Text("Harbour office").FontFeatures(FontFeatures.SmallCapitals),
            Text("BERTH 0O7").FontFeatures(FontFeatures.SlashedZero | FontFeatures.TabularFigures));
        #endregion
    }

    static Node Parts(Signal<int> boats, Action openTerms)
    {
        #region text-parts
        return Text(
            "There are ", Text(() => $"{boats.Value} boats").Bold(), " in the harbour. Read the ",
            Text("mooring terms").TextColor(t => t.Accent).Underline().Role(Role.Link).Focusable().OnClick(_ => openTerms()),
            " before you tie up.");
        #endregion
    }

    static Node Named()
    {
        #region font-named
        return Text("Chapter One").Font(FontFamily.Named("Avenir Next")).TextSize(28);
        #endregion
    }

    static Node Wrapping(string longText)
    {
        #region text-wrap
        return Div().W(280).Gap(8).Children(
            Text(longText),                      // wraps at the box's width
            Text(longText).NoWrap(),             // one line, overflowing the box
            Text(longText).LineClamp(2),         // two lines at most, the second ending in "…"
            Text(longText).Truncate());          // one line ending in "…"
        #endregion
    }

    static Node Selectable(string licence)
    {
        #region selectable
        return Text(licence).Selectable().W(480);    // drag to select; ⌘C (Ctrl+C) copies
        #endregion
    }
}

static class Fields
{
    static readonly Rgba Muted = Rgba.Hex(0x8B93A1);

    static Node Button(string label, Action click) =>
        Div().Px(10).Py(4).Rounded(6).Border().OnClick(_ => click()).Child(Text(label));

    static Node Bound(Signal<string> name, Signal<string> about)
    {
        #region field-bound
        return Div().Gap(8).Children(
            TextField(name, "Ada Lovelace").W(280),                          // one line, bound both ways
            TextArea(about, "About them, on as many lines as you like", rows: 4).W(420),
            Text(() => $"Hello, {name.Value}"));
        #endregion
    }

    static Node Grows(Signal<string> draft, Action send)
    {
        #region field-grows
        return TextArea(draft, "Say something", rows: 1).H(Length.Auto).MaxH(160)
            .PassKeys((in KeyDownEvent k, int _, int _, int _) => k is { Key: Key.Enter, Modifiers: Modifiers.None })
            .OnKeyDown(k =>
            {
                if (k is not { Key: Key.Enter, Modifiers: Modifiers.None })
                {
                    return false;
                }

                send();
                return true;
            });
        #endregion
    }

    static Node InPlace()
    {
        #region field-changed
        var length = Signal(0);
        return Div().Flex().ItemsCenter().Gap(12).Children(
            TextField(placeholder: "A note", changed: chars => length.Value = chars.Length).W(420),
            Text(t => t.Append($"{length.Value} characters")).TextColor(Muted));
        #endregion
    }

    static Node Filtered(Signal<string> code)
    {
        #region field-filter
        return TextField(code).W(120)
            .FilterEdits((text, start, end, insert, source) =>
                insert.IndexOfAnyExcept("0123456789abcdefABCDEF") < 0   // hex digits only
                && text.Length - (end - start) + insert.Length <= 6)    // at most six
            .OnTextChange(chars => { if (chars.Length == 6) { Submit(); } });
        #endregion
    }

    static Node Unit(Signal<string> unit)
    {
        #region field-completes
        string[] units = ["hours", "days", "weeks"];
        return TextField(unit).W(120).Completes(typed =>
        {
            foreach (string name in units)
            {
                if (name.AsSpan().StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                {
                    return name;   // "d" shows "days", with "ays" selected
                }
            }

            return null;           // nothing to add
        });
        #endregion
    }

    static void Submit() { }

    static Node Colours(Signal<string> query)
    {
        #region field-colours
        // Light whatever the theme, with a focus border of its own.
        var light = TextFieldColors.FromTheme(Theme.Light) with { FocusBorder = Rgba.Hex(0x3B6FF5) };
        return TextField(query, "Search", light).W(240).TextColor(Theme.Light.Text);
        #endregion
    }

    static Node Rich(Action<int, int, TextFormat> save)
    {
        #region rich-text
        var doc = RichTextArea(rows: 12).W(520);
        doc.Formatting.SetText("Notes\nPlain, then bold.", [
            new FormatRun(0, 5, new TextFormat(FormatFlags.Bold, Size: 24)),
            new FormatRun(18, 4, new TextFormat(FormatFlags.Bold))]);

        // A press on the toolbar takes focus from the area, which keeps its selection:
        // format it, then give focus back.
        Node Command(string label, Action<TextFormatting> apply) =>
            Button(label, () => { apply(doc.Formatting); doc.Focus(); });

        var toolbar = Div().Flex().Gap(6).Children(
            Command("B", f => f.Toggle(FormatFlags.Bold)),          // the selection, or what is typed next
            Command("I", f => f.Toggle(FormatFlags.Italic)),
            Command("Red", f => f.SetColor(Rgba.Hex(0xC0392B))),
            Command("Title", f => f.Change(static t => t with { Size = 24, Flags = t.Flags | FormatFlags.Bold })),
            Command("Plain", f => f.Clear()));
        #endregion

        #region rich-text-save
        foreach (var run in doc.Formatting.Runs)      // stretches whose format differs from the area's own
        {
            save(run.Start, run.Length, run.Format);
        }
        #endregion
        return Div().Gap(8).Children(toolbar, doc);
    }

    static Node Beside(string text, int found, int length)
    {
        #region text-places
        var at = Signal(found);          // where the words are now
        Node page = default, doc = default;
        page = Div().Relative().Children(
            Div().Absolute().Bg(t => t.Selection).Bind(() => doc.TextBounds(at.Value, length, page),
                static (mark, box) => mark.Left(box.X).Top(box.Y).W(box.Width).H(box.Height)),
            doc = RichTextArea(text).H(Length.Auto).FilterEdits((text, start, end, insert, source) =>
            {
                if (end <= at.Value)
                {
                    at.Value += insert.Length - (end - start);     // an edit before them moves them
                }

                return true;
            }));

        var bold = Div().P(6).Child(Text("B")).KeepsFocus()        // the caret stays in the text
            .State(NodeStates.Checked, () => doc.Formatting.Has(FormatFlags.Bold))
            .When(NodeStates.Checked, s => s.Bg(t => t.Selection))
            .OnClick(_ => doc.Formatting.Toggle(FormatFlags.Bold));
        #endregion
        return Div().Children(bold, page);
    }

    static void Selection(Node field)
    {
        #region field-selection
        field.Select(0, field.Text.Length);        // select everything
        var (anchor, caret) = field.Selection;     // UTF-16 offsets; equal when nothing is selected
        Console.WriteLine($"{anchor}..{caret}");
        #endregion
    }
}

static class Keyboard
{
    #region focus
    static Node Form(Signal<string> name, Signal<string> email, Action add)
    {
        bool AddOnEnter(KeyDownEvent key)
        {
            if (key.Key != Key.Enter)
            {
                return false;   // not ours: let it go further up
            }

            add();
            return true;                              // handled: it stops here
        }

        var nameField = TextField(name, "Name").W(280).OnKeyDown(AddOnEnter);
        nameField.Focus();                            // takes focus when the window mounts

        return Div().Gap(8).Children(
            nameField,
            TextField(email, "Email").W(280).OnKeyDown(AddOnEnter));
    }
    #endregion

    public static Node Use(Signal<string> name, Signal<string> email) => Form(name, email, () => { });

    #region focusable
    static Node Checkbox(string label, Signal<bool> on) =>
        Div().Flex().ItemsCenter().Gap(8).Px(4).Rounded(6).Cursor(CursorStyle.Pointer)
            .FocusVisible(s => s.Bg(t => t.Selection))
            .OnClick(_ => on.Value = !on.Peek())   // focusable by this: Space and Enter click it too
            .Child(Div().Size(16).Rounded(4).Border().BorderColor(t => t.BorderStrong)
                .Bg(() => on.Value ? Themes.Current.Accent : Rgba.Transparent))
            .Child(Text(label));
    #endregion

    public static Node UseCheckbox(Signal<bool> on) => Checkbox("Remember me", on);

    static Node SignUp(Signal<string> email, Signal<string> code, Signal<string> amount, Action join)
    {
        #region field-traits
        return Div().Gap(8).Children(
            TextField(email, "Email")
                .Traits(TextContent.Email, returnKey: ReturnKey.Next),        // has @, no capitals
            TextField(amount, "Amount").Traits(keyboard: TextKeyboard.Decimal),
            TextField(code, "Code")
                .Traits(TextContent.OneTimeCode, returnKey: ReturnKey.Join)   // offered from a message
                .OnKeyDown(e =>
                {
                    if (e.Key != Key.Enter)
                    {
                        return false;
                    }

                    join();   // the return key is Enter
                    return true;
                }));
        #endregion
    }

    static Node Focus(Signal<bool> focused)
    {
        #region on-focus
        return TextField(Signal(""), "Search").W(240).OnFocus(on => focused.Value = on);
        #endregion
    }

    static Node Typing(Signal<string> typed)
    {
        #region text-input
        return Div().Focusable().OnTextInput(e =>
        {
            typed.Value += e.Text.ToString();   // a Rune: one whole character, surrogate pairs included
            return true;
        });
        #endregion
    }
}

#region actions
sealed record Save;
sealed record GoToLine(int Line);
sealed record ShowShortcuts;
#endregion
sealed record StartInsert;
sealed record StopInsert;

static class Actions
{
    static void Save() { }
    static void ShowLine(Node editor, int line) => Console.WriteLine($"{editor.IsAlive} {line}");

    static void Bindings(SignalWindow window)
    {
        #region keymap
        window.Keymap = new Keymap()
            .Bind("secondary-s", new Save())                       // ⌘S on macOS, Ctrl+S elsewhere
            .Bind("ctrl-g", new GoToLine(1), context: "Editor")    // only while focus is in an Editor
            .Bind("secondary-k secondary-s", new ShowShortcuts()); // ⌘K, then ⌘S
        #endregion
    }

    static Node Handlers(Node editor)
    {
        #region on-action
        return Div().SizeFull()
            .OnAction<Save>(_ => Save())
            .Child(editor.KeyContext("Editor")
                .OnAction<GoToLine>(go => ShowLine(editor, go.Line)));
        #endregion
    }

    sealed record Note(string Title);

    static Node Undoing(List<Note> notes, Node page)
    {
        #region change-history
        var history = new ChangeHistory();
        void Delete(Note note)
        {
            int at = notes.IndexOf(note);
            history.Do($"Delete {note.Title}", () => notes.RemoveAt(at), () => notes.Insert(at, note));
        }

        return Div().SizeFull().Undoes(history).Children(      // ⌘Z and ⇧⌘Z, Ctrl+Z and Ctrl+Y
            page,
            Div().Child(Text(() => history.NextUndo is { } name ? $"Undo: {name}" : "Nothing to undo"))
                .Disabled(() => !history.CanUndo).OnClick(_ => history.Undo()),
            Div().Child(Text("Delete")).OnClick(_ => Delete(notes[0])));
        #endregion
    }

    static Node Modes(Signal<string> mode, Node field)
    {
        #region key-context-values
        return Div().KeyContext("Workspace").Child(
            Div().KeyContext("Editor").KeyContext("mode", () => mode.Value).Child(field));
        #endregion
    }

    static void Expressions(SignalWindow window)
    {
        #region key-context-expressions
        window.Keymap = new Keymap()
            .Bind("i", new StartInsert(), "Editor && mode == normal")
            .Bind("escape", new StopInsert(), "Editor && mode != normal")
            .Bind("ctrl-g", new GoToLine(1), "Workspace > Editor && !ReadOnly");
        #endregion
    }

    static void FromFile(SignalWindow window)
    {
        #region keymap-file
        Keymap.Register("file::Save", () => new Save());
        Keymap.Register("editor::GoToLine", (double line) => new GoToLine((int)line));

        var watch = window.Keymap.Watch("keymap.json", errors =>
        {
            foreach (var e in errors)
            {
                Console.WriteLine(e);   // "4:21: unknown action \"file::Sav\" …"
            }
        });
        #endregion
        watch.Dispose();
    }

    static void FromCode(SignalWindow window)
    {
        #region dispatch
        if (window.CanDispatch<Save>())
        {
            window.DispatchAction(new Save());   // from a menu or a button
        }

        foreach (var binding in window.Keymap.BindingsFor<Save>())
        {
            Console.WriteLine(binding);   // "⌘S", or "Ctrl+S" elsewhere
        }
        #endregion
    }
}

static class DragAndDrop
{
    #region drag-model
    public sealed record Card(int Id, string Title, int Column);
    #endregion

    static void Move(Card card, int column) => Console.WriteLine($"{card.Title} → {column}");
    static void Import(string path) => Console.WriteLine(path);

    static Node Board(Card card, int n)
    {
        #region drag
        var cardView = Div().Px(10).Py(8).Rounded(8).Border().Cursor(CursorStyle.Grab)
            .Draggable(() => card, c => Div().W(220).Px(10).Py(8).Rounded(8)
                .Bg(t => t.Accent).TextColor(t => t.TextOnAccent).Child(Text(c.Title)))
            .Child(Text(card.Title));

        var column = Div().Flex1().Gap(8).P(10).Border()
            .OnDrop<Card>((dropped, at) => Move(dropped, n), accept: dropped => dropped.Column != n)
            .DragOver(s => s.BorderColor(t => t.Accent));
        #endregion
        return Div().Children(cardView, column);
    }

    static Node Files()
    {
        #region drop-files
        return Div().SizeFull()
            .OnDrop<DroppedFile>((file, at) => Import(file.Path))
            .OnDrop<DroppedText>((text, at) => Import(text.Text))
            .DragOver(s => s.Bg(t => t.SurfaceRaised));
        #endregion
    }
}

static class FieldOptions
{
    static Node ReadOnlyAndLimit(Signal<string> id, Signal<string> handle, Signal<bool> locked)
    {
        #region field-readonly
        return Div().Gap(8).Children(
            TextField(id).W(280).ReadOnly(),                // selectable and copyable, never edited
            TextField(handle, "Handle").W(280)
                .ReadOnly(() => locked.Value)               // follows a signal
                .MaxLength(15));                            // 15 graphemes: an emoji counts once
        #endregion
    }

    sealed record Payment(string Payee, string Notes);

    static Node Notes(Signal<Payment> payment)
    {
        #region field-commits
        return TextArea(placeholder: "Add a note", rows: 4)
            .Commits(() => payment.Value.Notes, text => payment.Value = payment.Value with { Notes = text });
        #endregion
    }

    static Node Password(Signal<string> password)
    {
        #region field-secure
        var shown = Signal(false);
        return Div().Flex().ItemsCenter().Gap(6).Children(
            SecureField(password, "Password").W(220).Revealed(() => shown.Value),
            Div().Px(8).Py(4).Rounded(6).Border().OnClick(_ => shown.Value = !shown.Value)
                .Child(Text(() => shown.Value ? "Hide" : "Show")));
        #endregion
    }

    static void Fonts(string appFolder)
    {
        #region font-register
        var added = Iodine.CSUI.Fonts.Register(Path.Combine(appFolder, "Fonts", "Inter.ttf"));
        var heading = Text("Welcome").Font(FontFamily.Named("Inter")).TextSize(28);
        #endregion
    }

    static void EditActions(SignalWindow window, Keymap keymap)
    {
        #region edit-actions
        bool canUndo = window.CanDispatch<Edit.Undo>();      // does undo apply where focus is?
        window.DispatchAction(new Edit.SelectAll());         // what ⌘A does there
        keymap.Bind("f2", new Edit.SelectAll());             // or bind them like any action
        #endregion
    }
}
