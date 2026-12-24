using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a state style reads: it runs where its node was built, and again when a signal it read changes.</summary>
public class StateStyleTests
{
    static readonly Rgba Red = Rgba.Hex(0xFF0000), Green = Rgba.Hex(0x00FF00), Blue = Rgba.Hex(0x0000FF);
    static readonly Context<string> Tone = new("plain");

    static void With(Func<Node> app, Action<TestWindow> test) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(app, new Size(400, 300));
        test(w);
    });

    static Node Box(Action<StyleScope> hover) => Div().Size(60).Bg(Red).Hover(hover);

    [Fact]
    public void A_state_style_sees_that_its_node_was_disabled_before_it() => TestWindow.Run(() =>
    {
        Node before = default, after = default;
        var off = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().Children(
            before = Div().Size(10).When(NodeStates.Disabled, static s => s.Bg(Rgba.Black)).Disabled(() => off.Value),
            after = Div().Size(10).Disabled(() => off.Value).When(NodeStates.Disabled, static s => s.Bg(Rgba.Black))));
        (before.Style.Background, after.Style.Background).Should().Be((Rgba.Black, Rgba.Black));
        after.States.Should().Be(NodeStates.Disabled);
        off.Value = false;
        w.Draw();
        after.Style.Background.IsTransparent.Should().BeTrue();
    });

    [Fact]
    public void A_signal_it_reads_restyles_the_node_while_the_state_lasts()
    {
        var tint = Signal(Green);
        Node box = default;
        With(() => Div().Child(box = Box(s => s.Bg(tint.Value))), w =>
        {
            w.Hover(box);
            box.Style.Background.Should().Be(Green);
            tint.Value = Blue;
            w.Window.IsDirty.Should().BeTrue("a write has to ask for the frame that shows it");
            w.Draw();
            box.Style.Background.Should().Be(Blue);
            w.Hover(new Point(390, 290));
            box.Style.Background.Should().Be(Red);
        });
    }

    [Fact]
    public void It_follows_only_what_its_last_run_read()
    {
        var first = Signal(true);
        var a = Signal(Green);
        var b = Signal(Blue);
        int runs = 0;
        Node box = default;
        With(() => Div().Child(box = Box(s => { runs++; s.Bg(first.Value ? a.Value : b.Value); })), w =>
        {
            w.Hover(box);
            first.Value = false;
            w.Draw();
            box.Style.Background.Should().Be(Blue);
            int before = runs;
            a.Value = Red;
            w.Window.IsDirty.Should().BeFalse("the last run didn't read it");
            w.Draw();
            runs.Should().Be(before);
        });
    }

    [Fact]
    public void A_node_out_of_the_state_or_whose_styles_read_nothing_costs_the_graph_nothing()
    {
        var tint = Signal(Green);
        Node reads = default, constant = default;
        With(() => Div().Child(reads = Box(s => s.Bg(tint.Value))).Child(constant = Box(static s => s.Bg(Blue))), w =>
        {
            int nodes = Graph.Current.LiveNodes, links = Graph.Current.LiveLinks;
            w.Hover(constant);
            Graph.Current.LiveNodes.Should().Be(nodes);
            w.Hover(reads);
            Graph.Current.LiveNodes.Should().Be(nodes + 2, "the computation, and the signal now that something reads it");
            w.Hover(new Point(390, 290));
            (Graph.Current.LiveNodes, Graph.Current.LiveLinks).Should().Be((nodes, links));
            tint.Value = Blue;
            w.Window.IsDirty.Should().BeFalse();
        });
    }

    [Fact]
    public void A_node_freed_in_the_state_lets_go_of_what_it_read()
    {
        var tint = Signal(Green);
        var shown = Signal(true);
        Node box = default;
        With(() => Div().Show(() => shown.Value, () => box = Box(s => s.Bg(tint.Value))), w =>
        {
            int before = Graph.Current.LiveLinks;
            w.Hover(box);
            Graph.Current.LiveLinks.Should().BeGreaterThan(before);
            shown.Value = false;
            w.Draw();
            tint.Value = Blue;
            w.Draw();
            Graph.Current.LiveLinks.Should().BeLessThanOrEqualTo(before);
        });
    }

    [Fact]
    public void A_context_gives_the_value_provided_above_the_node()
    {
        Node inside = default, outside = default;
        static void Style(StyleScope s) => s.Bg(Tone.Value == "loud" ? Blue : Green);
        With(() => Div().Child(Provide(Tone, "loud", () => Div().Child(inside = Box(Style)))).Child(outside = Box(Style)), w =>
        {
            w.Hover(inside);
            inside.Style.Background.Should().Be(Blue);
            w.Hover(outside);
            outside.Style.Background.Should().Be(Green);
        });
    }

    [Fact]
    public void A_context_reaches_the_styles_of_a_virtual_lists_rows()
    {
        Node row = default;
        With(() => Provide(Tone, "loud", () => VirtualList<int>(static () => Enumerable.Range(0, 50).ToArray(), 30, _ =>
        {
            var made = Div().H(30).Bg(Red).Hover(static s => s.Bg(Tone.Value == "loud" ? Blue : Green));
            row = row.IsAlive ? row : made;
            return made;
        }).Node.SizeFull()), w =>
        {
            w.Hover(row);
            row.Style.Background.Should().Be(Blue);
        });
    }

    [Fact]
    public void A_provided_themes_change_runs_only_the_styles_under_it()
    {
        var dark = Signal(false);
        int under = 0, beside = 0;
        With(() => Div()
            .Child(ProvideTheme(() => dark.Value ? Theme.Dark : Theme.Light, () => Div().Child(Div().When(NodeStates.None, s => { under++; s.Bg(s.Theme.Surface); }))))
            .Child(ProvideTheme(static () => Theme.Light, () => Div().Child(Div().When(NodeStates.None, s => { beside++; s.Bg(s.Theme.Surface); })))), w =>
        {
            var before = (under, beside);
            dark.Value = true;
            w.Draw();
            (under - before.under, beside - before.beside).Should().Be((1, 0));
        });
    }

    [Fact]
    public void What_it_writes_takes_effect_after_it_and_a_style_that_never_settles_is_an_error()
    {
        var count = Signal(0);
        int seen = -1;
        Node box = default;
        With(() => Div().Bind(() => count.Value, (_, v) => seen = v).Child(box = Box(s => { count.Value = 7; seen.Should().NotBe(7); })), w =>
        {
            w.Hover(box);
            seen.Should().Be(7);
        });

        var loop = Signal(0);
        Node bad = default;
        TestWindow.Run(() =>
        {
            using var w = new TestWindow(() => Div().Child(bad = Box(s => loop.Value++)), new Size(400, 300));
            w.Invoking(x => x.Hover(bad)).Should().Throw<InvalidOperationException>().WithMessage("*state styles went on changing what they read*");
        });
    }

    [Fact]
    public void A_style_that_throws_leaves_the_graph_whole_and_runs_again()
    {
        var bad = Signal(true);
        Node box = default;
        With(() => Div().Child(box = Box(s => { if (bad.Value) { throw new FormatException("style"); } s.Bg(Blue); })), w =>
        {
            w.Invoking(x => x.Hover(box)).Should().Throw<FormatException>();
            Graph.Current.Validate();
            bad.Value = false;
            w.Draw();
            box.Style.Background.Should().Be(Blue);
        });
    }
}
