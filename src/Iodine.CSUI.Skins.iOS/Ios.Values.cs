using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a switch, as a <c>UISwitch</c> draws one, with an optional title before it.</summary>
    /// <remarks>
    /// Pressing the switch or its title flips the value, as do Space and Return while it has focus. A finger can also slide the
    /// knob, which flips the value as the finger lets go. With a title the switch is at the end of the line, as in a row of Settings.
    /// </remarks>
    /// <param name="value">The signal that holds whether the switch is on.</param>
    /// <param name="title">The title before the switch, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="tint">The color of the switch while it is on; <see langword="null"/> for iOS's green.</param>
    /// <param name="disabled">A function that says whether the switch is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The switch's node, or a node holding the title and the switch.</returns>
    public static Node Switch(Signal<bool> value, string? title = null, Func<Theme, Rgba>? tint = null, Func<bool>? disabled = null)
    {
        const float width = 63, height = 28, knobWidth = 37, knobHeight = 24, inset = 2;
        var toggle = new HL.Switch(value) { Disabled = disabled };
        var on = tint ?? IosColors.SystemGreen;
        float travel = Mirrored ? knobWidth + 2 * inset - width : width - knobWidth - 2 * inset;
        var sliding = Signal<bool?>(null);
        var at = Motion.Follow(() => sliding.Value ?? value.Value ? 1 : 0, Motion.Slide);
        var track = Capsule(Div().FlexNone().W(width).H(height).P(inset).FlexRow().HitOutset(0, (Metrics.Touch - height) / 2)
            .Bg(t => Themed.Between(IosColors.TertiaryLabel(t), on(t), at.Value) is var c && IsOff(disabled) ? c.WithAlpha(c.A / 2) : c));
        var held = Motion.Held(track, disabled);
        track.Child(toggle.Thumb(Div().W(knobWidth).H(knobHeight).Transform(() => Transform.Translate(travel * at.Value, 0))
            .Child(Motion.Lens(Capsule(Div().SizeFull()), t => IsOff(disabled) ? Themed.Half(t, Rgba.White) : Rgba.White, () => held.Value, 16, 12))));
        toggle.Root(track);
        int onward = Mirrored ? -1 : 1;
        track.OnPan(e =>
        {
            switch (e.Phase)
            {
                case PanPhase.Began:
                    if (disabled is not null && Untrack(disabled))
                    {
                        return false;
                    }

                    sliding.Value = value.Peek();
                    break;
                case PanPhase.Changed:
                    sliding.Value = (e.LocalPosition.X - width / 2) * onward > 0;
                    break;
                default:
                    if (e.Phase == PanPhase.Ended && sliding.Peek() is { } side && side != value.Peek())
                    {
                        toggle.Toggle();
                        Haptics.Answer(e.Pointer, Haptic.LightImpact);
                    }

                    sliding.Value = null;
                    break;
            }

            return true;
        }, Orientation.Horizontal);
        return title is null ? track : Font(Div().FlexRow().ItemsCenter().Gap(12), IosTextStyle.Body).Children(
            toggle.Label(Text(title)).Flex1().When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel)), track);
    }

    /// <summary>Builds a slider over a range, as a <c>UISlider</c> draws one.</summary>
    /// <remarks>
    /// The knob stays inside the track at both ends. A press beside it moves it there, where UIKit's stays until it is dragged.
    /// The arrow keys move it by <paramref name="step"/>, and a swipe up or down with VoiceOver by a tenth of the range in whole steps.
    /// </remarks>
    /// <param name="value">The signal that holds the value.</param>
    /// <param name="min">The value at the slider's start.</param>
    /// <param name="max">The value at the slider's end.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="disabled">A function that says whether the slider is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The slider's node. It fills a column as any box does, and is 160 points wide where nothing sizes it.</returns>
    public static Node Slider(Signal<double> value, double min = 0, double max = 100, double step = 1, Func<bool>? disabled = null)
    {
        const float height = 34, track = 6, knobWidth = 37, knobHeight = 24;
        var slider = new HL.Slider(value)
        {
            Min = min,
            Max = max,
            Step = step,
            Alignment = HL.ThumbAlignment.Edge,
            Disabled = disabled,
        };
        var control = Div().H(height).FlexCol().JustifyCenter().HitOutset(0, (Metrics.Touch - height) / 2);
        var held = Motion.Held(control, disabled);
        var thumb = slider.Thumb(Div().Top((track - knobHeight) / 2).W(knobWidth).H(knobHeight).Child(
            Motion.Lens(Capsule(Div().SizeFull()), t => IsOff(disabled) ? Themed.Half(t, Rgba.White) : Rgba.White, () => held.Value, 16, 12)
                .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.14f), new Point(0, 1), 5, 0))
                .When(NodeStates.Disabled, static s => s.Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.07f), new Point(0, 1), 5, 0)))));
        var root = slider.Root(Div().MinW(160).FlexCol().Child(
            slider.Control(control.Child(
                slider.Track(Capsule(Div().H(track)).Bg(t => (t.IsDark ? Rgba.White : Rgba.Black).WithAlpha(IsOff(disabled) ? 0.05f : 0.1f)).Children(
                    slider.Indicator(Capsule(Div().H(track)).Bg(t => IsOff(disabled) ? t.Accent.WithAlpha(t.Accent.A / 2) : t.Accent)),
                    thumb))))));
        thumb.LabelledBy(root);
        return root;
    }

    /// <summary>Builds a stepper: two halves that take a step from a value and add one, as a <c>UIStepper</c> draws them.</summary>
    /// <remarks>
    /// Held, a half goes on stepping. The half that would leave the range is disabled. Each half is a Tab stop, which Space and
    /// Return press, and keeps the focus as it reaches the end of the range; a finger or a mouse leaves the focus where it is. It shows no number, so put one beside it.
    /// </remarks>
    /// <param name="value">The signal that holds the value.</param>
    /// <param name="min">The least value.</param>
    /// <param name="max">The greatest value.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="disabled">A function that says whether the stepper is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The stepper's node.</returns>
    public static Node Stepper(Signal<double> value, double min = 0, double max = 100, double step = 1, Func<bool>? disabled = null)
    {
        const float width = 93, height = 32;
        var shown = Signal<double?>(value.Peek());
        Effect(() => shown.Value = value.Value);
        var number = new HL.NumberField(shown)
        {
            Min = min,
            Max = max,
            Step = step,
            Disabled = disabled,
            OnChange = (next, ref details) =>
            {
                value.Value = next ?? min;
                Haptics.Answer(details.Pointer, Haptic.Selection);
            },
        };
        var line = Div().W(1).H(24).Rounded(0.5f).Bg(IosColors.TertiaryLabel).When(NodeStates.Disabled, static s => s.Bg(IosColors.QuaternaryLabel));
        return number.Group(Capsule(Div().FlexNone().W(width).H(height).FlexRow().ItemsCenter().HitOutset(0, (Metrics.Touch - height) / 2).Bg(StepperFill)).Children(
            number.Decrement(StepperHalf(Glyphs.Minus, end: false)).Focusable().FocusableWhenDisabled().Label("Decrement"),
            disabled is null ? line : line.Disabled(disabled),
            number.Increment(StepperHalf(Glyphs.Plus, end: true)).Focusable().FocusableWhenDisabled().Label("Increment")));
    }

    static Rgba StepperFill(Theme theme) => IosColors.Theirs ? theme.SurfaceRaised
        : Rgba.Hex(0x767680, IosColors.Strong ? theme.IsDark ? 0.4f : 0.57f : theme.IsDark ? 0.153f : 0.12f);

    static Node StepperHalf(SvgDocument glyph, bool end)
    {
        const float round = 16;
        bool right = end != Mirrored;
        return Div().W(46).HFull().FlexRow().ItemsCenter().JustifyCenter().HitOutset(0, 6)
            .Rounded(right ? new Corners(0, round, round, 0) : new Corners(round, 0, 0, round))
            .TextColor(static t => t.Text)
            .Active(static s => s.Bg(IosColors.SecondarySystemFill))
            .When(NodeStates.Disabled, static s => s.TextColor(IosColors.TertiaryLabel))
            .Child(Svg(glyph).Size(20).AccessibilityHidden());
    }

    /// <summary>Builds a segmented control: a row of segments of which one is chosen, as a <c>UISegmentedControl</c> draws one.</summary>
    /// <remarks>
    /// The segments are as wide as the widest needs, or share the width the control is given. A finger can slide over them, and
    /// chooses the one it lets go of. The control is one Tab stop; the arrow keys choose as they move.
    /// </remarks>
    /// <typeparam name="T">The type of the value the control chooses.</typeparam>
    /// <param name="value">The signal that holds the chosen segment's value.</param>
    /// <param name="segments">Each segment's value and title, in order.</param>
    /// <param name="disabled">A function that says whether the control is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The control's node.</returns>
    public static Node Segmented<T>(Signal<T> value, ReadOnlySpan<(T Value, string Title)> segments, Func<bool>? disabled = null)
    {
        const float height = 32, inset = 2;
        int count = segments.Length;
        var values = new T[count];
        for (int i = 0; i < count; i++)
        {
            values[i] = segments[i].Value;
        }

        var group = new HL.RadioGroup<T>(value)
        {
            Orientation = Orientation.Horizontal,
            Disabled = disabled,
            OnChange = static (_, ref details) => Haptics.Answer(details.Pointer, Haptic.Selection),
        };
        var under = Signal(-1);
        int Chosen() => under.Value >= 0 ? under.Value : Array.IndexOf(values, value.Value);
        int last = Math.Max(0, Untrack(Chosen));
        var at = Motion.Follow(() => Chosen() is >= 0 and var i ? last = i : last, Motion.Slide);
        var row = Capsule(Div().Grid().GridCols(GridTracks.Repeat(count, GridTrack.MinMax(GridTrack.Auto, GridTrack.Fr()))).H(height)
            .FixedTextSize().TextSize(13).Tracking(TextSizes.Tracking(13)).HitOutset(0, (Metrics.Touch - height) / 2)
            .Bg(t => IosColors.TertiarySystemFill(t) is var c && IsOff(disabled) ? c.WithAlpha(c.A / 2) : c));
        var held = Motion.Held(row, disabled);
        int onward = Mirrored ? -1 : 1;
        float Width() => row.BoundsIn().Width / count;
        row.Child(Div().Absolute().Top(inset).Start(inset).H(height - 2 * inset).W(() => Math.Max(0, Width() - 2 * inset))
            .Transform(() => Transform.Translate(onward * at.Value * Width(), 0)).Hidden(() => Chosen() < 0)
            .Child(Motion.Lens(Capsule(Div().SizeFull()), t => IsOff(disabled) ? Themed.Half(t, SegmentThumb(t)) : SegmentThumb(t), () => held.Value, 14, 10)));
        for (int i = 0; i < count; i++)
        {
            int index = i;
            row.Child(group.Radio(segments[i].Value).Root(Div().H(height).Px(9.7f).FlexRow().ItemsCenter().JustifyCenter())
                .Child(Text(segments[i].Title).NoWrap().State(NodeStates.Selected, () => Chosen() == index).When(NodeStates.Selected, static s => s.Medium())));
        }

        row.OnPan(e =>
        {
            if (e.Phase == PanPhase.Began && disabled is not null && Untrack(disabled))
            {
                return false;
            }

            if (e.Phase is PanPhase.Began or PanPhase.Changed)
            {
                int now = Untrack(() => (int)(e.LocalPosition.X / Math.Max(1, Width())));
                now = Math.Clamp(onward < 0 ? count - 1 - now : now, 0, count - 1);
                if (now != Untrack(Chosen))
                {
                    Haptics.Answer(e.Pointer, Haptic.Selection);
                }

                under.Value = now;
                return true;
            }

            int chosen = under.Peek();
            if (e.Phase == PanPhase.Ended && chosen >= 0)
            {
                value.Value = values[chosen];
            }

            under.Value = -1;
            return true;
        }, Orientation.Horizontal);
        return group.Root(row).When(NodeStates.Disabled, static s => s.TextColor(static t => t.Text.WithAlpha(0.5f)));
    }

    static bool IsOff(Func<bool>? disabled) => disabled is not null && disabled();

    static Rgba SegmentThumb(Theme theme) => !theme.IsDark ? Rgba.White : Rgba.Hex(0xEBEBF5, IosColors.Strong ? 0.38f : 0.3f);
}
