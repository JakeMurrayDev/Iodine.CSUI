using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class MovedClipTests(GpuFixture gpu) : IClassFixture<GpuFixture>
{
    const int Across = 200, Down = 400;

    static readonly SvgDocument s_bar = SvgDocument.Parse("<svg viewBox='0 0 10 10'><path d='M0 0H10V10H0Z' fill='currentColor'/></svg>");

    /// <summary>How many of the window's pixels are dark, above its middle and below.</summary>
    (int Above, int Below) Dark(Func<Node> app, Action? after = null)
    {
        if (gpu.Gpu == null)
        {
            throw gpu.Missing();
        }

        byte[]? pixels = null;
        var t = new Thread(() =>
        {
            using var host = new HeadlessHost(gpu.Gpu, TextSystem.CreateDefault(), new Size(Across, Down), 1f);
            using var w = SignalWindow.Mount(host, app);
            w.Draw();
            if (after is not null)
            {
                after();
                w.Draw();
            }

            pixels = host.ReadPixels();
        });
        t.Start();
        t.Join();
        int above = 0, below = 0;
        for (int i = 0; i < pixels!.Length; i += 4)
        {
            if (pixels[i] < 100)
            {
                _ = i < pixels.Length / 2 ? above++ : below++;
            }
        }

        return (above, below);
    }

    static Node Clipped(Func<Node, Node> move, Node content) => Div().SizeFull().Bg(Rgba.White).Child(
        move(Div().Absolute().Left(0).Top(0).W(Across).H(100)).Child(Div().SizeFull().OverflowHidden().Rounded(10).TextColor(Rgba.Black).Child(content)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_moved_box_clips_is_drawn_where_the_box_has_gone(bool picture)
    {
        Node Content() => picture ? Svg(s_bar).Size(30) : Text("Moved");
        var there = Dark(() => Clipped(static n => n, Content()));
        there.Above.Should().BeGreaterThan(50);
        var moved = Dark(() => Clipped(static n => n.Transform(Transform.Translate(0, 250)), Content()));
        moved.Above.Should().Be(0);
        moved.Below.Should().Be(there.Above);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_lies_outside_the_window_is_there_once_its_live_node_has_moved_in(bool picture)
    {
        Signal<float> down = null!;
        var seen = Dark(() =>
        {
            down = Signal(0f);
            return Clipped(n => n.Top(Down + 100).Transform(() => Transform.Translate(0, down.Value)), picture ? Svg(s_bar).Size(30) : Text("Moved"));
        }, () =>
        {
            down.Value = -1;
            down.Value = -200;
        });
        seen.Below.Should().BeGreaterThan(50);
    }
}
