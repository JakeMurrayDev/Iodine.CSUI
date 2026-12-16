using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What an app builds beside text it doesn't draw itself: where a stretch of it is, what is selected and how it is
/// formatted, each told to bindings as it changes, with an input method composing or not; and a page that keeps the caret
/// of a long text in view.
/// </summary>
public sealed class TextPlacesTests
{
    static readonly string Lines = string.Join("\n", Enumerable.Range(0, 60).Select(static i => $"Line {i} of the log"));

    static TestWindow Paged(out Node page, out Node doc, string? text = null, float width = 390)
    {
        Node view = default, area = default;
        var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Div().H(50).FlexNone().Focusable().Label("Before"),
            view = Div().Flex1().MinH(0).OverflowYScroll().Children(
                Div().H(120),
                area = RichTextArea(text ?? Lines).H(Length.Auto).FlexNone(),
                Div().H(300))), new Size(width, 400));
        (page, doc) = (view, area);
        return w;
    }

    static void ShouldShowCaret(Node page, Node doc, string because)
    {
        var view = page.WindowBounds().Box;
        var caret = doc.TextBounds(doc.Selection.Caret, 0);
        float y = caret.Y - page.ScrollOffset.Y;
        (y >= view.Y - 0.01f && y + caret.Height <= view.Bottom + 0.01f).Should().BeTrue($"{because}: the caret's line is at {y} in {view}");
    }

    [Fact]
    public void A_page_keeps_the_caret_of_a_text_longer_than_it_in_view() => TestWindow.Run(() =>
    {
        using var w = Paged(out var page, out var doc);
        doc.Focus();
        doc.Select(0, 0);
        w.Draw();
        for (int i = 0; i < 59; i++)
        {
            w.Key(Key.Down);
            ShouldShowCaret(page, doc, $"{i + 1} lines down");
        }

        page.ScrollOffset.Y.Should().BeGreaterThan(600);
        w.Key(Key.Home, ModifierKeys.Primary);
        w.Key(Key.Up, ModifierKeys.Primary);
        doc.Select(0, 0);
        w.Key(Key.Right).Key(Key.Left);
        ShouldShowCaret(page, doc, "back at the start");

        page.ScrollOffset = new Point(0, 500);
        w.Draw();
        page.ScrollOffset.Y.Should().Be(500, "a page scrolled away stays");
        w.Type("x");
        ShouldShowCaret(page, doc, "typing brings the caret back");
        page.ScrollOffset = new Point(0, 500);
        w.Draw().Key(Key.Z, ModifierKeys.Primary);
        ShouldShowCaret(page, doc, "undoing");
        page.ScrollOffset = new Point(0, 500);
        w.Draw();
        w.Window.Dispatch(new CompositionEvent("かな", 2, 0));
        w.Draw();
        ShouldShowCaret(page, doc, "composing");
        w.Window.Dispatch(new CompositionEvent("", 0, 0));
        w.Draw();

        page.ScrollOffset = default;
        doc.Select(900, 900);
        w.Draw();
        page.ScrollOffset.Y.Should().Be(0, "an app that selects says itself what to show");
    });

    [Fact]
    public void Tab_into_a_text_longer_than_the_page_shows_where_the_caret_is_not_its_start() => TestWindow.Run(() =>
    {
        using var w = Paged(out var page, out var doc);
        doc.Select(900, 900);
        w.Draw().Key(Key.Tab);
        doc.IsFocused.Should().BeFalse();
        w.Key(Key.Tab);
        doc.IsFocused.Should().BeTrue();
        page.ScrollOffset.Y.Should().BeGreaterThan(300);
        ShouldShowCaret(page, doc, "Tab");
    });

    [Fact]
    public void A_binding_that_reads_the_selection_or_a_format_runs_as_they_change_and_not_otherwise() => TestWindow.Run(() =>
    {
        Node doc = default;
        var seen = new List<string>();
        using var w = new TestWindow(() =>
        {
            doc = RichTextArea("One two three");
            Effect(() => seen.Add($"{doc.Selection} {doc.Formatting.Has(FormatFlags.Bold)}"));
            return Div().SizeFull().Child(doc);
        });
        doc.Focus();
        w.Draw();
        seen.Clear();

        doc.Select(0, 3);
        seen.Should().BeEmpty("it is told once a frame");
        w.Draw();
        w.Key(Key.B, ModifierKeys.Primary);
        w.Key(Key.Right);
        w.Key(Key.Right);
        w.Draw().Draw();
        w.Type("!");
        w.Key(Key.Z, ModifierKeys.Primary);
        seen.Should().Equal(["(0, 3) False", "(0, 3) True", "(3, 3) True", "(4, 4) False", "(5, 5) False", "(4, 4) False"]);

        seen.Clear();
        w.DoubleClick(new Point(doc.TextBounds(9, 1).X, doc.TextBounds(9, 1).Y + 5));
        seen.Should().NotBeEmpty();
        seen[^1].Should().Be("(8, 13) False");
    });

    [Fact]
    public void Selectable_text_tells_its_selection_too() => TestWindow.Run(() =>
    {
        Node text = default;
        int length = 0;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            text = Text("Fair winds, following seas").Selectable(),
            Text(t => t.Append(Math.Abs(text.Selection.Caret - text.Selection.Anchor)).Append(" selected"))));
        w.GetByText("0 selected");
        w.DoubleClick(text);
        length = Math.Abs(text.Selection.Caret - text.Selection.Anchor);
        length.Should().BeGreaterThan(3);
        w.GetByText($"{length} selected");
    });

    [Fact]
    public void Nothing_read_of_a_field_counts_what_an_input_method_is_composing() => TestWindow.Run(() =>
    {
        using var w = Paged(out _, out var doc);
        doc.Formatting.SetText("Port watch. Starboard watch.", [new FormatRun(5, 5, new TextFormat(FormatFlags.Bold)), new FormatRun(12, 9, new TextFormat(FormatFlags.Italic))]);
        doc.Focus();
        var before = Runs(doc);
        foreach (int at in new[] { 0, 3, 5, 7, 10, 12, 15, 21, 28 })
        {
            doc.Select(at, at);
            w.Draw();
            var after = doc.TextBounds(22, 5);
            foreach (string composed in new[] { "か", "かな", "かなか" })
            {
                w.Window.Dispatch(new CompositionEvent(composed, composed.Length, 0));
                w.Draw();
                doc.Selection.Should().Be((at, at));
                Formats(doc).Should().Equal(Expand(before), $"composing at {at}");
                for (int i = 0; i < 28; i++)
                {
                    doc.Formatting.At(i).Should().Be(Expand(before)[i], $"character {i}, composing at {at}");
                }

                var moved = doc.TextBounds(22, 5);
                moved.Width.Should().BeApproximately(after.Width, at is > 22 and < 27 ? 60 : 0.01f);
                (moved.X - after.X).Should().BeInRange(at <= 22 ? 5 : 0, at <= 22 ? 80 : 0.01f, $"words after the composed text move with it, composing at {at}");
            }

            w.Window.Dispatch(new CompositionEvent("", 0, 0));
            w.Draw();
        }

        static List<FormatRun> Runs(Node doc)
        {
            var all = new List<FormatRun>();
            foreach (var run in doc.Formatting.Runs)
            {
                all.Add(run);
            }

            return all;
        }

        static List<TextFormat> Expand(List<FormatRun> runs) => [.. runs.SelectMany(static r => Enumerable.Repeat(r.Format, r.Length))];

        static List<TextFormat> Formats(Node doc)
        {
            var runs = Runs(doc);
            runs.Aggregate(0, static (at, r) => r.Start == at ? at + r.Length : -1).Should().Be(doc.Text.Length, "the runs cover the text, in order");
            return Expand(runs);
        }
    });

    [Theory]
    [InlineData(260, 11)]
    [InlineData(390, 12)]
    [InlineData(900, 13)]
    public void Words_are_where_a_press_finds_them_wherever_the_area_has_scrolled(int width, int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        Node area = default;
        using var w = new TestWindow(() => Div().SizeFull().P(20).Child(area = RichTextArea(rows: 8)), new Size(width, 400));
        string text = "Wind north by east, four. שלום לכולם כאן\nSighted the light at two bells and stood off until the morning watch came up.\n\nAll well.\n" + Lines;
        area.Formatting.SetText(text, [new FormatRun(0, 4, new TextFormat(FormatFlags.Bold, Size: 24)), new FormatRun(60, 12, new TextFormat(Size: 19))]);
        area.Focus();
        w.Draw();
        for (int step = 0; step < 150; step++)
        {
            int start = rng.Next(text.Length);
            if (text[start] is '\n' or (> 'א' and < 'ת') || start > 0 && text[start - 1] is > 'א' and < 'ת' || char.IsWhiteSpace(text[start]))
            {
                continue;
            }

            area.Select(start, start);
            w.Draw();
            w.Wheel(area, rng.Next(-30, 30)).Advance(TimeSpan.FromSeconds(1)).Draw();
            var box = area.TextBounds(start, 1);
            var field = area.WindowBounds().Box;
            if (box.Y < field.Y + 2 || box.Bottom > field.Bottom - 2)
            {
                continue;
            }

            w.Click(new Point(box.X + 0.4f, box.Y + box.Height / 2));
            area.Selection.Caret.Should().Be(start, $"the press was at {box}, on \"{text[start]}\"");
            area.TextBounds(start, 0).Width.Should().Be(0);
            area.TextBounds(start, 0).X.Should().BeApproximately(box.X, 0.01f);
        }
    });

    [Fact]
    public void A_stretch_over_several_lines_is_the_box_around_them_in_fields_areas_and_plain_text() => TestWindow.Run(() =>
    {
        Node field = default, label = default, centered = default, holder = default;
        using var w = new TestWindow(() => holder = Div().SizeFull().P(10).FlexCol().Gap(10).Children(
            field = TextField("One two"),
            label = Text("Alpha beta gamma delta epsilon zeta eta theta").P(6).W(120),
            centered = Text("Middle").W(200).TextCenter()));
        var all = label.TextBounds(0, label.Text.Length);
        var box = label.WindowBounds().Box;
        all.Height.Should().BeApproximately(box.Height - 12, 0.01f);
        (all.X, all.Y).Should().Be((box.X + 6, box.Y + 6));
        label.TextBounds(0, 5).Height.Should().BeLessThan(all.Height / 2);
        var middle = centered.TextBounds(0, 6);
        (middle.X + middle.Width / 2).Should().BeApproximately(centered.WindowBounds().Box.X + 100, 1);
        field.TextBounds(4, 3).X.Should().BeGreaterThan(field.TextBounds(0, 3).Right);
        field.TextBounds(4, 3, field).X.Should().BeApproximately(field.TextBounds(4, 3).X - field.WindowBounds().Box.X, 0.01f);
        field.TextBounds(400, 3).Should().Be(field.TextBounds(7, 0), "past the end is the end");
        holder.Invoking(static n => n.TextBounds(0, 1)).Should().Throw<InvalidOperationException>();
    });

    [Fact]
    public void A_mark_bound_to_words_goes_with_them_in_the_same_frame() => TestWindow.Run(() =>
    {
        Node page = default, doc = default, mark = default;
        var at = Signal(Lines.IndexOf("Line 30", StringComparison.Ordinal));
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Child(page = Div().Flex1().MinH(0).OverflowYScroll().Child(
            Div().Relative().FlexNone().Children(
                doc = RichTextArea(Lines).H(Length.Auto).FilterEdits((_, start, end, insert, _) =>
                {
                    at.Value += end <= at.Value ? insert.Length - (end - start) : 0;
                    return true;
                }),
                mark = Div().Absolute().Bind(() => doc.TextBounds(at.Value, 7, doc.Parent), static (n, b) => n.Left(b.X).Top(b.Y).W(b.Width).H(b.Height))))));
        Same("at first");
        doc.Focus();
        doc.Select(0, 0);
        for (int i = 0; i < 4; i++)
        {
            w.Key(Key.Enter);
            Same($"{i + 1} lines more above");
        }

        doc.Text.Substring(at.Value, 7).Should().Be("Line 30");
        doc.Select(0, 12);
        w.Draw();
        doc.Formatting.SetSize(40);
        w.Draw();
        Same("larger words above");
        w.Resize(new Size(150, 500));
        Same("in a narrower window");
        mark.Layout.Y.Should().BeGreaterThan(500);

        void Same(string because)
        {
            var words = doc.TextBounds(at.Value, 7, doc.Parent);
            (mark.Layout.X, mark.Layout.Y, mark.Layout.Width, mark.Layout.Height).Should().Be((words.X, words.Y, words.Width, words.Height), because);
            w.Window.CheckInvariants();
        }
    });

    [Fact]
    public void Following_words_and_a_selection_allocates_nothing() => TestWindow.Run(() =>
    {
        Node doc = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Child(Div().Flex1().MinH(0).OverflowYScroll().Child(Div().Relative().FlexNone().Children(
            doc = RichTextArea(Lines).H(Length.Auto),
            Div().Absolute().Bind(() => doc.TextBounds(doc.Selection.Anchor, 5, doc.Parent), static (n, b) => n.Left(b.X).Top(b.Y).W(b.Width).H(b.Height)),
            Div().Size(5).Hidden(() => !doc.Formatting.Has(FormatFlags.Bold))))), new Size(390, 400));
        doc.Focus();
        doc.Select(300, 300);
        w.Draw();
        w.CheckAllocations(i => w.Window.Dispatch(i % 2 == 0 ? new TextInputEvent(new System.Text.Rune('a')) : new KeyDownEvent(Key.Backspace)), steps: 240);
        w.CheckAllocations(i => w.Window.Dispatch(new KeyDownEvent(i % 40 < 20 ? Key.Down : Key.Up)), steps: 240);
    });

    [Fact]
    public void What_watched_a_text_goes_with_it() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        int ran = 0;
        using var w = new TestWindow(() => Div().SizeFull().Show(() => shown.Value, () =>
        {
            var field = TextField("One");
            Effect(() =>
            {
                _ = field.Selection;
                _ = field.TextBounds(0, 2);
                ran++;
            });
            return field;
        }));
        for (int i = 0; i < 6; i++)
        {
            shown.Value = !shown.Value;
            w.Draw();
        }

        ran.Should().BeInRange(8, 20);
        shown.Value = false;
        w.Draw();
        int before = ran;
        w.Window.Root.Store.UpdateLayoutWatches();
        w.Window.Root.Store.HasTextWatches.Should().BeFalse();
        ran.Should().Be(before);
    });
}
