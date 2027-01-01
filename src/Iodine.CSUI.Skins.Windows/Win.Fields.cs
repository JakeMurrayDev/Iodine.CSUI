using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Builds a text box bound both ways to a signal, as WinUI draws one.</summary>
    /// <remarks>While it has focus its bottom line is the accent color, two pixels thick, from a click or the keyboard.</remarks>
    /// <param name="value">The signal that holds the text.</param>
    /// <param name="placeholder">The text shown while the box is empty, which also names it to assistive technology where it has no header; <see langword="null"/> for none.</param>
    /// <param name="header">The title over the box, which also names it; <see langword="null"/> for none.</param>
    /// <param name="rows">How many lines high the box is: 1 for a single line, more for text that wraps and takes Enter.</param>
    /// <param name="disabled">A function that says whether the box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The box's node, or a node holding the header and the box. It fills a column as any box does.</returns>
    public static Node TextBox(Signal<string> value, string? placeholder = null, string? header = null, int rows = 1, Func<bool>? disabled = null)
    {
        var field = Typed(rows > 1 ? UI.TextArea(value, placeholder, rows) : UI.TextField(value, placeholder));
        if (disabled is not null)
        {
            field.Disabled(disabled);
        }

        return Headed(header, Look(field, placeholder, header));
    }

    /// <summary>Builds a text box that edits a value the app keeps elsewhere, as WinUI draws one. It holds the draft itself, and hands it over as focus leaves it or on Enter.</summary>
    /// <remarks><see cref="UI.Commits"/> says when it commits, what Escape does, and how it works in a form.</remarks>
    /// <param name="value">The value the box shows, read as a signal.</param>
    /// <param name="commit">Takes the finished text. It is called only for a text other than the value.</param>
    /// <returns>The box's node. It fills a column as any box does.</returns>
    public static Node TextBox(Func<string> value, Action<string> commit) => TextBox(value, commit, null, 1);

    /// <summary>Builds a text box of one line or several that edits a value the app keeps elsewhere, as WinUI draws one. It holds the draft itself, and hands it over as focus leaves it or, in one line, on Enter.</summary>
    /// <remarks>
    /// <see cref="UI.Commits"/> says when it commits, what Escape does, and how it works in a form. A box with a header is one bound
    /// to a signal, which then holds the draft: <c>TextBox(draft, header: "Notes").Commits(value, commit)</c>.
    /// </remarks>
    /// <param name="value">The value the box shows, read as a signal.</param>
    /// <param name="commit">Takes the finished text. It is called only for a text other than the value.</param>
    /// <param name="placeholder">The text shown while the box is empty, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="rows">How many lines high the box is: 1 for a single line, more for text that wraps and takes Enter.</param>
    /// <returns>The box's node. It fills a column as any box does.</returns>
    public static Node TextBox(Func<string> value, Action<string> commit, string? placeholder, int rows) =>
        Look(Typed(rows > 1 ? UI.TextArea(placeholder: placeholder, rows: rows) : UI.TextField(placeholder: placeholder)), placeholder, null).Commits(value, commit);

    static Node Typed(Node field) => Well(field, NodeStates.Focused).MinH(32).Px(10).Pt(5).Pb(6);

    /// <summary>Builds a text box that searches, with its magnifying glass and a button that clears it, as WinUI draws one.</summary>
    /// <remarks>Escape clears the text; the clear button shows while there is text. With suggestions to show under it, use <see cref="AutoSuggestBox{TKey}"/>.</remarks>
    /// <param name="value">The signal that holds the text searched for.</param>
    /// <param name="placeholder">The text shown while the box is empty, which also names it to assistive technology.</param>
    /// <returns>The box's node, 240 pixels wide unless the app sizes it.</returns>
    public static Node SearchBox(Signal<string> value, string placeholder = "Search")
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
        return SearchFrame().Children(field, ClearButton(value, field), SearchMark()).StandsFor(field);
    }

    /// <summary>Builds a box for a number with buttons that step it, as WinUI draws one with its buttons inside.</summary>
    /// <remarks>
    /// The box takes only what could be part of a number in <paramref name="format"/>; Up and Down step it, and the buttons
    /// step it once on a click and again while held.
    /// </remarks>
    /// <param name="value">The signal that holds the number, or <see langword="null"/> while the box is empty.</param>
    /// <param name="min">The least value, or <see langword="null"/> for none.</param>
    /// <param name="max">The greatest value, or <see langword="null"/> for none.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="format">How the number is read and written; <see langword="null"/> for a plain decimal.</param>
    /// <param name="header">The title over the box, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The box's node, or a node holding the header and the box, 160 pixels wide unless the app sizes it.</returns>
    public static Node NumberBox(Signal<double?> value, double? min = null, double? max = null, double step = 1,
        HL.NumberFormat? format = null, string? header = null, Func<bool>? disabled = null)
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
        return NumberBox(number, header);
    }

    /// <summary>Builds a box for a number field the app made, without a header.</summary>
    /// <param name="number">The number field.</param>
    /// <returns>The box's node, 160 pixels wide unless the app sizes it.</returns>
    /// <remarks>See <see cref="NumberBox(HL.NumberFieldBase, string)"/>.</remarks>
    public static Node NumberBox(HL.NumberFieldBase number) => NumberBox(number, null);

    /// <summary>Builds a box for a number field the app made, as WinUI draws one: for money, or to hear of each change.</summary>
    /// <remarks>
    /// An amount of money takes a <see cref="HL.DecimalField"/>, which is exact to the last digit:
    /// <code>
    /// var amount = new DecimalField { Min = 0, Step = 0.01m, LargeStep = 1, Format = s_dollars };
    /// Win.NumberBox(amount, "Amount")
    /// </code>
    /// <see cref="HL.NumberFieldBase.IsUnreadable"/> tells a box that holds no number from an empty one.
    /// </remarks>
    /// <param name="number">The number field, with its value, range, steps and format.</param>
    /// <param name="header">The title over the box, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <returns>The box's node, or a node holding the header and the box, 160 pixels wide unless the app sizes it.</returns>
    public static Node NumberBox(HL.NumberFieldBase number, string? header)
    {
        var field = Bare(UI.TextField()).W(0);
        var box = number.Root(number.Group(Frame().MinW(120).Children(
            number.Input(field),
            number.Increment(Inside(Glyphs.Up, 32)),
            number.Decrement(Inside(Glyphs.Down, 32))))).StandsFor(field);
        return Headed(header, box).W(160);
    }

    /// <summary>Builds a slider over a range, with an optional row of tick marks under it, as WinUI draws one.</summary>
    /// <remarks>
    /// The arrow keys step by <paramref name="step"/>, Page Up and Page Down by a tenth of the range, Home and End go to
    /// the ends.
    /// </remarks>
    /// <param name="value">The signal that holds the value.</param>
    /// <param name="min">The value at the slider's start.</param>
    /// <param name="max">The value at the slider's end.</param>
    /// <param name="step">How far one step moves the value.</param>
    /// <param name="tickMarks">How many tick marks to draw under the track, from start to end; 0 for none.</param>
    /// <param name="header">The title over the slider, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the slider is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The slider's node, 200 pixels wide unless the app sizes it.</returns>
    public static Node Slider(Signal<double> value, double min = 0, double max = 100, double step = 1, int tickMarks = 0,
        string? header = null, Func<bool>? disabled = null)
    {
        const float Thumb = 20, Track = 4;
        var slider = new HL.Slider(value)
        {
            Min = min,
            Max = max,
            Step = step,
            Alignment = HL.ThumbAlignment.Edge,
            Disabled = disabled,
        };
        var over = Signal(false);
        var dot = Div().Size(12).RoundedFull().Bg(t => disabled is not null && disabled() ? WinColors.AccentDisabled(t) : t.Accent)
            .Transform(() => Transform.Scale(slider.Dragging ? 0.71f : over.Value ? 1.167f : 0.86f))
            .Transition(StyleProps.Transform, 167, s_settle);
        var root = Div().W(200).FlexCol();
        if (header is not null)
        {
            root.Child(slider.Label(Text(header)));
        }

        var area = Div().H(32).FlexCol().JustifyCenter();
        if (tickMarks > 1)
        {
            var ticks = Div().Absolute().Start(Thumb / 2).End(Thumb / 2).Top(22).FlexRow().JustifyBetween();
            for (int i = 0; i < tickMarks; i++)
            {
                ticks.Child(Div().W(1).H(4).Bg(WinColors.Outlined));
            }

            area.Child(ticks);
        }

        var thumb = slider.Thumb(Erring(Raised(Div().Top((Track - Thumb) / 2).Size(Thumb).RoundedFull().FlexRow().ItemsCenter().JustifyCenter().Bg(WinColors.Thumb)
            .OnHover(h => over.Value = h).Child(dot))));
        root.Child(slider.Control(area.Child(
            slider.Track(Div().H(Track).Rounded(2).Bg(t => disabled is not null && disabled() ? WinColors.StrongDisabled(t) : WinColors.Outlined(t)).Children(
                slider.Indicator(Div().H(Track).Rounded(2).Bg(static t => t.Accent)
                    .When(NodeStates.Disabled, static s => s.Bg(WinColors.AccentDisabled))),
                thumb)))));
        return slider.Root(root).StandsFor(thumb);
    }

    /// <summary>Builds a progress bar, as WinUI draws one: a share of a thin line filled with the accent color, or a sweep while there is no value (a bar that fades in and out, where the person asks for less motion).</summary>
    /// <param name="value">A function that gives the progress, read as a signal, or <see langword="null"/> while it is not known.</param>
    /// <param name="min">The value at which nothing is done.</param>
    /// <param name="max">The value at which everything is done.</param>
    /// <returns>The bar's node, 200 pixels wide unless the app sizes it.</returns>
    public static Node ProgressBar(Func<double?> value, double min = 0, double max = 100)
    {
        const float Height = 3;
        var progress = new HL.Progress(value) { Min = min, Max = max };
        var track = Div().WFull().H(Height).Rounded(Height / 2).OverflowHidden();
        track.Children(
            Div().Absolute().Start(0).End(0).Top(1).H(1).Bg(WinColors.Outlined).Hidden(() => value() is null),
            progress.Indicator(Div().H(Height).Rounded(Height / 2).Bg(static t => t.Accent)
                .When(NodeStates.Indeterminate, static s => s.Hidden())),
            Div().Absolute().Left(0).Top(0).WFull().H(Height).Show(() => value() is null, () => Sweep(track, Height)));
        return progress.Root(Div().W(200).FlexCol().JustifyCenter().Child(progress.Track(track)));
    }

    /// <summary>Builds a progress ring, as WinUI draws one: an arc of the accent color that turns while work goes on, or that shows how much is done (one that fades in and out in place of turning, where the person asks for less motion).</summary>
    /// <remarks>A ring that turns draws frames only while it shows.</remarks>
    /// <param name="value">A function that gives the progress from 0 to 100, read as a signal, or <see langword="null"/>, as its result too, for a ring that turns.</param>
    /// <param name="size">How many pixels the ring is across; WinUI's is 32, and 16 at the least.</param>
    /// <param name="label">What it says to assistive technology.</param>
    /// <returns>The ring's node.</returns>
    public static Node ProgressRing(Func<double?>? value = null, float size = 32, string label = "Busy")
    {
        var progress = new HL.Progress(value ?? (static () => null));
        var ring = progress.Root(Div().Size(size).FlexNone().Label(label));
        if (value is null)
        {
            return ring.Child(Turning(ring, size));
        }

        return ring.Children(
            Canvas(() => (Part: value() is { } v ? (float)Math.Clamp(v / 100, 0, 1) : 0, Color: Themes.Current.Accent),
                (c, now) => Arc(c, size, now.Part, now.Color)).Size(size),
            Div().Absolute().Start(0).Top(0).Show(() => value() is null, () => Turning(ring, size)));
    }

    static void Arc(Canvas canvas, float size, float part, Rgba color)
    {
        if (part <= 0)
        {
            return;
        }

        float thick = size / 8, r = (size - thick) / 2, middle = size / 2;
        float angle = MathF.Min(part, 0.9999f) * MathF.Tau;
        var path = new PathBuilder().MoveTo(middle, middle - r)
            .ArcTo(r, r, 0, part > 0.5f, true, middle + r * MathF.Sin(angle), middle - r * MathF.Cos(angle)).ToPath();
        canvas.Stroke(path, new StrokeStyle(thick, LineCap.Round), color);
    }

    /// <summary>An arc that turns by six degrees at a time, so that a turn draws sixty pictures and keeps them.</summary>
    static Node Turning(Node ring, float size)
    {
        var turned = Signal(0);
        double at = 0;
        Running(ring, dt =>
        {
            at = (at + dt.TotalSeconds / 1.2) % 1;
            turned.Value = (int)(at * 60);
        });
        return Svg(Glyphs.Ring).Size(size).TextColor(static t => t.Accent)
            .Opacity(() => Preferences.ReduceMotion ? Pulse(turned.Value / 60f) : 1)
            .Transform(() => Preferences.ReduceMotion ? Transform.Identity : Transform.Rotate(turned.Value * 6));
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

    static Node Sweep(Node track, float height)
    {
        const float Length = 0.4f;
        var phase = Signal(0f);
        int onward = Mirrored ? -1 : 1;
        Running(track, dt => phase.Value = (phase.Peek() + (float)dt.TotalSeconds / 2f) % 1f);
        return Div().Absolute().Start(0).Top(0).W(static () => Iodine.CSUI.Length.Fraction(Preferences.ReduceMotion ? 1 : Length)).H(height).Rounded(height / 2)
            .Bg(static t => t.Accent)
            .Opacity(() => Preferences.ReduceMotion ? Pulse(phase.Value) : 1)
            .Transform(() =>
            {
                if (Preferences.ReduceMotion)
                {
                    return Transform.Identity;
                }

                float width = track.BoundsIn().Width;
                return Transform.Translate((phase.Value * width * (1 + Length) - width * Length) * onward, 0);
            });
    }

    /// <summary>The look of what text is typed into, lit while <paramref name="lit"/> is on, and edged in the color for errors while invalid.</summary>
    static Node Well(Node node, NodeStates lit) =>
        Erring(node.Rounded(4).Border(1).BorderColor(WinColors.Edge).BorderBColor(WinColors.Outlined).Bg(WinColors.Control)
            .Hover(static s => s.Bg(WinColors.ControlHover))
            .When(lit, static s => Lit(s.Bg(WinColors.InputActive).BorderColor(WinColors.Edge).BorderBColor(static t => t.Accent), Themes.Current.Accent)))
            .When(NodeStates.Invalid | lit, static s => Lit(s, Themes.Current.Danger))
            .When(NodeStates.Disabled, static s => s.Bg(WinColors.ControlDisabled).BorderColor(WinColors.Edge).TextColor(static t => t.TextDisabled));

    /// <summary>A second pixel over the bottom line, in the line's color.</summary>
    static StyleScope Lit(StyleScope s, Rgba line) => s.Shadow(new BoxShadow(line, new Point(0, -1), 0, 0, Inset: true));

    /// <summary>A control whose whole edge takes the color for errors while it is invalid, as thick as it was.</summary>
    static Node Erring(Node node) => node.When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger));

    static Node Frame() => Well(Div().FlexRow().ItemsCenter().MinH(32).Ps(10).Pe(4), NodeStates.FocusWithin);

    static Node SearchFrame() => Frame().W(240);

    static Node Bare(Node field) => field.Bg(Rgba.Transparent).Border(0).Px(0).Pt(4).Pb(5).Flex1();

    static Node Inside(SvgDocument glyph, float width) =>
        Div().W(width).MinH(24).FlexNone().Rounded(4).FlexRow().ItemsCenter().JustifyCenter().TextColor(static t => t.TextMuted)
            .Hover(static s => s.Bg(WinColors.Hovered))
            .Active(static s => s.Bg(WinColors.Pressed))
            .When(NodeStates.Disabled, static s => s.Bg(Rgba.Transparent).TextColor(static t => t.TextDisabled))
            .Child(Glyph(glyph));

    static Node ClearButton(Signal<string> value, Node field) =>
        Inside(Glyphs.Close, 28).Role(Role.Button).Label("Clear").Hidden(() => value.Value.Length == 0)
            .OnClick(_ =>
            {
                value.Value = "";
                field.Focus();
            })
            .Focusable(false).KeepsFocus();

    static Node SearchMark() =>
        Div().W(28).FlexNone().FlexRow().ItemsCenter().JustifyCenter().TextColor(static t => t.TextMuted).PointerPassThrough().Child(Glyph(Glyphs.Search));
}
