using Iodine.CSUI.Testing;
using Iodine.Validation;
using Iodine.Validation.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class Signup
{
    public string Name { get; set; } = "";

    public string Email { get; set; } = "";
}

[Validator]
public sealed partial class SignupValidator : Validator<Signup>
{
    static void Rules(RuleSet<Signup> r)
    {
        r.RuleFor(x => x.Name).NotEmpty();
        r.RuleFor(x => x.Email).NotEmpty().EmailAddress();
    }
}

public sealed class ValidationAdapterTests
{
    [Fact]
    public void A_model_validator_reports_each_issue_on_the_field_named_by_its_path() => TestWindow.Run(() =>
    {
        var name = Signal("");
        var email = Signal("");
        var form = new Form();
        using var w = new TestWindow(() => Div().Child(form.Root(Div().FlexCol().Label("Sign up"), () =>
        {
            var nameField = new FormField(nameof(Signup.Name));
            var emailField = new FormField(nameof(Signup.Email));
            return Div().FlexCol().Children(
                nameField.Control(TextField(name, "Name"), () => name.Value),
                emailField.Control(TextField(email, "Email"), () => email.Value),
                emailField.ErrorText(Div()),
                form.SubmitButton(Div().OnClick(_ => { }).Child(Text("Sign up"))));
        })));
        using var registration = form.ValidateWith(() => new Signup { Name = name.Value, Email = email.Value }, SignupValidator.Instance);

        w.Click(w.Get(Role.Button, "Sign up"));
        form.FieldNamed("Name")!.IsInvalid.Should().BeTrue();
        form.FieldNamed("Email")!.Error.Should().NotBeNullOrEmpty();
        w.QueryAll(Role.TextField)[1].States.Should().HaveFlag(AccessStates.Invalid);

        w.Click(w.QueryAll(Role.TextField)[0]).Type("Ada");
        form.FieldNamed("Name")!.IsInvalid.Should().BeFalse();
        w.Click(w.QueryAll(Role.TextField)[1]).Type("ada@example.org");
        form.FieldNamed("Email")!.IsInvalid.Should().BeFalse();
        form.IsValid.Should().BeTrue();
    });
}
