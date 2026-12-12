using System.Diagnostics;

using Iodine.CSUI;
using Iodine.CSUI.Typography;

namespace Iodine.CSUI.Bench;

/// <summary>
/// The text system on its own: shaping (words found in the cache, and words never seen), breaking into
/// lines, caret and hit-test queries, and painting a wrapped paragraph into a scene. Then editing, through
/// a window as input drives it: keystrokes, caret moves, undo and input-method text, each with its frame. Times are medians
/// of many runs on one thread; allocation is managed bytes per operation after warm-up.
/// </summary>
static class TextBench
{
    const string Lorem =
        "Text in an interface is mostly short: labels, numbers, a sentence of help. But a paragraph still has to wrap, " +
        "and a long one should not cost more than its words. This one has about a hundred words, enough to break into " +
        "a dozen lines in a narrow column and to show what shaping costs when every word is already known. Words are " +
        "cached by their text, font, script and direction, so a paragraph that repeats them, or text that changes a " +
        "little at a time, reshapes only what is new. Wrapping takes whole words and never shapes again, and painting " +
        "places glyphs from an atlas that each glyph enters once, at each subpixel position it is drawn at.";

    const string Mixed =
        "Mixed scripts: مرحبا بالعالم، هذا نص عربي 123 · שלום עולם (בדיקה) · 你好世界，这是一个测试 · こんにちは世界 · " +
        "안녕하세요 세계 · สวัสดีชาวโลก · नमस्ते दुनिया · Ελληνικά κείμενα · Кириллица тоже 😀 👍🏽 👨‍👩‍👧 🇯🇵 ❤️";

    public static void Run(TextSystem text, Options o)
    {
        Cpu.UseInteractiveQos();
        var rows = new List<(string Name, double Us, double PerUnit, string Unit, long Bytes)>();
        var shaper = text.Shaper;
        var font = TextFont.Default;
        int loremWords = Lorem.Split(' ').Length;
        int mixedChars = Mixed.Length;

        // Shaping a paragraph whose words are all in the cache.
        shaper.Shape(Lorem, font, 14);
        Add("shape 100-word paragraph, words cached", Micro.Time(() => shaper.Shape(Lorem, font, 14), 2000), loremWords, "µs/word");

        // Every run shapes words never seen before (precomputed so formatting is not timed).
        int uniqueRuns = 400;
        var fresh = Enumerable.Range(0, uniqueRuns + 50)
            .Select(r => string.Join(' ', Enumerable.Range(0, 100).Select(w => $"w{r}x{w}q"))).ToArray();
        int next = 0;
        Add("shape 100-word paragraph, every word new", Micro.Time(() => shaper.Shape(fresh[next++ % fresh.Length], font, 14), uniqueRuns, warmup: 20), 100, "µs/word");

        // A counter's label: one new number each time, the rest cached.
        var counters = Enumerable.Range(0, 3000).Select(i => $"Clicks: {100000 + i}").ToArray();
        next = 0;
        Add("shape \"Clicks: N\", N new each time", Micro.Time(() => shaper.Shape(counters[next++ % counters.Length], font, 14), 2500, warmup: 20), 0, "");

        // Mixed scripts: bidi, fallback fonts, emoji.
        shaper.Shape(Mixed, font, 14);
        Add("shape mixed-script line, words cached", Micro.Time(() => shaper.Shape(Mixed, font, 14), 2000), mixedChars, "µs/char");

        // Wrapping.
        var p = shaper.Shape(Lorem, font, 14);
        var glyphs = shaper.Glyphs.AsSpan(0, shaper.GlyphCount).ToArray();
        TextLine[]? lines = new TextLine[64];
        int lineCount = TextLayout.Wrap(Lorem, glyphs, p.Width, 300, 0, ref lines, out _, out _);
        Add($"wrap 100-word paragraph at 300 px ({lineCount} lines)", Micro.Time(() => TextLayout.Wrap(Lorem, glyphs, p.Width, 300, 0, ref lines, out _, out _), 5000), loremWords, "µs/word");
        float width = 150;
        Add("wrap at a new width each time (150–450 px)", Micro.Time(() => { width = width >= 450 ? 150 : width + 7; TextLayout.Wrap(Lorem, glyphs, p.Width, width, 0, ref lines, out _, out _); }, 5000), 0, "");

        // Caret queries on one wrapped line.
        var line = lines![2];
        int index = line.TextStart;
        Add("caret x of an index on a line", Micro.Time(() => { index = index >= line.TextEnd ? line.TextStart : index + 1; TextLayout.CaretX(Lorem, glyphs, p.Width, line, 0, index); }, 20000), 0, "");
        float x = 0;
        Add("hit test a point on a line", Micro.Time(() => { x = x > line.Width ? 0 : x + 3; TextLayout.HitTest(Lorem, glyphs, p.Width, line, 0, x); }, 20000), 0, "");

        // Painting a wrapped paragraph into a scene, glyphs already in the atlas.
        lineCount = TextLayout.Wrap(Lorem, glyphs, p.Width, 300, 0, ref lines, out _, out _);
        var scene = new Scene();
        var all = new Bounds(0, 0, 4096, 4096);
        var paint = new ParagraphPaint(14, 18, 14, p.Width, 0, p.PrimaryFont, TextAlign.Start, 300);
        void Paint()
        {
            scene.Begin(new Size(2560, 1600));
            text.PaintLines(scene, Lorem, glyphs, lines.AsSpan(0, lineCount), paint, new Point(10, 10), Rgba.White, all, 2f);
            scene.Finish();
        }
        Paint();
        Add($"paint the paragraph wrapped at 300 px ({glyphs.Length} glyphs, @2x)", Micro.Time(Paint, 2000), glyphs.Length, "µs/glyph");

        // A colour glyph seen for the first time: its COLRv1 paint graph painted on the CPU into a 32 px tile, over
        // the test font's ten (fills, gradients, a composite, a transform, a clip). Then an outline glyph of the
        // interface font, rasterized to coverage, for comparison.
        var colr = text.Fonts.AddFile(Iodine.CSUI.Tests.TestColorFont.Path, "Iodine Test Color");
        var colrFont = text.Fonts.Slots[text.Fonts.Resolve(colr, FontWeight.Normal, false, 32)];
        var colrGlyphs = new uint[10];
        int colrCount = 0;
        foreach (char ch in "ABCDEFGIJ")
        {
            if (Typography.HB.FontGetNominalGlyph(colrFont.Font, ch, out uint g) != 0)
            {
                colrGlyphs[colrCount++] = g;
            }
        }

        var raster = new GlyphRasterizer();
        var painter = new ColorPainter(raster);
        var tile = new byte[64 * 64 * 4];
        next = 0;
        Add($"paint a COLRv1 glyph at 32 px, first sight ({colrCount} kinds)", Micro.Time(() =>
        {
            painter.Paint(colrFont, colrGlyphs[next++ % colrCount], 32, 0xFF000000, out _, out _, out int w, out int h, out _);
            painter.CopyTo(tile.AsSpan(0, w * h * 4));
        }, 5000), 0, "");
        var ui = text.Fonts.Slots[text.Fonts.Resolve(FontFamily.SystemUI, FontWeight.Normal, false, 32)];
        Typography.HB.FontGetNominalGlyph(ui.Font, 'g', out uint outline);
        Add("  for comparison: rasterize an outline glyph at 32 px", Micro.Time(() =>
        {
            raster.Collect(ui.Font, outline, ui.Scale(32), 0);
            raster.Fill(tile, raster.Left, raster.Top, raster.Width, raster.Height);
        }, 5000), 0, "");

        // Editing: a keystroke in a long text area reshapes only its paragraph, then lays out and paints the frame.
        var host = new Micro.CpuHost(text);
        var doc = string.Join("\n", Enumerable.Range(0, 200).Select(i => Lorem[(i * 37 % 300)..]));
        Node area = default;
        var window = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().P(20)
            .Child(area = Iodine.CSUI.UI.TextArea(doc, rows: 30).W(600)));
        area.Focus();
        window.Draw();
        for (int k = 0; k < 400; k++)
        {
            window.Dispatch(new KeyDownEvent(Key.Up));   // into the middle
        }

        window.Draw();
        int toggle = 0;
        void Keystroke()
        {
            window.Dispatch((toggle++ & 1) == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
            window.Draw();
        }
        Add($"keystroke in a 200-paragraph text area ({doc.Length:N0} chars), frame included", Micro.Time(Keystroke, 2000), 0, "");
        Add("  for comparison: shaping all of that text", Micro.Time(() => shaper.Shape(doc, font, 14), 200, warmup: 5), 0, "");
        var docShaped = shaper.Shape(doc, font, 14);
        var docGlyphs = shaper.Glyphs.AsSpan(0, shaper.GlyphCount).ToArray();
        TextLine[]? docLines = null;
        int docLineCount = TextLayout.Wrap(doc, docGlyphs, docShaped.Width, 584, 0, ref docLines, out _, out _);
        Add($"  and breaking all of it into lines ({docLineCount:N0})", Micro.Time(() => TextLayout.Wrap(doc, docGlyphs, docShaped.Width, 584, 0, ref docLines, out _, out _), 200, warmup: 5), 0, "");
        void VerticalMove()
        {
            window.Dispatch(new KeyDownEvent((toggle++ & 1) == 0 ? Key.Down : Key.Up));
            window.Draw();
        }
        Add("caret up or down a line in the text area, frame included", Micro.Time(VerticalMove, 2000), 0, "");
        window.Dispatch(new TextInputEvent(new System.Text.Rune('y')));
        window.Draw();
        void UndoRedo()
        {
            window.Dispatch(new KeyDownEvent(Key.Z, (toggle++ & 1) == 0 ? ModifierKeys.Primary : ModifierKeys.Primary | Modifiers.Shift));
            window.Draw();
        }
        Add("undo or redo a typed character, frame included", Micro.Time(UndoRedo, 2000), 0, "");
        string[] composing = ["k", "か", "かn", "かな"];
        void Compose()
        {
            window.Dispatch(new CompositionEvent(composing[toggle & 3], composing[toggle & 3].Length));
            toggle++;
            window.Draw();
        }
        Add("an input method's text in progress changes, frame included", Micro.Time(Compose, 2000), 0, "");
        window.Dispatch(new CompositionEvent(""));
        window.Dispose();

        // Rich text: the same document, its paragraphs opening in bold, every fifth one with a run at a larger
        // size, and an italic and a coloured stretch in each.
        var runs = new List<FormatRun>();
        for (int i = 0, para = 0; i < doc.Length; para++)
        {
            int end = doc.IndexOf('\n', i);
            if (end < 0)
            {
                end = doc.Length;
            }

            int len = end - i;
            runs.Add(new FormatRun(i, Math.Min(6, len), new TextFormat(FormatFlags.Bold, para % 5 == 0 ? 20 : 0)));
            if (len > 40)
            {
                runs.Add(new FormatRun(i + 12, 10, new TextFormat(FormatFlags.Italic)));
            }

            if (len > 60)
            {
                runs.Add(new FormatRun(i + 30, 12, new TextFormat(Color: new Rgba(0.8f, 0.1f, 0.1f, 1))));
            }

            i = end + 1;
        }
        Node rich = default;
        var richWindow = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().P(20)
            .Child(rich = Iodine.CSUI.UI.RichTextArea(rows: 30).W(600)));
        rich.Focus();
        rich.Formatting.SetText(doc, runs.ToArray());
        richWindow.Draw();
        int runCount = 0;
        foreach (var _ in rich.Formatting.Runs)
        {
            runCount++;
        }

        for (int k = 0; k < 400; k++)
        {
            richWindow.Dispatch(new KeyDownEvent(Key.Up));   // into the middle
        }

        richWindow.Draw();
        void RichKeystroke()
        {
            richWindow.Dispatch((toggle++ & 1) == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
            richWindow.Draw();
        }
        Add($"keystroke in the same text area with formats ({runCount:N0} runs), frame included", Micro.Time(RichKeystroke, 2000), 0, "");
        var (caret, _) = rich.Selection;
        void RichBold()
        {
            rich.Select(caret - 8, caret);
            richWindow.Dispatch(new KeyDownEvent(Key.B, ModifierKeys.Primary));
            richWindow.Draw();
        }
        Add("bold on a selected word, then off, frame included", Micro.Time(RichBold, 2000), 0, "");
        void RichColour()
        {
            rich.Select(caret - 8, caret);
            rich.Formatting.SetColor((toggle++ & 1) == 0 ? new Rgba(0.1f, 0.5f, 0.1f, 1) : null);
            richWindow.Draw();
        }
        Add("a colour on a selected word, then none, frame included", Micro.Time(RichColour, 2000), 0, "");
        var fontRuns = new FontRun[runs.Count * 2 + 1];
        int fr = 0, at = 0;
        foreach (var r in runs)
        {
            if (r.Start > at)
            {
                fontRuns[fr++] = new FontRun(r.Start, font, 14);
            }

            var weight = r.Format.Has(FormatFlags.Bold) ? FontWeight.Bold : FontWeight.Normal;
            fontRuns[fr++] = new FontRun(r.Start + r.Length, font with { Weight = weight, Italic = r.Format.Has(FormatFlags.Italic) }, r.Format.Size > 0 ? r.Format.Size : 14);
            at = r.Start + r.Length;
        }
        fontRuns[fr++] = new FontRun(doc.Length, font, 14);
        Add($"  for comparison: shaping all of it in its {fr:N0} font runs", Micro.Time(() => shaper.Shape(doc, fontRuns.AsSpan(0, fr), TextDirection.Auto), 200, warmup: 5), 0, "");
        richWindow.Dispose();

        Node field = default;
        var longLine = string.Concat(Enumerable.Repeat("a single long line in a text field ", 15));
        var fieldWindow = SignalWindow.Mount(host, () => Iodine.CSUI.UI.Div().SizeFull().P(20)
            .Child(field = Iodine.CSUI.UI.TextField(longLine).W(400)));
        field.Focus();
        fieldWindow.Draw();
        field.Select(longLine.Length / 2, longLine.Length / 2);
        fieldWindow.Draw();
        void FieldKeystroke()
        {
            fieldWindow.Dispatch((toggle++ & 1) == 0 ? new TextInputEvent(new System.Text.Rune('x')) : new KeyDownEvent(Key.Backspace));
            fieldWindow.Draw();
        }
        Add($"keystroke mid-way along a {longLine.Length}-character field, frame included", Micro.Time(FieldKeystroke, 2000), 0, "");
        fieldWindow.Dispose();

        var (words, hits, misses) = shaper.CacheStats;
        var md = new System.Text.StringBuilder();
        md.AppendLine($"Text · {Path.GetFileName(text.PrimaryFontPath)} · .NET {Environment.Version} · word cache after the run: {words:N0} words, {hits:N0} hits, {misses:N0} misses");
        md.AppendLine();
        md.AppendLine("| operation | median µs | per unit | allocated per op |");
        md.AppendLine("|---|---:|---:|---:|");
        foreach (var r in rows)
        {
            md.AppendLine($"| {r.Name} | {r.Us:0.00} | {(r.PerUnit > 0 ? $"{r.PerUnit:0.000} {r.Unit}" : "")} | {r.Bytes} B |");
        }

        Console.WriteLine();
        Console.Write(md);
        Directory.CreateDirectory(o.OutDir);
        File.WriteAllText(Path.Combine(o.OutDir, "text.md"), md.ToString());
        Console.WriteLine($"Wrote {Path.Combine(o.OutDir, "text.md")}");

        void Add(string name, (double Us, long Bytes) t, int units, string unit) =>
            rows.Add((name, t.Us, units > 0 ? t.Us / units : 0, unit, t.Bytes));
    }
}
