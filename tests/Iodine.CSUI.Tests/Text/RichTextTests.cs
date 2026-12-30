using Iodine.CSUI;
using Iodine.CSUI.Typography;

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
        foreach (var r in s.EnumerateRunes())
        {
            w.Dispatch(new TextInputEvent(r)).Should().BeTrue();
        }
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
    public void Setting_rich_text_while_an_input_method_composes_ends_that_first()
    {
        var bold = new TextFormat { Flags = FormatFlags.Bold };
        foreach (var next in (string[])["", "Hello", "Hello world", "Bye"])
        {
            var window = Mount("Hello", out var area);
            window.Dispatch(new CompositionEvent("かなかな", 4, 0)).Should().BeTrue();
            area.ChildNodes.First().Text.Should().Be("Helloかなかな");
            area.Formatting.SetText(next, [new FormatRun(0, Math.Min(3, next.Length), bold)]);
            window.Draw();
            (area.Text, area.ChildNodes.First().Text).Should().Be((next, next));
            Runs(area).Should().Be(next.Length > 3 ? $"{next[..3]}:b|{next[3..]}:" : next.Length > 0 ? next + ":b" : "");
            area.Select(next.Length, next.Length);
            Type(window, "!");
            area.Formatting.Toggle(FormatFlags.Italic);
            window.Dispatch(new CompositionEvent("か", 1, 0)).Should().BeTrue();
            window.Dispatch(new CompositionEvent("", 0, 0)).Should().BeTrue();
            window.Draw();
            area.Text.Should().Be(next + "!");
            Runs(area).Should().EndWith("!:" + (next.Length is > 0 and <= 3 ? "b" : ""));
            window.Dispose();
        }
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
        Runs(made).Should().Be("Hello:b| world:");
        window.Focused.Should().Be(made);
        made.Selection.Should().Be((0, 5));

        made.Select(11, 11);
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        Type(window, "!");
        Runs(made).Should().Be("Hello:b| world:|!:b");
    }

    [Fact]
    public void Commands_format_the_selection_and_typed_text_takes_the_format_before_it()
    {
        var window = Mount("Hello world", out var area);
        Runs(area).Should().Be("Hello world:");

        area.Select(0, 5);
        area.Formatting.Toggle(FormatFlags.Bold);
        Runs(area).Should().Be("Hello:b| world:");
        area.Formatting.Has(FormatFlags.Bold).Should().BeTrue();

        area.Select(5, 5);
        Type(window, "!");
        Runs(area).Should().Be("Hello!:b| world:");
        Press(window, Key.End, P);
        Type(window, "?");
        Runs(area).Should().Be("Hello!:b| world?:");

        Press(window, Key.B, P);
        area.Formatting.Has(FormatFlags.Bold).Should().BeTrue();
        Type(window, "ab");
        Runs(area).Should().Be("Hello!:b| world?:|ab:b");
        Press(window, Key.Left);
        Press(window, Key.Right);
        Type(window, "c");
        Runs(area).Should().Be("Hello!:b| world?:|abc:b");

        area.Select(3, 9);
        area.Formatting.Has(FormatFlags.Bold).Should().BeFalse();
        area.Formatting.Toggle(FormatFlags.Bold);
        Runs(area).Should().Be("Hello! wo:b|rld?:|abc:b");
        area.Formatting.Toggle(FormatFlags.Bold);
        Runs(area).Should().Be("Hel:b|lo! world?:|abc:b");

        area.Select(0, 3);
        Press(window, Key.I, P);
        Press(window, Key.U, P);
        area.Formatting.SetColor(Red);
        area.Formatting.SetSize(20);
        Runs(area).Should().Be("Hel:biu20#red|lo! world?:|abc:b");
        area.Formatting.At(1).Should().Be(new TextFormat(FormatFlags.Bold | FormatFlags.Italic | FormatFlags.Underline, 20, Red));
        area.Formatting.Clear();
        Runs(area).Should().Be("Hello! world?:|abc:b");
        window.Dispose();
    }

    [Fact]
    public void Several_formats_change_at_once_as_one_undo_step()
    {
        var window = Mount("abc def", out var area);
        area.Select(0, 3);
        area.Formatting.Toggle(FormatFlags.Italic);
        window.Draw();
        var line = area.ChildNodes.First();
        _ = line.Store.ShapedGlyphs(line, out float plain, out _);

        area.Select(0, 7);
        area.Formatting.Change(static f => f with { Size = 28, Color = Red, Flags = f.Flags ^ FormatFlags.Italic | FormatFlags.Bold });
        Runs(area).Should().Be("abc:b28#red| def:bi28#red", "each stretch changes from what it was");
        window.Draw();
        _ = line.Store.ShapedGlyphs(line, out float wide, out _);
        wide.Should().BeGreaterThan(plain * 1.5f, "the text is shaped again in its new size");

        Press(window, Key.Z, P);
        Runs(area).Should().Be("abc:i| def:", "one undo takes all of it back");
        Press(window, Key.Z, P | Modifiers.Shift);
        Runs(area).Should().Be("abc:b28#red| def:bi28#red");

        area.Select(7, 7);
        area.Formatting.Change(static f => f with { Size = -5, Flags = FormatFlags.Underline });
        Type(window, "!");
        Runs(area).Should().Be("abc:b28#red| def:bi28#red|!:u#red", "with nothing selected, it is the format of what is typed next");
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
        Runs(area).Should().Be("abc:b| :|def:i");

        area.Select(2, 5);
        Type(window, "Z");
        Runs(area).Should().Be("abZ:b|ef:i");
        Press(window, Key.Z, P);
        Runs(area).Should().Be("abc:b| :|def:i");
        area.Selection.Should().Be((2, 5));

        area.Select(7, 7);
        for (int i = 0; i < 5; i++)
        {
            Press(window, Key.Backspace);
        }

        Runs(area).Should().Be("ab:b");
        Press(window, Key.Z, P);
        Runs(area).Should().Be("abc:b| :|def:i");

        Press(window, Key.Z, P);
        Runs(area).Should().Be("abc:b| def:");
        Press(window, Key.Z, P);
        Runs(area).Should().Be("abc def:");
        Press(window, Key.Z, P | Modifiers.Shift);
        Press(window, Key.Z, P | Modifiers.Shift);
        Runs(area).Should().Be("abc:b| :|def:i");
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
        clipboard.GetText().Should().Be("one t");
        Press(window, Key.End, P);
        Press(window, Key.V, P);
        Runs(area).Should().Be("one:b| two:|one:b| t:");

        clipboard.SetText("plain");
        Press(window, Key.V, P);
        Runs(area).Should().Be("one:b| two:|one:b| tplain:");
        window.Dispose();
    }

    [Fact]
    public void Setting_the_text_with_runs_replaces_both_and_plain_setting_clears_formats()
    {
        var window = Mount("", out var area);
        area.Formatting.SetText("Title body", [new FormatRun(0, 5, new TextFormat(FormatFlags.Bold, 24))]);
        Runs(area).Should().Be("Title:b24| body:");
        area.Selection.Should().Be((10, 10));
        area.Store.CanUndo(area).Should().BeFalse();
        area.Text = "plain";
        Runs(area).Should().Be("plain:");
        window.Dispose();
    }

    [Fact]
    public void Each_run_shapes_in_its_own_font_and_size()
    {
        var window = Mount("aaaa aaaa", out var area);
        var line = area.ChildNodes.First();
        var plain = line.Store.ShapedGlyphs(line, out float plainWidth, out _).ToArray();
        area.Select(5, 9);
        area.Formatting.SetSize(28);
        area.Select(0, 4);
        area.Formatting.Toggle(FormatFlags.Bold);
        window.Draw();
        var rich = line.Store.ShapedGlyphs(line, out float richWidth, out _).ToArray();
        rich.Length.Should().Be(plain.Length);
        rich[0].Font.Should().NotBe(plain[0].Font);
        (rich[1].X - rich[0].X > plain[1].X - plain[0].X).Should().BeTrue();
        float plainLast = plainWidth - plain[5].X, richLast = richWidth - rich[5].X;
        (richLast / plainLast).Should().BeInRange(1.6f, 2.05f);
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
        var lines = line.Store.WrappedLines(line, glyphs[5].X + word * 0.9f, out _);
        lines.Length.Should().Be(2);
        lines[1].TextStart.Should().Be(5);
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
        big.CaretY.Should().BeApproximately(plainLine, 0.01f);
        (big.LineHeight > 2.5f * plainLine).Should().BeTrue($"{big.LineHeight} vs {plainLine}");
        area.Select(12, 12);
        var third = store.LayoutEditor(area.Id, 1000, 1000, 1);
        third.CaretY.Should().BeApproximately(plainLine + big.LineHeight, 0.01f);
        third.LineHeight.Should().BeApproximately(plainLine, 0.01f);

        var origin = area.ChildNodes.First().WindowPosition;
        var at = new Point(origin.X + 1, origin.Y + plainLine + big.LineHeight - 2);
        window.Dispatch(new MouseDownEvent(at, MouseButton.Left));
        window.Dispatch(new MouseUpEvent(at, MouseButton.Left));
        area.Selection.Should().Be((6, 6));

        Press(window, Key.End, P);
        Press(window, Key.Enter);
        area.Formatting.SetSize(42);
        window.Draw();
        store.LayoutEditor(area.Id, 1000, 1000, 1).LineHeight.Should().BeApproximately(big.LineHeight, 0.01f);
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
        for (int i = 0; i < scene.SpriteCount; i++)
        {
            if (scene.SortedSprites[i].Color == Red)
            {
                red++;
            }
        }

        red.Should().Be(3);
        int quads = scene.QuadCount;

        area.Select(0, 3);
        area.Formatting.Toggle(FormatFlags.Underline);
        area.Select(4, 9);
        area.Formatting.Toggle(FormatFlags.Strikethrough);
        area.Select(4, 4);
        window.Draw();
        window.Scene.QuadCount.Should().Be(quads + 2);
        int bars = 0;
        for (int i = 0; i < window.Scene.QuadCount; i++)
        {
            var q = window.Scene.SortedQuads[i];
            if (q.Background == Red && q.Bounds.Height <= 4 && q.Bounds.Width > 10)
            {
                bars++;
            }
        }
        bars.Should().Be(1);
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
        var two = shaper.Shape(s, [new FontRun(3, font, 14), new FontRun(s.Length, font, 14)], TextDirection.Auto);
        var b = shaper.Glyphs.AsSpan(0, shaper.GlyphCount).ToArray();
        ((two.PrimaryFont, two.BaseLevel, two.HasBidi, two.HasHardBreaks)).Should().Be((one.PrimaryFont, one.BaseLevel, one.HasBidi, one.HasHardBreaks));
        two.Width.Should().BeApproximately(one.Width, 0.5f);
        b.Length.Should().Be(a.Length);
        for (int i = 0; i < a.Length; i++)
        {
            b[i].Id.Should().Be(a[i].Id);
            b[i].X.Should().BeApproximately(a[i].X, 0.5f);
            b[i].Bits.Should().Be(i == 3 ? (byte)(a[i].Bits & 0x7F) : a[i].Bits);
        }
    }
}
