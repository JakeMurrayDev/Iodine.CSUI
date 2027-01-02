using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A drawing bound to a computation: the node stays, and shows whichever one the computation gives.</summary>
[Collection(AllocationBudgets.Name)]
public class BoundSvgTests
{
    static readonly SvgDocument Ring = SvgDocument.Parse("""<svg viewBox="0 0 16 16"><circle cx="8" cy="8" r="6" fill="red"/></svg>""");
    static readonly SvgDocument Square = SvgDocument.Parse("""<svg viewBox="0 0 16 16"><rect x="1" y="1" width="14" height="14" fill="blue"/></svg>""");
    static readonly SvgDocument Wide = SvgDocument.Parse("""<svg viewBox="0 0 40 16"><rect x="1" y="1" width="38" height="14" fill="blue"/></svg>""");

    static SvgDocument? Shown(Node node) => node.Store.ContentOf(node.Id)!.Svg;

    static bool LaidOut(TestWindow w) => w.Window.Root.Store.Tree.IsLayoutValid(w.Window.Root.Id);

    [Fact]
    public void It_shows_what_the_computation_gives_in_the_node_it_has() => TestWindow.Run(() =>
    {
        var shown = Signal<SvgDocument?>(Ring);
        Node icon = default;
        using var w = new TestWindow(() => Div().ItemsStart().Child(icon = Svg(() => shown.Value)));
        w.Draw();
        (Shown(icon), icon.Layout.Width, icon.Layout.Height).Should().Be((Ring, 16, 16));

        shown.Value = Wide;
        w.Draw();
        (Shown(icon), icon.Layout.Width, icon.Layout.Height).Should().Be((Wide, 40, 16));
    });

    [Fact]
    public void None_shows_nothing_and_takes_no_room_until_there_is_one() => TestWindow.Run(() =>
    {
        var shown = Signal<SvgDocument?>(null);
        Node icon = default;
        using var w = new TestWindow(() => Div().ItemsStart().Child(icon = Svg(() => shown.Value)));
        w.Draw();
        (Shown(icon), icon.Layout.Width, icon.Layout.Height).Should().Be((null, 0, 0));
        shown.Value = Square;
        w.Draw();
        (Shown(icon), icon.Layout.Width).Should().Be((Square, 16));
        shown.Value = null;
        w.Draw();
        (Shown(icon), icon.Layout.Width).Should().Be((null, 0));
    });

    [Fact]
    public void One_of_the_same_size_is_drawn_again_without_a_layout_and_the_same_one_not_at_all() => TestWindow.Run(() =>
    {
        var shown = Signal<SvgDocument?>(Ring);
        var turn = Signal(0);
        using var w = new TestWindow(() => Div().ItemsStart().Child(Svg(() => turn.Value >= 0 ? shown.Value : null)));
        w.Draw();
        shown.Value = Square;
        LaidOut(w).Should().BeTrue();
        w.Window.Draw().Should().BeTrue();
        turn.Value++;
        w.Window.Draw().Should().BeFalse("the computation gave the drawing it shows already");
        shown.Value = Wide;
        LaidOut(w).Should().BeFalse();
    });

    [Fact]
    public void Changing_it_allocates_nothing() => TestWindow.Run(() =>
    {
        var shown = Signal<SvgDocument?>(Ring);
        using var w = new TestWindow(() => Div().ItemsStart().Child(Svg(() => shown.Value).Size(16)));
        w.CheckAllocations(i => shown.Value = i % 2 == 0 ? Square : Ring);
    });
}
