using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Builds a check box with its title, as WinUI draws one.</summary>
    /// <remarks>Pressing the box or its title flips the value; Space flips it while the box has focus.</remarks>
    /// <param name="title">The title beside the box, which also names it to assistive technology; <see langword="null"/> for the box alone,
    /// which the app names with <see cref="NodeExtensions.Label(Node, string)"/>.</param>
    /// <param name="value">The signal that holds whether the box is checked.</param>
    /// <param name="indeterminate">A function that says whether the box shows a mixed state, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="disabled">A function that says whether the check box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the box and its title, or the box.</returns>
    public static Node CheckBox(string? title, Signal<bool> value, Func<bool>? indeterminate = null, Func<bool>? disabled = null) =>
        CheckBox(title, new HL.Checkbox(value) { Indeterminate = indeterminate, Disabled = disabled }, mixes: indeterminate is not null, disabled);

    /// <summary>Builds a check box that shows what the app works out, as WinUI draws one: whether a row is selected, or whether all of them are.</summary>
    /// <remarks>The box keeps no value of its own. A press asks <paramref name="change"/>, and the box shows whatever <paramref name="isChecked"/> says after it.</remarks>
    /// <param name="title">The title beside the box, which also names it to assistive technology; <see langword="null"/> for the box alone,
    /// which the app names with <see cref="NodeExtensions.Label(Node, string)"/>.</param>
    /// <param name="isChecked">A function that says whether the box is checked, or <see langword="null"/> while it is mixed, read as a signal.</param>
    /// <param name="change">What a press does, given whether the box is to be checked: <see langword="true"/> for a mixed one.</param>
    /// <returns>A node holding the box and its title, or the box.</returns>
    public static Node CheckBox(string? title, Func<bool?> isChecked, Action<bool> change) =>
        CheckBox(title, new HL.Checkbox(isChecked, change), mixes: true, disabled: null);

    static Node CheckBox(string? title, HL.Checkbox checkbox, bool mixes, Func<bool>? disabled)
    {
        var box = Mark(Div().Size(20).Rounded(4), NodeStates.Checked);
        if (mixes)
        {
            On(box, NodeStates.Indeterminate);
        }

        checkbox.Indicator(box, mixes
            ? () => Div().Size(12).Opacity(() => checkbox.Checked || checkbox.IsIndeterminate ? 1 : 0).Children(
                Glyph(Glyphs.Check).Hidden(() => checkbox.IsIndeterminate),
                Glyph(Glyphs.Dash).Hidden(() => !checkbox.IsIndeterminate))
            : () => Glyph(Glyphs.Check).Opacity(() => checkbox.Checked ? 1 : 0),
            keepMounted: true);
        var root = checkbox.Root(box);
        if (title is null)
        {
            return root.HitOutset(6, 6);
        }

        return Fading(Div().FlexRow().ItemsCenter().Gap(8).MinH(32)).Children(root, checkbox.Label(Faded(Text(title), disabled).MinW(0))).StandsFor(root);
    }

    /// <summary>Builds a group of radio buttons, one for each choice, as WinUI draws them.</summary>
    /// <remarks>The group is one Tab stop; the arrow keys choose as they move.</remarks>
    /// <typeparam name="T">The type of the value the group chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen value.</param>
    /// <param name="choices">Each choice's value and title, in order.</param>
    /// <param name="header">The title over the group, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="orientation">Which way the radio buttons run.</param>
    /// <param name="disabled">A function that says whether the group is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The group's node, or a node holding the title and the group.</returns>
    public static Node RadioButtons<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> choices, string? header = null,
        Orientation orientation = Orientation.Vertical, Func<bool>? disabled = null)
    {
        var group = new HL.RadioGroup<T>(value) { Orientation = orientation, Disabled = disabled };
        var root = orientation == Orientation.Vertical ? Div().FlexCol() : Div().FlexRow().FlexWrap().GapX(16);
        foreach (var (choice, title) in choices)
        {
            var radio = group.Radio(choice);
            var ring = Mark(Div().Size(20).RoundedFull().Mt(6), NodeStates.Checked);
            radio.Indicator(ring, static () => Div().Size(12).RoundedFull()
                .When(NodeStates.Checked, static s => s.Bg(static t => t.TextOnAccent))
                .When(NodeStates.Checked | NodeStates.Hover, static s => s.Scale(14 / 12f))
                .When(NodeStates.Checked | NodeStates.Active, static s => s.Scale(10 / 12f))
                .When(NodeStates.Checked | NodeStates.Disabled, static s => s.Bg(WinColors.OnAccentDisabled))
                .Transition(StyleProps.Transform, 167, s_settle), keepMounted: true);
            root.Child(Div().FlexRow().ItemsStart().Gap(8).MinH(32).MaxW(Length.Full).Children(radio.Root(ring), radio.Label(Faded(Text(title), disabled).Mt(6).MinW(0))));
        }

        root = Fading(group.Root(root)).When(NodeStates.Invalid, static s => s.TextColor(static t => t.Danger));
        return Headed(header, root);
    }

    /// <summary>Builds a toggle switch, as WinUI draws one, with a title over it and what it is set to beside it.</summary>
    /// <remarks>Pressing the switch or the words beside it flips the value; Space and Enter flip it while it has focus.</remarks>
    /// <param name="value">The signal that holds whether the switch is on.</param>
    /// <param name="header">The title over the switch, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="on">The words beside the switch while it is on; <see langword="null"/> for none.</param>
    /// <param name="off">The words beside the switch while it is off; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the switch is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the switch, its title and its words.</returns>
    public static Node ToggleSwitch(Signal<bool> value, string? header = null, string? on = "On", string? off = "Off", Func<bool>? disabled = null)
    {
        const float Travel = 20;
        float travel = Mirrored ? -Travel : Travel;
        var toggle = new HL.Switch(value) { Disabled = disabled };
        var over = Signal(false);
        var knob = Div().Size(12).RoundedFull().Bg(static t => t.TextMuted)
            .When(NodeStates.Checked, static s => s.Bg(static t => t.TextOnAccent))
            .When(NodeStates.Disabled, static s => s.Bg(static t => t.TextDisabled))
            .When(NodeStates.Checked | NodeStates.Disabled, static s => s.Bg(WinColors.OnAccentDisabled))
            .Transform(() => Transform.Scale(over.Value ? 14 / 12f : 1).Then(Transform.Translate(value.Value ? travel : 0, 0)))
            .Transition(StyleProps.Transform, 167, s_settle);
        var track = Mark(Div().W(40).H(20).Px(3).Rounded(10), NodeStates.Checked).JustifyStart()
            .OnHover(h => over.Value = h).Child(toggle.Thumb(knob));
        var root = toggle.Root(track);
        var row = Fading(Div().FlexRow().ItemsCenter().Gap(12).MinH(32)).Child(root).StandsFor(root);
        if (on is not null || off is not null)
        {
            row.Child(Faded(Text(() => (value.Value ? on : off) ?? ""), disabled).MinW(0).AccessibilityHidden().OnClick(_ => toggle.Toggle()));
        }

        return Headed(header, row, gap: 4);
    }

    /// <summary>What a check box, a radio button and a switch share: a hollow well while off, filled with the accent color while on.</summary>
    static Node Mark(Node node, NodeStates on) =>
        On(Erring(node.FlexNone().FlexRow().ItemsCenter().JustifyCenter().Border(1).BorderColor(WinColors.Outlined).Bg(WinColors.Well)
            .TextColor(static t => t.TextOnAccent)
            .Hover(static s => s.Bg(WinColors.WellHover))
            .Active(static s => s.Bg(WinColors.WellPressed).BorderColor(WinColors.StrongDisabledEdge)))
            .When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).BorderColor(WinColors.StrongDisabledEdge)), on);

    static Node On(Node node, NodeStates on) =>
        node.When(on, static s => s.Bg(static t => t.Accent).BorderColor(Rgba.Transparent))
            .When(on | NodeStates.Hover, static s => s.Bg(static t => t.AccentHover))
            .When(on | NodeStates.Active, static s => s.Bg(static t => t.AccentPressed).TextColor(WinColors.OnAccentPressed))
            .When(on | NodeStates.Disabled, static s => s.Bg(WinColors.AccentDisabled).BorderColor(WinColors.AccentDisabledEdge).TextColor(WinColors.OnAccentDisabled));

    /// <summary>A row of a control and its words, which fade with it where the app disables the row.</summary>
    static Node Fading(Node row) => row.When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled));

    static Node Faded(Node text, Func<bool>? disabled) =>
        disabled is null ? text : text.Disabled(disabled).When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled));
}
