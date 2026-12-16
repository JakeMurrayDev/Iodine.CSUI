using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A rule that reads the layout and changes it: one that settles says nothing, and one that can't is reported.</summary>
public class LayoutRuleTests
{
    static Node Panel(string name, Func<float, float> rule)
    {
        var panel = Div().Flex().Label(name);
        var inner = Div().H(20);
        panel.Child(inner);
        inner.Bind(() => rule(panel.BoundsIn(panel).Width), static (n, v) => n.W(v));
        return Div().Flex().ItemsStart().Child(panel);
    }

    [Fact]
    public void A_rule_that_undoes_its_own_condition_is_reported_once_and_fails_a_test() => TestWindow.Run(() =>
    {
        const string Name = "the panel of this test";
        var heard = new List<DiagnosticMessage>();
        void Hear(DiagnosticMessage message)
        {
            if (message.Text.Contains(Name))
            {
                heard.Add(message);
            }
        }

        Diagnostics.Message += Hear;
        try
        {
            var stuck = Signal(false);
            using var w = new TestWindow(() => Panel(Name, width => !stuck.Value ? 50 : width >= 200 ? 100 : 300), new Size(800, 300));
            w.Window.LayoutProblem.Should().BeNull();
            stuck.Value = true;
            w.Invoking(x => x.Draw()).Should().Throw<InvalidOperationException>().WithMessage($"*layout rule never settled*\"{Name}\"*was told*not*");
            w.Window.InvalidatePaint();
            w.Window.Draw();
            heard.Should().ContainSingle().Which.Origin.Should().Be(DiagnosticOrigin.Layout);

            stuck.Value = false;
            w.Draw();
            w.Window.LayoutProblem.Should().BeNull("the rule settled");
            stuck.Value = true;
            w.Invoking(x => x.Draw()).Should().Throw<InvalidOperationException>();
            heard.Should().HaveCount(2, "it stopped settling again");
        }
        finally { Diagnostics.Message -= Hear; }
    });

    [Fact]
    public void A_rule_that_reads_two_boxes_runs_once_for_a_layout_that_moved_both() => TestWindow.Run(() =>
    {
        var width = Signal(100f);
        Node a = default, b = default;
        var sums = new List<float>();
        using var w = new TestWindow(() => Div().Flex().Children(
            a = Div().H(20).W(() => width.Value),
            b = Div().H(20).W(() => 400 - width.Value)));
        w.Window.Root.Bind(() => a.BoundsIn(a).Width + b.BoundsIn(b).Width, (_, sum) => sums.Add(sum));
        w.Draw();
        int runs = 0;
        w.Window.Root.Bind(() => { runs++; return a.BoundsIn(a).Width + b.BoundsIn(b).Width; }, static (_, _) => { });
        w.Draw();
        runs = 0;
        width.Value = 150;
        w.Draw();
        runs.Should().Be(1);
        sums.Should().OnlyContain(sum => sum == 400, "the two boxes are always of one layout");
    });

    [Fact]
    public void A_rule_that_settles_is_no_problem() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Panel("settles", static width => width >= 200 ? 300 : 250), new Size(800, 300));
        w.Draw();
        w.Window.LayoutProblem.Should().BeNull();
    });
}
