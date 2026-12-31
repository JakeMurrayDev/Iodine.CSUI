using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>That the framework starts, draws, takes fingers and typing, and comes back after the app was in the background.</summary>
static class BasicsPage
{
    static readonly Signal<string> s_typed = Signal("");
    static readonly Signal<float> s_height = Signal(120f);
    static readonly Signal<int> s_taps = Signal(0);

    public static Node Build()
    {
        var seconds = Signal(0);
        var clock = Dispatcher.Current.Every(TimeSpan.FromSeconds(1), () => seconds.Value++);
        OnCleanup(() => clock.Cancel());
        return Div().SizeFull().FlexCol().Gap(16).Px(20).Children(
            Text(OperatingSystem.IsAndroid() ? "Iodine on Android" : "Iodine on iPhone").TextSize(32).SemiBold().Heading(),
            Text("English, العربية, 中文, हिन्दी, 😀").TextSize(18),
            Div().H(static () => s_height.Value).OnPinch(Stretch).Rounded(24).FlexNone().Bg(Gradient.Linear(135, Rgba.Hex(0x7C3AED), Rgba.Hex(0x06B6D4))).ShadowLg(),
            TextField(s_typed).H(44).Px(12).Rounded(10).FlexNone().Border(1).BorderColor(static t => t.Border),
            Text(t => t.Append("Running for ").Append(seconds.Value).Append(" s")).TabularNums(),
            Div().Role(Role.Button).Focusable().Label("Tap").FlexRow().ItemsCenter().JustifyCenter().H(56).Rounded(16).FlexNone()
                .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Active(static s => s.Opacity(0.6f))
                .OnClick(static _ => s_taps.Value++)
                .Child(Text(static t => t.Append("Tapped ").Append(s_taps.Value)).SemiBold().TabularNums()),
            Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Children(
                [.. Enumerable.Range(1, 60).Select(static i => Div().Py(12).FlexNone().BorderT(1).BorderColor(static t => t.Border).Child(Text("Row " + i)))]));
    }

    static bool Stretch(PinchEvent e)
    {
        s_height.Value = Math.Clamp(s_height.Peek() * e.Scale, 60, 320);
        return true;
    }
}
