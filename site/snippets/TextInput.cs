using Iodine;
using Iodine.Signals;
using static Iodine.Signals.UI;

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
        #region text-style
        return Div().TextSm().TextColor(Muted).Children(            // set here, inherited below
            Text("Release notes").TextXl().Bold(),                  // its own size and weight win
            Text("Version 0.9").Weight(FontWeight.Medium),
            Text("dotnet build -c Release").FontMono(),
            Text("A quieter paragraph in a serif face.").FontSerif().Italic().Leading(1.5f),
            Text("Right-aligned").TextEnd().TextColor(Rgba.White));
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

    static Node Bound(Signal<string> name, Signal<string> about)
    {
        #region field-bound
        return Div().Gap(8).Children(
            TextField(name, "Ada Lovelace").W(280),                          // one line, bound both ways
            TextArea(about, "About them, on as many lines as you like", rows: 4).W(420),
            Text(() => $"Hello, {name.Value}"));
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

    static Node Colours(Signal<string> query)
    {
        #region field-colours
        var light = new TextFieldColors(
            Background: Rgba.Hex(0xFFFFFF),
            Border: Rgba.Hex(0xCDD1D6),
            FocusBorder: Rgba.Hex(0x3B6FF5),
            Selection: Rgba.Hex(0x3B6FF5, 0.22f),
            Caret: Rgba.Hex(0x1A1C20),
            Placeholder: Rgba.Hex(0x646B76));
        return TextField(query, "Search", light).W(240).TextColor(Rgba.Hex(0x1A1C20));
        #endregion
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
            if (key.Key != Key.Enter) return false;   // not ours: let it go further up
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
        Div().Flex().ItemsCenter().Gap(8).Px(4).Rounded(6).Focusable().Cursor(CursorStyle.Pointer)
            .FocusVisible(s => s.Bg(Themes.App.Selection))
            .OnClick(_ => on.Value = !on.Peek())
            .OnKeyDown(k =>
            {
                if (k.Key != Key.Space) return false;
                on.Value = !on.Peek();
                return true;
            })
            .Child(Div().Size(16).Rounded(4).Border().BorderColor(t => t.BorderStrong)
                .Bg(() => on.Value ? Themes.Current.Accent : Rgba.Transparent))
            .Child(Text(label));
    #endregion

    public static Node UseCheckbox(Signal<bool> on) => Checkbox("Remember me", on);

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

    static void FromCode(SignalWindow window)
    {
        #region dispatch
        if (window.CanDispatch<Save>()) window.DispatchAction(new Save());   // from a menu or a button

        foreach (var binding in window.Keymap.BindingsFor<Save>())
            Console.WriteLine(binding);   // "⌘S", or "Ctrl+S" elsewhere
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
            .DragOver(s => s.BorderColor(Themes.App.Accent));
        #endregion
        return Div().Children(cardView, column);
    }

    static Node Files()
    {
        #region drop-files
        return Div().SizeFull().OnDrop<DroppedFile>((file, at) => Import(file.Path));
        #endregion
    }
}
