using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.Headless.CSUI.Components;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class ChoicesPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Choices",
        "Switch, Checkbox, Checkbox Group and Radio Group. Every label presses its control and names it for a screen " +
        "reader. Indicators mount while they show, with Starting and Ending for an animation.",
        Switches(), Checkboxes(), Groups(), Radios());

    static Node SwitchLook(Signal<bool> on, float w, float h) =>
        Div().W(w).H(h).P(2).Rounded(h / 2).Flex().Cursor(CursorStyle.Pointer)
            .Bg(static t => t.BorderStrong)
            .When(NodeStates.Checked, static s => s.Bg(static t => t.Success))
            .When(NodeStates.Disabled, static s => s.Bg(static t => t.Border))
            .Transition(StyleProps.Colors, 150)
            .Child(Switch.Thumb(Div().Size(h - 4).Rounded((h - 4) / 2).Bg(Kit.Knob).ShadowSm()
                .Transform(() => Transform.Translate(on.Value ? w - h : 0, 0))
                .Transition(StyleProps.Transform, 180, Easing.EaseOut)));

    static Node Switches()
    {
        var wifi = Signal(true);
        var bluetooth = Signal(false);
        var airplane = Signal(false);
        static Node Line(string label, Signal<bool> value, float w, float h, Func<bool>? disabled = null)
        {
            var caption = Text(label).TextSm();
            var control = Switch.Root(() =>
            {
                Switch.Label(caption);
                return SwitchLook(value, w, h);
            }, value, disabled: disabled);
            return Div().Flex().ItemsCenter().JustifyBetween().W(280).Children(caption, control);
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

    static Node BoxLook(Node caption)
    {
        Checkbox.Label(caption);
        return Checkbox.Indicator(Div().Size(18).Rounded(4).Border(1).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .BorderColor(static t => t.BorderStrong).Bg(static t => t.Background)
                // When(a | b) styles the two together; checked and mixed are each their own.
                .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))
                .When(NodeStates.Indeterminate, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))
                .When(NodeStates.ReadOnly, static s => s.BorderColor(static t => t.Border))
                .Transition(StyleProps.Colors, 100),
            // The mark holds the box's states: a tick, or while mixed a bar, its tick hidden by the text colour it passes down.
            static () => Div().Size(12).Flex().ItemsCenter().JustifyCenter().TextColor(static t => t.TextOnAccent)
                .When(NodeStates.Indeterminate, static s => s.W(8).H(2).Rounded(1).Bg(static t => t.TextOnAccent).TextColor(Rgba.Transparent))
                .Child(Text("✓").FixedTextSize().TextXs().Bold()));
    }

    static Node Checkboxes()
    {
        var agree = Signal(false);
        var mixed = Signal(true);
        var readOnly = Signal(false);
        var news = Signal(true);
        static Node Line(string label, Signal<bool> value, Func<bool>? required = null, Func<bool>? indeterminate = null, Func<bool>? readOnly = null)
        {
            var caption = Text(label).TextSm();
            return Div().Flex().ItemsCenter().Gap(8).Children(
                Checkbox.Root(() => BoxLook(caption), value, required: required, indeterminate: indeterminate, readOnly: readOnly), caption);
        }
        return Kit.Section("Checkbox",
            "Space checks on key up; Enter doesn't, as it belongs to a form. Mixed shows a dash; read only takes focus " +
            "and changes nothing.",
            Kit.Split(
                Div().FlexCol().Gap(10).Children(
                    Line("I agree to the terms (required)", agree, required: static () => true),
                    Line("Send me news", news, indeterminate: () => mixed.Value, readOnly: () => readOnly.Value),
                    Text(() => $"agree = {agree.Value}, news = {news.Value}, mixed = {mixed.Value}").TextSm().FontMono()),
                Kit.Column(Kit.Switch("Show news as mixed", mixed), Kit.Switch("News is read only", readOnly))));
    }

    static Node Groups()
    {
        var apples = Signal(ImmutableArray.Create("gala"));
        var lockFuji = Signal(false);
        static Node Line(string label, string? value = null, Func<bool>? disabled = null)
        {
            var caption = Text(label).TextSm();
            Node Box() => BoxLook(caption);
            var control = value is null ? CheckboxGroup<string>.Parent(Box) : CheckboxGroup<string>.Checkbox(value, Box, disabled);
            return Div().Flex().ItemsCenter().Gap(8).Children(control, caption);
        }
        return Kit.Section("Checkbox Group",
            "The parent box is checked when all are, mixed when some are. Pressing it checks all, then none, then the " +
            "boxes as you left them by hand. A disabled box keeps its state.",
            Kit.Split(
                CheckboxGroup<string>.Root(() => Div().FlexCol().Gap(8).Children(
                    Line("All apples"),
                    Div().FlexCol().Gap(8).Pl(26).Children(
                        Line("Fuji", "fuji", () => lockFuji.Value),
                        Line("Gala", "gala"),
                        Line("Honeycrisp", "honeycrisp"),
                        Line("Pink Lady", "pink lady")),
                    Text(() => "Value: [" + string.Join(", ", apples.Value) + "]").TextSm().FontMono()),
                    apples, allValues: ["fuji", "gala", "honeycrisp", "pink lady"]),
                Kit.Column(Kit.Switch("Disable Fuji", lockFuji))));
    }

    static Node Radios()
    {
        var plan = Signal("monthly");
        var vertical = Signal(true);
        Node Group(bool down)
        {
            static Node Choice(string value, string label, string price, bool disabled = false)
            {
                return RadioGroup<string>.Radio(value, () => Div().Flex().ItemsCenter().Gap(10).P(10).Rounded(8).Border(1).Cursor(CursorStyle.Pointer).W(240)
                    .BorderColor(static t => t.Border)
                    .When(NodeStates.Checked, static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection))
                    .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled))
                    .Children(
                        Radio.Indicator(Div().Size(16).Rounded(8).Border(1).Flex().ItemsCenter().JustifyCenter()
                            .BorderColor(static t => t.BorderStrong), () => Div().Size(8).Rounded(4).Bg(static t => t.Accent)),
                        Div().FlexCol().Children(Text(label).TextSm().SemiBold(), Text(price).TextXs().TextColor(static t => t.TextMuted))),
                    disabled: disabled ? static () => true : null);
            }
            var row = Div().Gap(8);
            row = down ? row.FlexCol() : row.Flex();
            return RadioGroup<string>.Root(() => row.Children(
                Choice("monthly", "Monthly", "$9 a month"),
                Choice("yearly", "Yearly", "$90 a year"),
                Choice("lifetime", "Lifetime", "Sold out", disabled: true)), plan,
                orientation: down ? Orientation.Vertical : Orientation.Horizontal);
        }
        return Kit.Section("Radio Group",
            "One Tab stop on the chosen radio; the arrow keys of either axis choose as they move, passing over the " +
            "disabled one. Space chooses; Enter doesn't.",
            Kit.Split(
                Div().FlexCol().Gap(10).Children(Kit.Rebuild(() => vertical.Value, Group), Text(() => "plan = " + plan.Value).TextSm().FontMono()),
                Kit.Column(Kit.Switch("Vertical", vertical))));
    }
}
