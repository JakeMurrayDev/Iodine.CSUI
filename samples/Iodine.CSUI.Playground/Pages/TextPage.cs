using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class TextPage
{
    enum Family { System, Serif, Mono, Avenir, Georgia, Menlo }
    enum Wrapping { Wrap, NoWrap, TwoLines, Truncate }

    const string Sample =
        "The quick brown fox jumps over the lazy dog. Typography is shaped by HarfBuzz, broken into lines by the " +
        "Unicode rules, and drawn from a glyph atlas on the GPU: résumé, naïve, ﬁne ligatures, and 1,234.56 figures.";

    public static Node Build(PlaygroundApp app) => Kit.Page("Text",
        "Text is shaped once per word and kept in arenas, with no object per line. Every control below writes one " +
        "field of the text's style through a binding: the paragraph is shaped and laid out again in place.",
        Playground(), Scripts(), Families(), Selecting());

    static Node Playground()
    {
        var text = Signal(Sample);
        var size = Signal(18.0);
        var leading = Signal(1.4);
        var width = Signal(520.0);
        var weight = Signal(FontWeight.Normal);
        var family = Signal(Family.System);
        var align = Signal(TextAlign.Start);
        var wrap = Signal(Wrapping.Wrap);
        var italic = Signal(false);
        var color = Signal(Kit.Palette[9]);
        var useColor = Signal(false);

        var paragraph = Text(text)
            .Bind(() => (float)size.Value, static (n, v) => n.StyleRef.FontSize = v)
            .Bind(() => (float)leading.Value, static (n, v) => n.StyleRef.LineHeight = v)
            .Bind(() => weight.Value, static (n, v) => n.StyleRef.FontWeight = v)
            .Bind(() => italic.Value, static (n, v) => n.StyleRef.Italic = v)
            .Bind(() => align.Value, static (n, v) => n.StyleRef.TextAlign = v)
            .Bind(() => family.Value, static (n, v) => n.StyleRef.FontFamily = v switch
            {
                Family.Serif => FontFamily.Serif,
                Family.Mono => FontFamily.Monospace,
                Family.Avenir => FontFamily.Named("Avenir Next"),
                Family.Georgia => FontFamily.Named("Georgia"),
                Family.Menlo => FontFamily.Named("Menlo"),
                _ => FontFamily.SystemUI,
            })
            .Bind(() => wrap.Value, static (n, v) =>
            {
                ref var s = ref n.StyleRef;
                s.TextWrap = v == Wrapping.NoWrap || v == Wrapping.Truncate ? TextWrap.NoWrap : TextWrap.Wrap;
                s.MaxLines = v == Wrapping.TwoLines ? 2 : v == Wrapping.Truncate ? 1 : null;
                s.TextOverflow = v is Wrapping.TwoLines or Wrapping.Truncate ? TextOverflow.Ellipsis : null;
            })
            .TextColor(() => useColor.Value ? color.Value : Themes.Current.Text);

        var box = Div().P(12).Rounded(6).Border(1).BorderColor(static t => t.Accent).OverflowHidden()
            .Bind(() => (float)width.Value, static (n, w) => n.StyleRef.Width = w)
            .Child(paragraph);

        return Kit.Section("A paragraph to play with",
            "Type into the field to change the text; its box is outlined. A narrower box re-breaks only the lines " +
            "whose last word stops fitting.",
            Kit.Split(
                Div().FlexCol().Gap(12).Children(
                    Kit.Field(TextField(text)).WFull().Label("Text to set"),
                    Div().MinH(220).OverflowHidden().Child(box)),
                Kit.Column(
                    Kit.Slider("Size", size, 9, 64),
                    Kit.Slider("Line height", leading, 0.9, 2.4, 0.05, "0.00"),
                    Kit.Slider("Box width", width, 120, 760),
                    Kit.Labelled("Weight", Kit.Segmented(weight,
                        (FontWeight.Light, "300"), (FontWeight.Normal, "400"), (FontWeight.SemiBold, "600"),
                        (FontWeight.Bold, "700"), (FontWeight.Black, "900"))),
                    Kit.Labelled("Family", Div().FlexCol().Gap(6).Children(
                        Kit.Segmented(family, (Family.System, "System"), (Family.Serif, "Serif"), (Family.Mono, "Mono")),
                        Kit.Segmented(family, (Family.Avenir, "Avenir"), (Family.Georgia, "Georgia"), (Family.Menlo, "Menlo")))),
                    Kit.Labelled("Align", Kit.Segmented(align,
                        (TextAlign.Start, "Start"), (TextAlign.Center, "Centre"), (TextAlign.End, "End"))),
                    Kit.Labelled("Lines", Kit.Segmented(wrap,
                        (Wrapping.Wrap, "Wrap"), (Wrapping.NoWrap, "One"), (Wrapping.TwoLines, "Two…"), (Wrapping.Truncate, "One…"))),
                    Kit.Switch("Italic", italic),
                    Kit.Switch("Own colour", useColor),
                    Kit.Swatches(color))));
    }

    static Node Scripts()
    {
        (string Name, string Text)[] lines =
        [
            ("Latin", "Größe, façade, œuvre, Ångström, ǅemal"),
            ("Greek", "Η γρήγορη καφέ αλεπού πηδά πάνω από τον τεμπέλη σκύλο"),
            ("Cyrillic", "Съешь же ещё этих мягких французских булок"),
            ("Arabic", "نص حكيم له سر قاطع وذو شأن عظيم"),
            ("Hebrew", "דג סקרן שט בים מאוכזב ולפתע מצא חברה"),
            ("Mixed", "The word שלום means peace, and مرحبا means hello."),
            ("Devanagari", "ऋषियों को सताने वाले दुष्ट राक्षसों के राजा रावण का सर्वनाश करने वाले"),
            ("Thai", "เป็นมนุษย์สุดประเสริฐเลิศคุณค่า"),
            ("Chinese", "我能吞下玻璃而不伤身体。"),
            ("Japanese", "いろはにほへと ちりぬるを わかよたれそ"),
            ("Korean", "다람쥐 헌 쳇바퀴에 타고파"),
            ("Emoji", "👋 👩‍👩‍👧‍👦 🏳️‍🌈 🇳🇿 👍🏽 🫶🏿 🧑‍💻 ❤️‍🔥"),
            ("Marks", "Z̤͔ͧ̑̓ä͖̭̈̇lͮ̒ͫǧ̗͚̚o̙̔ͮ̇͐̇ and é = é"),
        ];
        var grid = Div().GridCols(GridTrack.Px(110), GridTrack.Fr()).GapX(16).GapY(8);
        foreach (var (name, text) in lines)
        {
            grid.Children(Text(name).TextSm().TextColor(static t => t.TextMuted), Text(text).TextLg().Selectable());
        }

        return Kit.Section("Scripts, directions and emoji",
            "Fallback finds a font for each script the system font lacks, keeping a grapheme cluster in one font. " +
            "Right-to-left runs are reordered per line. Emoji come from the colour atlas. Every line is selectable: " +
            "drag across one, double-click a word.", grid);
    }

    static Node Families()
    {
        string[] names = ["Helvetica Neue", "Avenir Next", "Futura", "Gill Sans", "Georgia", "Baskerville", "Didot", "Menlo", "Courier New", "Zapfino"];
        var grid = Kit.Grid(240);
        foreach (var n in names)
        {
            grid.Child(Div().FlexCol().Gap(4).P(12).Rounded(6).Bg(static t => t.Background).Children(
                Text(n).TextXs().TextColor(static t => t.TextMuted),
                Text("Sphinx of black quartz").TextXl().Font(FontFamily.Named(n))));
        }

        return Kit.Section("Installed families", "Any family the system has, by name. One it lacks falls back to the system font.", grid);
    }

    static Node Selecting() => Kit.Section("Selectable text",
        $"Drag to select across lines, double-click a word, triple-click the paragraph, then {Kit.Keys("secondary-c")}. {Kit.Keys("secondary-a")} selects all of it " +
        "while it has focus.",
        Text("Selection is drawn under the glyphs as quads, one per line it touches, and follows bidi runs: the " +
            "caret and hit tests go in visual order. A selection clears when the text loses focus. Text that is not " +
            "marked selectable takes no clicks at all, so a label never steals a press from the button it sits in.")
            .Selectable().Leading(1.6f).MaxW(640));
}
