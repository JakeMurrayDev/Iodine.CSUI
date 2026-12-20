using Iodine.CSUI;

using Parts = Iodine.Headless.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

/// <summary>
/// The playground's own look: pages, cards, buttons and the controls its pages are tuned with. The controls are the
/// headless primitives (a switch, a slider, a radio group drawn as segments) with styles from the theme's tokens, so
/// every page also shows them in use, in light and dark.
/// </summary>
static class Kit
{
    /// <summary>A page: a title, a line saying what it shows, then its sections, scrolling.</summary>
    public static Node Page(string title, string summary, params ReadOnlySpan<Node> sections)
    {
        var column = Div().FlexCol().Gap(20).Px(32).Py(28).MaxW(1180).Children(
            Div().FlexCol().Gap(6).Children(
                Text(title).TextSize(26).Bold().Heading(1),
                Text(summary).TextColor(static t => t.TextMuted).Leading(1.45f)));
        foreach (var s in sections)
        {
            column.Child(s);
        }

        return Div().SizeFull().OverflowYScroll().Child(column);
    }

    /// <summary>A width for text to stand in, which grows as the person's text does, as far as 1.6 times.</summary>
    public static Node TextW(this Node node, float width) => node.W(() => width * MathF.Min(Preferences.TextScale, 1.6f));

    /// <summary>A card: a title, an optional note under it, and what it shows.</summary>
    public static Node Section(string title, string? note, params ReadOnlySpan<Node> content)
    {
        var card = Div().FlexCol().Gap(14).P(18).Rounded(10).Border(1)
            .Bg(static t => t.Surface).BorderColor(static t => t.Border)
            .Child(Div().FlexCol().Gap(4).Children(
                Text(title).TextSize(16).SemiBold().Heading(2),
                note is null ? Div().Hidden(true) : Text(note).TextSm().TextColor(static t => t.TextMuted).Leading(1.45f)));
        foreach (var c in content)
        {
            card.Child(c);
        }

        return card;
    }

    /// <summary>What a demo shows on the left, and the controls that tune it on the right.</summary>
    public static Node Split(Node stage, Node controls) =>
        Div().Flex().Gap(18).ItemsStart().Children(
            stage.Flex1().MinW(0),
            controls.W(() => 280 * MathF.Min(Preferences.TextScale, 1.3f)).FlexNone().FlexCol().Gap(12).P(14).Rounded(8).Bg(static t => t.Background));

    /// <summary>A stage: a box to show something in, with a little room around it.</summary>
    public static Node Stage(float height = 0)
    {
        var stage = Div().P(16).Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.Background);
        return height > 0 ? stage.MinH(height) : stage;
    }

    /// <summary>Built again from <paramref name="build"/> whenever <paramref name="key"/> gives a different value.</summary>
    public static Node Rebuild<T>(Func<T> key, Func<T, Node> build) where T : notnull =>
        Div().For<T>(() => [key()], build);

    public static Node Row(params ReadOnlySpan<Node> items) => Div().Flex().FlexWrap().ItemsCenter().Gap(8).Children(items);
    public static Node Column(params ReadOnlySpan<Node> items) => Div().FlexCol().Gap(8).Children(items);
    public static Node Grid(float minWidth, params ReadOnlySpan<Node> items) => Div().Gap(16).Children(items)
        .Bind(static () => MathF.Min(Preferences.TextScale, 1.5f), (n, larger) => n.GridColsFill(minWidth * larger));

    public static Node Note(string text) => Text(text).TextSm().TextColor(static t => t.TextMuted).Leading(1.45f);
    public static Node Heading(string text) => Text(text).TextXs().SemiBold().TextColor(static t => t.TextMuted);

    public static Node Code(string text) =>
        Div().Px(12).Py(10).Rounded(6).Bg(static t => t.Background).Border(1).BorderColor(static t => t.Border)
            .Child(Text(text).FontMono().TextSize(12).Leading(1.5f).Selectable());

    public static Node Kbd(string keys) =>
        Div().Px(6).Py(1).Rounded(4).Border(1).BorderColor(static t => t.BorderStrong).Bg(static t => t.SurfaceRaised)
            .Child(Text(keys).TextXs().FontMono());

    public static Node Tag(string text) =>
        Div().Px(8).Py(2).Rounded(10).Bg(static t => t.SurfaceRaised).Child(Text(text).TextXs().Medium());

    /// <summary>A button: Enter and Space press it, and focus from the keyboard draws the ring.</summary>
    public static Node Button(string label, Action click, Func<bool>? disabled = null) =>
        ButtonBox(Div()).OnClick(_ => click()).Child(Text(label)).Disabled(disabled ?? Never, Dim);

    /// <summary>A button filled with the accent colour.</summary>
    public static Node Primary(string label, Action click, Func<bool>? disabled = null) =>
        Div().Px(12).Py(6).MinH(32).Flex().ItemsCenter().JustifyCenter().Rounded(6).Cursor(CursorStyle.Pointer)
            .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Medium().TextSm()
            .Hover(static s => s.Bg(static t => t.AccentHover)).Active(static s => s.Bg(static t => t.AccentPressed))
            .Transition(StyleProps.Colors, 100)
            .OnClick(_ => click()).Child(Text(label))
            .Disabled(disabled ?? Never, static s => s.Bg(static t => t.Border).TextColor(static t => t.TextDisabled).Cursor(CursorStyle.Arrow));

    /// <summary>The look of a plain button, for parts that press (a trigger, a close button).</summary>
    public static Node ButtonBox(Node node) =>
        // At least 32 high, taller where a narrow column wraps the label.
        node.Px(12).Py(5).MinH(32).Flex().ItemsCenter().JustifyCenter().Gap(6).Rounded(6).Border(1).TextSm().Medium()
            .Cursor(CursorStyle.Pointer)
            .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
            .Hover(static s => s.Bg(static t => t.Border))
            .Active(static s => s.BorderColor(static t => t.BorderStrong))
            .When(NodeStates.Open, static s => s.BorderColor(static t => t.Accent))
            .Transition(StyleProps.Colors, 100);

    /// <summary>The look of a popup's surface.</summary>
    public static Node Surface(Node node) =>
        node.FlexCol().P(4).Rounded(8).Border(1).Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border).ShadowLg();

    /// <summary>The look of an item in a list or menu: highlighted under the pointer or the keys.</summary>
    public static Node Item(Node node) =>
        node.Px(10).Py(6).Rounded(5).TextSm().Cursor(CursorStyle.Pointer)
            .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
            .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled));

    /// <summary>The look of a text field.</summary>
    public static Node Field(Node field) =>
        field.MinH(32).Px(10).Rounded(6).Border(1).TextSm();

    /// <summary>The colour of what moves on a track: white, but for someone who asks for more contrast, whose track may be light.</summary>
    public static Rgba Knob(Theme theme) => Preferences.IncreaseContrast ? theme.Background : Rgba.White;

    static readonly Func<bool> Never = static () => false;
    static void Dim(StyleScope s) => s.TextColor(static t => t.TextDisabled);

    /// <summary>A switch with its label: pressing either flips it.</summary>
    public static Node Switch(string label, Signal<bool> value)
    {
        var caption = Text(label).TextSm().FlexShrink().MinW(0);
        var control = Parts.Switch.Root(() =>
        {
            Parts.Switch.Label(caption);
            return Div().W(34).H(20).FlexNone().P(2).Rounded(10).Flex().Cursor(CursorStyle.Pointer)
                .Bg(static t => t.BorderStrong)
                .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent))
                .Transition(StyleProps.Colors, 120)
                .Child(Parts.Switch.Thumb(Div().Size(16).Rounded(8).Bg(Knob).ShadowSm()
                    .Transform(() => Transform.Translate(value.Value ? 14 : 0, 0))
                    .Transition(StyleProps.Transform, 140, Easing.EaseOut)));
        }, value);
        return Div().Flex().ItemsCenter().Gap(10).Children(control, caption);
    }

    /// <summary>A slider with its label and value.</summary>
    public static Node Slider(string label, Signal<double> value, double min, double max, double step = 1, string format = "0")
    {
        var caption = Text(label).TextSm();
        var control = Parts.Slider.Root(() =>
        {
            Parts.Slider.Label(caption);
            return Div().WFull().Child(
                Parts.Slider.Control(Div().H(18).JustifyCenter().Cursor(CursorStyle.Pointer).Child(
                    Parts.Slider.Track(Div().H(4).Rounded(2).Bg(static t => t.BorderStrong).Children(
                        Parts.Slider.Indicator(Div().H(4).Rounded(2).Bg(static t => t.Accent)),
                        Parts.Slider.Thumb(Div().Top(-6).Size(16).Rounded(8).Bg(Knob).Border(1)
                            .BorderColor(static t => t.BorderStrong).ShadowSm()
                            .When(NodeStates.Dragging, static s => s.BorderColor(static t => t.Accent))))))));
        }, value, min: min, max: max, step: step, largeStep: Math.Max(step, (max - min) / 10));
        return Div().FlexCol().Gap(4).Children(
            Div().Flex().FlexWrap().JustifyBetween().GapX(8).Children(
                caption, Text(t => t.Append(value.Value, format)).TextSm().FontMono().TextColor(static t => t.TextMuted)),
            control);
    }

    /// <summary>A choice of one, drawn as segments: a radio group, one Tab stop, the arrows choosing.</summary>
    public static Node Segmented<T>(Signal<T> value, params (T Value, string Label)[] options) =>
        Parts.RadioGroup<T>.Root(() =>
        {
            // Wraps rather than overflows when its choices are wider than the panel.
            var row = Div().Flex().FlexWrap().P(2).Gap(2).Rounded(7).Bg(static t => t.Background).Border(1).BorderColor(static t => t.Border);
            foreach (var (v, label) in options)
            {
                row.Child(Parts.RadioGroup<T>.Radio(v, Div().Px(8).MinH(26).Flex().ItemsCenter().Rounded(5).TextSm().Cursor(CursorStyle.Pointer)
                    .Label(label)
                    .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                    .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
                    .Transition(StyleProps.Colors, 100)
                    .Child(Text(label))));
            }
            return row;
        }, value, orientation: Orientation.Horizontal);

    /// <summary>A control under its caption, which names it for a screen reader.</summary>
    public static Node Labelled(string label, Node control) => Labelled(label, control, control);

    /// <summary>Keys in the keymap's notation, written as this platform writes them: <c>secondary-k</c> is ⌘K on macOS and Ctrl+K elsewhere; a space separates the keystrokes of a sequence.</summary>
    public static string Keys(string keys) =>
        string.Join(" ", keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static k => Keystroke.Parse(k).ToString()));

    /// <summary>A control under its caption, which names <paramref name="named"/> for a screen reader: the field in a row of more than the field.</summary>
    public static Node Labelled(string label, Node control, Node named)
    {
        var caption = Text(label).TextSm().TextColor(static t => t.TextMuted);
        named.LabelledBy(caption);
        return Div().FlexCol().Gap(6).Children(caption, control);
    }

    /// <summary>A value under its caption, which stays the value's own: a readout, not a control.</summary>
    public static Node Captioned(string label, Node value) =>
        Div().FlexCol().Gap(6).Children(Text(label).TextSm().TextColor(static t => t.TextMuted), value);

    /// <summary>A named value that follows what it reads.</summary>
    public static Node Stat(string label, Action<TextBuilder> value) =>
        Div().FlexCol().Gap(2).Px(12).Py(8).Rounded(8).Bg(static t => t.Background).Children(
            Text(label).TextXs().TextColor(static t => t.TextMuted),
            Text(value).TextLg().SemiBold().FontMono());

    /// <summary>A swatch that sets a colour.</summary>
    public static Node Swatch(Rgba color, Signal<Rgba> target, string name = "Colour") =>
        Div().Size(24).Rounded(12).Bg(color).Border(2).Cursor(CursorStyle.Pointer).Label(name)
            .Selected(() => target.Value == color)
            .BorderColor(() => target.Value == color ? Themes.Current.Text : Rgba.Transparent)
            .OnClick(_ => target.Value = color);

    /// <summary>A line of colours to choose from.</summary>
    public static readonly Rgba[] Palette =
    [
        Rgba.Hex(0x3B82F6), Rgba.Hex(0x7C3AED), Rgba.Hex(0xEC4899), Rgba.Hex(0xEF4444), Rgba.Hex(0xF97316),
        Rgba.Hex(0xEAB308), Rgba.Hex(0x22C55E), Rgba.Hex(0x14B8A6), Rgba.Hex(0x06B6D4), Rgba.Hex(0x64748B),
    ];

    static readonly string[] PaletteNames = ["Blue", "Violet", "Pink", "Red", "Orange", "Yellow", "Green", "Teal", "Cyan", "Slate"];

    public static Node Swatches(Signal<Rgba> target)
    {
        var row = Div().Flex().FlexWrap().Gap(6);
        for (int i = 0; i < Palette.Length; i++)
        {
            row.Child(Swatch(Palette[i], target, PaletteNames[i]));
        }

        return row;
    }
}
