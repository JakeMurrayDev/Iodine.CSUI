using System.Runtime.CompilerServices;

using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>One written text with any number of colours: drawn as parts of those colours would be, and plain text to everything else.</summary>
public sealed class ColoredTextTests
{
    static readonly Rgba White = Rgba.Hex(0xFFFFFF), Red = Rgba.Hex(0xFF0000), Blue = Rgba.Hex(0x0000FF), Green = Rgba.Hex(0x00FF00);

    static void Show(Func<Node> content, Action<TestWindow> test, float width = 400) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().TextColor(White).Children(content()), new Size(width, 300), 1);
        w.Draw();
        test(w);
    });

    static SpritePrim[] Sprites(TestWindow w)
    {
        w.Draw();
        var scene = w.Window.Scene;
        return [.. scene.SortedSprites.Take(scene.SpriteCount).OrderBy(static s => s.Bounds.Y).ThenBy(static s => s.Bounds.X)];
    }

    /// <summary>The colours the glyphs of a window are drawn in, from the left, each once where it repeats.</summary>
    static List<Rgba> Colors(TestWindow w)
    {
        var colors = new List<Rgba>();
        foreach (var s in Sprites(w).OrderBy(static s => s.Bounds.X))
        {
            if (colors.Count == 0 || colors[^1] != s.Color)
            {
                colors.Add(s.Color);
            }
        }

        return colors;
    }

    static ref TextRun RunOf(Node text) => ref text.Store.Runs[text.Store.Tree.Payload(text.Id)];

    /// <summary>A text drawn with colours has every glyph where, and as, text made of parts in those colours has it.</summary>
    static void DrawsAsParts(Func<Node> colored, Func<Node> parts, float width = 400)
    {
        SpritePrim[] one = [], other = [];
        Show(colored, w => one = Sprites(w), width);
        Show(parts, w => other = Sprites(w), width);
        one.Should().NotBeEmpty();
        one.Select(static s => (s.Bounds, s.Color, s.UvSize)).Should().Equal(other.Select(static s => (s.Bounds, s.Color, s.UvSize)));
    }

    [Fact]
    public void Everything_that_can_be_appended_can_have_a_color()
    {
        Node text = default;
        Show(() => text = Text(t => t.Append("let", Red).Append(' ').Append("x".AsSpan(), Blue).Append('=', Green).Append(12, Red).Append($" {3.5:0.00};", Blue).Append("end")), w =>
        {
            text.Text.Should().Be("let x=12 3.50;end");
            Colors(w).Should().Equal(Red, Blue, Green, Red, Blue, White);
        });
    }

    [Fact]
    public void It_is_drawn_as_parts_of_those_colors_are() => DrawsAsParts(
        static () => Text(t => t.Append("for ", Red).Append("each row ").Append("in view", Blue)).FontMono(),
        static () => Text(Text("for ").TextColor(Red), "each row ", Text("in view").TextColor(Blue)).FontMono());

    [Fact]
    public void It_wraps_as_one_text_with_its_colors() => DrawsAsParts(
        static () => Text(t => t.Append("A long sentence that ", Red).Append("goes on over several ").Append("lines of its narrow box", Blue).Append(" and ends.")),
        static () => Text(Text("A long sentence that ").TextColor(Red), "goes on over several ", Text("lines of its narrow box").TextColor(Blue), " and ends."), 120);

    [Fact]
    public void Right_to_left_text_has_its_colors_where_it_is_read() => DrawsAsParts(
        static () => Text(t => t.Append("שלום ", Red).Append("abc ").Append("עולם", Blue)),
        static () => Text(Text("שלום ").TextColor(Red), "abc ", Text("עולם").TextColor(Blue)));

    [Fact]
    public void Lines_under_and_through_it_have_the_colors_of_what_they_mark()
    {
        static List<(Bounds, Rgba)> Bars(TestWindow w)
        {
            w.Draw();
            var scene = w.Window.Scene;
            return [.. Enumerable.Range(0, scene.QuadCount).Select(i => (scene.Quad(i).Bounds, scene.Quad(i).Background)).OrderBy(static q => q.Bounds.X)];
        }

        List<(Bounds, Rgba)> one = [], other = [];
        Show(static () => Text(t => t.Append("red", Red).Append("plain").Append("blue", Blue)).Underline(), w => one = Bars(w));
        Show(static () => Text(Text("red").TextColor(Red), "plain", Text("blue").TextColor(Blue)).Underline(), w => other = Bars(w));
        one.Should().HaveCount(3);
        one.Should().Equal(other);
    }

    [Fact]
    public void Text_cut_short_ends_in_dots_of_its_own_color()
    {
        Node text = default;
        Show(() => text = Text(t => t.Append("red", Red).Append(" and a long way on in blue until it is cut", Blue)).W(120).Truncate(), w =>
        {
            Colors(w).Should().Equal(Red, Blue, White);
            Sprites(w)[^1].Bounds.Right.Should().BeLessThan(121);
            text.Layout.Height.Should().Be(MathF.Round(14 * TextStyle.DefaultLineHeight));
        });
    }

    [Fact]
    public void A_change_of_color_alone_paints_again_and_neither_shapes_nor_lays_out()
    {
        var keyword = Signal(Red);
        int written = 0;
        Node text = default;
        Show(() => text = Text(t =>
        {
            written++;
            t.Append("let", keyword.Value).Append(" x");
        }), w =>
        {
            var before = Sprites(w);
            var shaped = w.Window.Host.Text.Shaper.CacheStats;
            var run = RunOf(text);
            using var profile = w.Window.StartFrameProfile();
            keyword.Value = Green;
            var after = Sprites(w);
            written.Should().Be(2);
            profile[0].LayoutPasses.Should().Be(0);
            w.Window.Host.Text.Shaper.CacheStats.Should().Be(shaped);
            (RunOf(text).GlyphOffset, RunOf(text).Offset, RunOf(text).Edited).Should().Be((run.GlyphOffset, run.Offset, false));
            after.Select(static s => s.Bounds).Should().Equal(before.Select(static s => s.Bounds));
            after.Select(static s => s.Color).Should().Equal(before.Select(static s => s.Color == Red ? Green : s.Color));
        });
    }

    [Fact]
    public void The_same_text_written_again_in_the_same_colors_changes_nothing()
    {
        var tick = Signal(0);
        Show(() => Text(t => _ = tick.Value >= 0 ? t.Append("let", Red).Append(" x") : t), w =>
        {
            w.Draw();
            w.Window.IsDirty.Should().BeFalse();
            tick.Value++;
            w.Window.IsDirty.Should().BeFalse();
        });
    }

    [Fact]
    public void Colors_come_and_go_while_the_characters_stay()
    {
        var colored = Signal(false);
        Node text = default;
        Show(() => text = Text(t => _ = colored.Value ? t.Append("one").Append("two", Red) : t.Append("onetwo")), w =>
        {
            Colors(w).Should().Equal(White);
            for (int i = 0; i < 3; i++)
            {
                colored.Value = true;
                Colors(w).Should().Equal(White, Red);
                colored.Value = false;
                Colors(w).Should().Equal(White);
                RunOf(text).Rich.Should().Be(0);
            }
        });
    }

    [Fact]
    public void Text_set_plainly_has_no_colors_left_of_what_was_written_before() => TestWindow.Run(() =>
    {
        var on = Signal(true);
        Node text = default;
        using var w = new TestWindow(() => Div().SizeFull().TextColor(White).Child(text = Text(t => _ = on.Value ? t.Append("same", Red) : t)), new Size(200, 100), 1);
        Colors(w).Should().Equal(Red);
        text.SetText("same");
        Colors(w).Should().Equal(White);
    });

    [Fact]
    public void Its_own_color_changes_beside_those_it_was_given()
    {
        var own = Signal(Blue);
        Show(() => Text(static t => t.Append("red", Red).Append("own")).TextColor(() => own.Value), w =>
        {
            Colors(w).Should().Equal(Red, Blue);
            own.Value = Green;
            Colors(w).Should().Equal(Red, Green);
        });
    }

    [Fact]
    public void A_color_from_the_theme_follows_light_and_dark_and_a_theme_provided_above()
    {
        Node text = default;
        var provided = Signal(Theme.Light);
        TestWindow.Run(() =>
        {
            Themes.Mode = ThemeMode.Light;
            using (var w = new TestWindow(() => Div().SizeFull().Child(text = Text(static t => t.Append("link", Themes.Current.Accent).Append(" rest")).TextColor(White)), new Size(200, 100), 1))
            {
                var light = Themes.Current.Accent;
                Colors(w).Should().Equal(light, White);
                var shaped = w.Window.Host.Text.Shaper.CacheStats;
                int glyphs = RunOf(text).GlyphOffset;
                Themes.Mode = ThemeMode.Dark;
                Themes.Current.Accent.Should().NotBe(light);
                Colors(w).Should().Equal(Themes.Current.Accent, White);
                RunOf(text).GlyphOffset.Should().Be(glyphs);
            }

            using var inside = new TestWindow(() => ProvideTheme(() => provided.Value, static () => Div().SizeFull().Child(Text(static t => t.Append("link", Themes.Current.Accent)))), new Size(200, 100), 1);
            Colors(inside).Should().Equal(Theme.Light.Accent);
            provided.Value = Theme.Dark;
            Colors(inside).Should().Equal(Theme.Dark.Accent);
            Themes.Mode = ThemeMode.System;
        });
    }

    [Fact]
    public void Equal_colors_beside_each_other_are_one_and_the_outer_color_wins()
    {
        Node text = default;
        Show(() => text = Text(t => t.Append("a", Red).Append("b", Red).Append("").Append("", Blue).Append("c", Red).Append($"{Inner(t)}!", Green).Append("d", Green)), w =>
        {
            text.Text.Should().Be("abcin!d");
            RunOf(text).Rich.Should().Be(-2);
            Colors(w).Should().Equal(Red, Green);
        });

        static string Inner(TextBuilder t)
        {
            t.Append("in", Blue);
            return "";
        }
    }

    [Fact]
    public void A_text_written_while_another_is_keeps_its_colors_apart() => Show(
        static () => Div().Child(Text(static t =>
        {
            t.Append("out", Red);
            _ = Untrack(static () => Text(static i => i.Append("in", Blue).Append("ner", Green)));
            t.Append("er", Blue);
        })),
        static w => Colors(w).Should().Equal(Red, Blue));

    [Fact]
    public void Selecting_and_copying_see_one_text()
    {
        Node text = default;
        Show(() => text = Text(static t => t.Append("let", Red).Append(" x = ").Append("1", Blue)).Selectable(), w =>
        {
            w.Click(text);
            w.Key("secondary-a");
            w.Key("secondary-c");
            w.Window.Clipboard.GetText().Should().Be("let x = 1");
            w.DoubleClick(text.WindowPosition + new Point(4, 5));
            text.Selection.Should().Be((0, 3));
            Colors(w).Should().Equal(Red, White, Blue);
        });
    }

    [Fact]
    public void Lines_of_it_are_marked_and_copied_as_plain_ones_are() => TestWindow.Run(() =>
    {
        string[] lines = [.. Enumerable.Range(0, 500).Select(static i => $"let line{i} = {i};")];
        LineSelection selection = null!;
        VirtualList<string> list = null!;
        using var w = new TestWindow(() =>
        {
            selection = new LineSelection(() => lines.Length, i => lines[i]);
            return Div().FlexCol().P(10).Child(selection.Root(list = VirtualList(() => lines, 20, row => Div().H(20).FlexRow().Child(
                selection.Line(Text(t => t.Append(row.Item.AsSpan(0, 3), Red).Append(row.Item.AsSpan(3))).H(20).NoWrap().Flex1(), row)))).H(200).Label("Code"));
        }, new Size(400, 300));
        selection.Layout = list;
        w.Draw();
        var first = w.GetByText(lines[1]).Node;
        int quads = w.Window.Scene.QuadCount;
        float column = Untrack(() => first.TextBounds(0, 4, first)).Right;
        w.Drag(first.WindowPosition + new Point(column, 10), first.WindowPosition + new Point(column, 50));
        selection.GetText().Should().Be("line1 = 1;\nlet line2 = 2;\nlet ");
        w.Window.Scene.QuadCount.Should().Be(quads + 3);
    });

    [Fact]
    public void It_is_read_out_as_one_text_and_a_written_value_has_no_colors()
    {
        Show(static () => Div().Children(
            Text(static t => t.Append("let", Red).Append(" x = ").Append("1", Blue)),
            Div().Role(Role.ProgressBar).Label("Speed").AccessValue(static t => t.Append("12", Red).Append(" knots", Blue))), w =>
        {
            w.GetByText("let x = 1").Node.IsAlive.Should().BeTrue();
            w.Get(Role.ProgressBar, "Speed").Value.Should().Be("12 knots");
        });
    }

    [Fact]
    public void As_a_part_of_other_text_it_keeps_its_colors_as_faint_as_the_part()
    {
        var number = Signal(Green);
        Node whole = default;
        Show(() => whole = Text("Run ", Text(t => t.Append("make", Red).Append(" all ").Append("2", number.Value)).Opacity(0.5f), " now"), w =>
        {
            whole.Text.Should().Be("Run make all 2 now");
            var half = White with { A = 0.5f };
            Colors(w).Should().Equal(White, Red with { A = 0.5f }, half, Green with { A = 0.5f }, White);
            var shaped = w.Window.Host.Text.Shaper.CacheStats;
            number.Value = Blue;
            Colors(w).Should().Equal(White, Red with { A = 0.5f }, half, Blue with { A = 0.5f }, White);
            w.Window.Host.Text.Shaper.CacheStats.Should().Be(shaped);
        });
    }

    [Fact]
    public void Text_given_parts_after_it_was_written_keeps_its_colors_for_what_it_said()
    {
        Node text = default;
        Show(() => text = Text(static t => t.Append("red", Red).Append("own")).Child(Text("blue").TextColor(Blue)), w =>
        {
            text.Text.Should().Be("redownblue");
            Colors(w).Should().Equal(Red, White, Blue);
        });
    }

    [Fact]
    public void Text_without_colors_keeps_what_it_kept_before()
    {
        Unsafe.SizeOf<TextRun>().Should().Be(88);
        Allocation.Steady(static _ => GC.KeepAlive(new InlineText(null!)), warmUp: 100, steps: 10).Should().Be(10 * 1544, "a paragraph of parts has no field for colours");
        Node plain = default, colored = default;
        Show(() => Div().Children(plain = Text(static t => t.Append("sixteen letters!")), colored = Text(static t => t.Append("sixteen letters!", Red))), _ =>
        {
            TextArena.CapacityOf(RunOf(plain).Class).Should().Be(16);
            TextArena.CapacityOf(RunOf(colored).Class).Should().Be(32);
        });
    }

    /// <summary>
    /// Forty texts side by side are written over and over with words and colours at random, and always draw as texts just made
    /// with the same. Their blocks move, grow and shrink among each other's, and none is left when they go.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Written_over_at_random_it_always_draws_as_text_just_made(int seed) => TestWindow.Run(() =>
    {
        const int Texts = 40;
        var random = new Random(seed);
        Rgba?[] palette = [null, Red, Blue, Green];
        var words = new (string Text, Rgba? Color)[Texts][];
        void Change(int i) => words[i] = [.. Enumerable.Range(0, random.Next(4) == 0 ? 0 : random.Next(30)).Select(_ => (new string((char)('a' + random.Next(26)), random.Next(5)), palette[random.Next(4)]))];
        void Write(TextBuilder t, int i)
        {
            foreach (var (text, color) in words[i])
            {
                _ = color is { } c ? t.Append(text, c) : t.Append(text);
            }
        }

        Node Build(Func<int, Node> text) => Div().SizeFull().FlexCol().TextColor(White).Children([.. Enumerable.Range(0, Texts).Select(text)]);
        for (int i = 0; i < Texts; i++)
        {
            Change(i);
        }

        var changed = Enumerable.Range(0, Texts).Select(static _ => Signal(0)).ToArray();
        long held;
        using (var w = new TestWindow(() => Build(i => Text(t => { _ = changed[i].Value; Write(t, i); }).NoWrap().H(7)), new Size(600, 300), 1))
        {
            held = UiStore.Current.Arena.LiveSlots;
            for (int step = 0; step < 60; step++)
            {
                for (int k = random.Next(1, 12); k > 0; k--)
                {
                    int i = random.Next(Texts);
                    if (random.Next(3) > 0)
                    {
                        Change(i);
                    }
                    else
                    {
                        words[i] = [.. words[i].Select(word => (word.Text, palette[random.Next(4)]))];
                    }

                    changed[i].Value++;
                }

                var now = Sprites(w);
                using var fresh = new TestWindow(() => Build(i => Text(t => Write(t, i)).NoWrap().H(7)), new Size(600, 300), 1);
                now.Select(static s => (s.Bounds, s.Color, s.UvSize)).Should().Equal(Sprites(fresh).Select(static s => (s.Bounds, s.Color, s.UvSize)));
            }
        }

        held.Should().BeGreaterThan(0);
        UiStore.Current.Arena.LiveSlots.Should().Be(0);
    });
}
