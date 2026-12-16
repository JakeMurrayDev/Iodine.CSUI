using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class ErrorSummaryTests
{
    sealed class Server(params (string? Field, string Text)[] messages) : IFormValidator
    {
        public (string? Field, string Text)[] Messages = messages;

        public ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken)
        {
            var result = new FormValidationResult();
            foreach (var (field, text) in Messages)
            {
                if (field is null)
                {
                    result.AddFormMessage(text);
                }
                else
                {
                    result.Add(field, text);
                }
            }

            return ValueTask.FromResult(result);
        }
    }

    sealed class App(FormErrorFocus focus = FormErrorFocus.Summary, float gap = 8)
    {
        public readonly Signal<string> Ship = Signal(""), Master = Signal(""), Flag = Signal("");
        public readonly Signal<bool> Foreign = Signal(false);
        public Form Form = null!;
        public FormGroup Voyage = null!, Papers = null!;
        public Node Summary, Page;

        Node Field(string name, string label, Signal<string> value)
        {
            var field = new FormField(name) { Validate = () => value.Value.Length == 0 ? "Enter the " + name : null };
            return Div().FlexCol().Children(field.Label(Text(label)), field.ErrorText(Div()), field.Control(TextField(value).W(200), () => value.Value));
        }

        public Node Build()
        {
            Form = new Form { ErrorFocus = focus };
            return Page = Form.Root(Div().SizeFull().FlexCol().Gap(gap).OverflowYScroll(), () => Div().FlexCol().Gap(gap).FlexShrink(0).Children(
                Summary = Form.ErrorSummary(Div().FlexCol().Children(
                    Form.ErrorSummaryTitle(Text(() => Form.Errors.Length + " to put right")),
                    Div().FlexCol().ItemsStart().For(() => Form.Errors, e => Form.ErrorLink(Text(e.Text), e)))),
                (Voyage = new FormGroup()).Root(Div().FlexCol(), () => Div().FlexCol().Gap(gap).Children(
                    Voyage.Legend(Text("Voyage")),
                    Div().Show(() => Foreign.Value, () => (Papers = new FormGroup()).Root(Div(), () => Field("flag", "Flag", Flag))),
                    Field("ship", "Ship", Ship))),
                Field("master", "Master", Master),
                Form.SubmitButton(Div().Child(Text("Send")))));
        }

        public string[] Said => [.. Form.Errors.Select(static e => (e.Field?.Name ?? "form") + ": " + e.Text)];
    }

    static void Show(App app, Action<TestWindow> check, float height = 600) => TestWindow.Run(() =>
    {
        using var w = new TestWindow(app.Build, new Size(400, height));
        check(w);
        return Task.CompletedTask;
    });

    [Fact]
    public void A_failed_submit_shows_the_summary_and_focuses_it_and_its_links_go_to_the_fields()
    {
        var app = new App();
        Show(app, w =>
        {
            w.QueryAll(Role.Group, "2 to put right").Should().BeEmpty("nothing was submitted");
            w.Click(w.Get(Role.Button, "Send"));
            app.Summary.IsFocused.Should().BeTrue();
            var summary = w.Get(Role.Group, "2 to put right");
            summary.QueryAll(Role.Link).Select(static l => l.Name).Should().Equal("Enter the ship", "Enter the master");

            w.Click(summary.Get(Role.Link, "Enter the master"));
            w.Focused.Should().Be(w.Get(Role.TextField, "Master").Node);
            w.Type("Ada");
            w.Get(Role.Group, "1 to put right").QueryAll(Role.Link).Should().ContainSingle();
            w.Get(Role.Link, "Enter the ship").Node.Focus();
            w.Key(Key.Enter);
            w.Focused.Should().Be(w.Get(Role.TextField, "Ship").Node);
            w.Type("Iris");
            w.QueryAll(Role.Group).Should().ContainSingle("nothing is left to put right");
        });
    }

    [Fact]
    public void Errors_follow_the_page_with_the_forms_own_first_and_said_once()
    {
        var app = new App();
        Show(app, w =>
        {
            using var _ = app.Form.AddValidator(new Server((null, "The port is closed"), ("master", "Nobody has that name"), (null, "The port is closed"), ("nothing", "Lost")));
            w.Click(w.Get(Role.Button, "Send"));
            app.Said.Should().Equal("form: The port is closed", "form: Lost", "ship: Enter the ship", "master: Enter the master");
            w.Get(Role.Group, "4 to put right").QueryAll(Role.Link).Should().HaveCount(2, "the form's own errors have no field to go to");

            app.Foreign.Value = true;
            w.Draw();
            w.Click(w.Get(Role.Button, "Send"));
            app.Said.Should().Equal("form: The port is closed", "form: Lost", "flag: Enter the flag", "ship: Enter the ship", "master: Enter the master");
            app.Voyage.Errors.Select(static e => e.Field!.Name).Should().Equal("flag", "ship");
            app.Papers.Errors.Should().ContainSingle();
            app.Voyage.IsInvalid.Should().BeTrue();

            app.Foreign.Value = false;
            w.Draw();
            app.Voyage.Errors.Should().ContainSingle("the flag's field left");
            w.Get(Role.Group, "Voyage").Get(Role.TextField, "Ship");
        });
    }

    [Fact]
    public void Focus_can_go_to_the_first_invalid_field_instead()
    {
        var app = new App(FormErrorFocus.FirstInvalid);
        Show(app, w =>
        {
            w.Click(w.Get(Role.Button, "Send"));
            w.Get(Role.Group, "2 to put right");
            w.Focused.Should().Be(w.Get(Role.TextField, "Ship").Node);
        });
    }

    [Fact]
    public void Reset_puts_the_summary_away()
    {
        var app = new App();
        Show(app, w =>
        {
            w.Click(w.Get(Role.Button, "Send"));
            app.Form.Reset();
            w.Draw();
            w.QueryAll(Role.Group).Should().ContainSingle("only the voyage is left");
            app.Form.Errors.Should().BeEmpty();
        });
    }

    [Fact]
    public void On_a_long_form_the_summary_and_then_the_field_with_its_label_come_into_view()
    {
        var app = new App(gap: 400);
        Show(app, w =>
        {
            w.Get(Role.Button, "Send").Node.Focus();
            w.Key(Key.Enter).Draw();
            InView(app.Summary);
            var link = w.Get(Role.Link, "Enter the master");
            w.Click(link).Draw();
            InView(w.Get(Role.TextField, "Master").Node);
            InView(w.Get(Role.TextField, "Master").Node.Parent);
            app.Form.FieldNamed("ship")!.Focus().Should().BeTrue();
            w.Draw();
            InView(w.Get(Role.TextField, "Ship").Node.Parent);

            static void InView(Node node)
            {
                var box = node.WindowBounds().Box;
                box.Y.Should().BeGreaterThanOrEqualTo(0);
                box.Bottom.Should().BeLessThanOrEqualTo(300);
            }
        }, height: 300);
    }
}
