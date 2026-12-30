using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>An iPad's pointer: the shapes a node can ask for, and what it does with buttons and cards.</summary>
static class PointerPage
{
    static readonly Signal<string> s_over = Signal("nothing");
    static readonly Signal<string> s_typed = Signal("A text field, with the I-beam");

    public static Node Build() =>
        Div().SizeFull().FlexCol().Gap(16).Px(20).OverflowYScroll().Children(
            Text("The pointer").TextSize(28).SemiBold().Heading(),
            Text(static () => "Over " + s_over.Value).Label("Over"),
            Text("Effects").SemiBold(),
            Div().FlexRow().FlexWrap().Gap(16).Children(
                Effect("Highlight", PointerEffect.Highlight, 44, 110, filled: false),
                Effect("Lift", PointerEffect.Lift, 44, 110, filled: true),
                Effect("Hover", PointerEffect.Hover, 96, 180, filled: true),
                Effect("Automatic, small", PointerEffect.Automatic, 44, 150, filled: false),
                Effect("Automatic, large", PointerEffect.Automatic, 96, 180, filled: true)),
            Text("Shapes").SemiBold(),
            Div().FlexRow().FlexWrap().Gap(12).Children(
                [.. Enum.GetValues<CursorStyle>().Where(static c => c != CursorStyle.Auto).Select(Shape)]),
            TextField(s_typed).H(44).Px(12).Rounded(10).FlexNone().Border(1).BorderColor(static t => t.Border),
            Swaps());

    /// <summary>A box whose shape changes with each click, under a pointer that stands still.</summary>
    static Node Swaps()
    {
        bool wide = false;
        var box = Box("Click for another shape").Cursor(CursorStyle.Crosshair);
        return box.OnClick(_ => box.Cursor((wide = !wide) ? CursorStyle.ResizeEW : CursorStyle.Crosshair));
    }

    static Node Effect(string name, PointerEffect effect, float height, float width, bool filled) =>
        Heard(Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().JustifyCenter().H(height).W(width).Rounded(12)
            .Bg(t => filled ? t.Accent : t.Background).TextColor(t => filled ? t.TextOnAccent : t.Text)
            .Active(static s => s.Bg(static t => t.Danger)).PointerEffect(effect).Child(Text(name)), name);

    static Node Shape(CursorStyle cursor) => Box(cursor.ToString()).Cursor(cursor);

    static Node Box(string name) =>
        Heard(Div().FlexRow().ItemsCenter().JustifyCenter().Px(12).H(56).Rounded(10).Border(1).BorderColor(static t => t.Border).Child(Text(name)), name);

    static Node Heard(Node node, string name) => node.OnHover(on => s_over.Value = on ? name : "nothing");
}
