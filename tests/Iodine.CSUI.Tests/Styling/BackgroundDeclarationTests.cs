using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// One rule for a background declared more than once on a node: the last declaration replaces the one before it,
/// whether either is a plain colour or a binding, and whatever state styles the node has. The replaced binding is gone.
/// </summary>
public class BackgroundDeclarationTests
{
    static readonly Rgba Red = new(1, 0, 0, 1), Green = new(0, 1, 0, 1), Blue = new(0, 0, 1, 1), White = new(1, 1, 1, 1), Clear = default;

    public enum Form { Plain, Function, Signal, Token }

    public enum StateStyle { None, First, Between, Last }

    sealed class Declared(Form form, Rgba color)
    {
        public readonly Signal<Rgba> Source = Signal(color);
        public int Runs;

        public Node On(Node n) => form switch
        {
            Form.Plain => n.Bg(Source.Peek()),
            Form.Function => n.Bg(() => Read()),
            Form.Signal => n.Bg(Source),
            _ => n.Bg(_ => Read()),
        };

        Rgba Read()
        {
            Runs++;
            return Source.Value;
        }
    }

    public static TheoryData<Form, Form, StateStyle> Pairs()
    {
        var data = new TheoryData<Form, Form, StateStyle>();
        foreach (var first in Enum.GetValues<Form>())
        {
            foreach (var second in Enum.GetValues<Form>())
            {
                foreach (var state in Enum.GetValues<StateStyle>())
                {
                    data.Add(first, second, state);
                }
            }
        }

        return data;
    }

    static Node Styled(Node n, bool now) => now ? n.Hover(static s => s.Bg(White)) : n;

    static Rgba Painted(TestWindow w, Node box)
    {
        w.Draw();
        var scene = w.Window.Scene;
        var drawn = scene.QuadCount == 0 ? Clear : scene.Quad(scene.QuadCount - 1).Background;
        box.Background.Should().Be(drawn, "what a node says it paints is what is drawn");
        return drawn;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void The_last_declaration_replaces_the_one_before_it(Form first, Form second, StateStyle state) => TestWindow.Run(() =>
    {
        Declared a = new(first, Blue), b = new(second, Red);
        Node box = default;
        using var w = new TestWindow(() =>
        {
            var n = a.On(Styled(Div().Size(40), state == StateStyle.First));
            n = b.On(Styled(n, state == StateStyle.Between));
            return box = Styled(n, state == StateStyle.Last);
        });
        Painted(w, box).Should().Be(Red);

        int runs = a.Runs;
        a.Source.Value = Green;
        Painted(w, box).Should().Be(Red, "a replaced declaration doesn't come back");
        a.Runs.Should().Be(runs, "a replaced binding doesn't run again");

        b.Source.Value = White;
        Painted(w, box).Should().Be(second == Form.Plain ? Red : White);
    });

    [Theory]
    [MemberData(nameof(Pairs))]
    public void A_declaration_on_a_mounted_node_replaces_too(Form first, Form second, StateStyle state) => TestWindow.Run(() =>
    {
        Declared a = new(first, Blue), b = new(second, Clear), c = new(second, Red);
        Node box = default;
        using var w = new TestWindow(() => box = Styled(a.On(Styled(Div().Size(40), state == StateStyle.First)), state == StateStyle.Between));
        Painted(w, box).Should().Be(Blue);

        b.On(box);
        Painted(w, box).Should().Be(Clear, "a clear background replaces a colour like any other");
        c.On(box);
        Styled(box, state == StateStyle.Last);
        Painted(w, box).Should().Be(Red);

        a.Source.Value = Green;
        b.Source.Value = Green;
        Painted(w, box).Should().Be(Red);
    });

    [Fact]
    public void A_state_style_is_a_layer_over_the_declaration_not_a_second_one() => TestWindow.Run(() =>
    {
        var source = Signal(Blue);
        Node box = default;
        using var w = new TestWindow(() => Div().Child(box = Div().Size(40).Bg(() => source.Value).Hover(static s => s.Bg(Red))));
        w.Draw();
        w.Hover(box);
        Painted(w, box).Should().Be(Red);
        source.Value = Green;
        Painted(w, box).Should().Be(Red);
        w.Hover(new Point(300, 300));
        Painted(w, box).Should().Be(Green, "the binding under the state style goes on");
    });

    [Fact]
    public void A_recipe_written_for_any_styled_node_follows_the_rule() => TestWindow.Run(() =>
    {
        static T Override<T>(T node) where T : IStyledNode => node.Bg(Red);

        var source = Signal(Blue);
        VirtualList<int> list = null!;
        using var w = new TestWindow(() =>
        {
            list = Override(VirtualList<int>(static () => [1, 2], 10, static _ => Div()).Size(40).Bg(() => source.Value));
            return Div().Size(40).Child(list);
        });
        Node box = ((IStyledNode)list).Node;
        w.Draw();
        box.Background.Should().Be(Red);
        source.Value = Green;
        w.Draw();
        box.Background.Should().Be(Red);
    });

    [Fact]
    public void A_transition_moves_from_the_replaced_colour() => TestWindow.Run(() =>
    {
        var source = Signal(Blue);
        Node box = default;
        using var w = new TestWindow(() => box = Div().Size(40).Bg(() => source.Value).Transition(StyleProps.Background, 100, Easing.Linear));
        Painted(w, box).Should().Be(Blue);

        box.Bg(Red);
        w.Draw();
        w.Advance(TimeSpan.FromMilliseconds(50));
        var half = Painted(w, box);
        half.R.Should().BeApproximately(0.5f, 0.05f);
        half.B.Should().BeApproximately(0.5f, 0.05f);
        w.Advance(TimeSpan.FromMilliseconds(60));
        Painted(w, box).Should().Be(Red);
    });

    [Fact]
    public void Replacing_again_and_again_keeps_one_binding_and_one_colour() => TestWindow.Run(() =>
    {
        var source = Signal(Blue);
        Node box = default;
        using var w = new TestWindow(() => box = Div().Size(40).Bg(() => source.Value));
        w.Draw();
        var graph = box.Store.Graph;
        int bindings = graph.LiveNodes, links = graph.LiveLinks;
        var before = UI.LiveCounts;
        for (int i = 0; i < 100; i++)
        {
            box.Bg(Red);
            box.Bg(() => source.Value);
            box.Bg(source);
        }

        (graph.LiveNodes, graph.LiveLinks).Should().Be((bindings, links));
        UI.LiveCounts.Should().Be(before);
        graph.Validate();
        source.Value = Green;
        Painted(w, box).Should().Be(Green);
    });

    [Fact]
    public void Replacing_a_background_leaves_the_nodes_other_bindings() => TestWindow.Run(() =>
    {
        var source = Signal(Blue);
        Node box = default;
        using var w = new TestWindow(() => box = Div().Size(40).Border()
            .Bg(() => source.Value).BorderColor(() => source.Value).TextColor(() => source.Value).Bg(Red));
        source.Value = Green;
        Painted(w, box).Should().Be(Red);
        box.Style.BorderColor.Should().Be(Green);
        box.Store.TextColorOf(box.Id).Should().Be(Green);
    });

    [Fact]
    public void A_binding_whose_scope_ended_is_not_mistaken_for_one_made_since() => TestWindow.Run(() =>
    {
        var source = Signal(Blue);
        Node box = default, other = default;
        using var w = new TestWindow(() => Div().Children(box = Div().Size(40), other = Div().Size(20)));
        var owner = Reactive.CreateOwner();
        Reactive.RunWithOwner(owner, () => box.Bg(() => source.Value));
        owner.Dispose();
        other.Bg(() => source.Value);
        box.Bg(Red);
        source.Value = Green;
        w.Draw();
        box.Background.Should().Be(Red);
        other.Background.Should().Be(Green, "the record the first binding left went to this one");
    });
}
