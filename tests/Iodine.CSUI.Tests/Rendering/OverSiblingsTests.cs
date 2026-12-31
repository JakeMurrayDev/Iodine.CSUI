using System.Reflection;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Nodes drawn over the ones that follow them: what lies on top and is read first.</summary>
public class OverSiblingsTests
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Green = Rgba.Hex(0x00FF00), Blue = Rgba.Hex(0x0000FF);

    static Rgba[] Drawn(TestWindow w)
    {
        var scene = w.Window.Scene;
        return [.. Enumerable.Range(0, scene.QuadCount).Select(i => scene.SortedQuads[i].Background).Where(static c => c == Red || c == Green || c == Blue)];
    }

    static Node Box(string label, Rgba color, List<string> pressed) =>
        Div().Absolute().Top(0).Left(0).Size(100).Bg(color).Role(Role.Button).Label(label).OnClick(_ => pressed.Add(label));

    [Fact]
    public void A_node_over_those_beside_it_is_drawn_and_pressed_there_and_read_and_reached_where_it_is() => TestWindow.Run(() =>
    {
        List<string> pressed = [];
        Node bar = default;
        using var w = new TestWindow(() => Div().Relative().Size(200).Children(bar = Box("Bar", Red, pressed).OverSiblings(), Box("Page", Green, pressed), Box("Foot", Blue, pressed)));
        Drawn(w).Should().Equal(Green, Blue, Red);
        w.Tree.QueryAll(Role.Button).Select(static n => n.Name).Should().Equal("Bar", "Page", "Foot");
        var order = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            w.Key(Key.Tab);
            order.Add(w.Tree.Focus!.Name);
        }

        order.Should().Equal("Bar", "Page", "Foot");
        w.Click(new Point(50, 50));
        pressed.Should().Equal("Bar");

        bar.OverSiblings(false);
        w.Draw();
        Drawn(w).Should().Equal(Red, Green, Blue);
        w.Click(new Point(50, 50));
        pressed.Should().Equal("Bar", "Foot");
    });

    [Fact]
    public void Several_are_drawn_in_their_own_order_a_sticky_one_among_them_and_only_over_their_own_siblings() => TestWindow.Run(() =>
    {
        List<string> pressed = [];
        using var w = new TestWindow(() => Div().Relative().Size(200).Children(
            Div().Child(Box("Inner", Red, pressed).OverSiblings()),
            Box("Sticky", Green, pressed).Sticky(top: 0),
            Box("Over", Blue, pressed).OverSiblings(),
            Box("Last", Rgba.White, pressed)));
        Drawn(w).Should().Equal(Red, Green, Blue);
        w.Click(new Point(50, 50));
        pressed.Should().Equal("Over");
    });

    [Fact]
    public void A_finger_of_a_screen_reader_finds_what_is_drawn_over_the_page() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().Relative().Size(200).Children(
            Div().Absolute().Top(0).Left(0).Right(0).H(50).KeepsFocus().OverSiblings().Children(
                Div().Absolute().Left(0).Top(0).Size(50).Role(Role.Button).Label("Back").OnClick(static _ => { }),
                Div().Absolute().Left(100).Top(0).Size(50).Child(Text("Title"))),
            Div().H(200).Role(Role.Button).Label("Row").OnClick(static _ => { })), new Size(200, 200));
        w.Window.AccessKitUpdate(full: true);
        var source = (IAccessSource)typeof(SignalWindow).GetField("_accessBridge", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(w.Window)!;
        ulong Id(string name) => SignalWindow.AccessKitId(w.Tree.GetByText(name).Node, w.Tree.Root.Node);
        ulong? Finds(float x, float y) => source.FindsOver(new Point(x, y), out ulong found) ? found : null;
        Finds(25, 25).Should().Be(Id("Back"));
        Finds(105, 5).Should().Be(Id("Title"));
        Finds(75, 25).Should().Be(0, "the bar there says nothing, and the row is under it");
        Finds(25, 100).Should().BeNull("AccessKit finds the row by itself");
    });
}
