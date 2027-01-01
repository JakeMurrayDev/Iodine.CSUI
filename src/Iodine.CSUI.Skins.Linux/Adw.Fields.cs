using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>Builds an entry for a line of text, bound both ways to a signal, as libadwaita draws one.</summary>
    /// <remarks>While it has focus a ring in the accent color is drawn inside it, from a click or the keyboard. In a list of settings, use <see cref="EntryRow"/>.</remarks>
    /// <param name="value">The signal that holds the text.</param>
    /// <param name="placeholder">The text shown while the entry is empty, which also names it to assistive technology where it has no label; <see langword="null"/> for none.</param>
    /// <param name="label">What the entry is called, for assistive technology; <see langword="null"/> for its placeholder.</param>
    /// <param name="disabled">A function that says whether the entry is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The entry's node. It fills a column as any box does.</returns>
    public static Node Entry(Signal<string> value, string? placeholder = null, string? label = null, Func<bool>? disabled = null) =>
        Usable(Named(Well(UI.TextField(value, placeholder), NodeStates.Focused).Px(9).Py(5), label ?? placeholder), disabled);

    /// <summary>Builds a box for text of any length, bound both ways to a signal, as GNOME's apps draw a text view.</summary>
    /// <param name="value">The signal that holds the text.</param>
    /// <param name="placeholder">The text shown while the box is empty, which also names it to assistive technology where it has no label; <see langword="null"/> for none.</param>
    /// <param name="label">What the box is called, for assistive technology; <see langword="null"/> for its placeholder.</param>
    /// <param name="rows">How many lines high the box is.</param>
    /// <param name="disabled">A function that says whether the box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The box's node. It fills a column as any box does.</returns>
    public static Node TextView(Signal<string> value, string? placeholder = null, string? label = null, int rows = 4, Func<bool>? disabled = null) =>
        Usable(Named(Ringed(Edged(UI.TextArea(value, placeholder, rows).Rounded(12).Bg(static t => t.Surface), static t => t.Border), NodeStates.Focused),
            label ?? placeholder), disabled);

    /// <summary>Builds an entry that searches, with its magnifying glass and a button that clears it, as GTK draws one.</summary>
    /// <remarks>Escape clears the text; the clear button shows while there is text. With suggestions to show under it, use <see cref="SuggestionEntry{TKey}"/>.</remarks>
    /// <param name="value">The signal that holds the text searched for.</param>
    /// <param name="placeholder">The text shown while the entry is empty, which also names it to assistive technology.</param>
    /// <returns>The entry's node, 240 pixels wide unless the app sizes it.</returns>
    public static Node SearchEntry(Signal<string> value, string placeholder = "Search")
    {
        var field = Bare(UI.TextField(value, placeholder)).Role(Role.SearchBox).Label(placeholder);
        field.OnKeyDown(e =>
        {
            if (e.Key != Key.Escape || e.Modifiers != Modifiers.None || value.Peek().Length == 0)
            {
                return false;
            }

            value.Value = "";
            return true;
        });
        return Frame().Gap(6).Px(9).W(240).Children(SearchMark(), field, ClearButton(value, field)).StandsFor(field);
    }

    /// <summary>Builds an entry for a number with buttons that step it down and up, as libadwaita draws a spin button.</summary>
    /// <remarks>
    /// The entry takes only what could be part of a number in <paramref name="format"/>; Up and Down step it, and the
    /// buttons step it once on a click and again while held.
    /// </remarks>
    /// <param name="value">The signal that holds the number, or <see langword="null"/> while the entry is empty.</param>
    /// <param name="min">The least value, or <see langword="null"/> for none.</param>
    /// <param name="max">The greatest value, or <see langword="null"/> for none.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="format">How the number is read and written; <see langword="null"/> for a plain decimal.</param>
    /// <param name="label">What the entry is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="disabled">A function that says whether the spin button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The spin button's node, 140 pixels wide unless the app sizes it.</returns>
    public static Node SpinButton(Signal<double?> value, double? min = null, double? max = null, double step = 1,
        HL.NumberFormat? format = null, string? label = null, Func<bool>? disabled = null)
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
        return SpinButton(number, label);
    }

    /// <summary>Builds a spin button for a number field the app made, without a name of its own.</summary>
    /// <param name="number">The number field.</param>
    /// <returns>The spin button's node, 140 pixels wide unless the app sizes it.</returns>
    /// <remarks>See <see cref="SpinButton(HL.NumberFieldBase, string)"/>.</remarks>
    public static Node SpinButton(HL.NumberFieldBase number) => SpinButton(number, null);

    /// <summary>Builds a spin button for a number field the app made: for money, or to hear of each change.</summary>
    /// <remarks>
    /// An amount of money takes a <see cref="HL.DecimalField"/>, which is exact to the last digit:
    /// <code>
    /// var amount = new DecimalField { Min = 0, Step = 0.01m, LargeStep = 1, Format = s_dollars };
    /// Adw.SpinButton(amount, "Amount")
    /// </code>
    /// <see cref="HL.NumberFieldBase.IsUnreadable"/> tells an entry that holds no number from an empty one.
    /// </remarks>
    /// <param name="number">The number field, with its value, range, steps and format.</param>
    /// <param name="label">What the entry is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <returns>The spin button's node, 140 pixels wide unless the app sizes it.</returns>
    public static Node SpinButton(HL.NumberFieldBase number, string? label)
    {
        var field = Named(Bare(UI.TextField()).W(0).Px(9).TabularNums(), label);
        return number.Root(number.Group(Dims(Frame().W(140).OverflowHidden().Children(
            number.Input(field),
            number.Decrement(Step(Glyphs.Minus)),
            number.Increment(Step(Glyphs.Plus)))))).StandsFor(field);
    }

    static Node Step(SvgDocument glyph) =>
        Eased(Div().W(33).FlexNone().SelfStretch().FlexRow().ItemsCenter().JustifyCenter().BorderS(1).BorderSColor(AdwColors.Share10)
            .Hover(static s => s.Bg(AdwColors.Share7))
            .Active(static s => s.Bg(AdwColors.Share16))
            .Child(Glyph(glyph)));

    /// <summary>Builds a slider over a range, with an optional row of marks under it, as libadwaita draws a scale.</summary>
    /// <remarks>
    /// The arrow keys step by <paramref name="step"/>, Page Up and Page Down by a tenth of the range, Home and End go to
    /// the ends. With marks, the knob has a point toward them.
    /// </remarks>
    /// <param name="value">The signal that holds the value.</param>
    /// <param name="min">The value at the scale's start.</param>
    /// <param name="max">The value at the scale's end.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="marks">How many marks to draw under the trough, from start to end; 0 for none.</param>
    /// <param name="label">What the scale is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="disabled">A function that says whether the scale is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The scale's node, 200 pixels wide unless the app sizes it.</returns>
    public static Node Scale(Signal<double> value, double min = 0, double max = 100, double step = 1, int marks = 0,
        string? label = null, Func<bool>? disabled = null)
    {
        const float Knob = 20, Trough = 4, High = 34, Pad = 12, MarksTop = 28;
        var slider = new HL.Slider(value)
        {
            Min = min,
            Max = max,
            Step = step,
            Disabled = disabled,
        };
        var over = Signal(false);
        bool Off() => disabled is not null && disabled();
        var area = Div().H(High).Px(Pad).FlexCol().JustifyCenter().OnHover(h => over.Value = h);
        if (marks > 1)
        {
            var row = Div().Absolute().Start(Pad).End(Pad).Top(MarksTop).FlexRow().JustifyBetween();
            for (int i = 0; i < marks; i++)
            {
                row.Child(Div().W(1).H(6).Bg(t => Off() ? AdwColors.Faded(t.TextMuted) : t.TextMuted));
            }

            area.Child(row);
        }

        var knob = Div().Size(Knob).Bg(t => over.Value || slider.Dragging ? AdwColors.KnobHover(t) : AdwColors.Knob(t));
        if (marks > 1)
        {
            knob.Rounded(new Corners(Knob / 2, Knob / 2, 0, Knob / 2)).Transform(Transform.Rotate(45))
                .Shadow(new BoxShadow(AdwColors.Ink.WithAlpha(0.1f), default, 0, 1), new BoxShadow(AdwColors.Ink.WithAlpha(0.2f), new Point(1, 1), 4, 0));
        }
        else
        {
            knob.RoundedFull()
                .Shadow(new BoxShadow(AdwColors.Ink.WithAlpha(0.1f), default, 0, 1), new BoxShadow(AdwColors.Ink.WithAlpha(0.2f), new Point(0, 2), 4, 0));
        }

        KnobOff(knob, disabled, AdwColors.Knob, new BoxShadows(new BoxShadow(AdwColors.Ink.WithAlpha(0.05f), default, 0, 1)));
        var thumb = slider.Thumb(Div().Top((Trough - Knob) / 2).Size(Knob).RoundedFull()
            .FocusVisible(static s => s.Outline(2, 0, static t => t.Focus)).Child(knob));
        var root = slider.Root(Div().W(200).FlexCol().Child(slider.Control(area.Child(
            slider.Track(Eased(Div().H(Trough).Rounded(Trough / 2)
                .Bg(t => Off() ? AdwColors.Faded(AdwColors.Trough(t)) : over.Value ? AdwColors.TroughHover(t) : AdwColors.Trough(t)).Children(
                slider.Indicator(Eased(Div().H(Trough).Rounded(Trough / 2).Bg(t => Off() ? AdwColors.OnFaded(t, t.Accent) : over.Value ? t.AccentHover : t.Accent))),
                thumb)))))));
        return Named(Named(root, label).StandsFor(thumb), label);
    }

    /// <summary>Builds a progress bar, as libadwaita draws one: a share of a trough filled with the accent color, or a block that goes to and fro while there is no value (a bar that fades in and out, where the person asks for less motion).</summary>
    /// <param name="value">A function that gives the progress, read as a signal, or <see langword="null"/> while it is not known.</param>
    /// <param name="min">The value at which nothing is done.</param>
    /// <param name="max">The value at which everything is done.</param>
    /// <param name="label">What the bar is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <returns>The bar's node, 150 pixels wide unless the app sizes it.</returns>
    public static Node ProgressBar(Func<double?> value, double min = 0, double max = 100, string? label = null)
    {
        const float Height = 8;
        var progress = new HL.Progress(value) { Min = min, Max = max };
        var track = Div().WFull().H(Height).Rounded(Height / 2).OverflowHidden().Bg(AdwColors.Trough);
        track.Children(
            progress.Indicator(Div().H(Height).Rounded(Height / 2).Bg(static t => t.Accent)
                .When(NodeStates.Indeterminate, static s => s.Hidden())),
            Div().Absolute().Left(0).Top(0).WFull().H(Height).Show(() => value() is null, () => ToAndFro(track, Height)));
        return Named(progress.Root(Div().W(150).FlexCol().JustifyCenter().Child(progress.Track(track))), label);
    }

    /// <summary>Builds a spinner, as libadwaita draws one: an arc that turns while work goes on (one that fades in and out in place of turning, where the person asks for less motion).</summary>
    /// <remarks>It draws frames only while it shows.</remarks>
    /// <param name="size">How many pixels the spinner is across; libadwaita's are 16 beside text and grow to 64 at the most.</param>
    /// <param name="label">What it says to assistive technology.</param>
    /// <returns>The spinner's node.</returns>
    public static Node Spinner(float size = 32, string label = "Busy")
    {
        var turned = Signal(0);
        double at = 0;
        var ring = new HL.Progress(static () => null).Root(Div().Size(size).FlexNone().Label(label));
        Running(ring, dt =>
        {
            at = (at + dt.TotalSeconds / 1.2) % 1;
            turned.Value = (int)(at * 60);
        });
        return ring.Child(Svg(Glyphs.Arc).Size(size)
            .Opacity(() => Preferences.ReduceMotion ? Pulse(turned.Value / 60f) : 1)
            .Transform(() => Preferences.ReduceMotion ? Transform.Identity : Transform.Rotate(turned.Value * 6)));
    }

    static float Pulse(float phase) => 0.65f + 0.35f * MathF.Cos(phase * MathF.Tau);

    static void Running(Node shown, Action<TimeSpan> frame)
    {
        var frames = EveryFrame(frame);
        Effect(() =>
        {
            if (shown.IsShowing())
            {
                frames.Resume();
            }
            else
            {
                frames.Pause();
            }
        });
    }

    static Node ToAndFro(Node track, float height)
    {
        const float Block = 0.2f;
        var phase = Signal(0f);
        int onward = Mirrored ? -1 : 1;
        Running(track, dt => phase.Value = (phase.Peek() + (float)dt.TotalSeconds / 2f) % 1f);
        return Div().Absolute().Start(0).Top(0).W(static () => Length.Fraction(Preferences.ReduceMotion ? 1 : Block)).H(height).Rounded(height / 2)
            .Bg(static t => t.Accent)
            .Opacity(() => Preferences.ReduceMotion ? Pulse(phase.Value) : 1)
            .Transform(() => Preferences.ReduceMotion
                ? Transform.Identity
                : Transform.Translate((1 - MathF.Abs(1 - 2 * phase.Value)) * track.BoundsIn().Width * (1 - Block) * onward, 0));
    }

    /// <summary>What text is typed into: a faint fill, with a ring in the accent color inside it while <paramref name="lit"/> is on.</summary>
    static Node Well(Node node, NodeStates lit) =>
        Ringed(Edged(node.MinH(34).Rounded(9).Bg(AdwColors.Share10), AdwColors.Edge), lit);

    /// <summary>Draws a node's edge as a line inside it, in place of a border: a text field gives its border colors of its own as focus comes and goes.</summary>
    static Node Edged(Node node, Func<Theme, Rgba> color) =>
        node.Border(0).Bind(() => color(Themes.Current), static (n, c) => n.Shadow(new BoxShadow(c, default, 0, 1, Inset: true)));

    static Node Ringed(Node node, NodeStates lit) =>
        node.FocusRing(false).When(lit, static s => s.Outline(2, -2, static t => t.Focus));

    static Node Usable(Node field, Func<bool>? disabled) => disabled is null ? field : Dims(field.Disabled(disabled));

    static Node Frame() => Well(Div().FlexRow().ItemsCenter(), NodeStates.FocusWithin);

    static Node Bare(Node field) => Plain(field).Py(5).Flex1();

    static Node Plain(Node field) => field.Bg(Rgba.Transparent).Border(0).Px(0).Py(0).MinW(0);

    static Node ClearButton(Signal<string> value, Node field) =>
        Div().Size(16).FlexNone().Role(Role.Button).Label("Clear").Hidden(() => value.Value.Length == 0).Child(Glyph(Glyphs.Close))
            .Opacity(0.7f)
            .Hover(static s => s.Opacity(1))
            .Active(static s => s.Opacity(0.8f))
            .OnClick(_ =>
            {
                value.Value = "";
                field.Focus();
            })
            .Focusable(false).KeepsFocus();

    static Node SearchMark() => Glyph(Glyphs.Search).Opacity(0.7f).PointerPassThrough();
}
