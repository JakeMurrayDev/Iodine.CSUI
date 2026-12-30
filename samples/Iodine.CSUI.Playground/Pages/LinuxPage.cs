using Iodine.CSUI;
using Iodine.CSUI.Skins.Linux;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

// The Linux skin: every control drawn twice, in Adwaita's light and dark themes, sharing one set of signals, so a
// change in one shows in the other.
static partial class LinuxPage
{
    enum Speed { Slow, Medium, Fast }

    static readonly SvgDocument s_open = Icon("M2 4 H6.5 L8 5.5 H14 V12.5 H2 Z");
    static readonly SvgDocument s_add = Icon("M8 2.5 V13.5 M2.5 8 H13.5");
    static readonly SvgDocument s_edit = Icon("M10.5 2.5 L13.5 5.5 L5.5 13.5 H2.5 V10.5 Z M9 4 L12 7");
    static readonly SvgDocument s_delete = Icon("M2.5 4 H13.5 M6 4 V2.5 H10 V4 M4 4 L4.7 13.5 H11.3 L12 4 M6.8 6.5 V11 M9.2 6.5 V11");
    static readonly SvgDocument s_home = Icon("M2.5 7.5 L8 2.5 L13.5 7.5 V13.5 H9.8 V9.5 H6.2 V13.5 H2.5 Z");
    static readonly SvgDocument s_mail = Icon("M2 3.5 H14 V12.5 H2 Z M2 4.5 L8 8.8 L14 4.5");
    static readonly SvgDocument s_menu = Icon("M2.5 4 H13.5 M2.5 8 H13.5 M2.5 12 H13.5");

    static SvgDocument Icon(string path) =>
        SvgDocument.Parse($"""<svg viewBox="0 0 16 16"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    sealed class State
    {
        public readonly Signal<bool> Checked = Signal(true);
        public readonly Signal<bool> Unchecked = Signal(false);
        public readonly Signal<bool> Mixed = Signal(false);
        public readonly Signal<bool> Locked = Signal(true);
        public readonly Signal<Speed> Speed = Signal(LinuxPage.Speed.Medium);
        public readonly Signal<bool> WiFi = Signal(true);
        public readonly Signal<bool> Bluetooth = Signal(false);
        public readonly Signal<int> Presses = Signal(0);
    }

    static Signal<AdwAccent> s_accent = Signal(Adw.Accent);

    public static Node Build(PlaygroundApp app)
    {
        var state = new State();
        s_accent = Signal(Adw.Accent);
        return Kit.Page("Linux",
            "Iodine.CSUI.Skins.Linux: the headless controls drawn as libadwaita, GNOME's own library, draws its own, from the " +
            "colors and sizes in its stylesheet. The same controls show in the light theme and the dark one, sharing their " +
            "values. On Linux the accent starts as the one the desktop's settings have.",
            Kit.Section("Accent",
                "The nine accents GNOME offers. A color from another desktop's settings gives the nearest of them.",
                Kit.Segmented(s_accent, (AdwAccent.Blue, "Blue"), (AdwAccent.Teal, "Teal"), (AdwAccent.Green, "Green"), (AdwAccent.Yellow, "Yellow"),
                    (AdwAccent.Orange, "Orange"), (AdwAccent.Red, "Red"), (AdwAccent.Pink, "Pink"), (AdwAccent.Purple, "Purple"), (AdwAccent.Slate, "Slate"))),
            Kit.Section("Buttons and choices",
                "Tab reaches every control, and Space or Enter presses a button. The check buttons and radio buttons take a " +
                "click on their titles too.",
                Both(() => Controls(state))),
            FieldsSection(),
            MenusSection(),
            RowsSection(),
            ListsSection(),
            PopupsSection(),
            WindowsSection());
    }

    static Node Both(Func<Node> build)
    {
        var accent = s_accent;
        return Div().Flex().FlexWrap().Gap(16).Children(
            ProvideTheme(() => Adw.ThemeFor(accent.Value, dark: false), () => Window(build)),
            ProvideTheme(() => Adw.ThemeFor(accent.Value, dark: true), () => Window(build)));
    }

    static Node Window(Func<Node> build) =>
        Adw.Root(Div().FlexCol().Gap(18).P(20).Rounded(12).Border(1).BorderColor(static t => t.Border).Child(build()));

    static Node Row(params ReadOnlySpan<Node> items) => Div().FlexRow().FlexWrap().ItemsCenter().Gap(12).Children(items);

    static Node Controls(State s) => Div().FlexCol().Gap(18).Children(
        Row(
            Adw.Button("Standard"),
            Adw.Button("Suggested", AdwButtonStyle.Suggested).OnClick(_ => s.Presses.Value++),
            Adw.Button("Destructive", AdwButtonStyle.Destructive),
            Adw.Button("Flat", AdwButtonStyle.Flat)),
        Row(
            Adw.Button("Open", icon: s_open),
            Adw.ToggleButton("Toggle", s.Checked),
            Adw.LinkButton("Link"),
            Adw.Button("Disabled", disabled: static () => true),
            Adw.Button("Disabled", AdwButtonStyle.Suggested, static () => true)),
        Text(t => t.Append("Suggested pressed ").Append(s.Presses.Value).Append(" times")).TextColor(static t => t.TextMuted),
        Row(
            Adw.CheckButton("Checked", s.Checked),
            Adw.CheckButton("Off", s.Unchecked),
            Adw.CheckButton("Mixed", s.Mixed, indeterminate: () => !s.Mixed.Value),
            Adw.CheckButton("Disabled", s.Locked, disabled: static () => true)),
        Adw.RadioButtons(s.Speed, [(Speed.Slow, "Slow"), (Speed.Medium, "Medium"), (Speed.Fast, "Fast")], "Speed", Orientation.Horizontal),
        Row(
            Adw.Switch(s.WiFi, "Wi-Fi"),
            Adw.Switch(s.Bluetooth, "Bluetooth"),
            Adw.Switch(s.Locked, "Disabled", disabled: static () => true)));
}
