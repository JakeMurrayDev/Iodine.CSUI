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

    [Theory]
    [InlineData("an event handler")]
    [InlineData("a rule that is gone")]
    public void A_box_nothing_reads_any_more_is_no_rule(string reader) => TestWindow.Run(() =>
    {
        var width = Signal(100f);
        var boxes = new Node[6];
        using var w = new TestWindow(() =>
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                boxes[i] = Div().H(20);
            }

            boxes[0].W(() => width.Value);
            for (int i = 1; i < boxes.Length; i++)
            {
                var before = boxes[i - 1];
                boxes[i].W(() => before.BoundsIn(before).Width + 1);
            }

            return Div().Flex().OverflowXScroll().Children(boxes);
        }, new Size(300, 100));
        w.Draw();
        var last = boxes[^1];
        if (reader == "an event handler")
        {
            Read();
        }
        else
        {
            var owner = Root(o => { Effect(Read); return o; });
            w.Draw();
            owner.Dispose();
        }

        width.Value = 150;
        w.Draw();
        w.Window.LayoutProblem.Should().BeNull("the chain took the five layouts a chain may, and nothing waits for the last box");
        (last.BoundsIn(last).Width, last.WindowBounds().Box.Width).Should().Be((155, 155), "a plain read says what is there now");
        var told = new List<float>();
        boxes[0].H(() => last.BoundsIn(last).Height);
        last.Bind(() => last.BoundsIn(last).Height, (_, v) => told.Add(v));
        last.H(30);
        w.Draw();
        told.Should().Equal([20, 30], "a rule that starts reading it again is told from then on");
        boxes[0].BoundsIn(boxes[0]).Height.Should().Be(30);

        void Read() => _ = (last.BoundsIn(last), last.BoundsIn(), last.WindowBounds(), last.Parent.ScrollState());
    });

    [Fact]
    public void A_rule_that_settles_is_no_problem() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Panel("settles", static width => width >= 200 ? 300 : 250), new Size(800, 300));
        w.Draw();
        w.Window.LayoutProblem.Should().BeNull();
    });

    [Fact]
    public void A_rule_that_changes_the_text_size_of_a_box_reaches_the_texts_that_were_laid_out_in_the_same_frame() => TestWindow.Run(static () =>
    {
        const string Words = "A name that is long";
        Node inside = default, small = default, large = default;
        var words = Signal("");
        using var w = new TestWindow(() =>
        {
            var box = Div().FlexRow().Child(Div().Child(inside = Text(() => words.Value).NoWrap()));
            large = Text(() => words.Value).NoWrap().TextSize(20);
            box.Bind(() => large.BoundsIn(large).Width > 100, static (n, wide) => n.TextSize(wide ? 5 : 20));
            return Div().SizeFull().FlexCol().ItemsStart().Children(box, large, small = Text(Words).NoWrap().TextSize(5));
        });
        words.Value = Words;
        w.Draw();
        inside.WindowBounds().Box.Width.Should().Be(small.WindowBounds().Box.Width);
    });
}
