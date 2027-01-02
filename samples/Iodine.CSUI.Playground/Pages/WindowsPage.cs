using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

// The Windows skin: every control drawn twice, in the Windows light and dark themes, sharing one set of signals, so a
// change in one shows in the other.
static partial class WindowsPage
{
    enum Speed { Slow, Medium, Fast }

    static readonly Rgba s_blue = Rgba.Hex(0x0078D4), s_purple = Rgba.Hex(0x744DA9), s_red = Rgba.Hex(0xE81123), s_orange = Rgba.Hex(0xF7630C),
        s_yellow = Rgba.Hex(0xFFB900), s_green = Rgba.Hex(0x107C10), s_gray = Rgba.Hex(0x767676);

    static readonly SvgDocument s_save = Icon("M3 2.5 H11 L13.5 5 V13.5 H2.5 V3 A0.5 0.5 0 0 1 3 2.5 Z M5 2.5 V6 H10.5 V2.5 M4.5 13.5 V9 H11.5 V13.5");
    static readonly SvgDocument s_add = Icon("M8 2.5 V13.5 M2.5 8 H13.5");
    static readonly SvgDocument s_edit = Icon("M10.5 2.5 L13.5 5.5 L5.5 13.5 H2.5 V10.5 Z M9 4 L12 7");
    static readonly SvgDocument s_delete = Icon("M2.5 4 H13.5 M6 4 V2.5 H10 V4 M4 4 L4.7 13.5 H11.3 L12 4 M6.8 6.5 V11 M9.2 6.5 V11");
    static readonly SvgDocument s_home = Icon("M2.5 7.5 L8 2.5 L13.5 7.5 V13.5 H9.8 V9.5 H6.2 V13.5 H2.5 Z");
    static readonly SvgDocument s_mail = Icon("M2 3.5 H14 V12.5 H2 Z M2 4.5 L8 8.8 L14 4.5");
    static readonly SvgDocument s_folder = Icon("M2 4 H6.5 L8 5.5 H14 V12.5 H2 Z");

    static SvgDocument Icon(string path) =>
        SvgDocument.Parse($"""<svg viewBox="0 0 16 16"><path d="{path}" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    sealed class State
    {
        public readonly Signal<bool> Checked = Signal(true);
        public readonly Signal<bool> Unchecked = Signal(false);
        public readonly Signal<bool> Mixed = Signal(false);
        public readonly Signal<bool> Locked = Signal(true);
        public readonly Signal<Speed> Speed = Signal(WindowsPage.Speed.Medium);
        public readonly Signal<bool> WiFi = Signal(true);
        public readonly Signal<bool> Bluetooth = Signal(false);
        public readonly Signal<int> Presses = Signal(0);
    }

    static Signal<Rgba> s_accent = Signal(Win.Accent.Accent);

    public static Node Build(PlaygroundApp app)
    {
        var state = new State();
        s_accent = Signal(Win.Accent.Accent);
        return Kit.Page("Windows",
            "Iodine.CSUI.Skins.Windows: the headless controls drawn as WinUI 3 draws its own, from the colors and sizes in " +
            "WinUI's source. The same controls show in the light theme and the dark one, sharing their values. On Windows " +
            "the accent starts as the one chosen in Settings.",
            Kit.Section("Accent",
                "Windows keeps seven shades of the accent. Controls are filled with a darker one in light mode and a lighter " +
                "one in dark mode, so that text on them reads.",
                Kit.Segmented(s_accent, (s_blue, "Blue"), (s_purple, "Purple"), (s_red, "Red"), (s_orange, "Orange"), (s_yellow, "Yellow"),
                    (s_green, "Green"), (s_gray, "Gray"))),
            Kit.Section("Buttons and choices",
                "Tab reaches every control, and Space or Enter presses a button. The check boxes, radio buttons and switches " +
                "take a click on their titles too.",
                Both(() => Controls(state))),
            FieldsSection(),
            DatesSection(),
            MenusSection(),
            ListsSection(),
            PopupsSection(),
            WindowsSection());
    }

    static Node Both(Func<Node> build)
    {
        var accent = s_accent;
        AccentShades Shades() => accent.Value == Win.Accent.Accent ? Win.Accent : Win.ShadesOf(accent.Value);
        return Div().Flex().FlexWrap().Gap(16).Children(
            ProvideTheme(() => Win.ThemeFor(Shades(), dark: false), () => Window(build)),
            ProvideTheme(() => Win.ThemeFor(Shades(), dark: true), () => Window(build)));
    }

    static Node Window(Func<Node> build) =>
        Win.Root(Div().FlexCol().Gap(18).P(20).Rounded(8).Border(1).BorderColor(static t => t.Border).Child(build()));

    static Node Row(params ReadOnlySpan<Node> items) => Div().FlexRow().FlexWrap().ItemsCenter().Gap(16).Children(items);

    static Node Controls(State s) => Div().FlexCol().Gap(18).Children(
        Row(
            Win.Button("Standard"),
            Win.Button("Accent", WinButtonStyle.Accent).OnClick(_ => s.Presses.Value++),
            Win.Button("Subtle", WinButtonStyle.Subtle),
            Win.HyperlinkButton("Hyperlink"),
            Win.ToggleButton("Toggle", s.Checked)),
        Row(
            Win.Button("Save", icon: s_save),
            Win.Button("Disabled", disabled: static () => true),
            Win.Button("Disabled", WinButtonStyle.Accent, static () => true),
            Text(t => t.Append("Accent pressed ").Append(s.Presses.Value).Append(" times")).TextColor(static t => t.TextMuted)),
        Row(
            Win.CheckBox("Checked", s.Checked),
            Win.CheckBox("Off", s.Unchecked),
            Win.CheckBox("Mixed", s.Mixed, indeterminate: () => !s.Mixed.Value),
            Win.CheckBox("Disabled", s.Locked, disabled: static () => true)),
        Win.RadioButtons(s.Speed, [(Speed.Slow, "Slow"), (Speed.Medium, "Medium"), (Speed.Fast, "Fast")], "Speed", Orientation.Horizontal),
        Row(
            Win.ToggleSwitch(s.WiFi, "Wi-Fi"),
            Win.ToggleSwitch(s.Bluetooth, "Bluetooth"),
            Win.ToggleSwitch(s.Locked, "Disabled", disabled: static () => true)));
}
