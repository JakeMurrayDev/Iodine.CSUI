using Iodine.CSUI.Typography;
using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The rich text area: formats over runs of its text, kept through typing, undo and paste, shaped and painted per run.</summary>
public class RichTextTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    static readonly Rgba Red = new(1, 0, 0, 1);
    static readonly Modifiers P = ModifierKeys.Primary;

    static void Type(SignalWindow w, string s)
    {
        foreach (var r in s.EnumerateRunes()) Assert.True(w.Dispatch(new TextInputEvent(r)));
    }

    static bool Press(SignalWindow w, Key key, Modifiers m = Modifiers.None) => w.Dispatch(new KeyDownEvent(key, m));

    static SignalWindow Mount(string text, out Node area, float width = 400)
    {
        Node made = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol().P(20).Child(made = RichTextArea(text, rows: 8).W(width)));
        made.Focus();
        window.Draw();
        area = made;
        return window;
    }

    /// <summary>The runs, as "text:flags" pieces, for comparing.</summary>
    static string Runs(Node area)
    {
        var text = area.Text;
        var parts = new List<string>();
        foreach (var r in area.Formatting.Runs)
        {
            var f = r.Format;
            string marks = (f.Has(FormatFlags.Bold) ? "b" : "") + (f.Has(FormatFlags.Italic) ? "i" : "") + (f.Has(FormatFlags.Underline) ? "u" : "")
                + (f.Has(FormatFlags.Strikethrough) ? "s" : "") + (f.Size > 0 ? $"{f.Size}" : "") + (f.Color is { } c ? "#" + (c == Red ? "red" : c.ToString()) : "");
            parts.Add(text.Substring(r.Start, r.Length) + ":" + marks);
        }
        return string.Join("|", parts);
    }

    [Fact]
    public void A_toolbar_button_formats_the_selection_and_gives_focus_back()
    {
        Node made = default, bold = default;
        var window = SignalWindow.Mount(Host, () => Div().SizeFull().FlexCol().P(20).Gap(8).Children(
            bold = Div().W(40).H(24).OnClick(_ => { made.Formatting.Toggle(FormatFlags.Bold); made.Focus(); }),
            made = RichTextArea("Hello world", rows: 4).W(400)));
        made.Focus();
        window.Draw();
        made.Select(0, 5);

        var at = bold.WindowPosition + new Point(10, 10);
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        window.Draw();
        Assert.Equal("Hello:b| world:", Runs(made));
        Assert.Equal(made, window.Focused);
        Assert.Equal((0, 5), made.Selection);

        made.Select(11, 11);                                // nothing selected: the format of what is typed next
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        Type(window, "!");
        Assert.Equal("Hello:b| world:|!:b", Runs(made));
    }

    [Fact]
    public void Commands_format_the_selection_and_typed_text_takes_the_format_before_it()
    {
        var window = Mount("Hello world", out var area);
        Assert.Equal("Hello world:", Runs(area));

        area.Select(0, 5);
        area.Formatting.Toggle(FormatFlags.Bold);
        Assert.Equal("Hello:b| world:", Runs(area));
        Assert.True(area.Formatting.Has(FormatFlags.Bold));

        area.Select(5, 5);
        Type(window, "!");                                  // after bold text: bold
        Assert.Equal("Hello!:b| world:", Runs(area));
        Press(window, Key.End, P);
        Type(window, "?");                                  // after plain text: plain
        Assert.Equal("Hello!:b| world?:", Runs(area));

        Press(window, Key.B, P);                            // nothing selected: the next text typed is bold
        Assert.True(area.Formatting.Has(FormatFlags.Bold));
        Type(window, "ab");
        Assert.Equal("Hello!:b| world?:|ab:b", Runs(area));
        Press(window, Key.Left);                            // the caret moved: back to the text's own
        Press(window, Key.Right);
        Type(window, "c");
        Assert.Equal("Hello!:b| world?:|abc:b", Runs(area));

        // A mixed selection is not all bold: toggling makes it all bold, toggling again none of it.
        area.Select(3, 9);
        Assert.False(area.Formatting.Has(FormatFlags.Bold));
        area.Formatting.Toggle(FormatFlags.Bold);
        Assert.Equal("Hello! wo:b|rld?:|abc:b", Runs(area));
        area.Formatting.Toggle(FormatFlags.Bold);
        Assert.Equal("Hel:b|lo! world?:|abc:b", Runs(area));

        area.Select(0, 3);
        Press(window, Key.I, P);
        Press(window, Key.U, P);
        area.Formatting.SetColor(Red);
        area.Formatting.SetSize(20);
        Assert.Equal("Hel:biu20#red|lo! world?:|abc:b", Runs(area));
        Assert.Equal(new TextFormat(FormatFlags.Bold | FormatFlags.Italic | FormatFlags.Underline, 20, Red), area.Formatting.At(1));
        area.Formatting.Clear();
        Assert.Equal("Hello! world?:|abc:b", Runs(area));
        window.Dispose();
    }

    [Fact]
    public void Undo_brings_back_formats_with_the_text_and_steps_through_format_changes()
    {
        var window = Mount("abc def", out var area);
        area.Select(0, 3);
        area.Formatting.Toggle(FormatFlags.Bold);
        area.Select(4, 7);
        area.Formatting.Toggle(FormatFlags.Italic);
        Assert.Equal("abc:b| :|def:i", Runs(area));

        // Typing over a selection takes its first character's format; undo puts back what it replaced.
        area.Select(2, 5);
        Type(window, "Z");
        Assert.Equal("abZ:b|ef:i", Runs(area));
        Press(window, Key.Z, P);
        Assert.Equal("abc:b| :|def:i", Runs(area));
        Assert.Equal((2, 5), area.Selection);

        // Erasing backwards over two formats, as one step.
        area.Select(7, 7);
        for (int i = 0; i < 5; i++) Press(window, Key.Backspace);
        Assert.Equal("ab:b", Runs(area));
        Press(window, Key.Z, P);
        Assert.Equal("abc:b| :|def:i", Runs(area));

        Press(window, Key.Z, P);                            // the italic
        Assert.Equal("abc:b| def:", Runs(area));
        Press(window, Key.Z, P);                            // the bold
        Assert.Equal("abc def:", Runs(area));
        Press(window, Key.Z, P | Modifiers.Shift);
        Press(window, Key.Z, P | Modifiers.Shift);
        Assert.Equal("abc:b| :|def:i", Runs(area));
        window.Dispose();
    }

    [Fact]
    public void Copying_and_pasting_in_the_app_keeps_formats_and_text_from_elsewhere_comes_in_plain()
    {
        var window = Mount("one two", out var area);
        var clipboard = new LocalClipboard();
        window.Clipboard = clipboard;
        area.Select(0, 3);
        area.Formatting.Toggle(FormatFlags.Bold);
        area.Select(0, 5);
        Press(window, Key.C, P);
        Assert.Equal("one t", clipboard.GetText());
        Press(window, Key.End, P);
        Press(window, Key.V, P);
        Assert.Equal("one:b| two:|one:b| t:", Runs(area));

        clipboard.SetText("plain");
        Press(window, Key.V, P);
        Assert.Equal("one:b| two:|one:b| tplain:", Runs(area));
        window.Dispose();
    }

    [Fact]
    public void Setting_the_text_with_runs_replaces_both_and_plain_setting_clears_formats()
    {
        var window = Mount("", out var area);
        area.Formatting.SetText("Title body", [new FormatRun(0, 5, new TextFormat(FormatFlags.Bold, 24))]);
        Assert.Equal("Title:b24| body:", Runs(area));
        Assert.Equal((10, 10), area.Selection);
        Assert.False(area.Store.CanUndo(area));
        area.Text = "plain";
        Assert.Equal("plain:", Runs(area));
        window.Dispose();
    }

    [Fact]
    public void Each_run_shapes_in_its_own_font_and_size()
    {
        var window = Mount("aaaa aaaa", out var area);
        var line = area.ChildNodes.First();
        var plain = line.Store.ShapedGlyphs(line, out float plainWidth, out _).ToArray();
        area.Select(5, 9);
        area.Formatting.SetSize(28);                        // twice the default 14
        area.Select(0, 4);
        area.Formatting.Toggle(FormatFlags.Bold);
        window.Draw();
        var rich = line.Store.ShapedGlyphs(line, out float richWidth, out _).ToArray();
        Assert.Equal(plain.Length, rich.Length);
        Assert.NotEqual(plain[0].Font, rich[0].Font);       // bold: another instance
        Assert.True(rich[1].X - rich[0].X > plain[1].X - plain[0].X);
        // Twice the size, near twice as wide (a font with optical sizes draws large text a little tighter).
        float plainLast = plainWidth - plain[5].X, richLast = richWidth - rich[5].X;
        Assert.InRange(richLast / plainLast, 1.6f, 2.05f);
        window.Dispose();
    }

    [Fact]
    public void A_format_changing_inside_a_word_is_no_place_to_break_a_line()
    {
        var window = Mount("aaaa bbbbbbbbbbbb", out var area, width: 2000);
        var line = area.ChildNodes.First();
        area.Select(9, 12);
        area.Formatting.Toggle(FormatFlags.Bold);
        window.Draw();
        var glyphs = line.Store.ShapedGlyphs(line, out _, out _).ToArray();
        float word = glyphs[^1].X - glyphs[5].X;
        // Room for "aaaa " and most of the long word: it moves down whole, not split at the bold.
        var lines = line.Store.WrappedLines(line, glyphs[5].X + word * 0.9f, out _);
        Assert.Equal(2, lines.Length);
        Assert.Equal(5, lines[1].TextStart);
        window.Dispose();
    }

    [Fact]
    public void Lines_are_as_tall_as_their_largest_text_and_the_caret_and_clicks_follow()
    {
        var window = Mount("small\nBIG\nsmall", out var area);
        var store = area.Store;
        var plainLine = store.LayoutEditor(area.Id, 1000, 1000, 1).LineHeight;
        area.Select(6, 9);
        area.Formatting.SetSize(42);
        window.Draw();

        area.Select(7, 7);
        var big = store.LayoutEditor(area.Id, 1000, 1000, 1);
        Assert.Equal(plainLine, big.CaretY, 0.01f);
        Assert.True(big.LineHeight > 2.5f * plainLine, $"{big.LineHeight} vs {plainLine}");
        area.Select(12, 12);
        var third = store.LayoutEditor(area.Id, 1000, 1000, 1);
        Assert.Equal(plainLine + big.LineHeight, third.CaretY, 0.01f);
        Assert.Equal(plainLine, third.LineHeight, 0.01f);

        // A click low in the big line lands on it, not on the line a uniform height would put there.
        var origin = area.ChildNodes.First().WindowPosition;
        var at = new Point(origin.X + 1, origin.Y + plainLine + big.LineHeight - 2);
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        Assert.Equal((6, 6), area.Selection);

        // An empty last line takes the format typing would give it.
        Press(window, Key.End, P);
        Press(window, Key.Enter);
        area.Formatting.SetSize(42);
        window.Draw();
        Assert.Equal(big.LineHeight, store.LayoutEditor(area.Id, 1000, 1000, 1).LineHeight, 0.01f);
        window.Dispose();
    }

    [Fact]
    public void Runs_paint_in_their_own_colours_with_lines_under_and_through()
    {
        var window = Mount("red plain", out var area);
        area.Select(0, 3);
        area.Formatting.SetColor(Red);
        area.Select(4, 4);
        window.Draw();
        var scene = window.Scene;
        int red = 0;
        for (int i = 0; i < scene.SpriteCount; i++) if (scene.SortedSprites[i].Color == Red) red++;
        Assert.Equal(3, red);
        int quads = scene.QuadCount;

        area.Select(0, 3);
        area.Formatting.Toggle(FormatFlags.Underline);
        area.Select(4, 9);
        area.Formatting.Toggle(FormatFlags.Strikethrough);
        area.Select(4, 4);
        window.Draw();
        Assert.Equal(quads + 2, window.Scene.QuadCount);    // one bar under "red", one through "plain"
        int bars = 0;
        for (int i = 0; i < window.Scene.QuadCount; i++)
        {
            var q = window.Scene.SortedQuads[i];
            if (q.Background == Red && q.Bounds.Height <= 4 && q.Bounds.Width > 10) bars++;
        }
        Assert.Equal(1, bars);
        window.Dispose();
    }

    [Fact]
    public void Shaping_in_one_run_matches_shaping_in_one_font()
    {
        var shaper = Host.Text.Shaper;
        const string s = "Mixed مرحبا text, with a\nsecond paragraph";
        var font = TextFont.Default;
        var one = shaper.Shape(s, font, 14);
        var a = shaper.Glyphs.AsSpan(0, shaper.GlyphCount).ToArray();
        // Two runs in the same font and size: the same glyphs, but no break opportunity where they join.
        var two = shaper.Shape(s, [new FontRun(3, font, 14), new FontRun(s.Length, font, 14)]);
        var b = shaper.Glyphs.AsSpan(0, shaper.GlyphCount).ToArray();
        Assert.Equal((one.PrimaryFont, one.BaseLevel, one.HasBidi, one.HasHardBreaks), (two.PrimaryFont, two.BaseLevel, two.HasBidi, two.HasHardBreaks));
        Assert.Equal(one.Width, two.Width, 0.5f);           // no kerning across the join
        Assert.Equal(a.Length, b.Length);
        for (int i = 0; i < a.Length; i++)
        {
            Assert.Equal(a[i].Id, b[i].Id);
            Assert.Equal(a[i].X, b[i].X, 0.5f);
            Assert.Equal(i == 3 ? (byte)(a[i].Bits & 0x7F) : a[i].Bits, b[i].Bits);
        }
    }
}
