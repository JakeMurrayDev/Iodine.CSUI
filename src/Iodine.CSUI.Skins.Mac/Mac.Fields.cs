using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>Builds a text field bound both ways to a signal, as AppKit draws one.</summary>
    /// <remarks>The field shows the focus ring whenever it has focus, from a click or the keyboard, as a Mac text field does.</remarks>
    /// <param name="value">The signal that holds the field's text.</param>
    /// <param name="placeholder">The text shown while the field is empty, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="size">The field's size.</param>
    /// <param name="disabled">A function that says whether the field is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The field's node. It fills a column as any box does, and is 240 points wide where nothing sizes it.</returns>
    public static Node TextField(Signal<string> value, string? placeholder = null, MacControlSize size = MacControlSize.Regular,
        Func<bool>? disabled = null) =>
        Field(UI.TextField(value, placeholder), size, disabled);

    /// <summary>Builds a text area of several lines bound both ways to a signal, as AppKit draws a bordered text view.</summary>
    /// <param name="value">The signal that holds the area's text.</param>
    /// <param name="placeholder">The text shown while the area is empty; <see langword="null"/> for none.</param>
    /// <param name="rows">How many lines high the area is.</param>
    /// <param name="disabled">A function that says whether the area is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The area's node. It fills a column as any box does, and is 320 points wide where nothing sizes it.</returns>
    public static Node TextArea(Signal<string> value, string? placeholder = null, int rows = 4, Func<bool>? disabled = null)
    {
        var area = UI.TextArea(value, placeholder, rows).Px(6).Py(4).Rounded(6).Border(1)
            .Bg(MacColors.FieldBackground).BorderColor(MacColors.FieldBorder)
            .Focused(static s => s.Outline(3, 0, static t => t.Focus))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel));
        return disabled is null ? area : area.Disabled(disabled);
    }

    /// <summary>Builds a search field bound both ways to a signal, with its magnifying glass and a button that clears it, as AppKit draws one.</summary>
    /// <remarks>Escape clears the text, as it does in a Mac search field; the clear button shows while there is text.</remarks>
    /// <param name="value">The signal that holds the search text.</param>
    /// <param name="placeholder">The text shown while the field is empty, which also names it to assistive technology.</param>
    /// <param name="size">The field's size.</param>
    /// <returns>The node holding the field, 200 points wide unless the app sizes it.</returns>
    public static Node SearchField(Signal<string> value, string placeholder = "Search", MacControlSize size = MacControlSize.Regular)
    {
        var m = Metrics.Of(size);
        float glyph = m.FontSize + 1;
        var field = UI.TextField(value, placeholder).Role(Role.SearchBox).Label(placeholder)
            .Bg(Rgba.Transparent).Border(0).Px(0).Py(0).Flex1().H(m.Height - 2);
        field.OnKeyDown(e =>
        {
            if (e.Key != Key.Escape || e.Modifiers != Modifiers.None || value.Peek().Length == 0)
            {
                return false;
            }

            value.Value = "";
            return true;
        });
        var clear = Svg(Glyphs.Clear).Size(glyph).TextColor(MacColors.TertiaryLabel).Role(Role.Button).Label("Clear")
            .Hidden(() => value.Value.Length == 0)
            .OnClick(_ =>
            {
                value.Value = "";
                field.Focus();
            })
            .Focusable(false).KeepsFocus();
        return Div().FlexRow().ItemsCenter().Gap(4).W(200).H(m.Height).Px(m.Height / 4 + 2).Rounded(m.Height / 2).FixedTextSize().TextSize(m.FontSize)
            .Bg(MacColors.FieldBackground).Border(1).BorderColor(MacColors.FieldBorder)
            .When(NodeStates.FocusWithin, static s => s.Outline(3, 0, static t => t.Focus))
            .Children(Svg(Glyphs.Search).Size(glyph).TextColor(MacColors.SecondaryLabel), field, clear).StandsFor(field);
    }

    /// <summary>Builds a field for a number with a stepper beside it, as a Mac app pairs a text field with an AppKit stepper.</summary>
    /// <remarks>
    /// The field takes only what could be part of a number in <paramref name="format"/>; Up and Down step it, and the
    /// stepper's halves step it once on a click and again while held.
    /// </remarks>
    /// <param name="value">The signal that holds the number, or <see langword="null"/> while the field is empty.</param>
    /// <param name="min">The least value, or <see langword="null"/> for none.</param>
    /// <param name="max">The greatest value, or <see langword="null"/> for none.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="format">How the number is read and written; <see langword="null"/> for a plain decimal.</param>
    /// <param name="size">The field's size.</param>
    /// <param name="disabled">A function that says whether the field is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The node holding the field and the stepper.</returns>
    public static Node NumberField(Signal<double?> value, double? min = null, double? max = null, double step = 1,
        HL.NumberFormat? format = null, MacControlSize size = MacControlSize.Regular, Func<bool>? disabled = null)
    {
        var number = new HL.NumberField(value)
        {
            Min = min,
            Max = max,
            Step = step,
            LargeStep = step * 10,
            Format = format ?? HL.NumberFormat.Decimal,
            Disabled = disabled,
        };
        return NumberField(number, size);
    }

    /// <summary>Builds a field with a stepper, of the regular size, for a number field the app made.</summary>
    /// <param name="number">The number field.</param>
    /// <returns>The node holding the field and the stepper.</returns>
    /// <remarks>See <see cref="NumberField(HL.NumberFieldBase, MacControlSize)"/>.</remarks>
    public static Node NumberField(HL.NumberFieldBase number) => NumberField(number, MacControlSize.Regular);

    /// <summary>Builds a field with a stepper for a number field the app made: for money, or to hear of each change.</summary>
    /// <remarks>
    /// An amount of money takes a <see cref="HL.DecimalField"/>, which is exact to the last digit:
    /// <code>
    /// var amount = new DecimalField { Min = 0, Step = 0.01m, LargeStep = 1, Format = s_dollars };
    /// Mac.NumberField(amount).Label("Amount")
    /// </code>
    /// <see cref="HL.NumberFieldBase.IsUnreadable"/> tells a field that holds no number from an empty one.
    /// </remarks>
    /// <param name="number">The number field, with its value, range, steps and format.</param>
    /// <param name="size">The field's size.</param>
    /// <returns>The node holding the field and the stepper.</returns>
    public static Node NumberField(HL.NumberFieldBase number, MacControlSize size)
    {
        var m = Metrics.Of(size);
        float half = (m.Height - 2) / 2;
        float stepperWidth = m.Height * 0.55f + 2;
        var field = Field(UI.TextField(), size, null).W(64).TextEnd();
        return number.Root(Div().FlexRow().ItemsCenter().Gap(4).Children(
            number.Input(field),
            number.Group(Div().FlexCol().W(stepperWidth).H(m.Height).Rounded(m.Radius).Bg(MacColors.SecondaryFill).OverflowHidden().Children(
                number.Increment(Half(Glyphs.Up, half, m.Radius)),
                number.Decrement(Half(Glyphs.Down, half, m.Radius)))))).StandsFor(field);
    }

    /// <summary>Builds a slider over a range, with an optional row of tick marks under it, as AppKit draws one.</summary>
    /// <remarks>
    /// The knob stays inside the track at both ends, as a Mac slider's does. The arrow keys step by <paramref name="step"/>,
    /// Page Up and Page Down by a tenth of the range, Home and End go to the ends.
    /// </remarks>
    /// <param name="value">The signal that holds the value.</param>
    /// <param name="min">The value at the slider's start.</param>
    /// <param name="max">The value at the slider's end.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="tickMarks">How many tick marks to draw under the track, from start to end; 0 for none.</param>
    /// <param name="size">The slider's size.</param>
    /// <param name="disabled">A function that says whether the slider is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The slider's node, 160 points wide unless the app sizes it.</returns>
    public static Node Slider(Signal<double> value, double min = 0, double max = 100, double step = 1, int tickMarks = 0,
        MacControlSize size = MacControlSize.Regular, Func<bool>? disabled = null)
    {
        var slider = new HL.Slider(value)
        {
            Min = min,
            Max = max,
            Step = step,
            Alignment = HL.ThumbAlignment.Edge,
            Disabled = disabled,
        };
        var (track, knobWidth, knobHeight) = size switch
        {
            MacControlSize.Mini => (3f, 12f, 10f),
            MacControlSize.Small => (4f, 16f, 12f),
            _ => (6f, 20f, 16f),
        };
        var thumb = slider.Thumb(Div().Top((track - knobHeight) / 2).W(knobWidth).H(knobHeight).Rounded(knobHeight / 2).Bg(MacColors.SliderKnob)
            .Shadow(new BoxShadow(Rgba.Black.WithAlpha(0.25f), new Point(0, 0.5f), 2, 0))
            .When(NodeStates.Disabled, static s => s.Bg(MacColors.DisabledKnob)));
        var root = Div().W(160).FlexCol().Gap(3).Child(
            slider.Control(Div().H(knobHeight + 2).FlexCol().JustifyCenter().Child(
                slider.Track(Div().H(track).Rounded(track / 2).Bg(MacColors.Off).Children(
                    slider.Indicator(Div().H(track).Rounded(track / 2).Bg(static t => t.Accent)
                        .When(NodeStates.Disabled, static s => s.Bg(MacColors.TertiaryLabel))),
                    thumb)))));
        if (tickMarks > 1)
        {
            var ticks = Div().FlexRow().JustifyBetween().Px(knobWidth / 2);
            for (int i = 0; i < tickMarks; i++)
            {
                ticks.Child(Div().W(1).H(4).Bg(MacColors.SecondaryLabel));
            }

            root.Child(ticks);
        }

        return slider.Root(root).StandsFor(thumb);
    }

    /// <summary>Builds a progress bar, as AppKit draws one: a share of a track filled with the accent color, or a sweep while there is no value (a bar that fades in and out, where the person asks for less motion).</summary>
    /// <param name="value">A function that gives the progress, read as a signal, or <see langword="null"/> while it is not known.</param>
    /// <param name="min">The value at which nothing is done.</param>
    /// <param name="max">The value at which everything is done.</param>
    /// <param name="size">The bar's size.</param>
    /// <returns>The bar's node, 160 points wide unless the app sizes it.</returns>
    public static Node ProgressBar(Func<double?> value, double min = 0, double max = 100, MacControlSize size = MacControlSize.Regular)
    {
        var progress = new HL.Progress(value) { Min = min, Max = max };
        float h = size switch { MacControlSize.Mini => 4, MacControlSize.Small => 6, _ => 8 };
        var track = Div().WFull().H(h).Rounded(h / 2).Bg(MacColors.Track).OverflowHidden();
        track.Children(
            progress.Indicator(Div().H(h).Rounded(h / 2).Bg(static t => t.Accent)
                .When(NodeStates.Indeterminate, static s => s.Hidden())),
            Div().Absolute().Left(0).Top(0).WFull().H(h).Show(() => value() is null, () => Sweep(track, h)));
        return progress.Root(Div().W(160).FlexCol().JustifyCenter().H(Metrics.Of(size).Height - 4).Child(progress.Track(track)));
    }

    /// <summary>Builds a spinning progress indicator, as AppKit draws one, for work whose length is not known.</summary>
    /// <remarks>
    /// It turns an eighth of a turn eight times a second on a timer, so it wakes the window only when it moves, and it rests
    /// while it is hidden or out of view.
    /// </remarks>
    /// <param name="size">The indicator's size: 10, 16 or 32 points across.</param>
    /// <param name="label">What it says to assistive technology.</param>
    /// <returns>The indicator's node.</returns>
    public static Node Spinner(MacControlSize size = MacControlSize.Regular, string label = "Busy")
    {
        float across = size switch { MacControlSize.Mini => 10, MacControlSize.Small => 16, _ => 32 };
        var turn = Signal(0);
        var ticker = Ticker(() => turn.Value = (turn.Peek() + 1) & 7);
        var spinner = Svg(Glyphs.Spinner).Size(across).TextColor(MacColors.SecondaryLabel).Role(Role.ProgressBar).Label(label)
            .Transform(() => Transform.Rotate(turn.Value * 45));
        Effect(() =>
        {
            if (spinner.IsShowing())
            {
                ticker.Start(TimeSpan.FromMilliseconds(125), TimeSpan.FromMilliseconds(125));
            }
            else
            {
                ticker.Stop();
            }
        });
        return spinner;
    }

    static Node Field(Node field, MacControlSize size, Func<bool>? disabled)
    {
        var m = Metrics.Of(size);
        field.H(m.Height).Px(size == MacControlSize.Mini ? 4 : 7).Py(0).Rounded(size == MacControlSize.Large ? 7 : m.Radius)
            .FixedTextSize().TextSize(m.FontSize).Border(1).Bg(MacColors.FieldBackground).BorderColor(MacColors.FieldBorder)
            .Focused(static s => s.Outline(3, 0, static t => t.Focus))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel));
        return disabled is null ? field : field.Disabled(disabled);
    }

    static Node Half(SvgDocument glyph, float height, float radius) =>
        Div().H(height).FlexRow().ItemsCenter().JustifyCenter().TextColor(MacColors.SecondaryLabel)
            .Active(static s => s.Bg(MacColors.Pressed))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel))
            .Child(Svg(glyph).Size(height + 2));

    static Node Sweep(Node track, float height)
    {
        var phase = Signal(0f);
        int onward = Mirrored ? -1 : 1;
        var frames = EveryFrame(dt => phase.Value = (phase.Peek() + (float)dt.TotalSeconds / 1.4f) % 1f);
        Effect(() =>
        {
            if (track.IsShowing())
            {
                frames.Resume();
            }
            else
            {
                frames.Pause();
            }
        });
        return Div().Absolute().Start(0).Top(0).W(() => Length.Fraction(Preferences.ReduceMotion ? 1 : 0.3f)).H(height).Rounded(height / 2).Bg(static t => t.Accent)
            .Opacity(() => Preferences.ReduceMotion ? 0.65f + 0.35f * MathF.Cos(phase.Value * MathF.Tau) : 1)
            .Transform(() =>
            {
                if (Preferences.ReduceMotion)
                {
                    return Transform.Identity;
                }

                float width = track.BoundsIn().Width;
                return Transform.Translate((phase.Value * width * 1.3f - width * 0.3f) * onward, 0);
            });
    }
}
