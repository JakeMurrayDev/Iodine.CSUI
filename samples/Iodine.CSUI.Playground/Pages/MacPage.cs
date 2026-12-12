using Iodine.CSUI;
using Iodine.CSUI.Skins.Mac;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

// The Mac skin: every control drawn twice, in the Mac light and dark themes, sharing one set of signals, so a change in
// one shows in the other.
static partial class MacPage
{
    enum Speed { Slow, Medium, Fast }

    sealed class State
    {
        public readonly Signal<bool> Checked = Signal(true);
        public readonly Signal<bool> Unchecked = Signal(false);
        public readonly Signal<bool> Mixed = Signal(false);
        public readonly Signal<bool> Locked = Signal(true);
        public readonly Signal<Speed> Speed = Signal(MacPage.Speed.Medium);
        public readonly Signal<bool> WiFi = Signal(true);
        public readonly Signal<bool> Bluetooth = Signal(false);
        public readonly Signal<bool> Compact = Signal(true);
        public readonly Signal<int> Presses = Signal(0);
    }

    static Signal<MacAccent> s_accent = Signal(MacAccent.Blue);

    public static Node Build(PlaygroundApp app)
    {
        var state = new State();
        s_accent = Signal(Mac.Accent);
        return Kit.Page("Mac",
            "Iodine.CSUI.Skins.Mac: the headless controls drawn as AppKit draws its own, measured from AppKit's controls on " +
            "this macOS. The same controls show in the light theme and the dark one, sharing their values. The accent " +
            "starts as the one chosen in System Settings.",
            Kit.Section("Accent",
                "AppKit tints buttons, selections and focus rings with the accent, each with its own shades in light and dark.",
                Kit.Segmented(s_accent, (MacAccent.Blue, "Blue"), (MacAccent.Purple, "Purple"), (MacAccent.Pink, "Pink"),
                    (MacAccent.Red, "Red"), (MacAccent.Orange, "Orange"), (MacAccent.Yellow, "Yellow"), (MacAccent.Green, "Green"),
                    (MacAccent.Graphite, "Graphite"))),
            Kit.Section("Buttons and choices",
                "Return presses the default button and Escape the cancel button. Tab reaches the buttons and boxes only with " +
                "Keyboard Navigation on in System Settings, as in a Mac app.",
                Both(() => Controls(state))),
            FieldsSection(),
            MenusSection(),
            ListsSection(),
            PopupsSection());
    }

    static Node Both(Func<Node> build)
    {
        var accent = s_accent;
        return Div().Flex().FlexWrap().Gap(16).Children(
            ProvideTheme(() => Mac.ThemeFor(accent.Value, dark: false), () => Window(build)),
            ProvideTheme(() => Mac.ThemeFor(accent.Value, dark: true), () => Window(build)));
    }

    static Node Window(Func<Node> build) =>
        Mac.Root(Div().FlexCol().Gap(18).P(20).Rounded(12).Border(1).BorderColor(static t => t.Border).Child(build()));

    static Node Row(params ReadOnlySpan<Node> items) => Div().FlexRow().FlexWrap().ItemsCenter().Gap(16).Children(items);

    static Node Controls(State s) => Div().FlexCol().Gap(18).Children(
        Row(
            Mac.Button("Cancel", MacButtonRole.Cancel),
            Mac.Button("OK", MacButtonRole.Default).OnClick(_ => s.Presses.Value++),
            Mac.Button("Small", size: MacControlSize.Small),
            Mac.Button("Large", size: MacControlSize.Large),
            Mac.Button("Mini", size: MacControlSize.Mini),
            Mac.Button("Disabled", disabled: static () => true)),
        Row(
            Mac.Button("Delete", MacButtonRole.Destructive),
            Mac.Button("Borderless", bordered: false),
            Text(t => t.Append("OK pressed ").Append(s.Presses.Value).Append(" times")).TextColor(static t => t.TextMuted)),
        Row(
            Mac.Checkbox("Checked", s.Checked),
            Mac.Checkbox("Off", s.Unchecked),
            Mac.Checkbox("Mixed", s.Mixed, indeterminate: () => !s.Mixed.Value),
            Mac.Checkbox("Disabled", s.Locked, disabled: static () => true)),
        Mac.RadioGroup(s.Speed, [(Speed.Slow, "Slow"), (Speed.Medium, "Medium"), (Speed.Fast, "Fast")], Orientation.Horizontal),
        Row(
            Mac.Switch(s.WiFi, "Wi-Fi"),
            Mac.Switch(s.Bluetooth, "Bluetooth"),
            Mac.Switch(s.Compact, "Small", MacControlSize.Small),
            Mac.Switch(s.Locked, "Disabled", disabled: static () => true)),
        Row(
            Mac.Checkbox("Small", s.Checked, size: MacControlSize.Small),
            Mac.Checkbox("Mini", s.Checked, size: MacControlSize.Mini),
            Mac.RadioGroup(s.Speed, [(Speed.Slow, "Small"), (Speed.Medium, "radios")], Orientation.Horizontal, MacControlSize.Small)));
}
