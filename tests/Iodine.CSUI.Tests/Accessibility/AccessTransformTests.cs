using System.Globalization;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class AccessTransformTests
{
    static readonly Size s_size = new(400, 400);

    static Node Button(string name) => Div().Size(100).FlexNone().Role(Role.Button).Label(name);

    /// <summary>Every node is where <see cref="NodeExtensions.WindowBounds"/> has it drawn, and a walk of the whole tree finds no more.</summary>
    static void ShouldAgree(TestWindow w)
    {
        w.Draw();
        foreach (var node in w.Tree.All)
        {
            var (at, drawn) = (node.Bounds, Untrack(() => node.Node.WindowBounds().Box));
            (Math.Abs(at.X - drawn.X) + Math.Abs(at.Y - drawn.Y) + Math.Abs(at.Right - drawn.Right) + Math.Abs(at.Bottom - drawn.Bottom)).Should().BeLessThan(0.01f, "{0} is drawn at {1}, not {2}", node.Name, drawn, at);
        }

        w.Window.AccessMissed().Should().BeEmpty();
    }

    [Fact]
    public void A_node_is_told_where_it_is_drawn_through_every_transform() => TestWindow.Run(() =>
    {
        var moved = Signal(0f);
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Button("Still"),
            Div().FlexNone().Role(Role.Group).Label("Moves").Transform(() => Transform.Translate(moved.Value, moved.Value / 2)).Children(
                Button("Within"),
                Button("Turned").Transform(Transform.Rotate(90).Then(Transform.Scale(0.5f)))),
            Div().FlexNone().Transform(Transform.Scale(2).About(0, 0)).Child(Button("Plain box around"))), s_size, 2);
        ShouldAgree(w);
        moved.Value = 60;
        ShouldAgree(w);
        w.Get(Role.Button, "Within").Bounds.Should().Be(new Bounds(60, 130, 100, 100));
        w.Get(Role.Button, "Plain box around").Bounds.Width.Should().Be(200);
        moved.Value = 0;
        ShouldAgree(w);
    });

    [Fact]
    public void What_is_drawn_over_the_window_is_out_of_the_transforms_around_it() => TestWindow.Run(() =>
    {
        var moved = Signal(80f);
        using var w = new TestWindow(() => Div().SizeFull().Child(
            Div().Role(Role.Group).Label("Moves").Transform(() => Transform.Translate(moved.Value, 0)).Children(
                Button("Within"),
                Button("Over").Overlay(),
                Button("Over and moved").Overlay().Transform(Transform.Translate(5, 0)))), s_size, 2);
        ShouldAgree(w);
        moved.Value = 20;
        ShouldAgree(w);
        w.Get(Role.Button, "Over").Bounds.X.Should().Be(0);
    });

    [Fact]
    public void A_transform_that_scrolls_and_one_nothing_shows_through() => TestWindow.Run(() =>
    {
        var size = Signal(1f);
        Node list = default;
        using var w = new TestWindow(() => list = Div().SizeFull().OverflowYScroll().FlexCol().Children(
            Button("First").Transform(() => Transform.Scale(size.Value)), Button("Second"), Div().H(2000).FlexNone()), s_size, 2);
        ShouldAgree(w);
        w.Wheel(list, 0, -40);
        ShouldAgree(w);
        size.Value = 0;
        w.Draw();
        w.Get(Role.Button, "First").Bounds.Width.Should().Be(0);
        size.Value = 1;
        ShouldAgree(w);
    });

    [Fact]
    public void An_adapter_is_sent_only_what_a_transform_is_on() => TestWindow.Run(() =>
    {
        var moved = Signal(0f);
        using var w = new TestWindow(() => Div().SizeFull().Child(
            Div().Role(Role.Group).Label("Moves").Transform(() => Transform.Translate(moved.Value, 0)).Children(Button("One"), Button("Two"))), s_size, 2);
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        moved.Value = 30;
        w.Draw();
        string sent = w.Window.AccessKitUpdate(full: false);
        sent.Should().Contain("Moves").And.NotContain("One");
        sent.Should().Contain(30.0.ToString("0.0", CultureInfo.InvariantCulture));
        w.Draw();
        w.Window.AccessKitUpdate(full: false).Should().NotContain("Moves");
    });

    [Fact]
    public void Following_a_transform_allocates_nothing() => TestWindow.Run(() =>
    {
        var moved = Signal(0f);
        using var w = new TestWindow(() => Div().SizeFull().Child(
            Div().Role(Role.Group).Label("Moves").Transform(() => Transform.Translate(moved.Value, 0)).Children(Button("One"), Button("Two"))), s_size, 2);
        w.Draw();
        void Step(int i)
        {
            moved.Value = i % 50;
            w.Draw();
            w.Window.UpdateAccess(full: false);
        }

        for (int i = 0; i < 200; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            Step(i);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
    });
}
