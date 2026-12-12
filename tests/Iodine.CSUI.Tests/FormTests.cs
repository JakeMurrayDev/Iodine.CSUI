using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class FormTests
{
    sealed class Rules(Func<FormValidationRequest, FormValidationResult> check) : IFormValidator
    {
        public int Asked { get; private set; }

        public ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken)
        {
            Asked++;
            return ValueTask.FromResult(check(request));
        }
    }

    sealed class Signup
    {
        public readonly Signal<string> Name = Signal("");
        public readonly Signal<string> Email = Signal("");
        public FormField NameField = null!;
        public FormField EmailField = null!;
        public int Submitted;

        public Form Form = null!;

        public Node Build(FormValidationTiming timing = FormValidationTiming.OnSubmit)
        {
            Form = new Form
            {
                Timing = timing,
                OnSubmit = _ =>
                {
                    Submitted++;
                    return ValueTask.CompletedTask;
                },
                OnReset = () =>
                {
                    Name.Value = "";
                    Email.Value = "";
                },
            };
            return Div().Child(Form.Root(Div().FlexCol().Label("Sign up"), () =>
            {
                NameField = new FormField("name") { Required = true, Validate = () => Name.Value.Length == 0 ? "Enter a name" : null };
                EmailField = new FormField("email");
                var name = NameField.Control(TextField(Name, "Name"), () => Name.Value);
                var email = EmailField.Control(TextField(Email, "Email"), () => Email.Value);
                return Div().FlexCol().Children(
                    NameField.Label(Text("Name")), name, NameField.ErrorText(Div()),
                    EmailField.Label(Text("Email")), email, EmailField.ErrorText(Div()),
                    Form.SubmitButton(Div().OnClick(_ => { }).Child(Text("Sign up"))));
            }));
        }
    }

    static FormValidationResult EmailRule(Signup app)
    {
        var result = new FormValidationResult();
        if (!app.Email.Value.Contains('@'))
        {
            result.Add("email", "Enter an email address");
        }

        return result;
    }

    [Fact]
    public void Submitting_shows_errors_focuses_the_first_and_submits_once_valid() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        var rules = new Rules(_ => EmailRule(app));
        using var registration = app.Form.AddValidator(rules);

        w.Click(w.Get(Role.Button, "Sign up"));
        app.Submitted.Should().Be(0);
        app.NameField.Error.Should().Be("Enter a name");
        app.EmailField.Error.Should().Be("Enter an email address");
        w.Focused.Should().Be(w.Get(Role.TextField, "Name").Node);
        w.Get(Role.TextField, "Name").States.Should().HaveFlag(AccessStates.Invalid);
        w.Get(Role.TextField, "Name").Node.States.Should().HaveFlag(NodeStates.Touched);
        w.Window.Accessibility().Get(Role.Form, "Sign up").Should().NotBeNull();

        w.Type("Ada");
        app.NameField.Error.Should().BeNull();
        w.Get(Role.TextField, "Name").Node.States.Should().HaveFlag(NodeStates.Dirty | NodeStates.Filled);
        w.Click(w.Get(Role.TextField, "Email")).Type("ada@example.org");
        app.EmailField.Error.Should().BeNull();
        w.Key(Key.Enter);
        app.Submitted.Should().Be(1);
    });

    [Fact]
    public void Before_a_submit_errors_wait_and_on_blur_they_show_once_a_field_is_left() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build(FormValidationTiming.OnBlur));
        using var registration = app.Form.AddValidator(new Rules(_ => EmailRule(app)));
        w.Click(w.Get(Role.TextField, "Email")).Type("ada");
        app.EmailField.Error.Should().BeNull();
        w.Click(w.Get(Role.TextField, "Name"));
        app.EmailField.Error.Should().Be("Enter an email address");
        w.Get(Role.TextField, "Email").States.Should().HaveFlag(AccessStates.Invalid);
        w.Click(w.Get(Role.TextField, "Email")).Type("@x");
        app.EmailField.Error.Should().BeNull();
    });

    [Fact]
    public void A_field_scoped_request_names_the_field_and_form_messages_stay_with_the_form() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build(FormValidationTiming.OnChange));
        var names = new List<string?>();
        using var registration = app.Form.AddValidator(new Rules(r =>
        {
            names.Add(r.FieldName);
            var result = new FormValidationResult();
            result.AddFormMessage("Service is busy", MessageSeverity.Warning);
            result.Add("nickname", "Nobody has this field");
            return result;
        }));
        w.Click(w.Get(Role.TextField, "Name")).Type("A");
        names.Should().Equal("name");
        app.Form.Messages.Should().BeEmpty();
        w.Click(w.Get(Role.Button, "Sign up"));
        names.Should().Equal("name", "name", null);
        app.Form.Messages.Select(m => m.Text).Should().Equal("Service is busy", "Nobody has this field");
        app.Form.IsValid.Should().BeFalse();
    });

    [Fact]
    public void Reset_cleans_every_field_and_puts_the_values_back() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        w.Click(w.Get(Role.TextField, "Name")).Type("Ada");
        w.Click(w.Get(Role.Button, "Sign up"));
        app.Submitted.Should().Be(1);
        app.NameField.IsDirty.Should().BeTrue();
        app.Form.Reset();
        w.Draw();
        app.Name.Value.Should().BeEmpty();
        app.NameField.IsDirty.Should().BeFalse();
        app.NameField.IsTouched.Should().BeFalse();
        app.Form.IsSubmitted.Should().BeFalse();
        w.Get(Role.TextField, "Name").Node.States.Should().NotHaveFlag(NodeStates.Invalid);
    });
}
