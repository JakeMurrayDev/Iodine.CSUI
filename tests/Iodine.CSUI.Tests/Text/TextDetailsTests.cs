using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Letter spacing, and lines under and through text.</summary>
public class TextDetailsTests
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Blue = Rgba.Hex(0x0000FF);

    static void Show(Func<Node> content, Action<TestWindow> test, float width = 400) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(content()), new Size(width, 300), 1);
        test(w);
    });

    /// <summary>The thin quads a window draws, from the top down and the left across: where its text has lines.</summary>
    static List<(Bounds At, Rgba Color)> Bars(TestWindow w)
    {
        w.Draw();
        var bars = new List<(Bounds, Rgba)>();
        var scene = w.Window.Scene;
        for (int i = 0; i < scene.QuadCount; i++)
        {
            var q = scene.SortedQuads[i];
            if (q.Background.A > 0 && q.Bounds.Height is > 0 and <= 3)
            {
                bars.Add((q.Bounds, q.Background));
            }
        }

        return [.. bars.OrderBy(b => b.Item1.Y).ThenBy(b => b.Item1.X)];
    }

    static (ShapedGlyph[] Glyphs, ShapedParagraph Paragraph) Shape(string text, float spacing, TextSystem system, float size = 20)
    {
        var p = system.Shaper.Shape(text, TextFont.Default, size, spacing: spacing);
        return (system.Shaper.Glyphs.AsSpan(0, system.Shaper.GlyphCount).ToArray(), p);
    }

    static void Shaping(Action<TextSystem> test)
    {
        using var system = TextSystem.CreateDefault();
        test(system);
    }

    [Fact]
    public void Letter_spacing_is_a_part_of_the_font_size_added_after_each_letter()
    {
        Node plain = default, spaced = default, tight = default, large = default, largeSpaced = default;
        Show(() => Div().FlexCol().ItemsStart().TextSize(20).Children(
            plain = Text("Harbour"),
            spaced = Text("Harbour").Tracking(0.1f),
            tight = Text("Harbour").Tracking(-0.05f),
            large = Text("Harbour").TextSize(40),
            largeSpaced = Text("Harbour").TextSize(40).Tracking(0.1f)), w =>
        {
            w.Draw();
            spaced.Layout.Width.Should().BeApproximately(plain.Layout.Width + 7 * 2, 0.01f);
            tight.Layout.Width.Should().BeApproximately(plain.Layout.Width - 7, 0.01f);
            largeSpaced.Layout.Width.Should().BeApproximately(large.Layout.Width + 7 * 4, 0.01f);
            spaced.Layout.Height.Should().Be(plain.Layout.Height);
        });
    }

    [Fact]
    public void Letter_spacing_is_inherited_and_can_be_put_back()
    {
        Node plain = default, inherits = default, none = default;
        Show(() => Div().FlexCol().ItemsStart().TextSize(20).Children(
            plain = Text("Harbour"),
            Div().Tracking(0.1f).FlexCol().ItemsStart().Children(
                inherits = Text("Harbour"),
                none = Text("Harbour").Tracking(0))), w =>
        {
            w.Draw();
            inherits.Layout.Width.Should().BeApproximately(plain.Layout.Width + 7 * 2, 0.01f);
            none.Layout.Width.Should().BeApproximately(plain.Layout.Width, 0.01f);
        });
    }

    [Fact]
    public void Letters_that_join_up_are_not_pulled_apart() => Shaping(system =>
    {
        var (plain, at) = Shape("مرحبا", 0, system);
        var (spaced, after) = Shape("مرحبا", 3, system);
        spaced.Should().Equal(plain);
        after.Should().Be(at);
    });

    [Fact]
    public void Right_to_left_letters_are_spaced_as_left_to_right_ones_are() => Shaping(system =>
    {
        var (plain, at) = Shape("שלום", 0, system);
        var (spaced, after) = Shape("שלום", 3, system);
        after.Width.Should().BeApproximately(at.Width + 4 * 3, 0.01f);
        spaced.Select(g => g.Cluster).Should().Equal(plain.Select(g => g.Cluster));
        for (int i = 0; i < spaced.Length; i++)
        {
            spaced[i].X.Should().BeApproximately(plain[i].X + i * 3, 0.01f);
            ((int)spaced[i].Dx).Should().Be(plain[i].Dx + 3 * 64, "the space after a letter read from the right is at its left");
        }
    });

    [Theory]
    [InlineData("éa", 2)]
    [InlineData("\U0001F468‍\U0001F469‍\U0001F467a", 2)]
    [InlineData("a b", 3)]
    public void What_reads_as_one_letter_is_spaced_once(string text, int letters) => Shaping(system =>
        Shape(text, 5, system).Paragraph.Width.Should().BeApproximately(Shape(text, 0, system).Paragraph.Width + letters * 5, 0.01f));

    [Fact]
    public void Ligatures_come_apart_when_letters_are_spaced() => Shaping(system =>
    {
        const string word = "office";
        var (spaced, _) = Shape(word, 2, system);
        spaced.Select(g => g.Cluster).Should().Equal(0, 1, 2, 3, 4, 5);
        var (joined, _) = Shape(word, 0, system);
        var (again, _) = Shape(word, 2, system);
        again.Should().Equal(spaced);
        joined.Length.Should().BeLessThanOrEqualTo(spaced.Length);
    });

    [Fact]
    public void Letters_pulled_together_never_cross() => Shaping(system =>
    {
        foreach (var text in (string[])["Harbour mill", "שלום עולם", "é iii"])
        {
            var (glyphs, p) = Shape(text, -100, system);
            p.Width.Should().Be(0);
            glyphs.Select(g => g.X).Should().BeInAscendingOrder();
        }
    });

    [Fact]
    public void Letter_spacing_wraps_a_line_sooner_and_a_state_can_change_it()
    {
        Node text = default;
        Show(() => text = Text("Harbour wall").TextSize(20).Hover(static s => s.Tracking(0.5f)), w =>
        {
            w.Draw();
            float line = text.Layout.Height;
            w.Hover(new Point(5, 5));
            w.Draw();
            text.Layout.Height.Should().Be(line * 2);
            w.Hover(new Point(149, 290));
            w.Draw();
            text.Layout.Height.Should().Be(line);
        }, width: 150);
    }

    [Fact]
    public void An_underline_runs_under_each_line_in_the_colour_of_the_text()
    {
        Node text = default;
        Show(() => text = Text("Harbour wall and mill").TextSize(20).W(130).TextColor(Red).Underline(), w =>
        {
            var bars = Bars(w);
            bars.Should().HaveCount((int)MathF.Round(text.Layout.Height / 28)).And.HaveCountGreaterThan(1);
            bars.Should().OnlyContain(b => b.Color == Red && b.At.X == 0 && b.At.Right < 130);
            var store = text.Store;
            var lines = store.WrappedLines(text, 130, out _);
            for (int i = 0; i < lines.Length; i++)
            {
                bars[i].At.Width.Should().BeApproximately(lines[i].Width, 0.01f, "the space a line broke at isn't underlined");
            }
        });
    }

    [Fact]
    public void A_line_through_text_is_above_one_under_it_and_they_are_inherited_apart()
    {
        Node both = default, one = default;
        Show(() => Div().FlexCol().ItemsStart().TextSize(20).Underline().Strikethrough().Children(
            both = Text("both"),
            one = Text("one").Underline(false)), w =>
        {
            var bars = Bars(w);
            bars.Should().HaveCount(3);
            float second = both.Layout.Height;
            bars.Count(b => b.At.Y < second).Should().Be(2);
            bars[0].At.Y.Should().BeLessThan(second * 0.7f);
            bars[1].At.Y.Should().BeGreaterThan(second * 0.7f);
            bars[2].At.Y.Should().BeLessThan(second + second * 0.7f);
        });
    }

    [Fact]
    public void An_underline_follows_text_that_ends_in_an_ellipsis()
    {
        Show(() => Text("Harbour wall and mill").TextSize(20).W(120).Truncate().Underline(), w =>
            Bars(w).Should().ContainSingle().Which.At.Right.Should().BeInRange(100, 120));
    }

    [Fact]
    public void An_underline_in_right_to_left_text_starts_at_the_right()
    {
        Show(() => Text("שלום עולם").TextSize(20).W(200).Underline(), w =>
        {
            var bar = Bars(w).Should().ContainSingle().Subject.At;
            bar.Right.Should().BeApproximately(200, 0.01f);
            bar.X.Should().BeGreaterThan(50);
        });
    }

    [Fact]
    public void A_state_adds_an_underline_and_takes_it_away_without_moving_anything()
    {
        Node text = default;
        Show(() => text = Text("Harbour").TextSize(20).Hover(static s => s.Underline()), w =>
        {
            Bars(w).Should().BeEmpty();
            var was = text.Layout;
            w.Hover(new Point(5, 5));
            Bars(w).Should().ContainSingle();
            text.Layout.Should().Be(was);
            w.Hover(new Point(390, 290));
            Bars(w).Should().BeEmpty();
        });
    }

    [Fact]
    public void Underlined_text_that_changes_colour_changes_its_line_too()
    {
        var color = Signal(Red);
        Show(() => Div().TextColor(() => color.Value).Child(Text("Harbour").TextSize(20).Underline().Strikethrough()), w =>
        {
            Bars(w).Should().HaveCount(2).And.OnlyContain(b => b.Color == Red);
            color.Value = Blue;
            Bars(w).Should().HaveCount(2).And.OnlyContain(b => b.Color == Blue);
        });
    }

    [Fact]
    public void Formatted_text_takes_the_lines_and_the_spacing_of_its_area()
    {
        Node plain = default, spaced = default;
        Show(() => Div().FlexCol().ItemsStart().Children(
            plain = RichTextArea("Harbour", rows: 3).W(300).TextSize(20),
            spaced = RichTextArea("Harbour", rows: 3).W(300).TextSize(20).Tracking(0.1f).Underline()), w =>
        {
            var bar = Bars(w).Should().ContainSingle().Subject.At;
            WidthOf(spaced).Should().BeApproximately(WidthOf(plain) + 7 * 2, 0.01f);
            bar.Width.Should().BeApproximately(WidthOf(spaced), 0.01f);
        });

        static float WidthOf(Node area)
        {
            area.Store.ShapedGlyphs(area.Store.NodeOf(area.Store.EditorRef(area.Id).Line), out float width, out _);
            return width;
        }
    }
}
