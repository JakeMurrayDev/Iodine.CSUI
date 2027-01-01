using Iodine.CSUI;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A check box that shows what the app works out and tells it what was asked for, keeping no value of its own.</summary>
public sealed class MirroringCheckboxTests
{
    static void Show(Func<Node> build, Action<TestWindow> check) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().P(20).Child(build()), new Size(400, 300));
        check(w);
    });

    static Node Plain(Checkbox box) => box.Indicator(box.Root(Div().Size(16)), static () => Div().Size(8));

    static AccessStates Shown(TestWindow w) => w.Tree.Get(Role.CheckBox).States & (AccessStates.Checked | AccessStates.Mixed);

    [Fact]
    public void It_shows_checked_unchecked_and_mixed_as_the_function_says()
    {
        var value = Signal<bool?>(false);
        Checkbox box = null!;
        Show(() => Plain(box = new Checkbox(() => value.Value, static _ => { })), w =>
        {
            var root = w.Tree.Get(Role.CheckBox).Node;
            (Shown(w), box.Checked, root.States).Should().Be((AccessStates.None, false, NodeStates.None));
            value.Value = true;
            w.Draw();
            (Shown(w), box.Checked, root.States).Should().Be((AccessStates.Checked, true, NodeStates.Checked));
            value.Value = null;
            w.Draw();
            (Shown(w), box.Checked, root.States).Should().Be((AccessStates.Mixed, false, NodeStates.Indeterminate));
        });
    }

    [Fact]
    public void A_press_tells_the_app_and_shows_only_what_the_app_then_says()
    {
        var value = Signal<bool?>(null);
        var asked = new List<bool>();
        bool takes = false;
        Show(() => Plain(new Checkbox(() => value.Value, next =>
        {
            asked.Add(next);
            if (takes)
            {
                value.Value = next;
            }
        })), w =>
        {
            w.Click(w.Tree.Get(Role.CheckBox));
            asked.Should().Equal(true);
            Shown(w).Should().Be(AccessStates.Mixed, "the app took nothing, and the box has no value of its own");
            takes = true;
            w.Key(Key.Space);
            Shown(w).Should().Be(AccessStates.Checked);
            w.Key(Key.Space);
            Shown(w).Should().Be(AccessStates.None);
            asked.Should().Equal(true, true, false);
        });
    }

    [Fact]
    public void OnChange_may_still_refuse_and_a_disabled_or_read_only_box_asks_nothing()
    {
        int told = 0;
        var off = Signal(false);
        var locked = Signal(false);
        bool refuses = true;
        Show(() => Plain(new Checkbox(static () => false, _ => told++)
        {
            Disabled = () => off.Value,
            ReadOnly = () => locked.Value,
            OnChange = (bool next, ref ChangeDetails details) =>
            {
                if (refuses)
                {
                    details.Cancel();
                }
            },
        }), w =>
        {
            w.Click(w.Tree.Get(Role.CheckBox));
            told.Should().Be(0);
            refuses = false;
            locked.Value = true;
            w.Click(w.Tree.Get(Role.CheckBox));
            locked.Value = false;
            off.Value = true;
            w.Click(w.Tree.Get(Role.CheckBox));
            told.Should().Be(0);
            off.Value = false;
            w.Click(w.Tree.Get(Role.CheckBox));
            told.Should().Be(1);
        });
    }

    [Fact]
    public void The_function_runs_once_for_each_change_however_many_parts_show_it()
    {
        var value = Signal(0);
        int runs = 0;
        Show(() => Win.CheckBox("All", () =>
        {
            runs++;
            return value.Value switch { 0 => false, 3 => true, _ => null };
        }, static _ => { }), w =>
        {
            runs.Should().Be(1);
            value.Value = 1;
            w.Draw();
            runs.Should().Be(2);
            Shown(w).Should().Be(AccessStates.Mixed);
        });
    }

    [Fact]
    public void A_Windows_check_box_without_a_title_is_its_box_alone_named_by_the_app()
    {
        bool on = false;
        Node returned = default;
        Show(() => returned = Win.CheckBox(null, static () => false, next => on = next).Label("Choose Rent"), w =>
        {
            var told = w.Get(Role.CheckBox, "Choose Rent");
            told.Node.Should().Be(returned);
            returned.WindowBounds().Box.Width.Should().Be(20);
            var middle = returned.MiddleInWindow;
            w.Click(new Point(middle.X + 15, middle.Y));
            on.Should().BeTrue("a press near the box is the box's, as it is 32 high with a title");
        });
    }

    [Fact]
    public void A_Windows_check_box_on_a_signal_needs_no_title_either()
    {
        var value = Signal(false);
        Show(() => Win.CheckBox(null, value).Label("Choose Rent"), w =>
        {
            w.Click(w.Get(Role.CheckBox, "Choose Rent"));
            value.Value.Should().BeTrue();
        });
    }

    [Fact]
    public void A_Windows_check_box_draws_a_dash_while_mixed_and_a_check_while_checked()
    {
        var value = Signal<bool?>(null);
        Node returned = default;
        Show(() => returned = Win.CheckBox("All", () => value.Value, static _ => { }), w =>
        {
            Glyphs(returned).Should().Equal(false, true);
            value.Value = true;
            w.Draw();
            Glyphs(returned).Should().Equal(true, false);
        });

        static bool[] Glyphs(Node returned)
        {
            var mark = returned.Control.FirstChild;
            while (!mark.FirstChild.NextSibling.IsAlive)
            {
                mark = mark.FirstChild;
            }

            return [!mark.FirstChild.Style.Hidden, !mark.FirstChild.NextSibling.Style.Hidden];
        }
    }

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Flipping_a_box_that_shows_what_the_app_works_out_allocates_nothing()
        {
            var value = Signal<bool?>(false);
            Show(() => Win.CheckBox("All", () => value.Value, next => value.Value = next), w =>
            {
                w.Click(w.Get(Role.CheckBox, "All"));
                long bytes = Allocation.Steady(i =>
                {
                    if (i % 3 == 0)
                    {
                        value.Value = null;
                        w.Draw();
                    }

                    w.Key(Key.Space);
                }, 200, 300);
                (bytes == 0).Should().BeTrue($"{bytes} bytes over 300 steps");
            });
        }
    }
}
