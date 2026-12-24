using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Text made of other text: how its parts wrap, look, take the pointer and are read out together.</summary>
public sealed class TextPartsTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba White = Rgba.Hex(0xFFFFFF), Red = Rgba.Hex(0xFF0000), Blue = Rgba.Hex(0x0000FF), Green = Rgba.Hex(0x00FF00);

    static void Show(Func<Node> content, Action<TestWindow> test, float width = 400) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().Children(content()), new Size(width, 300), 1);
        w.Draw();
        test(w);
    });

    static float LineHeight(float size) => MathF.Round(size * TextStyle.Default.LineHeight);

    /// <summary>The colours the glyphs of a window are drawn in, from the left, each once where it repeats.</summary>
    static List<Rgba> Colors(TestWindow w)
    {
        w.Draw();
        var scene = w.Window.Scene;
        var sprites = new List<SpritePrim>();
        for (int i = 0; i < scene.SpriteCount; i++)
        {
            sprites.Add(scene.SortedSprites[i]);
        }

        var colors = new List<Rgba>();
        foreach (var s in sprites.OrderBy(s => s.Bounds.X))
        {
            if (colors.Count == 0 || colors[^1] != s.Color)
            {
                colors.Add(s.Color);
            }
        }

        return colors;
    }

    static List<Bounds> Quads(TestWindow w, Rgba color)
    {
        w.Draw();
        var found = new List<Bounds>();
        var scene = w.Window.Scene;
        for (int i = 0; i < scene.QuadCount; i++)
        {
            if (scene.SortedQuads[i] is var q && (q.Background == color || q.Background.A == 0 && q.BorderColor == color))
            {
                found.Add(q.Bounds);
            }
        }

        return [.. found.OrderBy(b => b.Y).ThenBy(b => b.X)];
    }

    [Fact]
    public void Parts_run_on_as_one_sentence()
    {
        Node whole = default, parts = default;
        Show(() => Div().FlexCol().ItemsStart().Children(
            whole = Text("Agree to the terms."),
            parts = Text("Agree to the ", Text("terms"), ".")), w =>
        {
            parts.Text.Should().Be("Agree to the terms.");
            parts.Layout.Width.Should().BeApproximately(whole.Layout.Width, 0.01f);
            parts.Layout.Height.Should().Be(whole.Layout.Height);
        });
    }

    [Fact]
    public void Parts_wrap_together()
    {
        Node whole = default, parts = default, link = default;
        Show(() => Div().FlexCol().ItemsStart().W(120).Children(
            whole = Text("Agree to the terms of the harbour and its mill."),
            parts = Text("Agree to the ", link = Text("terms of the harbour"), " and its mill.")), w =>
        {
            parts.Layout.Height.Should().Be(whole.Layout.Height);
            var store = parts.Store;
            store.WrappedLines(parts, 120, out _).Select(l => (l.TextStart, l.TextEnd)).Should()
                .Equal(store.WrappedLines(whole, 120, out _).Select(l => (l.TextStart, l.TextEnd)));
            link.Layout.Height.Should().BeGreaterThan(LineHeight(14), "it goes on over a line");
        });
    }

    [Fact]
    public void A_part_has_the_style_around_it_and_its_own()
    {
        Node plain = default, parts = default, bold = default;
        Show(() => Div().FlexCol().ItemsStart().TextSize(20).TextColor(Red).Children(
            plain = Text("one two three").TextColor(Rgba.Transparent),
            parts = Text("one ", bold = Text("two").Bold().TextColor(Blue), " three")), w =>
        {
            parts.Layout.Width.Should().BeGreaterThan(plain.Layout.Width);
            bold.Layout.X.Should().BeGreaterThan(0);
            plain.Hidden();
            Colors(w).Should().Equal(Red, Blue, Red);
        });
    }

    [Fact]
    public void A_line_is_as_tall_as_the_largest_part_on_it()
    {
        Node parts = default;
        Show(() => parts = Text("small ", Text("large").TextSize(40), " small"), _ =>
            parts.Layout.Height.Should().BeInRange(LineHeight(40), LineHeight(40) + 6));
    }

    [Fact]
    public void A_part_sits_where_it_is_drawn()
    {
        Node box = default, parts = default, first = default, second = default, before = default;
        Show(() => box = Div().FlexCol().ItemsStart().P(10).Children(
            parts = Text(first = Text("one "), second = Text("two")).P(5).TextSize(20),
            before = Text("one ").TextSize(20)), w =>
        {
            first.Layout.X.Should().Be(5);
            second.Layout.X.Should().BeApproximately(5 + before.Layout.Width, 0.01f);
            second.WindowPosition.X.Should().BeApproximately(15 + before.Layout.Width, 0.01f);
            second.Layout.Height.Should().BeInRange(20, 30, "it is as tall as its font's letters reach, which can be more than a line");
            (second.Layout.Y + second.Layout.Height / 2).Should().BeApproximately(5 + LineHeight(20) / 2, 1);
            parts.P(8);
            w.Draw();
            first.Layout.X.Should().Be(8);
        });
    }

    [Fact]
    public void A_link_in_a_sentence_is_clicked_on_each_line_it_covers_and_nowhere_else()
    {
        int clicks = 0;
        Node link = default, parts = default;
        Show(() => parts = Text("Agree to the ", link = Text("terms of the harbour").OnClick(_ => clicks++), " and its mill.").W(120).TextSize(14), w =>
        {
            var inline = parts.Store.InlineOf(parts.Id)!;
            var pieces = new List<Bounds>();
            for (int p = inline.Parts[1].First; p >= 0; p = inline.Pieces[p].Next)
            {
                pieces.Add(inline.Pieces[p].At);
            }

            pieces.Should().HaveCountGreaterThan(1);
            foreach (var piece in pieces)
            {
                int was = clicks;
                w.Click(new Point(piece.X + piece.Width / 2, piece.Y + piece.Height / 2));
                clicks.Should().Be(was + 1);
            }

            int all = clicks;
            w.Click(new Point(5, 8));
            w.Click(new Point(pieces[0].X - 3, pieces[0].Y + 5));
            clicks.Should().Be(all);
        });
    }

    [Fact]
    public void A_part_shows_its_hover_style_wherever_on_it_the_pointer_is()
    {
        Node link = default;
        Show(() => Text("Agree to the ", link = Text("terms").TextColor(Blue).Hover(static s => s.Underline().TextColor(Red)), ".").TextColor(Green), w =>
        {
            Colors(w).Should().Equal(Green, Blue, Green);
            w.Hover(link);
            Colors(w).Should().Equal(Green, Red, Green);
            Quads(w, Red).Should().ContainSingle();
            w.Hover(new Point(5, 250));
            Colors(w).Should().Equal(Green, Blue, Green);
            Quads(w, Red).Should().BeEmpty();
        });
    }

    [Fact]
    public void A_part_is_filled_only_while_its_hover_style_says()
    {
        Node link = default;
        Show(() => Text("Agree to the ", link = Text("terms").Hover(static s => s.Bg(Red).Outline(1, 1, Blue)), "."), w =>
        {
            for (int i = 0; i < 2; i++)
            {
                Quads(w, Red).Should().BeEmpty();
                Quads(w, Blue).Should().BeEmpty();
                w.Hover(link);
                Quads(w, Red).Should().ContainSingle();
                Quads(w, Blue).Should().ContainSingle();
                w.Hover(new Point(5, 250));
            }
        });
    }

    [Fact]
    public void A_hover_style_that_is_bolder_wraps_the_text_again()
    {
        Node parts = default, link = default;
        Show(() => parts = Text("to ", link = Text("the harbour").Hover(static s => s.Bold())), w =>
        {
            float was = parts.Layout.Width;
            w.Hover(link);
            w.Draw();
            parts.Layout.Width.Should().BeGreaterThan(was);
            w.Hover(new Point(5, 250));
            w.Draw();
            parts.Layout.Width.Should().Be(was);
        });
    }

    [Fact]
    public void A_part_is_filled_where_it_is_on_each_line()
    {
        Node code = default;
        Show(() => Text("Run ", code = Text("build and then the tests").Bg(Red), " first.").W(110), w =>
        {
            var fills = Quads(w, Red);
            fills.Should().HaveCountGreaterThan(1);
            fills.Min(f => f.X).Should().BeApproximately(code.Layout.X, 0.01f);
            fills.Sum(f => f.Height).Should().BeLessThan(code.Layout.Height + 2 * 20);
            fills.Should().OnlyContain(f => f.Right <= 110);
        });
    }

    [Fact]
    public void A_part_can_fade()
    {
        Show(() => Text("a", Text("b", Text("c").TextColor(Blue)).TextColor(Red).Bg(Green).Opacity(0.5f)).TextColor(White), w =>
        {
            Colors(w).Should().Equal(White, Red with { A = 0.5f }, Blue with { A = 0.5f });
            var scene = w.Window.Scene;
            scene.LayerOpacity((int)Enumerable.Range(0, scene.QuadCount).Select(i => scene.SortedQuads[i]).Single(q => q.Background == Green).Layer).Should().Be(0.5f);
        });
    }

    [Fact]
    public void A_parts_text_is_bound_like_any_other()
    {
        var name = Signal("mill");
        Node parts = default;
        Show(() => parts = Text("The ", Text(() => name.Value).Bold(), " is closed."), w =>
        {
            parts.Text.Should().Be("The mill is closed.");
            float was = parts.Layout.Width;
            name.Value = "harbour wall";
            parts.Text.Should().Be("The harbour wall is closed.");
            w.Draw();
            parts.Layout.Width.Should().BeGreaterThan(was);
            name.Value = "";
            w.Draw();
            parts.Text.Should().Be("The  is closed.");
        });
    }

    [Fact]
    public void Parts_come_and_go()
    {
        var late = Signal(false);
        Node parts = default, gone = default;
        Show(() => parts = Text("The mill").Show(() => late.Value, () => Text(" is late").TextColor(Red)).Child(gone = Text("!")), w =>
        {
            parts.Text.Should().Be("The mill!");
            late.Value = true;
            parts.Text.Should().Be("The mill is late!");
            w.Draw();
            Colors(w).Should().HaveCount(3);
            gone.SetHidden(true);
            parts.Text.Should().Be("The mill is late");
            w.Draw();
            gone.Layout.Width.Should().Be(0);
            late.Value = false;
            w.Draw();
            parts.Text.Should().Be("The mill");
        });
    }

    [Fact]
    public void Parts_can_hold_parts()
    {
        Node outer = default, inner = default, parts = default;
        Show(() => parts = Text("a ", outer = Text("b ", inner = Text("c").Italic(), " d").Underline().TextColor(Red), " e"), w =>
        {
            parts.Text.Should().Be("a b c d e");
            outer.Text.Should().Be("b c d");
            Quads(w, Red).Should().ContainSingle("one line runs under all of the part, and what it holds").Which.Width.Should().BeApproximately(outer.Layout.Width, 0.01f);
            inner.Layout.X.Should().BeGreaterThan(0);
            inner.WindowPosition.X.Should().BeApproximately(outer.Layout.X + inner.Layout.X, 0.01f);
            inner.Text = "longer";
            parts.Text.Should().Be("a b longer d e");
            outer.Text.Should().Be("b longer d");
        });
    }

    [Fact]
    public void Text_that_is_cut_short_hides_the_parts_past_the_dots()
    {
        Node shown = default, hidden = default, parts = default;
        Show(() => parts = Text(shown = Text("Harbour").TextColor(Red), " wall and the long road to ", hidden = Text("the mill").OnClick(_ => { })).TextColor(Blue).W(140).Truncate(), w =>
        {
            parts.Layout.Height.Should().Be(LineHeight(14));
            shown.Layout.Width.Should().BeGreaterThan(20);
            hidden.Layout.Width.Should().Be(0);
            Colors(w).Should().Equal(Red, Blue);
            var scene = w.Window.Scene;
            Enumerable.Range(0, scene.SpriteCount).Max(i => scene.SortedSprites[i].Bounds.Right).Should().BeInRange(110, 141);
        });
    }

    [Fact]
    public void Only_text_goes_inside_text()
    {
        Show(() => Div(), _ =>
        {
            FluentActions.Invoking(() => Text("a", Div())).Should().Throw<InvalidOperationException>().WithMessage("*Only text can go inside text, and images*");
            FluentActions.Invoking(() => Text("a", Text("b").Selectable())).Should().Throw<InvalidOperationException>().WithMessage("*Make the text around it selectable*");
            var part = Text("b");
            var parts = Text("a", part);
            FluentActions.Invoking(() => parts.Text = "c").Should().Throw<InvalidOperationException>().WithMessage("*made of other text*");
            FluentActions.Invoking(() => part.Selectable()).Should().Throw<InvalidOperationException>().WithMessage("*Make the text around it selectable*");
        });
    }

    [Fact]
    public void Text_with_nothing_but_words_in_it_is_read_as_one_sentence()
    {
        Show(() => Text("Agree to the ", Text("terms").Bold(), "."), w =>
            w.GetByText("Agree to the terms.").Children.Should().BeEmpty());
    }

    [Fact]
    public void A_link_in_text_is_read_between_the_words_around_it()
    {
        bool opened = false;
        Node link = default;
        var agreed = Signal(false);
        Show(() => Text("Agree to the ", link = Text("terms").Role(Role.Link).Focusable().OnClick(_ => opened = true), Text(() => agreed.Value ? " (read)" : "")), w =>
        {
            var node = w.Get(Role.Link, "terms");
            node.Bounds.X.Should().BeApproximately(link.Layout.X, 0.01f);
            w.GetByText("Agree to the").Role.Should().Be(Role.Label);
            w.QueryAll(Role.Label).Should().HaveCount(1);
            w.Tab();
            link.IsFocused.Should().BeTrue();
            w.Key(Key.Enter);
            opened.Should().BeTrue();
            agreed.Value = true;
            w.Draw();
            w.QueryAll(Role.Label).Select(l => l.Name).Should().Equal("Agree to the", "(read)");
        });
    }

    [Fact]
    public void Parts_give_back_what_they_held()
    {
        var names = Signal<IReadOnlyList<string>>(["one", "two", "three"]);
        Show(() => Div().Show(() => names.Value.Count > 0, () => Text("Boats: ").For(names, name => Text(name + " ", Text("(moored) ").Italic()))), w =>
        {
            var store = w.Window.Root.Store;
            w.GetByText("Boats: one (moored) two (moored) three (moored)");
            var held = (UI.LiveCounts, Reactive.LiveCounts, store.RichCount);
            store.RichCount.Should().Be(4);
            for (int i = 0; i < 20; i++)
            {
                names.Value = [];
                w.Draw();
                store.RichCount.Should().Be(0);
                names.Value = ["four"];
                w.Draw();
                store.RichCount.Should().Be(2);
                names.Value = ["five", "four", "six"];
                w.Draw();
                (UI.LiveCounts, Reactive.LiveCounts, store.RichCount).Should().Be(held);
            }
        });
    }

    [Fact]
    public void A_part_can_have_a_tooltip()
    {
        Node link = default, popup = default;
        Show(() =>
        {
            var tip = new Iodine.Headless.CSUI.Tooltip();
            return Div().FlexCol().ItemsStart().Children(
                Text("Agree to the ", link = tip.Trigger(Text("terms")), "."),
                tip.Portal(() => tip.Positioner(Div(), new PositionerOptions { Side = Side.Bottom, SideOffset = 4 })
                    .Child(popup = tip.Popup(Div().Child(Text("Read them first"))))));
        }, w =>
        {
            w.Hover(link).Advance(TimeSpan.FromSeconds(2)).Draw();
            popup.IsAlive.Should().BeTrue();
            float middle = popup.WindowPosition.X + popup.Layout.Width / 2;
            middle.Should().BeApproximately(Math.Max(link.WindowPosition.X + link.Layout.Width / 2, popup.Layout.Width / 2), 6);
            popup.WindowPosition.Y.Should().BeGreaterThan(link.WindowPosition.Y + link.Layout.Height);
        });
    }

    [Fact]
    public void A_sentence_says_a_parts_label_and_not_what_is_kept_from_assistive_technology()
    {
        Node name = default;
        Show(() => Text("The harbour", Text(" ★★★★").Label(", four stars"), Text(" →").AccessibilityHidden(), Text(" (", Text("open").Label("open now"), ")")), w =>
            w.GetByText("The harbour, four stars (open now)").Children.Should().BeEmpty());
        Show(() => Text(Text("→").AccessibilityHidden()), w => w.QueryAll(Role.Label).Should().BeEmpty());
        Show(() => Div().Children(name = Text("Notes ", Text("★").AccessibilityHidden()), Div().Size(10).Role(Role.Button).LabelledBy(name)), w => w.Get(Role.Button, "Notes"));
    }

    [Fact]
    public void Text_set_around_a_sentence_reaches_its_parts()
    {
        Node box = default, parts = default, link = default;
        Show(() => box = Div().Child(parts = Text("The ", link = Text("harbour wall"), " is closed.")), w =>
        {
            float was = link.Layout.Width, x = link.Layout.X;
            box.TextSize(28);
            w.Draw();
            link.Layout.Width.Should().BeGreaterThan(was * 1.5f);
            link.Layout.X.Should().BeGreaterThan(x * 1.5f);
            parts.TextSize(14);
            w.Draw();
            link.Layout.Width.Should().Be(was);
            link.Layout.X.Should().Be(x);
        });
    }

    [Fact]
    public void Text_becomes_more_than_words_when_a_part_does()
    {
        Node part = default;
        Show(() => Text("Agree to the ", part = Text("terms"), "."), w =>
        {
            w.GetByText("Agree to the terms.");
            part.Role(Role.Link);
            w.Draw();
            w.Get(Role.Link, "terms");
            part.Role(Role.Label);
            w.Draw();
            w.GetByText("Agree to the terms.");
        });
    }

    [Fact]
    public void A_focused_part_is_outlined_on_each_line_it_covers()
    {
        Node link = default;
        Show(() => Text("Agree to the ", link = Text("terms of the harbour").Focusable().FocusVisible(s => s.Outline(2, 2, Green)), ".").W(120), w =>
        {
            Quads(w, Green).Should().BeEmpty();
            w.Tab();
            Quads(w, Green).Should().HaveCountGreaterThan(1);
        });
    }

    [Fact]
    public void Text_with_parts_is_selected_and_copied_as_one()
    {
        Node parts = default, link = default;
        int clicks = 0;
        Show(() => parts = Text("Agree to the ", link = Text("terms").OnClick(_ => clicks++), ".").Selectable(), w =>
        {
            w.Press(new Point(1, 8)).Hover(new Point(399, 8)).Release();
            w.Key(Key.C, ModifierKeys.Primary);
            w.Host.ClipboardText.Should().Be("Agree to the terms.");
            w.Click(link);
            clicks.Should().Be(1);
            w.Press(link).Hover(new Point(399, 8)).Release();
            (parts.Selection.Caret - parts.Selection.Anchor).Should().Be(0, "the link has the focus, so a selection wouldn't show");
            link.Text = "rules";
            w.Click(new Point(1, 8));
            w.Key(Key.A, ModifierKeys.Primary);
            w.Key(Key.C, ModifierKeys.Primary);
            w.Host.ClipboardText.Should().Be("Agree to the rules.");
        });
    }

    [Fact]
    public void A_colour_from_around_the_text_reaches_its_parts()
    {
        var color = Signal(Red);
        Show(() => Div().TextColor(() => color.Value).Child(Text("one ", Text("two").TextColor(Blue), " three")), w =>
        {
            Colors(w).Should().Equal(Red, Blue, Red);
            color.Value = Green;
            Colors(w).Should().Equal(Green, Blue, Green);
        });
    }

    [Fact]
    public void The_same_characters_look_like_the_part_they_moved_to()
    {
        Node small = default, large = default, parts = default;
        Show(() => parts = Text(small = Text("x\n").TextSize(12), large = Text("x\n").TextSize(40)), w =>
        {
            var both = parts.Layout;
            small.Text = "x\nx\n";
            large.SetHidden(true);
            w.Draw();
            parts.Text.Should().Be("x\nx\n");
            parts.Layout.Height.Should().BeLessThan(both.Height - 20);
            parts.Layout.Width.Should().BeLessThan(both.Width / 2);
            small.Text = "x\n";
            large.SetHidden(false);
            w.Draw();
            parts.Layout.Should().Be(both);
        });
    }

    /// <summary>
    /// Editing parts shapes only what changed: the glyphs must be those that shaping it afresh gives. Lines that repeat
    /// find a line that stays as it is but is another part's now.
    /// </summary>
    [Theory]
    [InlineData("|a|x\n|x\ny|word |two words\n|\n\n|שלום|مرحبا |fi|😀 |z", 12)]
    [InlineData("|a|x\n|x\ny|word |two words\n|\n\n|שלום|مرحبا |fi|😀 |z", 12.3f)]
    [InlineData("|x\n|x\nx\n|x|\n", 12)]
    [InlineData("|x\n|x\nx\n|x|\n", 12.3f)]
    public void Edited_parts_look_as_if_they_had_been_made_that_way(string pieces, float size)
    {
        string[] texts = pieces.Split('|');
        var rng = new Random(5);
        TestWindow.Run(() =>
        {
            var parts = new Node[5];
            Node made = default;
            using var w = new TestWindow(() => Div().SizeFull().ItemsStart().Child(made = Make(parts)), new Size(200, 400), 1);
            for (int step = 0; step < 400; step++)
            {
                for (int edits = rng.Next(1, 4); edits > 0; edits--)
                {
                    int at = rng.Next(parts.Length);
                    if (rng.Next(6) == 0)
                    {
                        parts[at].SetHidden(!parts[at].Layout.Width.Equals(0));
                    }
                    else
                    {
                        parts[at].Text = texts[rng.Next(texts.Length)] + texts[rng.Next(texts.Length)];
                    }

                    if (rng.Next(3) == 0)
                    {
                        _ = made.Text;
                    }
                }

                w.Draw();
                var fresh = Make(new Node[5], parts);
                using var other = new TestWindow(() => Div().SizeFull().ItemsStart().Child(fresh), new Size(200, 400), 1, w.Host.Text);
                other.Draw();
                string what = $"step {step}: {string.Join("|", parts.Select(p => p.Text.Replace("\n", "\\n")))}";
                made.Text.Should().Be(fresh.Text, what);
                made.Layout.Height.Should().Be(fresh.Layout.Height, what);
                made.Layout.Width.Should().BeApproximately(fresh.Layout.Width, 0.01f, what);
                var got = made.Store.ShapedGlyphs(made, out float width, out _).ToArray();
                var expected = made.Store.ShapedGlyphs(fresh, out float freshWidth, out _).ToArray();
                width.Should().BeApproximately(freshWidth, 0.01f, what);
                got.Length.Should().Be(expected.Length, what);
                for (int g = 0; g < got.Length; g++)
                {
                    var (x, y) = (got[g], expected[g]);
                    (x.Id == y.Id && x.Font == y.Font && x.Cluster == y.Cluster && x.Bits == y.Bits && MathF.Abs(x.X - y.X) < 0.01f)
                        .Should().BeTrue($"{what}: glyph {g} is {x}, expected {y}");
                }
            }
        });

        Node Make(Node[] parts, Node[]? like = null)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = Text(like is null ? "start " : like[i].Text).TextSize(size + i * 3);
                if (i % 2 == 1)
                {
                    parts[i].Bold();
                }

                if (like is not null && like[i].Store.Tree.StyleOf(like[i].Id).Hidden)
                {
                    parts[i].SetHidden(true);
                }
            }

            return Text(parts[0], parts[1], Text(parts[2], parts[3]), parts[4]);
        }
    }

    [Fact]
    public void A_part_is_drawn_over_its_fill_and_within_the_text_around_it()
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        Node part = default;
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Bg(White).P(20).ItemsStart().Child(
                Text("██", part = Text("██").TextColor(Blue).Bg(Green), "██").TextColor(Red).TextSize(20)), new Size(200, 100), 2);
            w.Draw();
            var at = part.WindowPosition;
            var picture = w.Picture();
            picture.ColorAt(new Point(at.X + part.Layout.Width / 4, at.Y + 12)).Should().Be(Blue);
            picture.ColorAt(new Point(at.X - 5, at.Y + 12)).Should().Be(Red);
        });
    }
}
