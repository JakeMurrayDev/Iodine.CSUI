using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class ChoicesPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Choices",
        "Switch, Checkbox, Checkbox Group and Radio Group. Every label presses its control and names it for a screen " +
        "reader. Indicators mount while they show, with Starting and Ending for an animation.",
        Switches(), Checkboxes(), Groups(), Radios());

    static Node SwitchLook(Switch sw, Signal<bool> on, float w, float h) =>
        sw.Root(Div().W(w).H(h).P(2).Rounded(h / 2).Flex().Cursor(CursorStyle.Pointer)
            .Bg(static t => t.BorderStrong)
            .When(NodeStates.Checked, static s => s.Bg(static t => t.Success))
            .When(NodeStates.Disabled, static s => s.Bg(static t => t.Border))
            .Transition(StyleProps.Colors, 150)
            .Child(sw.Thumb(Div().Size(h - 4).Rounded((h - 4) / 2).Bg(Kit.Knob).ShadowSm()
                .Transform(() => Transform.Translate(on.Value ? w - h : 0, 0))
                .Transition(StyleProps.Transform, 180, Easing.EaseOut))));

    static Node Switches()
    {
        var wifi = Signal(true);
        var bluetooth = Signal(false);
        var airplane = Signal(false);
        static Node Line(string label, Signal<bool> value, float w, float h, Func<bool>? disabled = null)
        {
            var sw = new Switch(value) { Disabled = disabled };
            return Div().Flex().ItemsCenter().JustifyBetween().W(280).Children(sw.Label(Text(label).TextSm()), SwitchLook(sw, value, w, h));
        }
        return Kit.Section("Switch",
            "Space and Enter flip it. Airplane mode turns the other two off and disables them: their switches stay " +
            "reachable by screen readers, and refuse.",
            Kit.Split(
                Div().FlexCol().Gap(12).Children(
                    Line("Airplane mode", airplane, 52, 30),
                    Line("Wi-Fi", wifi, 44, 24, () => airplane.Value),
                    Line("Bluetooth", bluetooth, 36, 20, () => airplane.Value)),
                Kit.Column(Text(() => $"Wi-Fi {(wifi.Value ? "on" : "off")}, Bluetooth {(bluetooth.Value ? "on" : "off")}").TextSm())));
    }

    static Node BoxLook(Checkbox box, Func<Theme, Rgba>? fill = null) =>
        box.Indicator(box.Root(Div().Size(18).Rounded(4).Border(1).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .BorderColor(static t => t.BorderStrong).Bg(static t => t.Background)
                // When(a | b) styles the two together; checked and mixed are each their own.
                .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))
                .When(NodeStates.Indeterminate, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))
                .When(NodeStates.ReadOnly, static s => s.BorderColor(static t => t.Border))
                .Transition(StyleProps.Colors, 100)),
            // The mark holds the box's states: a tick, or while mixed a bar, its tick hidden by the text colour it passes down.
            static () => Div().Size(12).Flex().ItemsCenter().JustifyCenter().TextColor(static t => t.TextOnAccent)
                .When(NodeStates.Indeterminate, static s => s.W(8).H(2).Rounded(1).Bg(static t => t.TextOnAccent).TextColor(Rgba.Transparent))
                .Child(Text("✓").FixedTextSize().TextXs().Bold()));

    static Node Checkboxes()
    {
        var agree = Signal(false);
        var mixed = Signal(true);
        var readOnly = Signal(false);
        var news = Signal(true);
        static Node Line(Checkbox box, string label) => Div().Flex().ItemsCenter().Gap(8).Children(BoxLook(box), box.Label(Text(label).TextSm()));
        return Kit.Section("Checkbox",
            "Space checks on key up; Enter doesn't, as it belongs to a form. Mixed shows a dash; read only takes focus " +
            "and changes nothing.",
            Kit.Split(
                Div().FlexCol().Gap(10).Children(
                    Line(new Checkbox(agree) { Required = static () => true }, "I agree to the terms (required)"),
                    Line(new Checkbox(news) { Indeterminate = () => mixed.Value, ReadOnly = () => readOnly.Value }, "Send me news"),
                    Text(() => $"agree = {agree.Value}, news = {news.Value}, mixed = {mixed.Value}").TextSm().FontMono()),
                Kit.Column(Kit.Switch("Show news as mixed", mixed), Kit.Switch("News is read only", readOnly))));
    }

    static Node Groups()
    {
        var apples = new CheckboxGroup<string>("gala") { AllValues = ["fuji", "gala", "honeycrisp", "pink lady"] };
        var lockFuji = Signal(false);
        static Node Line(Checkbox box, string label) => Div().Flex().ItemsCenter().Gap(8).Children(BoxLook(box), box.Label(Text(label).TextSm()));
        return Kit.Section("Checkbox Group",
            "The parent box is checked when all are, mixed when some are. Pressing it checks all, then none, then the " +
            "boxes as you left them by hand. A disabled box keeps its state.",
            Kit.Split(
                apples.Root(Div().FlexCol().Gap(8).Children(
                    Line(apples.Parent(), "All apples"),
                    Div().FlexCol().Gap(8).Pl(26).Children(
                        Line(apples.Checkbox("fuji", disabled: () => lockFuji.Value), "Fuji"),
                        Line(apples.Checkbox("gala"), "Gala"),
                        Line(apples.Checkbox("honeycrisp"), "Honeycrisp"),
                        Line(apples.Checkbox("pink lady"), "Pink Lady")),
                    Text(() => "Value: [" + string.Join(", ", apples.Value.Value) + "]").TextSm().FontMono())),
                Kit.Column(Kit.Switch("Disable Fuji", lockFuji))));
    }

    static Node Radios()
    {
        var plan = Signal("monthly");
        var vertical = Signal(true);
        Node Group(bool down)
        {
            var group = new RadioGroup<string>(plan) { Orientation = down ? Orientation.Vertical : Orientation.Horizontal };
            Node Choice(string value, string label, string price, bool disabled = false)
            {
                var radio = group.Radio(value, disabled: disabled ? static () => true : null);
                return radio.Root(Div().Flex().ItemsCenter().Gap(10).P(10).Rounded(8).Border(1).Cursor(CursorStyle.Pointer).W(240)
                    .BorderColor(static t => t.Border)
                    .When(NodeStates.Checked, static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection))
                    .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled))
                    .Children(
                        radio.Indicator(Div().Size(16).Rounded(8).Border(1).Flex().ItemsCenter().JustifyCenter()
                            .BorderColor(static t => t.BorderStrong), () => Div().Size(8).Rounded(4).Bg(static t => t.Accent)),
                        Div().FlexCol().Children(Text(label).TextSm().SemiBold(), Text(price).TextXs().TextColor(static t => t.TextMuted))));
            }
            var row = Div().Gap(8);
            row = down ? row.FlexCol() : row.Flex();
            return group.Root(row.Children(
                Choice("monthly", "Monthly", "$9 a month"),
                Choice("yearly", "Yearly", "$90 a year"),
                Choice("lifetime", "Lifetime", "Sold out", disabled: true)));
        }
        return Kit.Section("Radio Group",
            "One Tab stop on the chosen radio; the arrow keys of either axis choose as they move, passing over the " +
            "disabled one. Space chooses; Enter doesn't.",
            Kit.Split(
                Div().FlexCol().Gap(10).Children(Kit.Rebuild(() => vertical.Value, Group), Text(() => "plan = " + plan.Value).TextSm().FontMono()),
                Kit.Column(Kit.Switch("Vertical", vertical))));
    }
}
