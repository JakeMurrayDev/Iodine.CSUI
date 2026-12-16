using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a server says of a form that was sent to it.</summary>
public sealed class FormReportTests
{
    sealed class App
    {
        public readonly Signal<string> Boat = Signal("Kittiwake"), Name = Signal("Ada");
        public readonly Queue<TaskCompletionSource<FormValidationResult>> Asked = [];
        public Form Form = null!;

        Node Line(string name, Signal<string> value)
        {
            var field = new FormField(name) { Validate = () => value.Value.Length == 0 ? "Enter the " + name : null };
            return Div().FlexCol().Children(field.Label(Text(name)), field.ErrorText(Div()), field.Control(TextField(value).W(200), () => value.Value));
        }

        public Node Build()
        {
            Form = new Form
            {
                OnSubmit = async _ =>
                {
                    var answer = new TaskCompletionSource<FormValidationResult>();
                    Asked.Enqueue(answer);
                    Form.Report(await answer.Task);
                },
            };
            return Form.Root(Div().FlexCol(), () => Div().FlexCol().Children(
                Form.ErrorSummary(Div().FlexCol().ItemsStart().For(() => Form.Errors, e => Form.ErrorLink(Text(e.Text), e))).Label("To put right"),
                Line("boat", Boat), Line("name", Name), Form.SubmitButton(Div().Child(Text("Send")))));
        }

        public void Answer(TestWindow w, params (string? Field, string Text)[] said)
        {
            var result = new FormValidationResult();
            foreach (var (field, text) in said)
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

            Asked.Dequeue().SetResult(result);
            w.Draw();
            w.Draw();
        }
    }

    static void Show(Action<App, TestWindow> check) => TestWindow.Run(() =>
    {
        var app = new App();
        using var w = new TestWindow(app.Build, new Size(400, 400));
        check(app, w);
        return Task.CompletedTask;
    });

    [Fact]
    public void A_server_that_refuses_is_heard_like_a_failed_check_until_the_field_changes() => Show((app, w) =>
    {
        w.Click(w.Get(Role.Button, "Send")).Draw();
        app.Form.IsSubmitting.Should().BeTrue();
        app.Answer(w, ("boat", "The Kittiwake is taken"), (null, "The office is closed"));

        app.Form.IsSubmitting.Should().BeFalse();
        app.Form.IsValid.Should().BeFalse();
        var summary = w.Get(Role.Group, "To put right");
        summary.Node.IsFocused.Should().BeTrue("the submit failed");
        w.Click(summary.Get(Role.Link, "The Kittiwake is taken"));
        var boat = w.Get(Role.TextField, "boat");
        boat.Node.IsFocused.Should().BeTrue();
        boat.Description.Should().Contain("The Kittiwake is taken");

        w.Type("!");
        app.Form.FieldNamed("boat")!.Error.Should().BeNull("the boat is another one now");
        app.Form.Messages.Should().ContainSingle("the form's own stay until it is sent again");
        w.Click(w.Get(Role.Button, "Send")).Draw();
        app.Asked.Should().ContainSingle("it is sent again");
        app.Answer(w);
        app.Form.IsValid.Should().BeTrue();
        w.QueryAll(Role.Group, "To put right").Should().BeEmpty();
    });

    [Fact]
    public void A_form_put_back_while_it_was_being_sent_does_not_hear_the_answer() => Show((app, w) =>
    {
        w.Click(w.Get(Role.Button, "Send")).Draw();
        app.Form.Reset();
        app.Answer(w, ("boat", "The Kittiwake is taken"));
        app.Form.Errors.Should().BeEmpty();
        app.Form.IsSubmitting.Should().BeFalse();
        w.Focused.Should().Be(w.Get(Role.Button, "Send").Node);
    });

    [Fact]
    public void A_warning_leaves_the_form_sent() => Show((app, w) =>
    {
        var sent = app.Form.SubmitAsync();
        var said = new FormValidationResult();
        said.Add("boat", "It leaks a little", MessageSeverity.Warning);
        app.Asked.Dequeue().SetResult(said);
        w.Draw();
        sent.AsTask().IsCompletedSuccessfully.Should().BeTrue();
        app.Form.FieldNamed("boat")!.Messages.Should().ContainSingle();
        app.Form.IsValid.Should().BeTrue();
    });
}
