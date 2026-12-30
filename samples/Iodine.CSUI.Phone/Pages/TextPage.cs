using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>Every kind of text a person edits or selects: the system's keyboard, caret, handles and menu work on it.</summary>
static class TextPage
{
    const string Letter =
        "The harbour master's letter came on the last boat. It says the swing bridge opens twice a day until the thaw, at six and at " +
        "eighteen, and that anyone who wants it opened between has to ring the bell on the north side and wait.\n\n" +
        "He adds, in pencil, that the bell has no rope.";

    static readonly Signal<string> s_name = Signal(""), s_email = Signal(""), s_password = Signal(""), s_code = Signal(""), s_amount = Signal("");
    static readonly Signal<string> s_notes = Signal(Letter);
    static readonly Signal<string> s_line = Signal("One long line that goes on past the end of its field, so the words slide under its edge as you move through them");
    static readonly Signal<string> s_search = Signal("");
    static readonly Signal<string> s_said = Signal("Nothing pasted yet");

    /// <summary>The field "Formatted", for a check that must not wake assistive technology to find it.</summary>
    public static Node Formatted { get; private set; }

    public static Node Build() =>
        Div().SizeFull().OverflowYScroll().Child(
            Div().FlexCol().Gap(14).Px(20).Pb(24).MaxW(402).FlexNone().Children(
                Text("Text").TextSize(32).SemiBold().Heading(),
                Div().FlexRow().Gap(10).FlexNone().Children(
                    PasteLook(PasteButtonLabel.IconAndText, 120, static item => Say("Pasted " + item.GetString())),
                    PasteLook(PasteButtonLabel.Icon, 56, static item => Say($"Pasted a picture of {item.Data.Length} bytes"), "image/png")),
                Text(s_said).TextSm().TextColor(static t => t.TextMuted).Live(),
                Labelled("Name", Boxed(TextField(s_name, "Ada Lovelace")).Traits(TextContent.Name, returnKey: ReturnKey.Next)),
                Labelled("Email", Boxed(TextField(s_email, "ada@example.com")).Traits(TextContent.Email, returnKey: ReturnKey.Next)),
                Labelled("Password", Boxed(SecureField(s_password)).Traits(TextContent.Password, returnKey: ReturnKey.Next)),
                Labelled("Code", Boxed(TextField(s_code)).Traits(TextContent.OneTimeCode)),
                Labelled("Amount", Boxed(TextField(s_amount)).Traits(keyboard: TextKeyboard.Decimal)),
                Labelled("Search", Boxed(TextField(s_search, "Search")).Traits(returnKey: ReturnKey.Search)
                    .OnKeyDown(static e => e.Key == Key.Enter && Say("Searched for " + s_search.Peek()))),
                Labelled("One long line", Boxed(TextField(s_line))),
                Labelled("Message", TextArea(rows: 3).H(84).P(10).Rounded(10).Border(1).BorderColor(static t => t.Border)
                    .Traits(returnKey: ReturnKey.Send)
                    .PassKeys(static (in KeyDownEvent k, int _, int _, int _) => k.Key == Key.Enter && k.Modifiers == Modifiers.None)
                    .OnKeyDown(static e => e.Key == Key.Enter && Say("Sent"))),
                Labelled("Notes", TextArea(s_notes, rows: 5).H(130).P(10).Rounded(10).Border(1).BorderColor(static t => t.Border)),
                Labelled("Formatted", Formatted = RichTextArea("Bold, italic and underline are on the menu above a selection.", rows: 3).H(84).P(10).Rounded(10).Border(1)
                    .BorderColor(static t => t.Border)),
                Text("To read and copy").TextSm().TextColor(static t => t.TextMuted),
                Text(Letter).Selectable().Label("Letter"),
                Div().H(320).FlexNone()));

    static Node PasteLook(PasteButtonLabel label, float width, Action<ClipboardItem> pasted, params string[] types) =>
        Div().W(width).H(44).FlexRow().ItemsCenter().JustifyCenter().Rounded(10).Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
            .Label(types.Length == 0 ? "Paste text" : "Paste a picture").Child(Text("Paste"))
            .PasteButton(pasted, types.Length == 0 ? new() { Label = label } : new() { Label = label, MimeTypes = types });

    static bool Say(string words)
    {
        s_said.Value = words;
        return true;
    }

    static Node Boxed(Node field) => field.H(44).Px(12).Rounded(10).FlexNone().Border(1).BorderColor(static t => t.Border);

    static Node Labelled(string label, Node field) =>
        Div().FlexCol().Gap(4).FlexNone().Children(Text(label).TextSm().TextColor(static t => t.TextMuted), field.Label(label));
}
