using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;
using Dialog = Iodine.CSUI.Components.Popup;

namespace Iodine.CSUI.Phone;

/// <summary>
/// What a screen reader does: activates, steps a value, scrolls by a page, closes with a scrub, hears announcements, and draws its
/// outline around a slider's thumb and a turned vane, which are drawn away from where layout put them.
/// </summary>
static class VoiceOverPage
{
    static readonly Signal<int> s_volume = Signal(4);
    static readonly Signal<bool> s_quiet = Signal(false), s_open = Signal(false);
    static readonly Signal<int> s_pressed = Signal(0);

    /// <summary>What the slider "Depth" is set to, from 0 to 100, and how far the vane is turned, in degrees.</summary>
    internal static readonly Signal<double> Depth = Signal(40.0), Wind = Signal(30.0);

    /// <summary>The slider's thumb, and the vane.</summary>
    internal static Node Thumb, Vane;

    public static Node Build()
    {
        return Div().SizeFull().FlexCol().Gap(16).Px(20).Children(
            Text("VoiceOver").TextSize(32).SemiBold().Heading(),
            Div().FlexRow().ItemsCenter().Gap(12).FlexNone().Children(Slider(), Text(static t => t.Append("Volume ").Append(s_volume.Value)).TabularNums()),
            Div().FlexRow().ItemsCenter().Gap(24).H(44).FlexNone().Children(Moved(), Turned()),
            Div().FlexRow().ItemsCenter().Gap(10).H(44).FlexNone().Role(Role.Switch).Label("Quiet hours").OnAccessAction("Silence everything", static () => { s_quiet.Value = true; s_volume.Value = 0; }).Focusable().Checked(static () => s_quiet.Value)
                .OnClick(static _ => s_quiet.Value = !s_quiet.Peek()).Children(
                    Div().W(48).H(28).Rounded(14).P(2).FlexRow().Bg(static t => s_quiet.Value ? t.Success : t.Border)
                        .Children(Div().W(static () => s_quiet.Value ? 20 : 0), Div().Size(24).Rounded(12).Bg(Rgba.White)),
                    Text("Quiet hours")),
            Button("Announce", static n => n.Announce("The tide turns in ten minutes")),
            Button("Count", static _ => s_pressed.Value++),
            Text(static t => t.Append("Pressed ").Append(s_pressed.Value).Append(" times")).TabularNums().Live(),
            Dialog.Root(new Popup(s_open) { Modality = PopupModal.Modal }, static () => Div().FlexNone().Children(
                Button("Open a dialog", static _ => s_open.Value = true),
                Dialog.Portal(static () => Div().Children(
                    Dialog.Backdrop(Div().Bg(static t => t.Overlay)),
                    Dialog.Viewport(Div().FlexRow().ItemsCenter().JustifyCenter().Child(
                        Dialog.Surface(Div().W(280).P(20).FlexCol().Gap(12).Rounded(16).Bg(static t => t.SurfaceRaised), Role.Dialog).Children(
                            Dialog.Title(Text("Leave the harbour?").SemiBold()),
                            Dialog.Close(Button("Stay", static _ => { }))))))))),
            Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Label("Boats").Children(
                [.. Enumerable.Range(1, 60).Select(static i => Div().Py(12).FlexNone().BorderT(1).BorderColor(static t => t.Border).Child(Text("Boat " + i)))]));
    }

    static Node Slider() =>
        Div().W(200).H(28).Rounded(14).Role(Role.Slider).Label("Volume").Focusable().Bg(static t => t.Border)
            .Range(static () => s_volume.Value, 0, 10)
            .OnAccessAction(AccessAction.Increment, static _ => s_volume.Value = Math.Min(10, s_volume.Peek() + 1))
            .OnAccessAction(AccessAction.Decrement, static _ => s_volume.Value = Math.Max(0, s_volume.Peek() - 1))
            .Child(Div().H(28).Rounded(14).Bg(static t => t.Accent).W(static () => 28 + s_volume.Value * 17.2f));

    static Node Moved()
    {
        var depth = new Slider(Depth);
        return depth.Control(Div().W(200).H(44).FlexRow().ItemsCenter()).Child(depth.Track(Div().Relative().Flex1().H(6).Rounded(3).Bg(static t => t.Border)).Children(
            depth.Indicator(Div().Absolute().Top(0).H(6).Rounded(3).Bg(static t => t.Accent)),
            Thumb = depth.Thumb(Div().Label("Depth").Top(-11).Size(28).Rounded(14).Bg(Rgba.White).Border(1).BorderColor(static t => t.Border).ShadowLg())));
    }

    static Node Turned() =>
        Vane = Div().W(64).H(12).FlexNone().Rounded(6).Bg(static t => t.Accent).Role(Role.Image).Label("Vane")
            .Transform(static () => Transform.Rotate((float)Wind.Value)).Transition(StyleProps.Transform, 300);

    static Node Button(string label, Action<Node> press)
    {
        Node button = default;
        button = Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().JustifyCenter().H(44).Rounded(12).FlexNone()
            .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Active(static s => s.Opacity(0.6f))
            .OnClick(_ => press(button)).Child(Text(label).SemiBold());
        return button;
    }
}
