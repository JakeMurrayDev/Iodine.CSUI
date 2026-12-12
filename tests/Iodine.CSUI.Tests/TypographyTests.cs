using Iodine.CSUI;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Shaping, fonts, line breaking and painting of paragraphs: the text system on its own, then text nodes
/// laid out and painted in a window.
/// </summary>
public class TypographyTests
{
    static readonly CpuHost Host = new(TextSystem.CreateDefault());
    static TextSystem Text => Host.Text;

    const string Lorem = "The quick brown fox jumps over the lazy dog. Pack my box with five dozen liquor jugs.";

    static ShapedGlyph[] Shape(string s, out ShapedParagraph p, TextDirection direction = TextDirection.Auto, float size = 14)
    {
        p = Text.Shaper.Shape(s, TextFont.Default, size, direction);
        return Text.Shaper.Glyphs.AsSpan(0, Text.Shaper.GlyphCount).ToArray();
    }

    [Fact]
    public void Plain_text_shapes_the_same_in_one_pass_as_through_itemizing_and_the_line_breaker()
    {
        // Letters, digits, spaces and . , : ; take the one-pass path; check it against the general one, words cached or not.
        const string Alphabet = "ab cd EF gh 12 .,:; xyz 0 9 Q";
        var rng = new Random(7);
        var texts = new List<string> { "", " ", "a", "1", "  lead", "trail  ", "x .5", "1,000.25: done; ok", "a.b,c:d;e", "12 .3 , 4" };
        for (int i = 0; i < 300; i++)
        {
            texts.Add(new string(Enumerable.Range(0, rng.Next(1, 40)).Select(_ => Alphabet[rng.Next(Alphabet.Length)]).ToArray()));
        }

        foreach (float size in new[] { 14f, 31f })
        {
            foreach (var t in texts)
            {
                Text.Shaper.PlainPath = true;
                var fast = Shape(t, out var pf, size: size);
                Text.Shaper.PlainPath = false;
                var slow = Shape(t, out var ps, size: size);
                Text.Shaper.PlainPath = true;
                pf.Should().Be(ps);
                fast.Should().Equal(slow);
            }
        }
    }

    [Fact]
    public void A_style_keeps_optional_properties_in_their_own_bits()
    {
        var s = Style.Default;
        s.TextColor.Should().BeNull(); s.FontSize.Should().BeNull(); s.FontFamily.Should().BeNull(); s.FontWeight.Should().BeNull();
        s.Italic.Should().BeNull(); s.LineHeight.Should().BeNull(); s.TextAlign.Should().BeNull(); s.TextWrap.Should().BeNull();
        s.MaxLines.Should().BeNull(); s.TextOverflow.Should().BeNull(); s.HoverBackground.Should().BeNull(); s.Shadow.Should().BeNull();
        s.AlignSelf.Should().BeNull(); s.JustifySelf.Should().BeNull();
        s.SetsText.Should().BeFalse();

        var shadow = new BoxShadow(new Rgba(0, 0, 0, 0), new Point(-1, 2), 0, -3);
        s.TextColor = Rgba.Transparent; s.FontSize = -0f; s.FontFamily = FontFamily.SystemUI; s.FontWeight = FontWeight.Bold;
        s.Italic = false; s.LineHeight = float.NaN; s.TextAlign = TextAlign.Start; s.TextWrap = TextWrap.Wrap;
        s.MaxLines = 0; s.TextOverflow = TextOverflow.Clip; s.HoverBackground = new Rgba(0.1f, 0.2f, 0.3f, 0);
        s.Shadow = shadow; s.AlignSelf = Align.Stretch; s.JustifySelf = Align.End;
        s.TextColor.Should().Be(Rgba.Transparent);
        BitConverter.SingleToInt32Bits(s.FontSize!.Value).Should().Be(BitConverter.SingleToInt32Bits(-0f));
        s.FontFamily.Should().Be(FontFamily.SystemUI); s.FontWeight.Should().Be(FontWeight.Bold);
        s.Italic.Should().BeFalse(); float.IsNaN(s.LineHeight!.Value).Should().BeTrue(); s.TextAlign.Should().Be(TextAlign.Start);
        s.TextWrap.Should().Be(TextWrap.Wrap); s.MaxLines.Should().Be(0); s.TextOverflow.Should().Be(TextOverflow.Clip);
        s.HoverBackground.Should().Be(new Rgba(0.1f, 0.2f, 0.3f, 0)); s.Shadow.Should().Be(shadow);
        s.AlignSelf.Should().Be(Align.Stretch); s.JustifySelf.Should().Be(Align.End);
        s.SetsText.Should().BeTrue();
        s.MaxLines = int.MaxValue; s.MaxLines.Should().Be(int.MaxValue);
        s.MaxLines = -5; s.MaxLines.Should().Be(-5);

        // Cleared again, the style is the default to the byte, so it is shared with every other default.
        s.TextColor = null; s.FontSize = null; s.FontFamily = null; s.FontWeight = null; s.Italic = null; s.LineHeight = null;
        s.TextAlign = null; s.TextWrap = null; s.MaxLines = null; s.TextOverflow = null; s.HoverBackground = null; s.Shadow = null;
        s.AlignSelf = null; s.JustifySelf = null;
        var table = new StyleTable();
        int a = table.Intern(table.AddPrivate(in s)), b = table.Intern(table.AddPrivate(Style.Default));
        b.Should().Be(a);
        s.Should().Be(Style.Default);
    }

    [Fact]
    public void Refining_a_text_style_takes_what_the_style_sets_and_passes_the_rest()
    {
        var parent = TextStyle.Default with { Italic = true, MaxLines = 3 };
        parent.Refine(Style.Default).Should().Be(parent);
        var s = Style.Default;
        s.FontSize = 20; s.TextAlign = TextAlign.Center; s.Italic = false;
        parent.Refine(s).Should().Be(parent with { FontSize = 20, Align = TextAlign.Center, Italic = false });
    }

    [Fact]
    public void Gradient_stops_keep_colours_made_from_hex_exactly()
    {
        var a = Rgba.Hex(0x3366FF);
        var b = Rgba.Hex(0xFF3366, 0.4f);
        var g = Gradient.Linear(90, a, b);
        g[0].Color.Should().Be(a);
        g[1].Color.Should().Be(new Rgba(b.R, b.G, b.B, 102 / 255f));   // alpha is kept to 1/255 too
        Gradient.Linear(90, a, b).Should().Be(g);
    }

    [Fact]
    public void A_glyph_run_draws_after_what_is_under_it_and_before_what_covers_it()
    {
        var scene = new Scene();
        var mask = new Bounds(0, 0, 1000, 1000);
        scene.Begin(new Size(1000, 1000));
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(0, 0, 300, 40), ContentMask = mask });      // a row under the text
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(500, 500, 10, 10), ContentMask = mask });   // apart from everything
        var run = new SpritePrim[3];
        for (int i = 0; i < run.Length; i++)
        {
            run[i] = new SpritePrim { Bounds = new Bounds(10 + i * 12, 10, 10, 16), ContentMask = mask };
        }

        scene.InsertSprites(run);
        scene.InsertQuad(new QuadPrim { Bounds = new Bounds(30, 20, 5, 5), ContentMask = mask });       // a caret over the text
        scene.InsertSprites([new SpritePrim { Bounds = new Bounds(10, 2000, 10, 10), ContentMask = mask }]);   // clipped away
        scene.Finish();
        scene.SpriteCount.Should().Be(3);
        scene.Batches.Select(b => b.Kind).Should().Equal([PrimitiveKind.Quad, PrimitiveKind.Sprite, PrimitiveKind.Quad]);
        scene.Batches.Select(b => b.Count).Should().Equal([2, 3, 1]);
    }

    // ---------------------------------------------------------------- graphemes

    [Theory]
    [InlineData("áb", 1, 0)]                       // inside a combining sequence
    [InlineData("x\U0001F468‍\U0001F469‍\U0001F467y", 4, 1)]   // inside a ZWJ family
    [InlineData("\U0001F1EF\U0001F1F5\U0001F1FA\U0001F1F8", 5, 4)]    // between two flags, inside the second
    [InlineData("क्षa", 2, 0)]            // an Indic conjunct (GB9c)
    public void Floor_finds_the_grapheme_boundary_at_or_before_an_index(string text, int index, int floor)
    {
        Graphemes.Floor(text, index).Should().Be(floor);
        Graphemes.Previous(text, Graphemes.Next(text, floor)).Should().Be(floor);
    }

    // ---------------------------------------------------------------- shaping

    [Fact]
    public void Shaping_kerns_and_reuses_cached_words()
    {
        Shape("AV", out var pair).Length.Should().Be(2);
        Shape("A", out var a);
        Shape("V", out var v);
        (pair.Width < a.Width + v.Width).Should().BeTrue("kerning pulls V under A");

        var before = Text.Shaper.CacheStats;
        Shape(Lorem, out var first);
        var mid = Text.Shaper.CacheStats;
        Shape(Lorem, out var second);
        var after = Text.Shaper.CacheStats;
        second.Width.Should().Be(first.Width);
        after.Misses.Should().Be(mid.Misses);            // the second time, every word came from the cache
        (after.Hits > mid.Hits).Should().BeTrue();
        (mid.Misses >= before.Misses).Should().BeTrue();
    }

    [Fact]
    public void Pen_positions_only_grow_and_clusters_point_into_the_text()
    {
        foreach (var s in new[] { Lorem, "مرحبا بالعالم 123 hello", "é ﬁ office", "你好世界 😀👍🏽" })
        {
            var glyphs = Shape(s, out var p);
            for (int g = 1; g < glyphs.Length; g++)
            {
                (glyphs[g].X >= glyphs[g - 1].X).Should().BeTrue($"{s}: glyph {g}");
            }

            glyphs.Should().AllSatisfy(g => g.Cluster.Should().BeInRange(0, s.Length - 1));
            (p.Width >= glyphs[^1].X).Should().BeTrue();
        }
    }

    [Fact]
    public void Clusters_the_primary_font_lacks_go_to_a_fallback_and_emoji_to_the_colour_font()
    {
        var latin = Shape("abc", out var p);
        var cjk = Shape("你好", out _);
        var emoji = Shape("😀", out _);
        latin.Should().AllSatisfy(g => g.Font.Should().Be(p.PrimaryFont));
        cjk.Should().AllSatisfy(g => g.Font.Should().NotBe(p.PrimaryFont));
        Text.Fonts.Slots[emoji[0].Font].Face.IsColor.Should().BeTrue();
        emoji[0].Id.Should().NotBe(0);
    }

    [Fact]
    public void Chinese_text_draws_each_character_from_a_face_that_can_draw_it()
    {
        // macOS 26 picks PingFang UI for Chinese, whose outlines HarfBuzz can't read: it drew nothing, then, asked
        // for another face, the primary's missing-glyph box four times over. Four characters are four tiles.
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().Child(UI.Text("你好世界").TextSize(18)));
        w.Draw();
        w.Scene.SpriteCount.Should().Be(4);
        var tiles = new HashSet<uint>();
        for (int i = 0; i < 4; i++)
        {
            var s = w.Scene.SortedSprites[i];
            s.Bounds.Height.Should().BeInRange(16, 50);   // device px at 2x: a character, not a hairline
            tiles.Add(s.UvOrigin);
        }
        tiles.Count.Should().Be(4);
        w.Dispose();
    }

    [Fact]
    public void Marks_the_primary_font_lacks_come_from_a_face_that_has_them_or_draw_nothing()
    {
        // The fallback was asked about the cluster's first code point, the letter, which the primary has: the marks
        // came back as the primary's missing-glyph boxes over it.
        var glyphs = Shape("Z\u0324\u0354\u0367\u0311\u0313a", out _);
        glyphs.Length.Should().Be(7);
        glyphs.Should().AllSatisfy(g => g.Id.Should().NotBe(0));
        if (OperatingSystem.IsMacOS())
        {
            glyphs.Should().AllSatisfy(g => g.Id.Should().NotBe(ushort.MaxValue));   // all drawn
        }
    }

    [Fact]
    public void A_missing_glyph_with_no_advance_is_kept_as_no_glyph()
    {
        // A mark no font has comes back from HarfBuzz as glyph 0 with no advance: no box is drawn over its letter.
        using var cache = new WordCache();
        Span<HB.GlyphInfo> infos = [new() { Codepoint = 36, Cluster = 0 }, new() { Codepoint = 0, Cluster = 1 }, new() { Codepoint = 0, Cluster = 2 }];
        Span<HB.GlyphPosition> positions = [new() { XAdvance = 600 }, new() { XAdvance = 0 }, new() { XAdvance = 500 }];
        int entry = cache.Add("a\u0300\u4E00", 0, 0, false, infos, positions);
        var glyphs = cache.GlyphsOf(entry);
        glyphs[0].Id.Should().Be(36);
        glyphs[1].Id.Should().Be(ushort.MaxValue);   // a mark: nothing
        glyphs[2].Id.Should().Be(0);                 // a letter with an advance: its box, so the gap shows why
    }

    [Fact]
    public void Right_to_left_paragraphs_have_an_odd_base_level_and_words_in_visual_order()
    {
        var glyphs = Shape("שלום עולם", out var p);
        (p.BaseLevel & 1).Should().Be(1);
        p.HasBidi.Should().BeTrue();
        // Within a right-to-left word, glyphs run right to left through the text.
        (glyphs[0].Cluster > glyphs[1].Cluster).Should().BeTrue();
        Shape("hello", out var ltr);
        ltr.BaseLevel.Should().Be(0);
        ltr.HasBidi.Should().BeFalse();
        Shape("hello", out var forced, TextDirection.RightToLeft);
        forced.BaseLevel.Should().Be(1);
    }

    // ---------------------------------------------------------------- wrapping

    static int Wrap(string s, float width, out TextLine[] lines, out float widest, out bool truncated, int maxLines = 0)
    {
        var glyphs = Shape(s, out var p);
        TextLine[]? buffer = new TextLine[1];
        int n = TextLayout.Wrap(s, glyphs, p.Width, width, maxLines, ref buffer, out widest, out truncated);
        lines = buffer![..n];
        return n;
    }

    [Fact]
    public void Wrapping_breaks_between_words_and_every_line_fits()
    {
        int n = Wrap(Lorem, 150, out var lines, out float widest, out bool truncated);
        (n >= 4).Should().BeTrue();
        truncated.Should().BeFalse();
        (widest <= 150).Should().BeTrue();
        lines[0].TextStart.Should().Be(0);
        lines[^1].TextEnd.Should().Be(Lorem.Length);
        for (int i = 0; i < n; i++)
        {
            (lines[i].Width <= 150).Should().BeTrue($"line {i}: {lines[i].Width}");
            if (i > 0)
            {
                lines[i].TextStart.Should().Be(lines[i - 1].TextEnd);
                Lorem[lines[i].TextStart - 1].Should().Be(' ');   // a break follows a space
            }
        }
    }

    [Fact]
    public void Hard_breaks_always_break_and_a_line_limit_cuts_the_paragraph_short()
    {
        Wrap("one\ntwo\nthree", float.PositiveInfinity, out _, out _, out _).Should().Be(3);
        Wrap("one\ntwo\n\nfour", float.PositiveInfinity, out var lines, out _, out _).Should().Be(4);
        lines[2].Width.Should().Be(0);   // the empty line

        Wrap(Lorem, 150, out _, out _, out bool truncated, maxLines: 2).Should().Be(2);
        truncated.Should().BeTrue();
    }

    [Fact]
    public void A_word_wider_than_the_line_splits_between_grapheme_clusters()
    {
        string word = string.Concat(Enumerable.Repeat("é", 30));   // é as e + combining acute, 30 times
        int n = Wrap(word, 60, out var lines, out _, out _);
        (n > 1).Should().BeTrue();
        foreach (var line in lines)
        {
            (line.TextStart % 2).Should().Be(0);   // never between e and its accent
        }
    }

    // ---------------------------------------------------------------- carets and hit testing

    [Fact]
    public void Carets_and_hit_tests_agree_on_a_line()
    {
        string s = "Hello, wörld";
        var glyphs = Shape(s, out var p);
        var line = TextLayout.SingleLine(s, glyphs, p.Width);
        float previous = -1;
        for (int i = 0; i <= s.Length; i++)
        {
            float x = TextLayout.CaretX(s, glyphs, p.Width, line, p.BaseLevel, i);
            (x > previous).Should().BeTrue();
            previous = x;
            TextLayout.HitTest(s, glyphs, p.Width, line, p.BaseLevel, x + 0.5f).Should().Be(i);
        }
    }

    [Fact]
    public void In_right_to_left_text_the_first_caret_stop_is_at_the_right()
    {
        string s = "שלום";
        var glyphs = Shape(s, out var p);
        var line = TextLayout.SingleLine(s, glyphs, p.Width);
        TextLayout.CaretX(s, glyphs, p.Width, line, p.BaseLevel, 0).Should().BeApproximately(p.Width, MathF.Pow(10, -3));
        TextLayout.CaretX(s, glyphs, p.Width, line, p.BaseLevel, s.Length).Should().BeApproximately(0, MathF.Pow(10, -3));
        TextLayout.HitTest(s, glyphs, p.Width, line, p.BaseLevel, p.Width - 0.5f).Should().Be(0);
    }

    // ---------------------------------------------------------------- text nodes

    [Fact]
    public void A_text_node_wraps_to_its_box_and_grows_a_line_at_a_time()
    {
        Node text = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().ItemsStart().Child(Div().W(200).Child(text = UI.Text(Lorem))));
        w.Draw();
        float lh = TextStyle.Default.LineBoxHeight;
        int lines = (int)MathF.Round(text.Layout.Height / lh);
        (lines >= 3).Should().BeTrue();
        text.Layout.Height.Should().Be(lines * lh);
        text.Layout.Width.Should().Be(200);   // stretched across its parent

        text.Text = "short";
        w.Draw();
        text.Layout.Height.Should().Be(lh);
        w.Dispose();
    }

    [Fact]
    public void No_wrap_keeps_one_line_and_line_clamp_limits_the_height()
    {
        Node one = default, two = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().ItemsStart().Children(
            Div().W(200).Child(one = UI.Text(Lorem).NoWrap()),
            Div().W(200).Child(two = UI.Text(Lorem).LineClamp(2))));
        w.Draw();
        float lh = TextStyle.Default.LineBoxHeight;
        one.Layout.Height.Should().Be(lh);
        two.Layout.Height.Should().Be(2 * lh);
        w.Dispose();
    }

    [Fact]
    public void Text_style_is_inherited_and_a_bolder_weight_shapes_wider()
    {
        Node regular = default, bold = default, big = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().ItemsStart().Children(
            regular = UI.Text("Weight"),
            Div().Bold().Child(bold = UI.Text("Weight")),
            Div().TextSize(28).Leading(1.5f).Child(big = UI.Text("Weight"))));
        w.Draw();
        (bold.Layout.Width > regular.Layout.Width).Should().BeTrue();
        big.Layout.Height.Should().Be(MathF.Round(28 * 1.5f));
        w.Dispose();
    }

    [Fact]
    public void Colour_emoji_draw_as_colour_sprites()
    {
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().Child(UI.Text("ok 😀")));
        w.Draw();
        w.Scene.ColorSpriteCount.Should().Be(1);
        w.Scene.SpriteCount.Should().Be(2);
        w.Dispose();
    }

    [Fact]
    public void Truncated_text_ends_in_an_ellipsis_inside_its_box()
    {
        Node text = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().ItemsStart().Child(Div().W(120).Child(text = UI.Text(Lorem).Truncate())));
        w.Draw();
        text.Layout.Width.Should().Be(120);
        int sprites = w.Scene.SpriteCount;
        sprites.Should().BeInRange(5, 30);   // the glyphs that fit, and the ellipsis
        w.Dispose();
    }

    // ---------------------------------------------------------------- selectable text

    [Fact]
    public void Selectable_text_selects_by_dragging_and_words_by_double_press_and_copies()
    {
        Node text = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().P(10).Child(text = UI.Text("alpha beta gamma").Selectable()));
        w.Draw();
        var at = text.WindowPosition;
        float y = at.Y + 5;
        float End(int index) => at.X + TextLayout.CaretX("alpha beta gamma", Shape("alpha beta gamma", out var p), p.Width,
            TextLayout.SingleLine("alpha beta gamma", Shape("alpha beta gamma", out p), p.Width), 0, index);

        w.Dispatch(new MouseDownEvent(new Point(at.X + 1, y), MouseButton.Left));
        w.Dispatch(new MouseMoveEvent(new Point(End(5) + 0.5f, y)));
        w.Dispatch(new MouseUpEvent(new Point(End(5) + 0.5f, y), MouseButton.Left));
        text.IsFocused.Should().BeTrue();
        text.Selection.Should().Be((0, 5));

        w.Draw();
        (w.Scene.QuadCount >= 1).Should().BeTrue();   // the highlight

        w.Dispatch(new MouseDownEvent(new Point(End(7), y), MouseButton.Left, ClickCount: 2));
        w.Dispatch(new MouseUpEvent(new Point(End(7), y), MouseButton.Left));
        text.Selection.Should().Be((6, 10));

        w.Dispatch(new KeyDownEvent(Key.C, ModifierKeys.Primary));
        w.Clipboard.GetText().Should().Be("beta");
        w.Dispatch(new KeyDownEvent(Key.A, ModifierKeys.Primary));
        text.Selection.Should().Be((0, 16));
        w.Dispose();
    }

    [Fact]
    public void Pressing_on_a_later_line_selects_into_it()
    {
        Node text = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().ItemsStart().Child(Div().W(160).Child(text = UI.Text(Lorem).Selectable())));
        w.Draw();
        var at = text.WindowPosition;
        float lh = TextStyle.Default.LineBoxHeight;
        w.Dispatch(new MouseDownEvent(new Point(at.X, at.Y + lh / 2), MouseButton.Left));
        w.Dispatch(new MouseMoveEvent(new Point(at.X + 1000, at.Y + 2.5f * lh)));
        var (anchor, caret) = text.Selection;
        anchor.Should().Be(0);
        (caret > 20 && caret < Lorem.Length).Should().BeTrue($"caret {caret}");

        w.Dispatch(new MouseMoveEvent(new Point(at.X, at.Y + 100 * lh)));   // dragged below the text: its end
        text.Selection.Caret.Should().Be(Lorem.Length);
        w.Dispatch(new MouseUpEvent(new Point(at.X, at.Y + 100 * lh), MouseButton.Left));
        w.Dispose();
    }

    /// <summary>
    /// Edits reshape only the paragraphs they touch. Random edits over mixed text (scripts, both directions,
    /// emoji sequences, combining marks, every kind of line ending, inserted and deleted in pieces, sometimes
    /// two before shaping) must leave exactly the glyphs shaping the whole text gives, and the lines that
    /// breaking all of it gives.
    /// </summary>
    [Fact]
    public void An_edit_reshapes_its_paragraphs_to_what_shaping_the_whole_text_gives()
    {
        Node text = default;
        var w = SignalWindow.Mount(Host, () => Div().SizeFull().Child(text = UI.Text("")));
        w.Draw();
        var store = Iodine.CSUI.UiStore.Current;
        string[] pieces = ["word ", "AV ", "office ", "مرحبا بالعالم ", "שלום ", "123 ", "4.5 ", "\n", "\r\n", "\r", "\u2029", "\u2028",
            "😀", "👨‍👩‍👧", "e\u0301", "漢字", "สวัสดี", "\t", " "];
        var rng = new Random(3);
        var sb = new System.Text.StringBuilder();
        int reshapes = 0, rewrapped = 0;
        const float LineWidth = 120;
        for (int step = 0; step < 3000; step++)
        {
            int edits = step % 5 == 0 ? 2 : 1;
            for (int e = 0; e < edits; e++)
            {
                int a = Snap(sb, rng.Next(sb.Length + 1)), b = Snap(sb, Math.Min(sb.Length, a + rng.Next(0, 8)));
                sb.Remove(a, b - a);
                if (rng.Next(4) != 0)
                {
                    sb.Insert(a, pieces[rng.Next(pieces.Length)]);
                }

                if (sb.Length > 400)
                {
                    sb.Remove(0, Snap(sb, 200));
                }

                text.SetText(sb.ToString());
            }
            var made = store.ShapedGlyphs(text, out float width, out byte level).ToArray();
            reshapes++;
            var whole = Host.Text.Shaper.Shape(sb.ToString(), TextStyle.Default.Font, TextStyle.Default.FontSize);
            var expected = Host.Text.Shaper.Glyphs.AsSpan(0, Host.Text.Shaper.GlyphCount).ToArray();
            string at = $"step {step}: \"{Escape(sb.ToString())}\"";
            (expected.Length == made.Length).Should().BeTrue($"{at}: {made.Length} glyphs, expected {expected.Length}");
            (MathF.Abs(whole.Width - width) < 1e-3f).Should().BeTrue($"{at}: width {width}, expected {whole.Width}");
            (whole.BaseLevel == level).Should().BeTrue($"{at}: base level");
            for (int g = 0; g < made.Length; g++)
            {
                var x = made[g]; var y = expected[g];
                (x.Id == y.Id && x.Font == y.Font && x.Cluster == y.Cluster && x.Dx == y.Dx && x.Dy == y.Dy && x.Bits == y.Bits
                    && MathF.Abs(x.X - y.X) < 1e-3f).Should().BeTrue($"{at}: glyph {g} is {x}, expected {y}");
            }
            // The lines too: an edit breaks again only the lines it touched.
            var lines = store.WrappedLines(text, LineWidth, out float widest);
            TextLine[]? fresh = new TextLine[8];
            int count = TextLayout.Wrap(sb.ToString(), expected, whole.Width, LineWidth, 0, ref fresh, out float freshWidest, out _);
            (count == lines.Length).Should().BeTrue($"{at}: {lines.Length} lines, expected {count}");
            if (count == 1)
            {
                continue;   // one line keeps no record (and counts its trailing spaces as width)
            }

            rewrapped++;
            (MathF.Abs(widest - freshWidest) < 1e-3f).Should().BeTrue($"{at}: widest {widest}, expected {freshWidest}");
            for (int l = 0; l < count; l++)
            {
                var x = lines[l]; var y = fresh![l];
                (x.GlyphStart == y.GlyphStart && x.GlyphEnd == y.GlyphEnd && x.TextStart == y.TextStart && x.TextEnd == y.TextEnd
                    && MathF.Abs(x.Width - y.Width) < 1e-3f && MathF.Abs(x.PenStart - y.PenStart) < 1e-3f && MathF.Abs(x.PenEnd - y.PenEnd) < 1e-3f).Should().BeTrue($"{at}: line {l} is {x}, expected {y}");
            }
        }
        (reshapes > 0).Should().BeTrue();
        (rewrapped > 1000).Should().BeTrue($"{rewrapped}");
        w.Dispose();

        static int Snap(System.Text.StringBuilder sb, int i) => i > 0 && i < sb.Length && char.IsLowSurrogate(sb[i]) ? i - 1 : i;
        static string Escape(string s) => s.Replace("\r", "\\r").Replace("\n", "\\n");
    }
}
