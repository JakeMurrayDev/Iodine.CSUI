using Iodine.CSUI;

using static Iodine.CSUI.UI;

// Public, and on Program, so the statements in Program.cs and the tests can both mount it.
public partial class Program
{
    public static Node Counter()
    {
        var count = Signal(0);

        return Div().SizeFull().Flex().ItemsCenter().JustifyCenter().Gap(12)
            .Bg(t => t.Background).TextColor(t => t.Text).TextLg()
            .Child(Text(t => t.Append($"Clicked {count.Value} times")))
            .Child(Div().Px(14).Py(6).Rounded(6).Cursor(CursorStyle.Pointer)
                .Bg(t => t.Accent).TextColor(t => t.TextOnAccent)
                .Hover(s => s.Bg(t => t.AccentHover))
                .OnClick(_ => count.Value++)
                .Child(Text("Add one")));
    }
}
