using AwesomeAssertions;

using Iodine.CSUI.Testing;

using Xunit;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Rows whose items share a baseline, told by where their letters are drawn.</summary>
public class BaselineTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    /// <summary>Where a text draws its first line's baseline in the window: the bottom of an H, which stands on it.</summary>
    static float BaselineOf(TestWindow w, Node text)
    {
        var picture = w.Picture();
        var box = text.WindowBounds().Box;
        int left = (int)(box.X * picture.Scale), right = (int)(box.Right * picture.Scale), top = (int)(box.Y * picture.Scale);
        bool seen = false;
        for (int y = top; y < picture.Height; y++)
        {
            bool dark = false;
            for (int x = left; x < right; x++)
            {
                dark |= picture.Pixels.Span[(y * picture.Width + x) * 4] < 110;
            }

            if (seen && !dark)
            {
                return y / picture.Scale;
            }

            seen |= dark;
        }

        throw new InvalidOperationException("Nothing is drawn there.");
    }

    static Node Letter(float size) => Text("H").TextSize(size).TextColor(Rgba.Hex(0x000000));

    void Draw(Func<Node> root, Action<TestWindow> test)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Bg(Rgba.Hex(0xFFFFFF)).Child(root()), new Size(400, 300), 2);
            w.Draw();
            test(w);
        });
    }

    [Fact]
    public void Text_of_any_size_in_a_row_stands_on_one_line()
    {
        Node a = default, b = default, c = default, row = default;
        Draw(() => row = Div().Flex().ItemsBaseline().Gap(10).Children(a = Letter(12), b = Letter(40), c = Letter(24).P(7)), w =>
        {
            float line = BaselineOf(w, a);
            BaselineOf(w, b).Should().Be(line);
            BaselineOf(w, c).Should().Be(line);
            row.Layout.Height.Should().Be(new[] { a, b, c }.Max(static n => n.Layout.Y + n.Layout.Height));
            new[] { a, b, c }.Min(static n => n.Layout.Y).Should().Be(0);
        });
    }

    [Fact]
    public void A_box_stands_by_its_first_text_however_deep_it_is()
    {
        Node alone = default, inButton = default, inColumn = default, inCentre = default, inField = default;
        Draw(() => Div().Flex().ItemsBaseline().Gap(10).Children(
            alone = Letter(30),
            Div().Px(12).Py(6).Border(1).BorderColor(Rgba.Hex(0xF0F0F0)).Child(inButton = Letter(14)),
            Div().FlexCol().Gap(4).Children(inColumn = Letter(18), Letter(40)),
            Div().H(80).Flex().ItemsCenter().Children(inCentre = Letter(16), Letter(10)),
            Div().H(90).FlexCol().JustifyEnd().Child(inField = Letter(13))), w =>
        {
            float line = BaselineOf(w, alone);
            foreach (var text in new[] { inButton, inColumn, inCentre, inField })
            {
                BaselineOf(w, text).Should().Be(line);
            }
        });
    }

    [Fact]
    public void A_box_with_no_text_stands_on_its_bottom_edge_and_hidden_items_count_for_nothing()
    {
        Node text = default, square = default, empty = default;
        Draw(() => Div().Flex().ItemsBaseline().Children(text = Letter(40), square = Div().Size(10), Letter(90).Hidden(true), empty = Div().Size(14).Child(Div().Hidden(true))), w =>
        {
            float line = BaselineOf(w, text);
            (square.WindowBounds().Box.Bottom).Should().Be(line);
            (empty.WindowBounds().Box.Bottom).Should().Be(line);
        });
    }

    [Fact]
    public void One_item_can_join_the_baseline_by_itself_and_the_rest_stay_where_they_were()
    {
        Node big = default, small = default, top = default;
        Draw(() => Div().H(120).Flex().ItemsStart().Children(top = Letter(12), big = Letter(50).SelfBaseline(), small = Letter(12).SelfBaseline()), w =>
        {
            top.Layout.Y.Should().Be(0);
            big.Layout.Y.Should().Be(0);
            BaselineOf(w, small).Should().Be(BaselineOf(w, big));
        });
    }

    [Fact]
    public void Each_line_of_a_wrapped_row_has_its_own_baseline_and_room_for_it()
    {
        Node a = default, b = default, c = default, d = default, row = default;
        Draw(() => row = Div().W(200).Flex().FlexWrap().ItemsBaseline().Children(
            a = Letter(12).W(90), b = Letter(30).W(90), c = Letter(40).W(90), d = Letter(16).W(90).My(30)), w =>
        {
            BaselineOf(w, a).Should().Be(BaselineOf(w, b));
            BaselineOf(w, c).Should().Be(BaselineOf(w, d));
            c.Layout.Y.Should().BeGreaterThanOrEqualTo(b.Layout.Y + b.Layout.Height - 0.01f);
            row.Layout.Height.Should().BeApproximately(MathF.Max(c.Layout.Y + c.Layout.Height, d.Layout.Y + d.Layout.Height + 30), 0.01f);
        });
    }

    [Fact]
    public void A_row_sized_by_its_content_is_as_tall_measured_as_laid_out()
    {
        Node inner = default, outer = default;
        Draw(() => Div().FlexCol().ItemsStart().Child(outer = Div().Flex().ItemsCenter().Child(
            inner = Div().Flex().ItemsBaseline().Children(Letter(10).My(20), Letter(40), Letter(14).My(25)))), _ =>
        {
            outer.Layout.Height.Should().Be(inner.Layout.Height);
            inner.Layout.Height.Should().BeGreaterThan(0);
            int id = inner.Id;
            var tree = UiStore.Current.Tree;
            float bottom = 0;
            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                bottom = MathF.Max(bottom, tree.Box(c).Y + tree.Box(c).Height + tree.StyleOf(c).Margin.Bottom);
            }

            inner.Layout.Height.Should().BeApproximately(bottom, 0.01f);
        });
    }

    [Fact]
    public void A_row_follows_text_that_changes_size_or_words()
    {
        var size = Signal(12f);
        Node a = default, b = default;
        Draw(() => Div().Flex().ItemsBaseline().Children(a = Letter(30), b = Div().Child(Text("H").TextColor(Rgba.Hex(0x000000)).Bind(() => size.Value, static (n, v) => n.TextSize(v)))), w =>
        {
            foreach (float next in new[] { 12f, 60f, 20f })
            {
                size.Value = next;
                w.Draw();
                BaselineOf(w, b).Should().Be(BaselineOf(w, a), $"at {next} px");
            }
        });
    }

    [Fact]
    public void A_column_and_a_grid_take_it_as_the_start()
    {
        Node a = default, b = default;
        Draw(() => Div().Flex().Children(Div().W(100).FlexCol().ItemsBaseline().Child(a = Letter(20)), Div().W(100).GridCols(1).ItemsBaseline().Child(b = Letter(20))), _ =>
        {
            a.Layout.X.Should().Be(0);
            a.Layout.Width.Should().BeLessThan(60);
            b.Layout.Y.Should().Be(0);
        });
    }

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(20);

    /// <summary>A row of rows, columns and grids of texts, whose sizes and paddings the test changes.</summary>
    static Node Rows(Random random, int depth, Signal<float>[] sizes, List<Node> made)
    {
        var node = Div();
        made.Add(node);
        var pad = sizes[random.Next(sizes.Length)];
        node.Bind(() => pad.Value, static (n, v) => n.Py(v / 4));
        if (depth == 0)
        {
            var size = sizes[random.Next(sizes.Length)];
            var text = Text(random.Next(4) == 0 ? "some words that wrap" : "Word").Bind(() => size.Value, static (n, v) => n.TextSize(v));
            made.Add(text);
            return random.Next(6) == 0 ? node.Size(9) : node.Child(text);
        }

        switch (random.Next(5))
        {
            case 0: node.FlexCol(); break;
            case 1: node.GridCols(2); break;
            case 2: node.Flex().ItemsBaseline().FlexWrap(); break;
            default: node.Flex().ItemsBaseline(); break;
        }

        if (random.Next(4) == 0)
        {
            node.SelfBaseline();
        }

        int children = random.Next(1, 5);
        for (int i = 0; i < children; i++)
        {
            node.Child(Rows(random, depth - 1, sizes, made));
        }

        return node;
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Rows_whose_text_changed_lay_out_as_rows_made_that_way(int seed) => TestWindow.Run(() =>
    {
        var change = new Random(seed);
        var sizes = Enumerable.Range(0, 5).Select(_ => Signal(8f + change.Next(30))).ToArray();
        var kept = new List<Node>();
        using var w = new TestWindow(() => Rows(new Random(seed), 3, sizes, kept).W(350), new Size(400, 300));
        w.Draw();
        for (int step = 0; step < FuzzSeeds.Steps(12); step++)
        {
            sizes[change.Next(sizes.Length)].Value = 8f + change.Next(30);
            w.Draw();
            var fresh = new List<Node>();
            using var other = new TestWindow(() => Rows(new Random(seed), 3, [.. sizes.Select(static s => Signal(s.Peek()))], fresh).W(350), new Size(400, 300));
            other.Draw();
            for (int i = 0; i < kept.Count; i++)
            {
                if (kept[i].IsAlive)
                {
                    kept[i].Layout.Local.Should().Be(fresh[i].Layout.Local, $"seed {seed}, step {step}, node {i}");
                }
            }
        }
    });
}
