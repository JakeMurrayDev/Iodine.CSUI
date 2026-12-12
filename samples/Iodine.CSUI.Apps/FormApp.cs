using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Apps.Signals;

/// <summary>
/// A small form for the framework's keyboard side: two fields bound to signals, a third read in place,
/// an Add button, and the list it builds. The name field has focus from the start; Tab and Shift+Tab
/// move between the fields; Enter in either adds the contact and returns to the name.
/// </summary>
public sealed class SignalsFormApp : IDisposable
{
    public sealed record Contact(int Id, string Name, string Email);

    readonly Signal<string> _name = new(""), _email = new("");
    readonly Signal<IReadOnlyList<Contact>> _contacts = new(Array.Empty<Contact>());
    readonly Signal<int> _noteLength = new(0), _bioLength = new(0);
    readonly SignalWindow _window;
    int _nextId = 1;
    Node _nameField, _emailField, _noteField, _bioField;

    public SignalsFormApp(IRenderHost host) => _window = SignalWindow.Mount(host, App);

    public SignalWindow Window => _window;
    public Node NameField => _nameField;
    public Node EmailField => _emailField;
    public Node NoteField => _noteField;
    public Node BioField => _bioField;
    public int BioLength => _bioLength.Peek();
    public Signal<string> Name => _name;
    public Signal<string> Email => _email;
    public int NoteLength => _noteLength.Peek();
    public IReadOnlyList<Contact> Contacts => _contacts.Peek();
    public FrameStats LastStats => _window.LastStats;

    public bool Dispatch(InputEvent e) => _window.Dispatch(e);
    public bool Draw() => _window.Draw();
    public void Dispose() => _window.Dispose();

    void Add()
    {
        var name = _name.Peek().Trim();
        if (name.Length > 0)
        {
            _contacts.Value = [.. _contacts.Peek(), new Contact(_nextId++, name, _email.Peek().Trim())];
            _name.Value = "";
            _email.Value = "";
        }
        _nameField.Focus();
    }

    bool AddOnEnter(KeyDownEvent k)
    {
        if (k.Key != Key.Enter)
        {
            return false;
        }

        Add();
        return true;
    }

    static Node Label(string text) => Div().W(64).TextColor(AppTheme.Muted).Child(Text(text));

    // The form is drawn in this app's own dark palette, not the system's theme, so its fields are given colours
    // to match rather than following the theme.
    static readonly TextFieldColors Fields = new(
        Background: Rgba.Hex(0x1C1C22), Border: Rgba.Hex(0x3A3A46), FocusBorder: AppTheme.Accent,
        Selection: Rgba.Hex(0x2D4F80), Caret: AppTheme.Text, Placeholder: Rgba.Hex(0x7A7A88));

    // Its background eases to the hover colour and back rather than switching: each frame of that restyles
    // one quad in place.
    static Node Button(string label, Action onClick)
    {
        var hovered = Signal(false);
        var bg = Tween(() => hovered.Value ? AppTheme.ButtonHover : AppTheme.Button, TimeSpan.FromMilliseconds(120));
        return Div().Flex().ItemsCenter().JustifyCenter().H(30).Px(12).Rounded(6)
            .Bg(() => bg.Value).OnHover(h => hovered.Value = h).Border(1).BorderColor(AppTheme.Border)
            .OnClick(_ => onClick())
            .Child(Text(label));
    }

    Node App()
    {
        _nameField = TextField(_name, "Ada Lovelace", Fields).W(280).OnKeyDown(AddOnEnter);
        _emailField = TextField(_email, "ada@example.com", Fields).W(280).OnKeyDown(AddOnEnter);
        // Read in place: the length comes straight from the field's characters, so typing here makes no string.
        _noteField = TextField(placeholder: "A note, counted as you type", changed: s => _noteLength.Value = s.Length, colors: Fields).W(420);
        _bioField = TextArea(placeholder: "About them, on as many lines as you like", rows: 4, changed: s => _bioLength.Value = s.Length, colors: Fields).W(420);
        _nameField.Focus();

        return Div().SizeFull().FlexCol().Gap(14).P(24).Bg(AppTheme.Background).TextColor(AppTheme.Text)
            .Child(Div().TextSize(18).Child(Text("New contact")))
            .Child(Div().Flex().ItemsCenter().Gap(12).Child(Label("Name")).Child(_nameField))
            .Child(Div().Flex().ItemsCenter().Gap(12).Child(Label("Email")).Child(_emailField))
            .Child(Div().Flex().ItemsCenter().Gap(12)
                .Child(Label(""))
                .Child(Button("Add", Add))
                .Child(Div().TextColor(AppTheme.Muted).Child(Text("Enter adds · Tab moves between fields"))))
            .Child(Div().Flex().ItemsCenter().Gap(12)
                .Child(Label("Note"))
                .Child(_noteField)
                .Child(Div().TextColor(AppTheme.Muted).Child(Text(t => t.Append($"{_noteLength.Value} characters")))))
            .Child(Div().Flex().ItemsStart().Gap(12)
                .Child(Label("About").Pt(7))
                .Child(_bioField)
                .Child(Div().Pt(7).TextColor(AppTheme.Muted).Child(Text(t => t.Append($"{_bioLength.Value} characters")))))
            .Child(Div().FlexCol().BorderT(1).BorderColor(AppTheme.Border).Pt(8)
                .For(_contacts, c => Div().Flex().ItemsCenter().H(AppTheme.RowHeight).BorderB(1).BorderColor(AppTheme.RowBorder)
                    .Child(Div().W(220).Child(Text(c.Name)))
                    .Child(Div().TextColor(AppTheme.Muted).Child(Text(c.Email)))));
    }
}
