using Iodine.CSUI.Rendering;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A node whose transform takes it out of a box that isn't in the window itself is drawn where it lands.</summary>
public class StrayTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    static readonly Rgba s_mark = Rgba.Hex(0x12AB34);

    static int Marks(TestWindow w) => w.Window.Scene.SortedQuads[..w.Window.Scene.QuadCount].ToArray().Count(static q => q.Background == s_mark);

    static Node At(float left, float top, float width, float height) => Div().Absolute().Left(left).Top(top).W(width).H(height);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_box_moved_into_the_window_shows_though_those_around_it_dont(bool outer) => TestWindow.Run(() =>
    {
        int pressed = 0;
        using var w = new TestWindow(() => Div().SizeFull().Child((outer ? At(150, 0, 110, 170).Transform(Transform.Translate(56, 0)) : At(206, 0, 110, 170)).Child(
            At(0, 0, 105, 170).Child(At(0, 0, 100, 170).Bg(s_mark).OnClick(_ => pressed++).Transform(Transform.Translate(-62, 0))))), new Size(200, 400));
        w.Draw();
        Marks(w).Should().Be(1);
        w.Click(new Point(160, 80));
        pressed.Should().Be(1);
    });

    [Fact]
    public void One_that_moves_in_and_out_by_itself_shows_as_it_comes_and_costs_nothing_after() => TestWindow.Run(() =>
    {
        var x = Signal(0f);
        using var w = new TestWindow(() => Div().SizeFull().Child(At(210, 0, 110, 170).Child(At(0, 0, 100, 170).Bg(s_mark).Transform(() => Transform.Translate(x.Value, 0)))), new Size(200, 400));
        w.Draw();
        Marks(w).Should().Be(0);
        x.Value = 10;
        w.Draw();
        x.Value = -60;
        w.Draw();
        Marks(w).Should().Be(1);
        using (var profile = w.Window.StartFrameProfile())
        {
            x.Value = -80;
            w.Draw();
            profile[0].Reasons.Should().NotHaveFlag(FrameReason.LayerFallback, "it moves in place from then on");
        }

        w.CheckAllocations(i => x.Value = -60 - i % 20);
        x.Value = 0;
        w.Draw();
    });

    [Fact]
    public void One_that_moves_in_a_row_out_of_view_or_in_a_hidden_part_takes_no_paints() => TestWindow.Run(() =>
    {
        var x = Signal(0f);
        Node Row() => Div().H(100).FlexNone().Child(Div().H(100).Child(At(0, 0, 50, 50).Bg(s_mark).Transform(() => Transform.Translate(x.Value, 0))));
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().Absolute().Top(0).Left(0).H(200).W(200).FlexCol().OverflowYScroll().Children(Div().H(600).FlexNone(), Row()),
            Div().Hidden().Child(Row())), new Size(200, 400));
        w.Draw();
        x.Value = 150;
        w.Draw();
        using var profile = w.Window.StartFrameProfile();
        x.Value = 180;
        w.Draw();
        x.Value = 300;
        w.Draw();
        profile[0].Reasons.Should().NotHaveFlag(FrameReason.LayerFallback);
        profile[profile.Count - 1].Reasons.Should().NotHaveFlag(FrameReason.LayerFallback);
        Marks(w).Should().Be(0);
    });

    [Fact]
    public void Whatever_moves_in_whatever_the_window_shows_what_one_built_that_way_does() => TestWindow.Run(() =>
    {
        for (int seed = 0; seed < 120; seed++)
        {
            byte[] moved = Pixels(seed, moves: true), built = Pixels(seed, moves: false);
            int off = 0;
            for (int i = 0; i < moved.Length; i++)
            {
                off += Math.Abs(moved[i] - built[i]) > 24 ? 1 : 0;
            }

            off.Should().BeLessThan(9, "seed {0} is the same either way", seed);
        }
    });

    byte[] Pixels(int seed, bool moves)
    {
        List<(Signal<Point> At, Point To)> movers = [];
        using var host = new HeadlessHost(gpu.Gpu ?? throw gpu.Missing(), TextSystem.CreateDefault(), new Size(200, 400), 1);
        using var window = SignalWindow.Mount(host, () =>
        {
            var random = new Random(seed);
            return Div().SizeFull().Bg(Rgba.White).Children(Nest(random, 3, moves ? movers : null), Nest(random, 3, moves ? movers : null));
        });
        window.Draw();
        foreach (var (at, to) in movers)
        {
            at.Value = to;
        }

        window.Draw();
        return host.ReadPixels();
    }

    /// <summary>Boxes in boxes, some filled, clipped, faded or drawn elsewhere. Those that move start somewhere else if <paramref name="movers"/> is given.</summary>
    static Node Nest(Random random, int depth, List<(Signal<Point> At, Point To)>? movers)
    {
        var node = At(random.Next(-60, 160), random.Next(-80, 360), random.Next(40, 160), random.Next(30, 200)).Opacity(random.Next(5) == 0 ? 0.6f : 1);
        if (random.Next(2) == 0)
        {
            node.Bg(Rgba.Hex((uint)random.Next(0xFFFFFF)));
        }

        if (random.Next(2) == 0)
        {
            node.OverflowHidden().Rounded(random.Next(2) * 10);
        }

        Point from = new(random.Next(-300, 300), random.Next(-500, 500)), to = new(random.Next(-80, 80), random.Next(-120, 120));
        switch (random.Next(3))
        {
            case 0:
                node.Transform(Transform.Translate(to.X, to.Y));
                break;
            case 1:
                var at = Signal(movers is null ? to : from);
                movers?.Add((at, to));
                node.Transform(() => Transform.Translate(at.Value.X, at.Value.Y));
                break;
        }

        for (int i = depth == 0 ? 0 : random.Next(1, 4); i > 0; i--)
        {
            node.Child(Nest(random, depth - 1, movers));
        }

        return node;
    }

    [Fact]
    public void Another_windows_paint_leaves_a_window_to_see_its_own() => TestWindow.Run(() =>
    {
        var x = Signal(0f);
        Node App() => Div().SizeFull().Child(At(210, 0, 110, 170).Child(At(0, 0, 100, 170).Bg(s_mark).Transform(() => Transform.Translate(x.Value, 0))));
        using var one = new TestWindow(App, new Size(200, 400));
        using var two = new TestWindow(App, new Size(200, 400));
        one.Draw();
        two.Draw();
        x.Value = -60;
        one.Draw();
        two.Draw();
        (Marks(one), Marks(two)).Should().Be((1, 1));
    });

    [Fact]
    public void One_that_stays_within_what_is_around_it_or_is_clipped_there_leaves_that_skipped() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().Children(
            At(210, 0, 110, 170).Bg(s_mark).Child(At(5, 5, 100, 100).Transform(Transform.Scale(-1, 1))),
            At(210, 0, 110, 170).Bg(s_mark).OverflowHidden().Child(At(0, 0, 100, 170).Bg(s_mark).Transform(Transform.Translate(-62, 0)))), new Size(200, 400));
        w.Draw();
        Marks(w).Should().Be(0);
    });
}
