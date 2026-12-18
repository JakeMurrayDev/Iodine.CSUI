using Iodine.CSUI;
using Iodine.Validation;
using Iodine.Validation.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

/// <summary>The model the forms page validates.</summary>
public sealed class Account
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Gets or sets the email address.</summary>
    public string Email { get; set; } = "";

    /// <summary>Gets or sets the age.</summary>
    public int Age { get; set; }
}

/// <summary>The account's rules, generated at build time.</summary>
[Validator]
public sealed partial class AccountValidator : Validator<Account>
{
    static void Rules(RuleSet<Account> r)
    {
        r.RuleFor(x => x.Name).NotEmpty();
        r.RuleFor(x => x.Email).NotEmpty().EmailAddress();
        r.RuleFor(x => x.Age).InclusiveBetween(13, 120);
    }
}

static class FormsPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Forms",
        "A form keeps what each field holds to the person filling it in: dirty, touched, filled, and the messages its " +
        "validators report. A validation library plugs in as a validator: here Iodine.Validation's generated rules. The " +
        "dialog's buttons take the platform's order, Enter presses its default and Escape its cancel button, and Alt with " +
        "an underlined letter presses a button where the platform has access keys.",
        Signup(), Dialog(app));

    static Node Signup()
    {
        var timing = Signal(FormValidationTiming.OnSubmit);
        var submitted = Signal(0);
        return Kit.Section("Sign up", "Pick when errors show. Submitting focuses the first field in error.",
            Kit.Segmented(timing, (FormValidationTiming.OnSubmit, "On submit"), (FormValidationTiming.OnBlur, "On leaving a field"), (FormValidationTiming.OnChange, "As you type")),
            Kit.Rebuild(() => timing.Value, t =>
            {
                var name = Signal("");
                var email = Signal("");
                var age = Signal("");
                var form = new Form
                {
                    Timing = t,
                    OnSubmit = _ =>
                    {
                        submitted.Value++;
                        return ValueTask.CompletedTask;
                    },
                    OnReset = () => (name.Value, email.Value, age.Value) = ("", "", ""),
                };
                var registration = form.ValidateWith(
                    () => new Account { Name = name.Value, Email = email.Value, Age = int.TryParse(age.Value, out int a) ? a : 0 },
                    AccountValidator.Instance);
                OnCleanup(registration.Dispose);
                Node Field(string label, string path, Signal<string> value, string placeholder, bool required = true)
                {
                    var field = new FormField(path) { Required = required };
                    var control = field.Control(Kit.Field(TextField(value, placeholder)).W(280)
                        .When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger))
                        .When(NodeStates.Valid, static s => s.BorderColor(static t => t.Success)), () => value.Value);
                    return Kit.Column(
                        field.Label(Text(label).TextSm().Medium()),
                        control,
                        field.ErrorText(Div().TextXs().TextColor(static t => t.Danger)));
                }

                return form.Root(Div().FlexCol().Gap(12).Label("Sign up"), () => Kit.Column(
                    Field("Name", nameof(Account.Name), name, "Ada Lovelace"),
                    Field("Email", nameof(Account.Email), email, "ada@example.org"),
                    Field("Age", nameof(Account.Age), age, "36"),
                    Kit.Row(
                        form.SubmitButton(Kit.ButtonBox(Div()).Child(Text("Create account"))),
                        Kit.Button("Reset", form.Reset),
                        Kit.Stat("Submitted", s => s.Append(submitted.Value)))));
            }));
    }

    static Node Dialog(PlaygroundApp app)
    {
        var said = Signal("Nothing yet");
        Node Choice(string label, char key, string result) =>
            Kit.ButtonBox(Div()).OnClick(_ => said.Value = result).AccessKey(key).Children(
                Text(label),
                Text(() => app.Window.AccessKeysShown ? "(" + key + ")" : "").TextXs().TextColor(static t => t.TextMuted));
        return Kit.Section("Dialog buttons", "Save is the default button and Cancel the cancel button; their order follows the platform chosen on the Collections page.",
            Div().FlexCol().Gap(12).P(16).TextW(420).Rounded(10).Border(1).BorderColor(static t => t.Border).Children(
                Text("Save changes to “Board.txt” before closing?").Medium(),
                Rebuild(() => PlatformConventions.Current.ButtonOrder, _ => DialogButtons(
                    Choice("Save", 's', "Saved"),
                    Choice("Cancel", 'c', "Cancelled"),
                    Choice("Don't Save", 'd', "Closed without saving")).FlexWrap().Gap(8)),
                Kit.Stat("Last answer", t => t.Append(said.Value))));
    }

    static Node Rebuild<T>(Func<T> key, Func<T, Node> build) where T : notnull => Kit.Rebuild(key, build);
}
