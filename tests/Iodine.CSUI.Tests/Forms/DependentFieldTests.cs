using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Fields that hang on others: a check that reads another field, and a field in a section that can be closed.</summary>
public sealed class DependentFieldTests
{
    static void Show(Func<Node> build, Action<TestWindow> check, float height = 600) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(build, new Size(400, height));
        check(w);
        return Task.CompletedTask;
    });

    static Node Line(FormField field, Signal<string> value) => Div().FlexCol().Children(
        field.Label(Text(field.Name)), field.ErrorText(Div()), field.Control(TextField(value).W(200), () => value.Value));

    [Theory]
    [InlineData(FormValidationTiming.OnSubmit)]
    [InlineData(FormValidationTiming.OnBlur)]
    [InlineData(FormValidationTiming.OnChange)]
    public void A_check_that_reads_another_field_follows_it_once_it_has_run(FormValidationTiming timing)
    {
        Signal<string> from = Signal("Ithaca"), to = Signal("");
        int checks = 0;
        Form form = null!;
        FormField there = null!;
        Show(() => (form = new Form { Timing = timing }).Root(Div().FlexCol(), () => Div().FlexCol().Children(
            Line(new FormField("from"), from),
            Line(there = new FormField("to")
            {
                Validate = () =>
                {
                    checks++;
                    return to.Value == from.Value ? "That is where you start" : null;
                },
            }, to),
            form.SubmitButton(Div().Child(Text("Send"))))), w =>
        {
            from.Value = "Paxos";
            w.Draw();
            checks.Should().Be(0, "nothing asked for a check yet");

            w.Get(Role.TextField, "to").Node.Focus();
            w.Type("Paxos");
            w.Click(w.Get(Role.Button, "Send")).Draw();
            there.Error.Should().Be("That is where you start");
            form.IsValid.Should().BeFalse();

            from.Value = "Ithaca";
            w.Draw();
            there.Error.Should().BeNull("the other field put it right");
            form.IsValid.Should().BeTrue();
            form.Errors.Should().BeEmpty();

            from.Value = "Paxos";
            w.Draw();
            there.Error.Should().NotBeNull("the other field made it wrong");

            form.Reset();
            w.Draw();
            int before = checks;
            from.Value = "Corfu";
            from.Value = "Paxos";
            w.Draw();
            there.Error.Should().BeNull("a reset form waits to be asked again");
            checks.Should().Be(before);
        });
    }

    sealed class Sections(bool reveal, bool moving = false)
    {
        public readonly Signal<string> Ship = Signal(""), Name = Signal("");
        public readonly Accordion<string> Open = new() { Multiple = true, KeepMounted = true };
        public Form Form = null!;
        public Node Page;

        Node Section(string title, float space, Func<Node> content)
        {
            var item = Open.Item(title);
            var group = new FormGroup
            {
                Reveal = reveal ? () =>
                {
                    if (!item.Open)
                    {
                        item.Toggle();
                    }
                } : null,
            };
            return group.Root(Div().FlexCol(), () => Div().FlexCol().Children(
                item.Header(Div().Child(item.Trigger(Div().Child(group.Legend(Text(title)))))),
                item.Panel(Div().FlexCol(), () =>
                {
                    var panel = Div().FlexCol().FlexNone().OverflowHidden().Children(Div().H(space).FlexNone(), content());
                    return moving
                        ? panel.When(NodeStates.Starting, static s => s.H(0)).When(NodeStates.Ending, static s => s.H(0)).Transition(StyleProps.Height, TimeSpan.FromMilliseconds(200))
                        : panel;
                })));
        }

        public Node Build()
        {
            Form = new Form();
            return Page = Form.Root(Div().SizeFull().FlexCol().OverflowYScroll(), () => Div().FlexCol().FlexNone().Children(
                Form.ErrorSummary(Div().FlexCol().ItemsStart().For(() => Form.Errors, e => Form.ErrorLink(Text(e.Text), e))).Label("To put right"),
                Section("Voyage", 500, () => Line(new FormField("ship") { Validate = () => Ship.Value.Length == 0 ? "Enter the ship" : null }, Ship)),
                Section("You", 500, () => Line(new FormField("name") { Validate = () => Name.Value.Length == 0 ? "Enter your name" : null }, Name)),
                Form.SubmitButton(Div().Child(Text("Send")))));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_link_to_a_field_in_a_closed_section_opens_it_and_shows_the_field(bool moving)
    {
        var app = new Sections(reveal: true, moving);
        Show(app.Build, w =>
        {
            w.Click(w.Get(Role.Button, "Send")).Draw();
            w.QueryAll(Role.TextField).Should().BeEmpty("both sections are closed");
            w.Click(w.Get(Role.Link, "Enter your name")).Draw();
            w.Advance(TimeSpan.FromSeconds(1));
            app.Open.Value.Peek().Should().Equal("You");
            var field = w.Get(Role.TextField, "name");
            field.Node.IsFocused.Should().BeTrue();
            var box = field.Node.WindowBounds().Box;
            box.Y.Should().BeGreaterThanOrEqualTo(0);
            box.Bottom.Should().BeLessThanOrEqualTo(300);
            w.Type("Ada");
            app.Name.Peek().Should().Be("Ada");
        }, height: 300);
    }

    [Fact]
    public void Scrolling_while_a_section_opens_is_the_persons_to_decide()
    {
        var app = new Sections(reveal: true, moving: true);
        Show(app.Build, w =>
        {
            w.Click(w.Get(Role.Button, "Send")).Draw();
            w.Click(w.Get(Role.Link, "Enter your name")).Draw();
            w.Advance(TimeSpan.FromMilliseconds(100));
            app.Page.ScrollOffset.Y.Should().BeGreaterThan(0, "the page follows the section as it opens");
            w.Wheel(new Point(200, 150), -1000);
            w.Advance(TimeSpan.FromSeconds(2));
            app.Page.ScrollOffset.Y.Should().Be(0, "they scrolled back to the top");
        }, height: 300);
    }

    [Fact]
    public void A_field_that_nothing_can_show_takes_no_focus()
    {
        var app = new Sections(reveal: false);
        Show(app.Build, w =>
        {
            w.Click(w.Get(Role.Button, "Send")).Draw();
            app.Form.FieldNamed("name")!.Focus().Should().BeFalse();
            app.Open.Value.Peek().Should().BeEmpty();
        });
    }
}
