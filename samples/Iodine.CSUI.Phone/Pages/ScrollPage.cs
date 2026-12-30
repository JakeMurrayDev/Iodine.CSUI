using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>Scrolling with a trackpad or a wheel as with a finger: a list, one inside another, and a box that takes the wheel itself.</summary>
static class ScrollPage
{
    static readonly Signal<ScrollWheelEvent> s_last = Signal(default(ScrollWheelEvent));
    static readonly Signal<float> s_size = Signal(60f);

    public static void Hear(InputEvent e)
    {
        if (e is ScrollWheelEvent s)
        {
            s_last.Value = s;
        }
    }

    public static Node Build() =>
        Div().SizeFull().FlexCol().Gap(12).Px(20).Children(
            Text("Scrolling").TextSize(28).SemiBold().Heading(),
            Text(static t =>
            {
                var e = s_last.Value;
                t.Append($"{(e.Precise ? "Trackpad" : "Wheel")} {e.Phase}, moved {e.Delta.X:0}, {e.Delta.Y:0}, speed {e.Velocity.X:0}, {e.Velocity.Y:0}");
            }).TabularNums().Label("Last scroll"),
            Div().FlexRow().FlexNone().Gap(8).OverflowXScroll().Role(Role.List).Label("Across").Children(
                [.. Enumerable.Range(1, 30).Select(static i => Div().Role(Role.ListItem).FlexNone().W(96).H(64).Rounded(12).FlexRow().ItemsCenter().JustifyCenter()
                    .Bg(static t => t.Surface).Child(Text("Card " + i)))]),
            Div().FlexNone().H(120).FlexRow().ItemsCenter().JustifyCenter().Rounded(12).Border(1).BorderColor(static t => t.Border).Label("Wheel box").Role(Role.Group)
                .OnWheel(static e => { s_size.Value = Math.Clamp(s_size.Peek() + (e.Delta.Y / 4), 20, 110); return true; })
                .Child(Div().W(static () => s_size.Value).H(static () => s_size.Value).Rounded(10).Bg(static t => t.Accent)),
            Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Role(Role.List).Label("Down").Children(
                [.. Enumerable.Range(1, 80).Select(static i => i == 4
                    ? Div().Role(Role.ListItem).FlexNone().H(120).OverflowYScroll().FlexCol().Px(12).Rounded(12).Bg(static t => t.Surface).Label("Inner").Children(
                        [.. Enumerable.Range(1, 12).Select(static j => Text("Inner row " + j).Py(6))])
                    : Div().Role(Role.ListItem).Py(12).FlexNone().BorderT(1).BorderColor(static t => t.Border).Child(Text("Row " + i)))]));
}
