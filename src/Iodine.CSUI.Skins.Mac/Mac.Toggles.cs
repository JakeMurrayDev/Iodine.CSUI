using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>Builds a check box with its title, as AppKit draws one.</summary>
    /// <remarks>Pressing the box or its title flips the value; Space flips it while the box has focus.</remarks>
    /// <param name="title">The title beside the box, which also names it to assistive technology.</param>
    /// <param name="value">The signal that holds whether the box is checked.</param>
    /// <param name="indeterminate">A function that says whether the box shows a mixed state, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="size">The check box's size.</param>
    /// <param name="disabled">A function that says whether the check box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the box and its title.</returns>
    public static Node Checkbox(string title, Signal<bool> value, Func<bool>? indeterminate = null,
        MacControlSize size = MacControlSize.Regular, Func<bool>? disabled = null)
    {
        var m = Metrics.Of(size);
        var checkbox = new HL.Checkbox(value) { Indeterminate = indeterminate, Disabled = disabled };
        var box = Div().Size(m.Box).Rounded(m.Box / 4).Bg(MacColors.Off).TextColor(static t => t.TextOnAccent)
            .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent))
            .When(NodeStates.Indeterminate, static s => s.Bg(static t => t.Accent))
            .When(NodeStates.Disabled, static s => s.Bg(MacColors.TertiaryFill).TextColor(MacColors.TertiaryLabel));
        float glyph = m.Box;
        checkbox.Indicator(box, indeterminate is null
            ? () => Svg(Glyphs.Check).Size(glyph).Opacity(() => value.Value ? 1 : 0)
            : () => Div().Size(glyph).Opacity(() => value.Value || indeterminate() ? 1 : 0).Children(
                Svg(Glyphs.Check).Size(glyph).Hidden(indeterminate),
                Svg(Glyphs.Dash).Size(glyph).Hidden(() => !indeterminate())),
            keepMounted: true);
        var root = checkbox.Root(box.FlexNone());
        return Fading(Div().FlexRow().ItemsCenter().Gap(6).FixedTextSize().TextSize(m.FontSize)).Children(
            root,
            checkbox.Label(Fading(Text(title)).MinW(0))).StandsFor(root);
    }

    /// <summary>Builds a group of radio buttons, one for each choice, as AppKit draws them.</summary>
    /// <remarks>The group is one Tab stop; the arrow keys choose as they move.</remarks>
    /// <typeparam name="T">The type of the value the group chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen value.</param>
    /// <param name="choices">Each choice's value and title, in order.</param>
    /// <param name="orientation">Which way the radio buttons run.</param>
    /// <param name="size">The radio buttons' size.</param>
    /// <param name="disabled">A function that says whether the group is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The group's node.</returns>
    public static Node RadioGroup<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> choices,
        Orientation orientation = Orientation.Vertical, MacControlSize size = MacControlSize.Regular, Func<bool>? disabled = null)
    {
        var m = Metrics.Of(size);
        var group = new HL.RadioGroup<T>(value) { Orientation = orientation, Disabled = disabled };
        var root = Div().Gap(orientation == Orientation.Vertical ? 6 : 16).FixedTextSize().TextSize(m.FontSize);
        root = orientation == Orientation.Vertical ? root.FlexCol() : root.FlexRow().FlexWrap();
        float dot = m.Dot;
        foreach (var (choice, title) in choices)
        {
            var radio = group.Radio(choice);
            var circle = Div().Size(m.Box).FlexNone().RoundedFull().FlexRow().ItemsCenter().JustifyCenter().Bg(MacColors.Off)
                .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent))
                .When(NodeStates.Disabled, static s => s.Bg(MacColors.TertiaryFill));
            radio.Indicator(circle, () => Div().Size(dot).RoundedFull().When(NodeStates.Checked, static s => s.Bg(MacColors.Knob)), keepMounted: true);
            root.Child(Div().FlexRow().ItemsCenter().Gap(6).MaxW(Length.Full).Children(
                radio.Root(circle),
                radio.Label(Fading(Text(title)).MinW(0))));
        }

        return Fading(group.Root(root));
    }

    /// <summary>Builds a switch, as AppKit draws one, with an optional title before it.</summary>
    /// <remarks>Pressing the switch or its title flips the value; Space and Return flip it while it has focus.</remarks>
    /// <param name="value">The signal that holds whether the switch is on.</param>
    /// <param name="title">The title before the switch, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="size">The switch's size; a large switch is drawn at the regular size, as AppKit draws it.</param>
    /// <param name="disabled">A function that says whether the switch is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The switch's node, or a node holding the title and the switch.</returns>
    public static Node Switch(Signal<bool> value, string? title = null, MacControlSize size = MacControlSize.Regular, Func<bool>? disabled = null)
    {
        var m = Metrics.Of(size);
        var toggle = new HL.Switch(value) { Disabled = disabled };
        float travel = Mirrored ? -m.Travel : m.Travel;
        var knob = Div().W(m.KnobWidth).H(m.KnobHeight).Rounded(m.KnobHeight / 2).Bg(MacColors.Knob)
            .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.22f), new Point(0, 0.5f), 1.5f, 0))
            .When(NodeStates.Disabled, static s => s.Bg(MacColors.DisabledKnob))
            .Transform(() => Transform.Translate(value.Value ? travel : 0, 0))
            .Transition(StyleProps.Transform, 150, Easing.EaseOut);
        var track = Div().W(m.TrackWidth).H(m.TrackHeight).FlexNone().P(m.Inset).Rounded(m.TrackHeight / 2).FlexRow().ItemsCenter()
            .Bg(MacColors.Off)
            .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent))
            .When(NodeStates.Disabled, static s => s.Bg(MacColors.TertiaryFill))
            .Transition(StyleProps.Colors, 150)
            .Child(toggle.Thumb(knob));
        var root = toggle.Root(track);
        if (title is null)
        {
            return root;
        }

        return Fading(Div().FlexRow().ItemsCenter().Gap(8).FixedTextSize().TextSize(m.FontSize)).Children(
            toggle.Label(Fading(Text(title)).MinW(0)),
            root).StandsFor(root);
    }

    /// <summary>Words that fade with their control, themselves or as part of a row the app disables.</summary>
    static Node Fading(Node node) => node.When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel));
}
