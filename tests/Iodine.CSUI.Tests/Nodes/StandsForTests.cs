using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A box that stands for a control in it: what reaches the control, and what stays the box's.</summary>
public sealed class StandsForTests
{
    static void Show(Func<Node> build, Action<TestWindow> check) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().ItemsStart().P(20).Child(build()), new Size(400, 300));
        check(w);
    });

    [Fact]
    public void A_node_is_its_own_control_until_it_stands_for_another() => Show(static () => Div(), static _ =>
    {
        Node field = TextField(), frame = Div().Child(field), box = Div().Child(frame);
        box.Control.Should().Be(box);
        frame.StandsFor(field).Should().Be(frame);
        box.StandsFor(frame).Control.Should().Be(field);
        frame.Control.Should().Be(field);
        field.Control.Should().Be(field);
    });

    [Fact]
    public void A_box_and_its_control_cannot_stand_for_each_other() => Show(static () => Div(), static _ =>
    {
        Node field = TextField(), box = Div().Child(field).StandsFor(field);
        ((Action)(() => field.StandsFor(box))).Should().Throw<ArgumentException>().WithMessage("Iodine: *");
        ((Action)(() => field.StandsFor(field))).Should().Throw<ArgumentException>().WithMessage("Iodine: *");
    });

    [Fact]
    public void A_box_whose_control_is_gone_stands_for_itself()
    {
        var shown = Signal(true);
        Node field = default, box = default;
        Show(() => box = Div().Show(() => shown.Value, () => field = TextField()), w =>
        {
            box.StandsFor(field);
            box.Control.Should().Be(field);
            shown.Value = false;
            w.Draw();
            box.Control.Should().Be(box);
            box.CanFocus.Should().BeFalse();
            box.Label("Box").Should().Be(box);
        });
    }

    [Fact]
    public void A_name_the_app_gives_wins_over_a_title_that_named_the_control_before()
    {
        Node field = default, box = default, other = default;
        Show(() =>
        {
            var title = Text("Title");
            field = TextField().LabelledBy(title);
            return Div().Children(other = Text("Other"), box = Div().Children(title, field).StandsFor(field));
        }, w =>
        {
            w.Tree.Find(field)!.Name.Should().Be("Title");
            box.Label("Given").Description("Told");
            w.Draw();
            w.Tree.Find(field)!.Name.Should().Be("Given");
            w.Tree.Find(field)!.Description.Should().Be("Told");
            box.LabelledBy(other);
            w.Draw();
            w.Tree.Find(field)!.Name.Should().Be("Other");
        });
    }

    [Fact]
    public void States_and_disabling_given_before_are_the_controls_from_then_on() => Show(static () => Div(), static _ =>
    {
        Node field = Styled(TextField()), box = Div().Child(field).State(NodeStates.Invalid | NodeStates.Open).Disabled();
        box.StandsFor(field);
        field.States.Should().Be(NodeStates.Invalid | NodeStates.Disabled, "a form's states reach the control, and the box's own do not");
        box.State(NodeStates.Invalid, false).Disabled(false);
        field.States.Should().Be(NodeStates.None);
    });

    [Fact]
    public void A_control_disabled_of_itself_stays_so_when_its_box_is_enabled() => Show(static () => Div(), static _ =>
    {
        Node field = Styled(TextField()), box = Div().Child(field).StandsFor(field);
        field.Disabled();
        box.Disabled();
        box.Disabled(false);
        field.States.Should().Be(NodeStates.Disabled);
        box.Disabled();
        field.Disabled(false);
        field.States.Should().Be(NodeStates.Disabled, "its box is still disabled");
        box.Disabled(false);
        field.States.Should().Be(NodeStates.None);
    });

    [Fact]
    public void A_control_given_styles_in_a_disabled_box_has_them_at_once() => Show(static () => Div(), static _ =>
    {
        Node field = TextField(), box = Div().Child(field).StandsFor(field).Disabled();
        Styled(field).States.Should().Be(NodeStates.Disabled);
        box.IsDisabled.Should().BeTrue();
    });

    static Node Styled(Node node) => node.When(NodeStates.Disabled, static s => s.Opacity(0.5f));

    [Fact]
    public void A_field_is_set_up_by_the_box_that_stands_for_it()
    {
        Node field = default, box = default;
        string told = "";
        var locked = Signal(false);
        Show(() => box = Div().Child(field = TextField("")).StandsFor(field)
            .MaxLength(3).ReadOnly(() => locked.Value).Traits(keyboard: TextKeyboard.Email)
            .OnTextChange(t => told = t.ToString())
            .FilterEdits(static (text, start, end, insert, source) => !insert.Contains('x'))
            .PassKeys(static (in KeyDownEvent key, int anchor, int caret, int length) => key.Key == Key.Home), w =>
        {
            box.Focus();
            w.Draw();
            w.Type("axbcd");
            field.Text.Should().NotContain("x");
            told.Should().Be(field.Text);
            locked.Value = true;
            w.Type("e");
            w.Tree.Find(field)!.Has(AccessStates.ReadOnly).Should().BeTrue();
        });
        ((Action)(() => Show(static () => Div().MaxLength(3), static _ => { }))).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_select_in_a_form_is_still_required_once_something_is_chosen()
    {
        var chosen = new SelectionModel<string>();
        Node trigger = default;
        Show(() =>
        {
            var select = new Select<string>(new ListCollection<string, string>(static () => ["One", "Two"], static t => t, static t => t), chosen);
            var field = new FormField("size") { Required = true };
            return field.Control(select.Trigger(trigger = Div().Child(select.ValueText(Div()))), () => chosen.Count);
        }, w =>
        {
            w.Tree.Find(trigger)!.Has(AccessStates.Required).Should().BeTrue();
            foreach (string key in (string[])["Two", "One", "Two"])
            {
                var details = new ChangeDetails(ChangeReason.None);
                chosen.Replace(key, ref details);
                w.Draw();
                w.Tree.Find(trigger)!.Has(AccessStates.Required).Should().BeTrue($"{key} was chosen");
            }
        });
    }

    [Fact]
    public void A_code_in_a_form_is_still_required_as_its_digits_come()
    {
        Node root = default;
        var digits = Signal("");
        Show(() =>
        {
            var code = new OtpField(4, digits);
            return new FormField("code") { Required = true }.Control(root = code.Root(Div()), static () => 0);
        }, w =>
        {
            digits.Value = "12";
            w.Draw();
            w.Tree.Find(root)!.Has(AccessStates.Required).Should().BeTrue();
        });
    }

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>A form's states, and disabling, go through two boxes to a field without allocating.</summary>
        [Theory]
        [InlineData("invalid"), InlineData("disabled"), InlineData("focus")]
        public void What_a_box_passes_on_allocates_nothing(string scenario)
        {
            Node field = default, box = default;
            var on = Signal(false);
            Show(() =>
            {
                field = Styled(TextField());
                var frame = Div().Child(field).When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger)).StandsFor(field);
                box = Div().Child(frame).StandsFor(frame);
                return scenario switch
                {
                    "invalid" => box.State(NodeStates.Invalid, () => on.Value),
                    "disabled" => box.Disabled(() => on.Value),
                    _ => box,
                };
            }, w =>
            {
                long bytes = Allocation.Steady(i =>
                {
                    if (scenario == "focus")
                    {
                        if (i % 2 == 0)
                        {
                            box.Focus();
                        }
                        else
                        {
                            w.Window.ClearFocus();
                        }
                    }

                    on.Value = i % 2 == 0;
                    w.Draw();
                }, 200, 300);
                (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 300 steps");
            });
        }
    }
}
