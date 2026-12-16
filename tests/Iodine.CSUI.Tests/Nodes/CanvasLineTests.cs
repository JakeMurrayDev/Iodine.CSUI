using System.Numerics;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class CanvasLineTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba Ink = Rgba.Hex(0x000000);

    static readonly Point[] s_spiky = [new(10, 70), new(30, 12), new(34, 60), new(37, 50), new(60, 52), new(62, 10), new(64, 90), new(110, 20), new(112, 24), new(150, 24), new(170, 80), new(168, 30), new(190, 40)];

    static readonly Point[] s_smooth = [.. Enumerable.Range(0, 60).Select(static i => new Point(10 + i * 3, 50 + 35 * MathF.Sin(i * 0.2f)))];

    static VectorPath Path(Point[] points, float? level = null)
    {
        var path = new PathBuilder().MoveTo(points[0].X, points[0].Y);
        foreach (var p in points.Skip(1))
        {
            path.LineTo(p.X, p.Y);
        }

        return level is { } l ? path.LineTo(points[^1].X, l).LineTo(points[0].X, l).Close().ToPath() : path.ToPath();
    }

    Picture Drawn(Action<Canvas> draw, float scale = 2, Func<Node, Node>? placed = null)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        return TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().SizeFull().Bg(Rgba.White).Child((placed ?? (static n => n))(Canvas(draw).W(200).H(100))), new Size(200, 100), scale);
            return w.Picture();
        });
    }

    /// <summary>The ink in a picture, in whole pixels of it.</summary>
    static float InkIn(Picture picture)
    {
        float sum = 0;
        var pixels = picture.Pixels.Span;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            sum += 1 - pixels[i] / 255f;
        }

        return sum;
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(2, 1.25f)]
    [InlineData(2, 2)]
    [InlineData(9, 2)]
    public void A_line_is_where_its_path_stroked_would_be(float width, float scale)
    {
        foreach (var points in new[] { s_spiky, s_smooth, [.. s_spiky.Reverse()] })
        {
            var line = Drawn(c => c.StrokeLine(points, width, Ink), scale);
            var path = Drawn(c => c.Stroke(Path(points), new StrokeStyle(width, LineCap.Round, LineJoin.Round), Ink), scale);
            var difference = line.DifferenceFrom(path, tolerance: 90);
            difference.Pixels.Should().BeLessThan(points == s_smooth ? 1 : 5, $"{points.Length} points differ at {difference.Where} by {difference.Largest}");
            InkIn(line).Should().BeApproximately(InkIn(path), InkIn(path) * 0.03f);
        }
    }

    /// <summary>The largest difference, of 255, between a picture and what 12 × 12 points in each of its pixels say is inked.</summary>
    static (int Largest, Point At) Off(Picture picture, Func<Vector2, float> outside)
    {
        const int Fine = 12;
        var pixels = picture.Pixels.Span;
        var worst = (Largest: 0, At: default(Point));
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x < picture.Width; x++)
            {
                int inked = 0;
                float middle = outside(new Vector2(x + 0.5f, y + 0.5f) / picture.Scale) * picture.Scale;
                for (int i = 0; i < Fine * Fine && MathF.Abs(middle) < 1; i++)
                {
                    inked += outside(new Vector2(x + (i % Fine + 0.5f) / Fine, y + (i / Fine + 0.5f) / Fine) / picture.Scale) <= 0 ? 1 : 0;
                }

                int want = MathF.Abs(middle) < 1 ? 255 - inked * 255 / (Fine * Fine) : middle < 0 ? 0 : 255, off = Math.Abs(want - pixels[(y * picture.Width + x) * 4]);
                worst = off > worst.Largest ? (off, new Point(x / picture.Scale, y / picture.Scale)) : worst;
            }
        }

        return worst;
    }

    static float FromLine(Point[] line, Vector2 p)
    {
        float nearest = float.MaxValue;
        for (int i = 1; i < line.Length; i++)
        {
            Vector2 a = new(line[i - 1].X, line[i - 1].Y), d = new Vector2(line[i].X, line[i].Y) - a;
            nearest = MathF.Min(nearest, Vector2.Distance(p, a + d * Math.Clamp(Vector2.Dot(p - a, d) / d.LengthSquared(), 0, 1)));
        }

        return nearest;
    }

    [Theory]
    [InlineData(1.5f, LineJoin.Round, LineCap.Round)]
    [InlineData(2, LineJoin.Round, LineCap.Round)]
    [InlineData(2, LineJoin.Miter, LineCap.Round)]
    [InlineData(9, LineJoin.Round, LineCap.Round)]
    public void A_stroke_covers_each_pixel_as_much_as_it_should(float width, LineJoin join, LineCap cap)
    {
        var stroke = new StrokeStyle(width, cap, join);
        var ring = Drawn(c => c.Stroke(new PathBuilder().AddCircle(100, 50, 37).ToPath(), stroke, Ink));
        var (largest, at) = Off(ring, p => MathF.Abs(Vector2.Distance(p, new(100, 50)) - 37) - width / 2);
        largest.Should().BeLessThan(24, $"a ring is off at {at}");
        var wave = Drawn(c => c.Stroke(Path(s_smooth), stroke, Ink));
        (largest, at) = Off(wave, p => FromLine(s_smooth, p) - width / 2);
        largest.Should().BeLessThan(24, $"a wave is off at {at}");
    }

    [Theory]
    [InlineData(1.5f)]
    [InlineData(2)]
    [InlineData(9)]
    public void A_line_covers_each_pixel_as_much_as_it_should(float width)
    {
        var wave = Drawn(c => c.StrokeLine(s_smooth, width, Ink));
        var (largest, at) = Off(wave, p => FromLine(s_smooth, p) - width / 2);
        largest.Should().BeLessThan(24, $"it is off at {at}");
    }

    [Fact]
    public void An_area_is_where_its_path_filled_would_be_and_even_throughout()
    {
        var ink = Ink.WithAlpha(0.4f);
        foreach (var points in new[] { s_smooth, [.. s_smooth.Reverse()] })
        {
            foreach (float level in new[] { 100f, 50f, 0f })
            {
                var area = Drawn(c => c.FillArea(points, level, ink));
                var path = Drawn(c => c.Fill(Path(points, level), ink));
                var difference = area.DifferenceFrom(path, tolerance: 40);
                difference.Pixels.Should().Be(0, $"level {level} differs at {difference.Where} by {difference.Largest}");
                InkIn(area).Should().BeApproximately(InkIn(path), InkIn(path) * 0.01f);
            }
        }

        var even = Drawn(c => c.FillArea([.. Enumerable.Range(0, 70).Select(static i => new Point(i * 2.9f, 10))], 90, ink));
        for (float x = 1; x < 199; x += 0.5f)
        {
            even.ColorAt(new Point(x, 50)).Should().Be(even.ColorAt(new Point(100, 50)), $"two pieces meet near {x}");
        }
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(1, -1)]
    [InlineData(2, 1)]
    public void Pieces_that_meet_in_the_middle_of_a_pixel_leave_no_gap_and_no_overlap(int dx, int dy)
    {
        var ink = Ink.WithAlpha(0.4f);
        float steps = MathF.Min(dx == 0 ? 1000 : 190f / dx, dy == 0 ? 1000 : 90f / MathF.Abs(dy)), top = dy < 0 ? 95.5f : 5.5f;
        Point At(float along) => new(5.5f + along * dx, top + along * dy);
        Point[] whole = [At(0), At(steps)], pieces = [.. Enumerable.Range(0, (int)steps + 1).Select(static i => (float)i).Append(steps).Select(At)];
        foreach (float offset in new[] { 0, 0.25f, 1 / 3f })
        {
            var place = (Node n) => n.Absolute().Left(offset).Top(offset);
            Drawn(c => c.StrokeLine(pieces, 3, ink), 1, place).DifferenceFrom(Drawn(c => c.StrokeLine(whole, 3, ink), 1, place), tolerance: 2).Pixels.Should().Be(0, $"a line at {offset}");
            if (dx > 0)
            {
                Drawn(c => c.FillArea(pieces, 50, ink), 1, place).DifferenceFrom(Drawn(c => c.FillArea(whole, 50, ink), 1, place), tolerance: 2).Pixels.Should().Be(0, $"an area at {offset}");
            }
        }
    }

    [Fact]
    public void A_see_through_line_is_no_darker_where_it_bends()
    {
        var half = Drawn(static c => c.StrokeLine(s_smooth, 12, Ink.WithAlpha(0.5f)));
        var once = Drawn(static c => c.FillRect(new Bounds(0, 0, 200, 100), Ink.WithAlpha(0.5f))).ColorAt(new Point(100, 50));
        var pixels = half.Pixels.Span;
        int darkest = 255;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            darkest = Math.Min(darkest, pixels[i]);
        }

        darkest.Should().BeInRange((int)(once.R * 255) - 2, (int)(once.R * 255) + 2);
    }

    [Fact]
    public void A_line_moves_turns_fades_and_is_cut_with_its_canvas()
    {
        static Node Placed(Node n) => n.Transform(Transform.Scale(0.8f).Then(Transform.Rotate(10))).Opacity(0.5f);
        var line = Drawn(static c => c.StrokeLine(s_smooth, 8, Ink), placed: Placed);
        var path = Drawn(static c => c.Stroke(Path(s_smooth), new StrokeStyle(8, LineCap.Round, LineJoin.Round), Ink), placed: Placed);
        line.DifferenceFrom(path, tolerance: 70).Pixels.Should().Be(0);

        var cut = Drawn(static c => c.StrokeLine([new(-500, 50), new(500, 50)], 10, Ink), placed: static n => Div().W(60).H(100).OverflowHidden().Child(n));
        cut.ColorAt(new Point(30, 50)).Should().Be(Ink);
        cut.ColorAt(new Point(70, 50)).Should().Be(Rgba.White);
    }

    [Fact]
    public void What_is_no_line_draws_nothing_and_one_point_is_a_dot()
    {
        InkIn(Drawn(static c =>
        {
            c.StrokeLine([], 2, Ink);
            c.StrokeLine(s_smooth, 0, Ink);
            c.StrokeLine(s_smooth, float.NaN, Ink);
            c.StrokeLine(s_smooth, 2, default);
            c.FillArea([], 50, Ink);
            c.FillArea([new(10, 10)], 50, Ink);
            c.FillArea([new(10, 10), new(10, 20)], 50, Ink);
        })).Should().Be(0);
        InkIn(Drawn(static c => c.StrokeLine([new(50, 50), new(50, 50)], 20, Ink))).Should().BeApproximately(MathF.PI * 20 * 20, 10);
        InkIn(Drawn(static c => c.StrokeLine([new(20, 50), new(20, 50), new(80, 50), new(80, 50)], 4, Ink))).Should().BeApproximately(120 * 8 + MathF.PI * 4 * 4, 6);
        InkIn(Drawn(static c => c.StrokeLine([new(20, 50), new(80, 50)], 0.25f, Ink))).Should().BeApproximately(120 * 0.5f, 3, "a line thinner than a pixel is fainter");
    }

    [Fact]
    public void A_line_that_changes_every_frame_allocates_nothing_and_leaves_the_letters_in_the_atlas() => TestWindow.Run(() =>
    {
        var now = Signal(0);
        var points = new Point[240];
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Text(t => t.Append($"{now.Value}")),
            Canvas(() => now.Value, (c, at) =>
            {
                for (int i = 0; i < points.Length; i++)
                {
                    points[i] = new Point(i * c.Size.Width / (points.Length - 1), c.Size.Height * (0.5f + 0.4f * MathF.Sin((i + at) * 0.11f)));
                }

                c.FillArea(points, c.Size.Height, Ink.WithAlpha(0.1f));
                c.StrokeLine(points, 2, Ink);
            }).Flex1()), new Size(800, 600), scale: 2);
        w.Draw();
        int emptied = w.Window.Text.AtlasGeneration, kept = w.Window.Text.Paths.TileCount;
        w.CheckAllocations(_ => now.Value++, steps: 300);
        w.Window.Text.AtlasGeneration.Should().Be(emptied);
        w.Window.Text.Paths.TileCount.Should().Be(kept);
    });

    [Theory]
    [InlineData(0.3f, 0, SubpixelOrder.None)]
    [InlineData(0.8f, 0, SubpixelOrder.None)]
    [InlineData(0.8f, 7, SubpixelOrder.None)]
    [InlineData(0.55f, 45, SubpixelOrder.Rgb)]
    [InlineData(0.8f, 0, SubpixelOrder.Rgb)]
    [InlineData(1.7f, 20, SubpixelOrder.None)]
    public void Letters_and_paths_on_a_scaled_or_turned_layer_show_nothing_of_what_lies_beside_them_in_the_atlas(float scale, float turn, SubpixelOrder order)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        TestWindow.Run(() =>
        {
            var round = VectorPath.Parse("M2 2H30V30H2Z");
            Picture Shown(string beside)
            {
                Node Turned(int at, Node node) => Div().Absolute().Left(20 + at * 46).Top(90).Transform(Transform.Scale(scale).Then(Transform.Rotate(turn))).TextColor(Rgba.Black).Child(node);
                using var w = new TestWindow(() => Div().SizeFull().Bg(Rgba.White).Children(
                    [.. "O f . 6 \U0001F7E5 -".Split(' ').SelectMany((letter, at) => new[]
                        {
                            Text(beside).TextSize(12 + at).Absolute().Left(4).Top(4),
                            Turned(at, Text(letter).TextSize(20)),
                            Text(beside).TextSize(20 + at).Absolute().Left(4).Top(4),
                        }),
                        Turned(6, Canvas(c => c.Fill(round, Rgba.Black)).Size(32)),
                        Text(beside).TextSize(30).Absolute().Left(4).Top(4),
                        Div().Absolute().Left(0).Top(0).W(360).H(50).Bg(Rgba.White)]), new Size(360, 200), 1, new TextSystem(subpixel: order));
                return w.Draw().Picture();
            }

            var difference = Shown("\u2588\U0001F7E6").DifferenceFrom(Shown(" "), tolerance: 2);
            difference.Pixels.Should().Be(0, $"what differs is at {difference.Where}, by {difference.Largest}");
        });
    }
}
