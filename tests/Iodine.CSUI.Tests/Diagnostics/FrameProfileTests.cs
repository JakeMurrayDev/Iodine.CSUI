using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class FrameProfileTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hover_distinguishes_a_bound_restyle_from_an_explicit_repaint(bool invalidate) => TestWindow.Run(() =>
    {
        var hover = Signal(false);
        int bindings = 0, paints = 0;
        Node target = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            target = Div().W(120).H(40).OnHover(over =>
            {
                hover.Value = over;
                if (invalidate) { target.InvalidatePaint(); }
            }).Bg(() =>
            {
                bindings++;
                return Rgba.Hex(hover.Value ? 0x337799u : 0x225588u);
            }),
            Canvas(_ => paints++).W(40).H(20)));
        using var profile = w.Window.StartFrameProfile();
        int before = paints, reads = bindings;
        w.Hover(new Point(24, 16));
        var frame = profile[0];
        frame.Outcome.Should().Be(invalidate ? FrameOutcome.Repainted : FrameOutcome.Restyled);
        frame.PaintPasses.Should().Be(invalidate ? 1 : 0);
        frame.LayoutPasses.Should().Be(0);
        frame.Stats.Should().Be(w.Window.LastStats);
        (bindings - reads).Should().Be(1);
        (paints - before).Should().Be(invalidate ? 1 : 0);
        var causes = profile.Sources(0).ToArray();
        var binding = causes.Single(x => x.Reason == FrameReason.Background);
        binding.Matches(target).Should().BeTrue();
        binding.Computation.Should().BeGreaterThan(0);
        causes.Any(x => x.Reason == FrameReason.NodePaint && x.Matches(target)).Should().Be(invalidate);
        w.Draw();
        profile[1].Outcome.Should().Be(FrameOutcome.Skipped);
        profile[1].Stats.Should().BeNull();
        profile[1].SourceCount.Should().Be(0);
    });

    [Fact]
    public void A_missing_quad_records_the_actual_fallback_and_offending_box() => TestWindow.Run(() =>
    {
        Node box = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(box = Div().W(40).H(40).Border(2)));
        using var profile = w.Window.StartFrameProfile();
        box.SetBorderColor(Rgba.White);
        w.Draw();
        profile[0].Outcome.Should().Be(FrameOutcome.Repainted);
        profile[0].Reasons.HasFlag(FrameReason.MissingQuad).Should().BeTrue();
        profile.Sources(0).ToArray().Single(s => s.Reason == FrameReason.MissingQuad).Matches(box).Should().BeTrue();
    });

    [Fact]
    public void Independent_windows_keep_multiple_reasons_and_dispose_their_own_recordings() => TestWindow.Run(() =>
    {
        using var a = new TestWindow(() => Div().SizeFull());
        using var b = new TestWindow(() => Div().SizeFull());
        using var first = a.Window.StartFrameProfile();
        using var second = b.Window.StartFrameProfile();
        FluentActions.Invoking(() => a.Window.StartFrameProfile()).Should().Throw<InvalidOperationException>();
        var target = a.Window.Root;
        target.InvalidatePaint();
        target.InvalidatePaint();
        target.InvalidateLayout();
        b.Draw();
        second[0].Reasons.Should().Be(FrameReason.None);
        second[0].Outcome.Should().Be(FrameOutcome.Skipped);
        first.Count.Should().Be(0);
        a.Resize(new Size(400, 300));
        first[0].Reasons.HasFlag(FrameReason.Viewport | FrameReason.Layout | FrameReason.NodePaint).Should().BeTrue();
        first[0].LayoutPasses.Should().BeGreaterThan(0);
        first.Sources(0).ToArray().Single(s => s.Reason == FrameReason.NodePaint).Requests.Should().Be(2);
        first.Dispose();
        a.Draw();
        first.Count.Should().Be(1);
        b.Window.Root.InvalidateLayout();
        b.Draw();
        second.Sources(1)[0].Matches(b.Window.Root).Should().BeTrue();
        b.Dispose();
        second.Dispose();
        UiStore.Current.Tree.Dirtied.Should().BeNull();
    });

    [Fact]
    public void Overflow_is_explicit_for_both_sources_and_frames() => TestWindow.Run(() =>
    {
        Node[] boxes = new Node[10];
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Enumerable.Range(0, 10).Select(i => boxes[i] = Div().Size(10)).ToArray()));
        using var profile = w.Window.StartFrameProfile(2);
        foreach (var box in boxes) { box.InvalidatePaint(); }
        w.Draw();
        profile[0].SourceCount.Should().Be(8);
        profile[0].DroppedSources.Should().Be(2);
        w.Draw();
        boxes[9].InvalidatePaint();
        w.Draw();
        profile.Count.Should().Be(2);
        profile.DroppedFrames.Should().Be(1);
        profile[0].Sequence.Should().Be(2);
        profile.Sources(0).Length.Should().Be(0);
        profile[1].Sequence.Should().Be(3);
        profile.Sources(1).Length.Should().Be(1);
        profile.Sources(1)[0].Matches(boxes[9]).Should().BeTrue();
        profile[1].DroppedSources.Should().Be(0);
    });

    [Fact]
    public void Steady_hover_allocates_nothing_with_or_without_a_wrapping_profile() => TestWindow.Run(() =>
    {
        var hover = Signal(false);
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Size(40).OnHover(over => hover.Value = over)
            .Bg(() => hover.Value ? Rgba.White : Rgba.Black)));
        void Move(int i) => w.Hover((i & 1) == 0 ? new Point(10, 10) : new Point(200, 200));
        w.CheckAllocations(Move);
        using var profile = w.Window.StartFrameProfile(4);
        w.CheckAllocations(Move);
        profile.DroppedFrames.Should().BeGreaterThan(0);
        profile[2].Outcome.Should().Be(FrameOutcome.Restyled);
        profile[3].Outcome.Should().Be(FrameOutcome.Skipped);
    });
}
