using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class WindowRegionTests
{
    [Fact]
    public void A_title_bar_drags_the_window_and_what_takes_presses_in_it_keeps_them() => TestWindow.Run(() =>
    {
        Node title = default, button = default, below = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Div().H(40).FlexRow().ItemsCenter().Px(80).Gap(8).WindowDrag().Children(
                title = Text("Title"),
                button = Div().W(60).H(24).OnClick(_ => { }).Child(Text("Go"))),
            below = Div().Flex1().OnClick(_ => { })));

        w.Host.HitTest.Should().NotBeNull();
        var region = w.Host.HitTest!;
        static Point Inside(Node n) => new(n.WindowPosition.X + 4, n.WindowPosition.Y + 4);
        region(new Point(10, 10)).Should().Be(WindowRegion.Drag);
        region(Inside(title)).Should().Be(WindowRegion.Drag);
        region(Inside(button)).Should().Be(WindowRegion.Client);
        region(Inside(below)).Should().Be(WindowRegion.Client);

        int clicks = 0;
        button.OnClick(_ => clicks++);
        w.Click(button);
        clicks.Should().Be(1);
    });

    [Fact]
    public void An_overlay_over_the_title_bar_and_a_disabled_or_unmarked_bar_take_their_presses() => TestWindow.Run(() =>
    {
        var open = Signal(false);
        var disabled = Signal(false);
        Node bar = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            bar = Div().H(40).WindowDrag().Disabled(() => disabled.Value),
            Div().Absolute().Top(0).Left(0).Show(() => open.Value, () => Div().W(100).H(100).Overlay(1).OnClick(_ => { }))));
        var region = w.Host.HitTest!;
        region(new Point(50, 20)).Should().Be(WindowRegion.Drag);

        open.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(20));
        region(new Point(50, 20)).Should().Be(WindowRegion.Client);
        region(new Point(150, 20)).Should().Be(WindowRegion.Drag);

        open.Value = false;
        disabled.Value = true;
        w.Advance(TimeSpan.FromMilliseconds(20));
        region(new Point(150, 20)).Should().Be(WindowRegion.Client);

        disabled.Value = false;
        bar.WindowDrag(false);
        w.Advance(TimeSpan.FromMilliseconds(20));
        region(new Point(150, 20)).Should().Be(WindowRegion.Client);
    });

    [Fact]
    public void A_window_whose_nodes_drag_nothing_leaves_its_host_alone() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().OnClick(_ => { }));
        w.Host.HitTest.Should().BeNull();
        w.Window.RegionAt(new Point(10, 10)).Should().Be(WindowRegion.Client);
    });

    [Fact]
    public void A_saved_placement_opens_the_window_there_again_and_a_minimized_one_opens_normal()
    {
        var options = new WindowOptions { Title = "Notes", MinimumSize = new Size(300, 200) };
        var at = options.At(new WindowPlacement(new Point(40, 60), new Size(700, 500), WindowState.Maximized));
        at.Should().Be(options with { Position = new Point(40, 60), Size = new Size(700, 500), State = WindowState.Maximized });
        options.At(new WindowPlacement(new Point(1, 2), new Size(3, 4), WindowState.Minimized)).State.Should().Be(WindowState.Normal);
        new WindowOptions().Should().Be(new WindowOptions { Size = new Size(800, 600), Resizable = true });
    }
}
