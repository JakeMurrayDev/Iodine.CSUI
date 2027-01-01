using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>Builds a check button with its title, as libadwaita draws one.</summary>
    /// <remarks>Pressing the box or its title flips the value; Space flips it while the box has focus.</remarks>
    /// <param name="title">The title beside the box, which also names it to assistive technology.</param>
    /// <param name="value">The signal that holds whether the box is checked.</param>
    /// <param name="indeterminate">A function that says whether the box shows a mixed state, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="disabled">A function that says whether the check button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the box and its title.</returns>
    public static Node CheckButton(string title, Signal<bool> value, Func<bool>? indeterminate = null, Func<bool>? disabled = null)
    {
        var checkbox = new HL.Checkbox(value) { Indeterminate = indeterminate, Disabled = disabled };
        var box = Mark(Div().Rounded(6));
        if (indeterminate is not null)
        {
            Lit(box, NodeStates.Indeterminate);
        }

        checkbox.Indicator(box, indeterminate is null
            ? () => Glyph(Glyphs.Check, 14).Opacity(() => value.Value ? 1 : 0)
            : () => Div().Size(14).Opacity(() => value.Value || indeterminate() ? 1 : 0).Children(
                Glyph(Glyphs.Check, 14).Hidden(indeterminate),
                Glyph(Glyphs.Mixed, 14).Hidden(() => !indeterminate())),
            keepMounted: true);
        var root = checkbox.Root(box);
        return Div().FlexRow().ItemsCenter().Gap(4).MinH(28).Px(4).Children(root, checkbox.Label(Dimmed(Text(title), disabled).MinW(0))).StandsFor(root);
    }

    /// <summary>Builds a group of radio buttons, one for each choice, as libadwaita draws them.</summary>
    /// <remarks>The group is one Tab stop; the arrow keys choose as they move.</remarks>
    /// <typeparam name="T">The type of the value the group chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen value.</param>
    /// <param name="choices">Each choice's value and title, in order.</param>
    /// <param name="label">What the group is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="orientation">Which way the radio buttons run.</param>
    /// <param name="disabled">A function that says whether the group is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The group's node.</returns>
    public static Node RadioButtons<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> choices, string? label = null,
        Orientation orientation = Orientation.Vertical, Func<bool>? disabled = null)
    {
        var group = new HL.RadioGroup<T>(value) { Orientation = orientation, Disabled = disabled };
        var root = orientation == Orientation.Vertical ? Div().FlexCol() : Div().FlexRow().FlexWrap().GapX(12);
        foreach (var (choice, title) in choices)
        {
            var radio = group.Radio(choice);
            var ring = Mark(Div().RoundedFull());
            radio.Indicator(ring, static () => Glyph(Glyphs.Dot, 14).Opacity(0).When(NodeStates.Checked, static s => s.Opacity(1)), keepMounted: true);
            root.Child(Div().FlexRow().ItemsCenter().Gap(4).MinH(28).MaxW(Length.Full).Px(4).Children(radio.Root(ring), radio.Label(Dimmed(Text(title), disabled).MinW(0))));
        }

        return Named(group.Root(root), label);
    }

    /// <summary>Builds a switch, as libadwaita draws one.</summary>
    /// <remarks>Pressing it flips the value, as do Space and Enter while it has focus. Beside its title in a list, use <see cref="SwitchRow"/>.</remarks>
    /// <param name="value">The signal that holds whether the switch is on.</param>
    /// <param name="label">What the switch is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="disabled">A function that says whether the switch is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The switch's node.</returns>
    public static Node Switch(Signal<bool> value, string? label = null, Func<bool>? disabled = null) =>
        Named(new HL.Switch(value) { Disabled = disabled }.Root(RingOutside(Track(value, disabled))), label);

    static Node Track(Signal<bool> value, Func<bool>? disabled)
    {
        float travel = Mirrored ? -20 : 20;
        var over = Signal(false);
        var knob = Div().Size(20).RoundedFull().Shadow(new BoxShadow(AdwColors.Ink.WithAlpha(0.2f), new Point(0, 2), 4, 0))
            .Bg(t => value.Value ? AdwColors.KnobOn(t) : over.Value ? AdwColors.KnobHover(t) : AdwColors.Knob(t))
            .Transform(() => Transform.Translate(value.Value ? travel : 0, 0))
            .Transition(StyleProps.Transform, Change, s_ease);
        KnobOff(knob, disabled, t => value.Value ? AdwColors.KnobOn(t) : AdwColors.Knob(t), default);
        return Eased(On(Div().W(46).H(26).P(3).FlexNone().Rounded(13).FlexRow().ItemsCenter().JustifyStart().Bg(AdwColors.Trough)
            .Hover(static s => s.Bg(AdwColors.TroughHover))
            .Active(static s => s.Bg(AdwColors.TroughActive))
            .When(NodeStates.Disabled, static s => s.Bg(static t => AdwColors.Faded(AdwColors.Trough(t))))
            .OnHover(h => over.Value = h).Child(knob), NodeStates.Checked));
    }

    /// <summary>What a check button's box and a radio button's ring share: a ring while off, filled with the accent color while on.</summary>
    static Node Mark(Node node) =>
        RingOutside(Eased(Lit(node.Size(20).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Border(2).BorderColor(AdwColors.Trough)
            .TextColor(static t => t.TextOnAccent)
            .Hover(static s => s.BorderColor(AdwColors.TroughHover))
            .Active(static s => s.Bg(AdwColors.TroughActive).BorderColor(Rgba.Transparent))
            .When(NodeStates.Disabled, static s => s.BorderColor(static t => AdwColors.Faded(AdwColors.Trough(t)))), NodeStates.Checked)));

    static Node Lit(Node node, NodeStates on) =>
        On(node.When(on, static s => s.BorderColor(Rgba.Transparent)).When(on | NodeStates.Disabled, static s => s.BorderColor(Rgba.Transparent)), on);

    static Node On(Node node, NodeStates on) =>
        node.When(on, static s => s.Bg(static t => t.Accent))
            .When(on | NodeStates.Hover, static s => s.Bg(static t => t.AccentHover))
            .When(on | NodeStates.Active, static s => s.Bg(static t => t.AccentPressed))
            .When(on | NodeStates.Disabled, static s => s.Bg(static t => AdwColors.Faded(t.Accent)).TextColor(static t => AdwColors.OnFaded(t, t.TextOnAccent)));
}
