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

    sealed class Pending : IFormValidator
    {
        public readonly List<(FormValidationRequest Request, CancellationToken Token, TaskCompletionSource<FormValidationResult> Reply)> Asked = [];

        public ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken)
        {
            var reply = new TaskCompletionSource<FormValidationResult>();
            Asked.Add((request, cancellationToken, reply));
            return new(reply.Task);
        }

        public void Answer(int index, FormValidationResult result) => Asked[index].Reply.SetResult(result);
    }

    sealed class Cooperative : IFormValidator
    {
        public readonly List<(FormValidationRequest Request, TaskCompletionSource<FormValidationResult> Reply)> Asked = [];

        public ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken)
        {
            var reply = new TaskCompletionSource<FormValidationResult>();
            cancellationToken.Register(() => reply.TrySetCanceled(cancellationToken));
            Asked.Add((request, reply));
            return new(reply.Task);
        }
    }

    sealed class Throwing(Func<FormValidationRequest, Exception?> fail) : IFormValidator
    {
        public ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken) =>
            fail(request) is { } error ? throw error : ValueTask.FromResult(FormValidationResult.None);
    }

    static FormValidationResult Errors(params string[] fields)
    {
        var result = new FormValidationResult();
        foreach (var field in fields)
        {
            if (field.Length == 0)
            {
                result.AddFormMessage("The form is wrong");
            }
            else
            {
                result.Add(field, "Wrong " + field);
            }
        }

        return result;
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

    [Fact]
    public void A_reset_during_the_submits_validation_keeps_it_from_submitting_even_if_the_validator_ignores_cancellation() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        app.Name.Value = "Ada";
        var pending = new Pending();
        using var registration = app.Form.AddValidator(pending);

        var submit = app.Form.SubmitAsync().AsTask();
        app.Form.IsSubmitting.Should().BeTrue();
        app.Form.Reset();
        pending.Asked.Single().Token.IsCancellationRequested.Should().BeTrue();
        app.Form.IsSubmitting.Should().BeFalse();

        pending.Answer(0, Errors("email"));
        submit.IsCompletedSuccessfully.Should().BeTrue();
        submit.Result.Should().BeFalse();
        app.Submitted.Should().Be(0);
        app.Form.IsSubmitted.Should().BeFalse();
        app.EmailField.Error.Should().BeNull();
    });

    [Fact]
    public void A_reset_ends_the_submit_at_once_so_the_form_submits_again_and_the_abandoned_result_counts_for_nothing() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        var pending = new Pending();
        using var registration = app.Form.AddValidator(pending);

        var abandoned = app.Form.SubmitAsync().AsTask();
        app.Form.Reset();
        app.Name.Value = "Ada";
        var second = app.Form.SubmitAsync().AsTask();
        app.Form.IsSubmitting.Should().BeTrue();
        pending.Asked.Should().HaveCount(2);

        pending.Answer(0, FormValidationResult.None);
        abandoned.Result.Should().BeFalse();
        app.Submitted.Should().Be(0);
        app.Form.IsSubmitting.Should().BeTrue();

        pending.Answer(1, FormValidationResult.None);
        second.Result.Should().BeTrue();
        app.Submitted.Should().Be(1);
        app.Form.IsSubmitting.Should().BeFalse();
    });

    [Fact]
    public void A_reset_while_the_submit_action_runs_cancels_its_token() => TestWindow.Run(() =>
    {
        CancellationToken given = default;
        var form = new Form
        {
            OnSubmit = token =>
            {
                given = token;
                var saving = new TaskCompletionSource();
                token.Register(() => saving.TrySetCanceled(token));
                return new ValueTask(saving.Task);
            },
        };
        var email = Signal("a@b");
        using var w = new TestWindow(() => Div().Child(form.Root(Div(), () =>
            new FormField("email").Control(TextField(email, "Email"), () => email.Value))));

        var submit = form.SubmitAsync().AsTask();
        given.CanBeCanceled.Should().BeTrue();
        form.IsSubmitting.Should().BeTrue();
        form.Reset();
        given.IsCancellationRequested.Should().BeTrue();
        submit.IsCompletedSuccessfully.Should().BeTrue();
        submit.Result.Should().BeFalse();
        form.IsSubmitting.Should().BeFalse();
    });

    [Fact]
    public void A_value_changed_while_the_submit_validates_is_validated_again_before_anything_is_submitted() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        app.Name.Value = "Ada";
        app.Email.Value = "ada@example.org";
        var pending = new Pending();
        using var registration = app.Form.AddValidator(pending);

        var submit = app.Form.SubmitAsync().AsTask();
        app.Email.Value = "ada";
        pending.Asked.Select(a => a.Request.FieldName).Should().Equal(null, "email");

        pending.Answer(0, FormValidationResult.None);
        app.Submitted.Should().Be(0);
        submit.IsCompleted.Should().BeFalse();
        pending.Asked.Select(a => a.Request.FieldName).Should().Equal(null, "email", null);
        pending.Asked[1].Token.IsCancellationRequested.Should().BeTrue();

        pending.Answer(1, FormValidationResult.None);
        pending.Answer(2, Errors("email"));
        submit.Result.Should().BeFalse();
        app.Submitted.Should().Be(0);
        app.EmailField.Error.Should().Be("Wrong email");
    });

    [Fact]
    public void A_submit_whose_validation_another_overtakes_uses_neither_result_alone_and_validates_again() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        app.Name.Value = "Ada";
        var pending = new Pending();
        using var registration = app.Form.AddValidator(pending);

        var submit = app.Form.SubmitAsync().AsTask();
        var check = app.Form.ValidateAsync(FormValidationTrigger.Explicit, null).AsTask();
        pending.Asked[0].Token.IsCancellationRequested.Should().BeTrue();
        pending.Answer(1, FormValidationResult.None);
        check.IsCompletedSuccessfully.Should().BeTrue();
        pending.Answer(0, Errors("email"));
        app.Submitted.Should().Be(0);
        pending.Asked.Should().HaveCount(3);

        pending.Answer(2, FormValidationResult.None);
        submit.Result.Should().BeTrue();
        app.Submitted.Should().Be(1);
    });

    [Fact]
    public void A_validator_that_gives_up_as_its_token_is_cancelled_lets_a_newer_validation_overtake_a_submit_cleanly() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        app.Name.Value = "Ada";
        var cooperative = new Cooperative();
        using var registration = app.Form.AddValidator(cooperative);

        var submit = app.Form.SubmitAsync().AsTask();
        var check = app.Form.ValidateAsync(FormValidationTrigger.Explicit, null).AsTask();
        check.IsCompletedSuccessfully.Should().BeTrue();
        cooperative.Asked.Where(a => !a.Reply.Task.IsCompleted).Should().ContainSingle();
        app.Submitted.Should().Be(0);

        cooperative.Asked.Single(a => !a.Reply.Task.IsCompleted).Reply.SetResult(FormValidationResult.None);
        submit.Result.Should().BeTrue();
        app.Submitted.Should().Be(1);
        app.Form.IsSubmitting.Should().BeFalse();
    });

    [Fact]
    public void A_late_field_result_never_replaces_a_newer_one() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        var pending = new Pending();
        using var registration = app.Form.AddValidator(pending);

        var older = app.Form.ValidateAsync(FormValidationTrigger.Change, "email").AsTask();
        var newer = app.Form.ValidateAsync(FormValidationTrigger.Change, "email").AsTask();
        pending.Asked[0].Token.IsCancellationRequested.Should().BeTrue();
        pending.Asked[1].Token.IsCancellationRequested.Should().BeFalse();

        pending.Answer(1, FormValidationResult.None);
        newer.IsCompletedSuccessfully.Should().BeTrue();
        app.EmailField.Error.Should().BeNull();

        pending.Answer(0, Errors("email"));
        older.IsCompletedSuccessfully.Should().BeTrue();
        app.EmailField.Error.Should().BeNull();
        app.Form.IsValid.Should().BeTrue();
    });

    [Fact]
    public void A_field_result_and_a_whole_form_result_land_in_the_order_they_were_asked_whichever_answers_first() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        app.Name.Value = "Ada";
        var pending = new Pending();
        using var registration = app.Form.AddValidator(pending);

        _ = app.Form.ValidateAsync(FormValidationTrigger.Explicit, null);
        _ = app.Form.ValidateAsync(FormValidationTrigger.Change, "email");
        pending.Answer(1, FormValidationResult.None);
        pending.Answer(0, Errors("email", "name", ""));
        app.EmailField.Error.Should().BeNull();
        app.NameField.Error.Should().Be("Wrong name");
        app.Form.Messages.Select(m => m.Text).Should().Equal("The form is wrong");

        _ = app.Form.ValidateAsync(FormValidationTrigger.Change, "email");
        _ = app.Form.ValidateAsync(FormValidationTrigger.Explicit, null);
        pending.Asked[2].Token.IsCancellationRequested.Should().BeTrue();
        pending.Answer(3, FormValidationResult.None);
        app.NameField.Error.Should().BeNull();
        app.Form.Messages.Should().BeEmpty();
        pending.Answer(2, Errors("email"));
        app.EmailField.Error.Should().BeNull();
        app.Form.IsValid.Should().BeTrue();
    });

    [Fact]
    public void A_reset_drops_every_result_under_way() => TestWindow.Run(() =>
    {
        var app = new Signup();
        using var w = new TestWindow(() => app.Build());
        var pending = new Pending();
        using var registration = app.Form.AddValidator(pending);

        _ = app.Form.ValidateAsync(FormValidationTrigger.Change, "email");
        _ = app.Form.ValidateAsync(FormValidationTrigger.Explicit, null);
        _ = app.Form.ValidateAsync(FormValidationTrigger.Change, "name");
        app.Form.Reset();
        pending.Asked.Should().AllSatisfy(static a => a.Token.IsCancellationRequested.Should().BeTrue());
        pending.Answer(0, Errors("email"));
        pending.Answer(1, Errors("email", "name", ""));
        pending.Answer(2, Errors("name"));
        app.Form.IsValid.Should().BeTrue();
        app.Form.Messages.Should().BeEmpty();
        app.EmailField.Messages.Should().BeEmpty();
    });

    [Fact]
    public void A_field_built_again_under_the_same_name_never_takes_the_result_asked_for_the_one_before() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        var email = Signal("");
        var made = new List<FormField>();
        var form = new Form();
        using var w = new TestWindow(() => Div().Child(form.Root(Div(), () => Div().Show(() => shown.Value, () =>
        {
            var field = new FormField("email");
            made.Add(field);
            return field.Control(TextField(email, "Email"), () => email.Value);
        }))));
        var pending = new Pending();
        using var registration = form.AddValidator(pending);

        _ = form.ValidateAsync(FormValidationTrigger.Change, "email");
        shown.Value = false;
        w.Draw();
        pending.Asked[0].Token.IsCancellationRequested.Should().BeTrue();
        shown.Value = true;
        w.Draw();
        made.Should().HaveCount(2);
        form.FieldNamed("email").Should().BeSameAs(made[1]);

        pending.Answer(0, Errors("email"));
        made[1].Error.Should().BeNull();
        form.IsValid.Should().BeTrue();
    });

    [Fact]
    public void A_validator_that_throws_as_a_field_changes_goes_to_the_error_boundary_around_the_field() => TestWindow.Run(() =>
    {
        Exception? caught = null;
        var email = Signal("");
        var form = new Form { Timing = FormValidationTiming.OnChange };
        using var w = new TestWindow(() => Div().ErrorBoundary(
            () => form.Root(Div(), () => new FormField("email").Control(TextField(email, "Email"), () => email.Value)),
            (error, _) =>
            {
                caught = error;
                return Text("failed");
            }));
        using var registration = form.AddValidator(new Throwing(r => r.FieldName == "email" ? new InvalidOperationException("validator broke") : null));

        email.Value = "a";
        w.Draw();
        caught.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be("validator broke");
    });

    [Fact]
    public void A_submit_action_that_throws_from_the_submit_button_goes_to_the_error_boundary_and_ends_the_submit() => TestWindow.Run(() =>
    {
        Exception? caught = null;
        int calls = 0;
        var saving = new TaskCompletionSource();
        var form = new Form
        {
            OnSubmit = _ =>
            {
                calls++;
                return new ValueTask(saving.Task);
            },
        };
        var email = Signal("a@b");
        using var w = new TestWindow(() => Div().ErrorBoundary(
            () => form.Root(Div(), () => Div().Children(
                new FormField("email").Control(TextField(email, "Email"), () => email.Value),
                form.SubmitButton(Div().OnClick(_ => { }).Child(Text("Save"))))),
            (error, _) =>
            {
                caught = error;
                return Text("failed");
            }));

        w.Click(w.Get(Role.Button, "Save"));
        calls.Should().Be(1);
        form.IsSubmitting.Should().BeTrue();
        saving.SetException(new InvalidOperationException("save failed"));
        w.Draw();
        caught.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be("save failed");
        form.IsSubmitting.Should().BeFalse();
    });
}
