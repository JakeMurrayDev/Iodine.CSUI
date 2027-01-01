using System.Collections.Immutable;
using System.Runtime.ExceptionServices;

namespace Iodine.CSUI;

/// <summary>Specifies what asked for a validation.</summary>
public enum FormValidationTrigger : byte
{
    /// <summary>Specifies that a field's value changed.</summary>
    Change,

    /// <summary>Specifies that focus left a field.</summary>
    Blur,

    /// <summary>Specifies that the form is being submitted.</summary>
    Submit,

    /// <summary>Specifies that code asked.</summary>
    Explicit,
}

/// <summary>Specifies when a form shows what its validators report.</summary>
public enum FormValidationTiming : byte
{
    /// <summary>Specifies that fields are validated when the form is submitted, and as they change from then on.</summary>
    OnSubmit,

    /// <summary>Specifies that a field is validated when focus leaves it, and as it changes once it has been left.</summary>
    OnBlur,

    /// <summary>Specifies that a field is validated each time it changes.</summary>
    OnChange,
}

/// <summary>Specifies how much a message counts against a field.</summary>
public enum MessageSeverity : byte
{
    /// <summary>Specifies a message that makes the field invalid and keeps the form from being submitted.</summary>
    Error,

    /// <summary>Specifies a message shown with the field that doesn't keep the form from being submitted.</summary>
    Warning,
}

/// <summary>
/// Represents a validator a form asks for its verdict: on submit, and for one field as the form's timing says. A
/// validation library plugs into a form by implementing it and adding itself with
/// <see cref="IFormValidationHost.AddValidator"/>.
/// </summary>
public interface IFormValidator
{
    /// <summary>Validates the form, or one field of it.</summary>
    /// <param name="request">What is asked.</param>
    /// <param name="cancellationToken">Canceled when a newer validation replaces this one.</param>
    /// <returns>The messages found.</returns>
    ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken);
}

/// <summary>Represents what a validator plugs into: a form.</summary>
public interface IFormValidationHost
{
    /// <summary>Adds a validator the form asks from now on.</summary>
    /// <param name="validator">The validator.</param>
    /// <returns>A registration whose disposal removes it.</returns>
    IDisposable AddValidator(IFormValidator validator);
}

/// <summary>Represents one validation a form asks of its validators.</summary>
public sealed class FormValidationRequest
{
    internal FormValidationRequest(FormValidationTrigger trigger, string? fieldName)
    {
        Trigger = trigger;
        FieldName = fieldName;
    }

    /// <summary>Gets what asked for the validation.</summary>
    /// <value>The trigger: a change, focus leaving, a submit or code.</value>
    public FormValidationTrigger Trigger { get; }

    /// <summary>Gets the name of the one field asked about.</summary>
    /// <value>The field's name, or <see langword="null"/> when the whole form is asked about.</value>
    public string? FieldName { get; }

    /// <summary>Gets a value indicating whether one field is asked about.</summary>
    /// <value><see langword="true"/> if the request is for one field; otherwise, <see langword="false"/>.</value>
    public bool IsFieldScoped => FieldName is not null;
}

/// <summary>
/// Represents the messages a validator found, each for a field by name or for the form as a whole. A result for one
/// field replaces the messages that validator reported for that field before; a result for the form replaces all of
/// them.
/// </summary>
public sealed class FormValidationResult
{
    List<FormMessage>? _messages;

    /// <summary>Initializes a new instance of the <see cref="FormValidationResult"/> class.</summary>
    /// <remarks>The result starts with no messages.</remarks>
    public FormValidationResult()
    {
    }

    /// <summary>Gets an empty result.</summary>
    /// <value>A new result with no messages.</value>
    public static FormValidationResult None => new();

    internal IReadOnlyList<FormMessage> Messages => _messages is null ? [] : _messages;

    /// <summary>Adds a message for a field.</summary>
    /// <param name="fieldName">The field's name, as the form knows it.</param>
    /// <param name="message">The text shown with the field.</param>
    /// <param name="severity">How much it counts.</param>
    /// <exception cref="ArgumentException"><paramref name="fieldName"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="fieldName"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    public void Add(string fieldName, string message, MessageSeverity severity = MessageSeverity.Error)
    {
        ArgumentException.ThrowIfNullOrEmpty(fieldName);
        ArgumentNullException.ThrowIfNull(message);
        (_messages ??= []).Add(new FormMessage(fieldName, message, severity));
    }

    /// <summary>Adds a message for the form as a whole.</summary>
    /// <param name="message">The text.</param>
    /// <param name="severity">How much it counts.</param>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public void AddFormMessage(string message, MessageSeverity severity = MessageSeverity.Error)
    {
        ArgumentNullException.ThrowIfNull(message);
        (_messages ??= []).Add(new FormMessage(null, message, severity));
    }
}

/// <summary>Represents a message a validator reported.</summary>
/// <param name="FieldName">The name of the field the message is for, or <see langword="null"/> for the form as a whole.</param>
/// <param name="Text">The text shown.</param>
/// <param name="Severity">How much the message counts against its field.</param>
public readonly record struct FormMessage(string? FieldName, string Text, MessageSeverity Severity);

/// <summary>Represents one thing that keeps a form from being submitted, as a summary of them lists it.</summary>
/// <param name="Field">The field to put right, or <see langword="null"/> for an error of the form as a whole.</param>
/// <param name="Text">The error's text, the same the field shows.</param>
public readonly record struct FormError(FormField? Field, string Text);

/// <summary>Specifies where focus goes when a form is submitted and something reports an error.</summary>
public enum FormErrorFocus : byte
{
    /// <summary>Specifies the error summary, or the first invalid field when the form shows no summary.</summary>
    Summary,

    /// <summary>Specifies the first invalid field, even when the form shows a summary.</summary>
    FirstInvalid,
}

/// <summary>
/// Represents a form: its fields by name, what they hold to the person filling them in (dirty, touched, filled), what
/// its validators report, and submitting and resetting it.
/// </summary>
/// <remarks>
/// A form holds no values: the app's controls and model do. A validation library is added as a validator; a field's
/// own check is <see cref="FormField.Validate"/>.
/// </remarks>
public sealed class Form : IFormValidationHost
{
    static readonly Context<Form?> Scope = new(null);
    readonly List<IFormValidator> _validators = [];
    readonly Dictionary<string, FormField> _fields = new(StringComparer.Ordinal);
    readonly Signal<ImmutableArray<FormMessage>> _formMessages = new(ImmutableArray<FormMessage>.Empty);
    readonly Signal<bool> _submitting = new(false);
    readonly Signal<bool> _submitted = new(false);
    readonly Signal<int> _membership = new(0);
    CancellationTokenSource? _whole, _submit;
    Popup? _dialog;
    Node _root, _summary, _summaryTitle;
    Owner _owner;
    bool _callingSubmit, _refused;
    int _sequence, _wholeLatest, _edits, _closings;

    /// <summary>Initializes a new instance of the <see cref="Form"/> class.</summary>
    /// <remarks>The form starts with no fields and no validators.</remarks>
    public Form()
    {
    }

    /// <summary>Gets the form being built around the code that reads it.</summary>
    /// <value>The nearest form provided above, or <see langword="null"/> outside one.</value>
    public static Form? Current => Scope.Value;

    /// <summary>Gets or initializes when what validators report shows.</summary>
    /// <value>The validation timing; <see cref="FormValidationTiming.OnSubmit"/> by default.</value>
    public FormValidationTiming Timing { get; init; } = FormValidationTiming.OnSubmit;

    /// <summary>Gets or initializes where focus goes when a submit finds an error.</summary>
    /// <value>Where focus goes; <see cref="FormErrorFocus.Summary"/> by default.</value>
    public FormErrorFocus ErrorFocus { get; init; } = FormErrorFocus.Summary;

    /// <summary>Gets or initializes what submitting does once nothing reports an error.</summary>
    /// <value>The submit action, or <see langword="null"/> for none.</value>
    /// <remarks>Where it can be refused, as by a server, it calls <see cref="Report"/> with what was wrong.</remarks>
    public Func<CancellationToken, ValueTask>? OnSubmit { get; init; }

    /// <summary>Gets or initializes what resetting does after the fields are clean again.</summary>
    /// <value>The action that puts the app's values back, or <see langword="null"/> for none.</value>
    public Action? OnReset { get; init; }

    /// <summary>Gets the messages for the form as a whole, and those for names no field has.</summary>
    /// <value>The form's own messages, read as a signal.</value>
    public ImmutableArray<FormMessage> Messages => _formMessages.Value;

    /// <summary>Gets a value indicating whether a submit is running.</summary>
    /// <value><see langword="true"/> if a submit is running; otherwise, <see langword="false"/>.</value>
    public bool IsSubmitting => _submitting.Value;

    /// <summary>Gets a value indicating whether the form has been submitted since it was made or last reset.</summary>
    /// <value><see langword="true"/> if the form has been submitted; otherwise, <see langword="false"/>.</value>
    public bool IsSubmitted => _submitted.Value;

    /// <summary>Gets a value indicating whether no field and no form message reports an error.</summary>
    /// <value><see langword="true"/> if nothing reports an error; otherwise, <see langword="false"/>.</value>
    public bool IsValid
    {
        get
        {
            _ = _membership.Value;
            foreach (var m in _formMessages.Value)
            {
                if (m.Severity == MessageSeverity.Error)
                {
                    return false;
                }
            }

            foreach (var f in _fields.Values)
            {
                if (f.IsInvalid)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Gets what is wrong with the form now: its own errors, then each field's first in the order the fields have on the page.</summary>
    /// <value>The errors, read as a signal. A field's is the one its <see cref="FormField.ErrorText"/> shows.</value>
    public ImmutableArray<FormError> Errors => ErrorsWithin(null);

    internal ImmutableArray<FormError> ErrorsWithin(FormGroup? group)
    {
        _ = _membership.Value;
        ImmutableArray<FormError>.Builder? errors = null;
        if (group is null)
        {
            foreach (var m in _formMessages.Value)
            {
                var error = new FormError(null, m.Text);
                if (m.Severity == MessageSeverity.Error && errors?.Contains(error) != true)
                {
                    (errors ??= ImmutableArray.CreateBuilder<FormError>()).Add(error);
                }
            }
        }

        List<FormField>? invalid = null;
        foreach (var field in _fields.Values)
        {
            if (field.Error is not null && (group is null || group.Holds(field)))
            {
                (invalid ??= []).Add(field);
            }
        }

        if (invalid is not null)
        {
            SortByPage(invalid);
            errors ??= ImmutableArray.CreateBuilder<FormError>(invalid.Count);
            foreach (var field in invalid)
            {
                errors.Add(new FormError(field, field.Error!));
            }
        }

        return errors is null ? ImmutableArray<FormError>.Empty : errors.ToImmutable();
    }

    /// <summary>Put fields in the order their controls have in the tree, those with none last.</summary>
    static void SortByPage(List<FormField> fields)
    {
        for (int i = 1; i < fields.Count; i++)
        {
            var field = fields[i];
            int at = i;
            for (; at > 0 && Before(field.ControlNode, fields[at - 1].ControlNode); at--)
            {
                fields[at] = fields[at - 1];
            }

            fields[at] = field;
        }

        static bool Before(Node a, Node b) => a.IsAlive && (!b.IsAlive || a.Store.Precedes(a.Id, b.Id));
    }

    /// <summary>Returns a field of the form.</summary>
    /// <param name="name">The field's name.</param>
    /// <returns>The field, or <see langword="null"/> when there is none.</returns>
    public FormField? FieldNamed(string name) => _fields.GetValueOrDefault(name);

    /// <summary>Makes a node the form: it takes the form role and becomes the scope the fields built inside it join.</summary>
    /// <param name="node">The node.</param>
    /// <param name="content">Builds what the form holds, inside its scope.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// A form that shows no <see cref="SubmitButton"/>, but exactly one text field of one line, submits itself on Enter in that
    /// field, unless the popup, dialog or window around it has a <see cref="Node.DefaultButton"/>. With two such fields or more it
    /// doesn't, as Enter in the first would submit what isn't filled in yet.
    /// </remarks>
    public Node Root(Node node, Func<Node> content)
    {
        _owner = Graph.Current.CurrentOwnerHandle;
        _dialog = Popup.OverWindowAround;
        _dialog?.Hold(this);
        _root = node;
        node.Role(Role.Form);
        node.Store.HoldForm(node, this);
        return node.Child(UI.Provide(Scope, this, content));
    }

    /// <summary>Makes a node the form's submit button: Enter in the form presses it, and pressing it submits.</summary>
    /// <param name="node">The node.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// <para>Enter presses it while focus is in its form and nothing that has focus takes Enter, so several forms in a window
    /// each answer their own. In a modal dialog it answers from anywhere in the dialog, where no <see cref="Node.DefaultButton"/>
    /// does. While it is disabled, Enter in its form does nothing. Call <see cref="Node.DefaultButton"/> on it as well to have
    /// it answer for its whole window.</para>
    /// <para>An error the submit ends with goes to the nearest error boundary around the button.</para>
    /// </remarks>
    public Node SubmitButton(Node node)
    {
        var owner = Graph.Current.CurrentOwnerHandle;
        node.Store.SetSubmit(node, this);
        return node.OnClick(_ => Observe(SubmitAsync(), owner));
    }

    /// <summary>Submits the form as its submit button does, for a control that submits it by itself.</summary>
    /// <remarks>
    /// A one-time-code field that submits once its last slot fills calls it, say. It runs <see cref="SubmitAsync"/>
    /// without waiting for it; an error the submit ends with goes to the nearest error boundary around the form.
    /// </remarks>
    public void RequestSubmit() => Observe(SubmitAsync(), _owner.Equals(default) ? Graph.Current.CurrentOwnerHandle : _owner);

    /// <summary>Makes a node the form's error summary: hidden until a submit finds an error, and while there is none.</summary>
    /// <param name="node">The node, which holds a title and a list of <see cref="Errors"/>.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// <para>A failed submit moves focus to it, so that a person hears and sees how much there is to put right before going
    /// to a field; <see cref="ErrorFocus"/> keeps focus on the fields instead. Tab doesn't stop at it.</para>
    /// <para>It is a group to assistive technology, named by its <see cref="ErrorSummaryTitle"/>, and follows the fields as
    /// they are put right. Set apart from what scrolls, it takes no room from the field being edited.</para>
    /// </remarks>
    public Node ErrorSummary(Node node)
    {
        _summary = node;
        NameSummary();
        return node.Role(Role.Group).Focusable().TabStop(false).PartHidden(() => !_submitted.Value || Errors.IsEmpty);
    }

    /// <summary>Makes a node the title of the form's error summary, naming it.</summary>
    /// <param name="node">The title.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node ErrorSummaryTitle(Node node)
    {
        _summaryTitle = node;
        NameSummary();
        return node;
    }

    void NameSummary()
    {
        if (_summary.IsAlive && _summaryTitle.IsAlive)
        {
            _summary.LabelledBy(_summaryTitle);
        }
    }

    /// <summary>Makes a node the link from an error to the field it is about: pressing it, or Enter, focuses the field.</summary>
    /// <param name="node">The node, which holds the error's text.</param>
    /// <param name="error">The error, from <see cref="Errors"/>.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>An error of the form as a whole has no field to go to, so its node is left as it is.</remarks>
    public Node ErrorLink(Node node, FormError error) =>
        error.Field is { } field ? node.Role(Role.Link).OnClick(_ => field.Focus()) : node;

    /// <inheritdoc />
    public IDisposable AddValidator(IFormValidator validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        _validators.Add(validator);
        return new Registration(this, validator);
    }

    /// <summary>Submits the form, running <see cref="OnSubmit"/> once no validator reports an error.</summary>
    /// <remarks>
    /// <para>Every field is touched, and every validator is asked about the whole form. When an error is reported, focus
    /// moves to the error summary or the first invalid field on the page, as <see cref="ErrorFocus"/> says. A call while a submit is running does nothing and returns
    /// <see langword="false"/>.</para>
    /// <para>A field that commits its text (<see cref="UI.Commits"/>) hands over its draft first, so that what is submitted is what
    /// the form shows, whatever asked for it. Only a word an input method is in the middle of is left to it.</para>
    /// <para>The form is submitted only on a validation of what it holds now: when a field's value changes while the
    /// validators are asked, or another validation of the whole form overtakes the submit's, they are asked again.
    /// <see cref="Reset"/> ends the submit at once, even when a validator ignores its token, and nothing is submitted;
    /// once <see cref="OnSubmit"/> runs, a reset cancels the token it was given.</para>
    /// </remarks>
    /// <returns><see langword="true"/> if the form was valid and submitted; otherwise, <see langword="false"/>.</returns>
    public async ValueTask<bool> SubmitAsync()
    {
        int closings = _closings;
        bool submitted = await Submit();
        if (submitted && closings == _closings)
        {
            _dialog?.Submitted(this);
        }

        return submitted;
    }

    /// <summary>
    /// The dialog the form is in closes, so a submit that runs doesn't close it again. One the person puts an end to that
    /// way is cancelled as <see cref="Reset"/> cancels it, with the fields left as they are.
    /// </summary>
    internal void DialogCloses(bool stop)
    {
        _closings++;
        if (!stop || _submit is not { } submit)
        {
            return;
        }

        var stale = Supersede(++_sequence);
        if (!_callingSubmit)
        {
            _submit = null;
            _submitting.Value = false;
        }

        submit.Cancel();
        Cancel(stale);
    }

    async ValueTask<bool> Submit()
    {
        if (_submitting.Value)
        {
            return false;
        }

        var source = new CancellationTokenSource();
        _submit = source;
        using (Reactive.BatchScope())
        {
            _submitted.Value = true;
            foreach (var field in _fields.Values)
            {
                field.Touch();
            }

            _submitting.Value = true;
        }

        try
        {
            while (true)
            {
                FinishDrafts();
                int edits = _edits;
                var (current, errors) = await Run(FormValidationTrigger.Submit, null);
                if (source.IsCancellationRequested)
                {
                    return false;
                }

                if (!current || edits != _edits)
                {
                    continue;
                }

                if (errors || !IsValid)
                {
                    FocusErrors();
                    return false;
                }

                if (!FinishDrafts())
                {
                    break;
                }
            }

            if (OnSubmit is { } submit)
            {
                _callingSubmit = true;
                _refused = false;
                try
                {
                    await submit(source.Token);
                }
                catch (OperationCanceledException) when (source.IsCancellationRequested)
                {
                    return false;
                }
                finally
                {
                    _callingSubmit = false;
                }

                if (_refused && !source.IsCancellationRequested)
                {
                    FocusErrors();
                    return false;
                }
            }

            return true;
        }
        finally
        {
            if (ReferenceEquals(_submit, source))
            {
                _submit = null;
                _submitting.Value = false;
            }

            source.Dispose();
        }
    }

    /// <summary>
    /// Has the fields that commit hand over their drafts, as what the form holds is what it shows. One that is refused stays, for
    /// its error to be found; if the validators no longer find it, it is handed over then. Returns whether one was.
    /// </summary>
    bool FinishDrafts()
    {
        using var _ = Reactive.BatchScope();
        return _root.IsAlive && _root.Store.FinishDrafts(this);
    }

    /// <summary>Shows what something other than a validator found, such as a server that was sent the form.</summary>
    /// <param name="result">What was found. It takes the place of every message shown before, but not of the fields' own checks.</param>
    /// <remarks>
    /// <para>A field's messages stay until the field changes, and the form's until it is submitted again, which asks
    /// <see cref="OnSubmit"/> again.</para>
    /// <para>Called by <see cref="OnSubmit"/> with an error, it makes the submit one that failed: focus goes to what is
    /// wrong, and <see cref="SubmitAsync"/> returns <see langword="false"/>. Once a reset has cancelled that submit, it
    /// does nothing.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
    public void Report(FormValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (_callingSubmit && _submit is { IsCancellationRequested: true })
        {
            return;
        }

        int sequence = ++_sequence;
        Cancel(Supersede(sequence));
        List<FormMessage> found = [.. result.Messages];
        Apply(sequence, null, found);
        _refused |= _callingSubmit && HasError(found);
    }

    /// <summary>Makes every field clean and untouched, clears every message, and runs <see cref="OnReset"/>.</summary>
    /// <remarks>
    /// Every validation under way is cancelled and its result dropped. A submit still validating ends at once without
    /// submitting; one whose <see cref="OnSubmit"/> runs has its token cancelled.
    /// </remarks>
    public void Reset()
    {
        var submit = _submit;
        bool abandoned = submit is not null && !_callingSubmit;
        if (abandoned)
        {
            _submit = null;
        }

        var stale = Supersede(++_sequence);
        submit?.Cancel();
        Cancel(stale);
        using (Reactive.BatchScope())
        {
            if (abandoned)
            {
                _submitting.Value = false;
            }

            _submitted.Value = false;
            _formMessages.Value = ImmutableArray<FormMessage>.Empty;
            foreach (var field in _fields.Values)
            {
                field.Clean();
            }

            OnReset?.Invoke();
            foreach (var field in _fields.Values)
            {
                field.Rebase();
            }
        }
    }

    /// <summary>Asks every validator about the whole form, or about one field.</summary>
    /// <remarks>
    /// Results land in the order validations were asked for, whichever answers first. A validation of the whole form
    /// cancels the one before it and the field validations under way, and a field's cancels the field's before it; the
    /// result of a cancelled one is dropped, even when its validator ignores the token. A field's newer result is kept
    /// over an older validation of the whole form, and a reset drops them all. A field validation is not asked for a
    /// name no field of the form has.
    /// </remarks>
    /// <param name="trigger">What asks.</param>
    /// <param name="fieldName">The field, or <see langword="null"/> for the whole form.</param>
    /// <returns>A task that ends once every validator has answered, or the validation has been overtaken.</returns>
    public async ValueTask ValidateAsync(FormValidationTrigger trigger, string? fieldName) => await Run(trigger, fieldName);

    async ValueTask<(bool Current, bool Errors)> Run(FormValidationTrigger trigger, string? fieldName)
    {
        int sequence = ++_sequence;
        FormField? field = null;
        var source = _validators.Count > 0 ? new CancellationTokenSource() : null;
        if (fieldName is null)
        {
            var stale = Supersede(sequence);
            _whole = source;
            Cancel(stale);
        }
        else if (_fields.TryGetValue(fieldName, out field))
        {
            field.Begin(sequence, source, out var before);
            before?.Cancel();
        }
        else
        {
            return (false, false);
        }

        List<FormMessage>? found = null;
        try
        {
            if (!IsCurrent(sequence, field))
            {
                return (false, false);
            }

            if (source is null)
            {
                Apply(sequence, field, null);
                return (true, false);
            }

            var request = new FormValidationRequest(trigger, fieldName);
            var token = source.Token;
            foreach (var validator in _validators.ToArray())
            {
                FormValidationResult result;
                try
                {
                    result = await validator.ValidateAsync(request, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    return (false, false);
                }

                if (!IsCurrent(sequence, field))
                {
                    return (false, false);
                }

                if (result.Messages.Count > 0)
                {
                    (found ??= []).AddRange(result.Messages);
                }
            }
        }
        finally
        {
            if (field is null)
            {
                if (ReferenceEquals(_whole, source))
                {
                    _whole = null;
                }
            }
            else
            {
                field.End(source);
            }
        }

        Apply(sequence, field, found);
        return (true, HasError(found));
    }

    bool IsCurrent(int sequence, FormField? field) => field is null
        ? _wholeLatest == sequence
        : field.Latest == sequence && _fields.TryGetValue(field.Name, out var held) && ReferenceEquals(held, field);

    /// <summary>
    /// Mark every validation asked for before <paramref name="sequence"/>, the whole form's and each field's, as
    /// overtaken, and return their tokens' sources to cancel once the form's own state is settled: a cancellation can
    /// run a validator's code, which may ask for a validation of its own.
    /// </summary>
    List<CancellationTokenSource>? Supersede(int sequence)
    {
        List<CancellationTokenSource>? stale = null;
        if (sequence > _wholeLatest)
        {
            _wholeLatest = sequence;
            if (_whole is { } whole)
            {
                _whole = null;
                (stale ??= []).Add(whole);
            }
        }

        foreach (var field in _fields.Values)
        {
            if (field.Supersede(sequence) is { } pending)
            {
                (stale ??= []).Add(pending);
            }
        }

        return stale;
    }

    static void Cancel(List<CancellationTokenSource>? stale)
    {
        if (stale is null)
        {
            return;
        }

        foreach (var source in stale)
        {
            source.Cancel();
        }
    }

    static bool HasError(List<FormMessage>? found)
    {
        if (found is not null)
        {
            foreach (var m in found)
            {
                if (m.Severity == MessageSeverity.Error)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Watch work a handler started without waiting for it: what it ends with goes to the error boundary above <paramref name="owner"/>.</summary>
    internal static void Observe(ValueTask task, Owner owner)
    {
        if (task.IsCompletedSuccessfully)
        {
            task.GetAwaiter().GetResult();
            return;
        }

        _ = Watch(task.AsTask(), owner);
    }

    internal static void Observe(ValueTask<bool> task, Owner owner)
    {
        if (task.IsCompletedSuccessfully)
        {
            task.GetAwaiter().GetResult();
            return;
        }

        _ = Watch(task.AsTask(), owner);
    }

    static async Task Watch(Task task, Owner owner)
    {
        try
        {
            await task;
        }
        catch (Exception error)
        {
            if (!Graph.Current.TryRouteError(owner, error))
            {
                var held = ExceptionDispatchInfo.Capture(error);
                Dispatcher.Current.Post(held.Throw);
            }
        }
    }

    internal void Edited() => _edits++;

    internal void Join(FormField field)
    {
        _fields[field.Name] = field;
        MembersChanged();
    }

    void MembersChanged() => _membership.Value = _membership.Peek() + 1;

    internal void Leave(FormField field)
    {
        if (_fields.TryGetValue(field.Name, out var held) && ReferenceEquals(held, field))
        {
            _fields.Remove(field.Name);
            MembersChanged();
        }
    }

    internal bool ValidatesOn(FormValidationTrigger trigger, FormField field) => Timing switch
    {
        FormValidationTiming.OnChange => trigger is FormValidationTrigger.Change or FormValidationTrigger.Blur,
        FormValidationTiming.OnBlur => trigger == FormValidationTrigger.Blur || (trigger == FormValidationTrigger.Change && field.IsTouched),
        _ => trigger == FormValidationTrigger.Change && _submitted.Value,
    };

    void Apply(int sequence, FormField? field, List<FormMessage>? found)
    {
        using (Reactive.BatchScope())
        {
            if (field is not null)
            {
                field.SetMessages(found, reported: true);
                return;
            }

            var rest = ImmutableArray.CreateBuilder<FormMessage>();
            if (found is not null)
            {
                foreach (var m in found)
                {
                    if (m.FieldName is null || !_fields.ContainsKey(m.FieldName))
                    {
                        rest.Add(m);
                    }
                }
            }

            _formMessages.Value = rest.Count == 0 ? ImmutableArray<FormMessage>.Empty : rest.ToImmutable();
            foreach (var f in _fields.Values)
            {
                f.SetMessages(found, reported: f.Latest <= sequence);
            }
        }
    }

    void FocusErrors()
    {
        if (ErrorFocus == FormErrorFocus.Summary && _summary.IsAlive && _summary.Store.IsShown(_summary.Parent.Id))
        {
            _summary.Focus();
            _summary.ScrollIntoView();
            foreach (var field in _fields.Values)
            {
                field.LeaveUnsaid();
            }

            return;
        }

        foreach (var error in Errors)
        {
            if (error.Field?.Focus() == true)
            {
                return;
            }
        }
    }

    sealed class Registration(Form form, IFormValidator validator) : IDisposable
    {
        public void Dispose() => form._validators.Remove(validator);
    }
}

/// <summary>
/// Represents one field of a <see cref="Form"/>: its name, its control, its label, description and error nodes, what it
/// holds to the person (dirty, touched, filled) and the messages reported for it.
/// </summary>
/// <remarks>What the field holds is kept both as node states on its control and as signals its properties read.</remarks>
public sealed class FormField
{
    readonly Form? _form;
    readonly Signal<bool> _dirty = new(false);
    readonly Signal<bool> _touched = new(false);
    readonly Signal<bool> _filled = new(false);
    readonly Signal<ImmutableArray<FormMessage>> _messages = new(ImmutableArray<FormMessage>.Empty);
    readonly Signal<int> _checks = new(0);
    readonly Memo<string?> _own;
    readonly Owner _owner;
    readonly FormGroup? _group;
    Node _label, _description, _error, _said;
    string? _readElsewhere;
    Action? _rebase;
    Effect _follows;
    bool _within, _outdated;
    CancellationTokenSource? _pending;

    /// <summary>Initializes a new instance of the <see cref="FormField"/> class.</summary>
    /// <remarks>
    /// The field joins the form being built around it (<see cref="Form.Current"/>) and the group
    /// (<see cref="FormGroup.Current"/>), and leaves them when its owner is disposed.
    /// </remarks>
    /// <param name="name">The field's name, as validators report messages for it.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public FormField(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
        _form = Form.Current;
        _group = FormGroup.Current;
        _owner = Graph.Current.CurrentOwnerHandle;
        _own = Reactive.Memo(() => _checks.Value == 0 ? null : Validate?.Invoke());
        _form?.Join(this);
        UI.OnCleanup(Leave);
    }

    /// <summary>Gets the field's name.</summary>
    /// <value>The name validators report messages for.</value>
    public string Name { get; }

    /// <summary>Gets or initializes the field's own check of its value.</summary>
    /// <value>
    /// A function that returns an error's text, or <see langword="null"/> when the value is valid; or
    /// <see langword="null"/> for no check of its own.
    /// </value>
    /// <remarks>
    /// The form's timing says when it first runs. From then on it runs again when a signal it reads changes, so a check
    /// that reads another field follows that field too, until the form is reset.
    /// </remarks>
    public Func<string?>? Validate { get; init; }

    /// <summary>Gets or initializes a value indicating whether the field must be filled in.</summary>
    /// <remarks>It is said to assistive technology and held as <see cref="NodeStates.Required"/> on the control.</remarks>
    /// <value><see langword="true"/> if the field must be filled in; otherwise, <see langword="false"/>.</value>
    public bool Required { get; init; }

    /// <summary>Gets a value indicating whether the value differs from what it was at first.</summary>
    /// <value><see langword="true"/> if the value has changed; otherwise, <see langword="false"/>.</value>
    public bool IsDirty => _dirty.Value;

    /// <summary>Gets a value indicating whether focus has left the field, or the form was submitted.</summary>
    /// <value><see langword="true"/> if the field has been touched; otherwise, <see langword="false"/>.</value>
    public bool IsTouched => _touched.Value;

    /// <summary>Gets a value indicating whether the field holds a value.</summary>
    /// <value><see langword="true"/> if the field holds a value; otherwise, <see langword="false"/>.</value>
    public bool IsFilled => _filled.Value;

    /// <summary>Gets the messages shown with the field.</summary>
    /// <value>The messages reported for the field, with its own check's first.</value>
    public ImmutableArray<FormMessage> Messages
    {
        get
        {
            var reported = _messages.Value;
            return Own is { } own ? reported.Insert(0, new FormMessage(Name, own, MessageSeverity.Error)) : reported;
        }
    }

    /// <summary>Gets a value indicating whether an error is shown with the field.</summary>
    /// <value><see langword="true"/> if the field has an error; otherwise, <see langword="false"/>.</value>
    public bool IsInvalid
    {
        get
        {
            if (Own is not null)
            {
                return true;
            }

            foreach (var m in _messages.Value)
            {
                if (m.Severity == MessageSeverity.Error)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Gets the text of the field's first error.</summary>
    /// <value>The first error's text, or <see langword="null"/> when there is none.</value>
    public string? Error
    {
        get
        {
            if (Own is { } own)
            {
                return own;
            }

            foreach (var m in _messages.Value)
            {
                if (m.Severity == MessageSeverity.Error)
                {
                    return m.Text;
                }
            }

            return null;
        }
    }

    /// <summary>Gets the group the field was built in.</summary>
    /// <value>The innermost group, or <see langword="null"/> for a field in none.</value>
    public FormGroup? Group => _group;

    internal Node ControlNode { get; private set; }

    /// <summary>Gets the sequence number of the newest validation asked for that covers the field.</summary>
    internal int Latest { get; private set; }

    /// <summary>Makes a node the field's control, following the value it edits.</summary>
    /// <remarks>
    /// <para>The value's changes make the field dirty and filled and validate it as the form's timing says, and focus
    /// leaving the node touches it. The node's states and its invalid and required flags follow the field.</para>
    /// <para>The control can be a group, such as a set of radio buttons: focus moving between its parts, or into a list one of
    /// them opened, hasn't left it.</para>
    /// </remarks>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="node">The control.</param>
    /// <param name="value">The value it edits, read as a signal.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Control<T>(Node node, Func<T> value)
    {
        ControlNode = node;
        node.Store.SetFormField(node, this);
        Connect();
        _within = false;
        var first = Reactive.Untrack(value);
        bool started = false;
        _rebase = () => first = Reactive.Untrack(value);
        _follows = Reactive.Effect(() =>
        {
            var now = value();
            using (UI.UntrackScope())
            {
                _dirty.Value = !EqualityComparer<T>.Default.Equals(now, first);
                _filled.Value = typeof(T) == typeof(string)
                    ? System.Runtime.CompilerServices.Unsafe.As<T, string?>(ref now) is { Length: > 0 }
                    : !EqualityComparer<T>.Default.Equals(now, default!);
                if (started)
                {
                    _form?.Edited();
                    Changed(FormValidationTrigger.Change);
                }

                started = true;
            }
        });
        node.OnWindowFocus(now =>
        {
            bool was = _within;
            _within = now.IsAlive && node.Store.BelongsTo(now.Id, node.Id);
            if (was && !_within)
            {
                Touch();
                Changed(FormValidationTrigger.Blur);
            }
        });
        node.State(NodeStates.Dirty | NodeStates.Touched | NodeStates.Filled | NodeStates.Invalid | NodeStates.Valid | NodeStates.Required, States);
        return node;
    }

    /// <summary>Moves focus to the field's control and scrolls it into view, its label and error with it.</summary>
    /// <returns><see langword="true"/> if the control, or the first part of it that Tab reaches, took focus, or will as
    /// soon as a group around the field has shown it; otherwise, <see langword="false"/>.</returns>
    /// <remarks>The groups around the field are asked to show it first (<see cref="FormGroup.Reveal"/>).</remarks>
    public bool Focus()
    {
        if (!ControlNode.IsAlive)
        {
            return false;
        }

        bool held = _within, asked = _group?.ShowContent() ?? false;
        if (asked && !ControlNode.Store.IsShown(ControlNode.Id))
        {
            Dispatcher.Current.Post(() => FocusNow());
        }
        else if (!FocusNow())
        {
            return false;
        }

        if (!held)
        {
            LeaveUnsaid();
        }

        return true;
    }

    bool FocusNow()
    {
        if (!ControlNode.IsAlive || !ControlNode.Store.IsShown(ControlNode.Id))
        {
            return false;
        }

        if (ControlNode.CanFocus)
        {
            ControlNode.Focus();
        }
        else if (!ControlNode.FocusFirst())
        {
            return false;
        }

        if (_error.IsAlive)
        {
            _error.ScrollIntoView();
        }

        if (_label.IsAlive)
        {
            _label.ScrollIntoView();
        }

        ControlNode.ScrollIntoView();
        return true;
    }

    /// <summary>Tie the parts there are to the control, whichever of them was built first.</summary>
    void Connect()
    {
        if (!ControlNode.IsAlive)
        {
            return;
        }

        if (_label.IsAlive)
        {
            ControlNode.LabelledBy(_label);
        }

        if (_description.IsAlive && _error.IsAlive)
        {
            ControlNode.DescribedBy(_description, _error);
        }
        else if (_description.IsAlive || _error.IsAlive)
        {
            ControlNode.DescribedBy(_description.IsAlive ? _description : _error);
        }
    }

    /// <summary>Makes a node the field's label: it names the control, and pressing it focuses the control.</summary>
    /// <param name="node">The label.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>The parts can be built in any order.</remarks>
    public Node Label(Node node)
    {
        _label = node;
        Connect();
        bool named = node.Store.AccessOf(node.Id) is { Role: not Role.Unknown };
        if (!named)
        {
            node.Role((node.Store.Ui[node.Id].Flags & UiFlags.Text) != 0 ? Role.Label : Role.Generic);
        }

        return node.Focusable(false).KeepsFocus().OnClick(_ =>
        {
            if (ControlNode.IsAlive && ControlNode.CanFocus)
            {
                ControlNode.Focus();
            }
        }).State(NodeStates.Invalid, () => IsInvalid);
    }

    /// <summary>Makes a node the field's description, describing its control.</summary>
    /// <param name="node">The description.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Description(Node node)
    {
        _description = node;
        Connect();
        return node;
    }

    /// <summary>Makes a node show the field's first error, hidden while there is none.</summary>
    /// <remarks>
    /// The node also describes the field's control, after its description. A screen reader reads the error out as it appears or
    /// changes, once it is idle. When focus moves to the field, or to the form's <see cref="Form.ErrorSummary"/>, as a submit
    /// fails, the error is read there instead.
    /// </remarks>
    /// <param name="node">The node, which holds the text.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node ErrorText(Node node)
    {
        _error = node;
        Connect();
        _said = UI.Text("");
        Reactive.Bind(_said, this, static (text, field) => field.Say(text));
        return node.PartHidden(() => Error is null).Child(_said);
    }

    /// <summary>Shows the error there is now, which is read out as it is new unless focus went where it is read.</summary>
    void Say(Node text)
    {
        var error = Error;
        if (error != _readElsewhere)
        {
            _readElsewhere = null;
        }

        text.Text = error ?? "";
        if (error is not null)
        {
            ReadOut(text, _readElsewhere is null ? LiveRegion.Polite : LiveRegion.Off);
        }
    }

    static void ReadOut(Node text, LiveRegion live)
    {
        if ((text.Store.AccessOf(text.Id)?.Live ?? LiveRegion.Off) != live)
        {
            text.Live(live);
        }
    }

    /// <summary>
    /// Leaves the error there is now unsaid, as focus goes where it is read, whether or not it shows yet: it is shown as the
    /// batch ends. The next one is read out again.
    /// </summary>
    internal void LeaveUnsaid()
    {
        if (!_said.IsAlive)
        {
            return;
        }

        using (UI.UntrackScope())
        {
            _readElsewhere = Error;
            if (_readElsewhere is not null)
            {
                ReadOut(_said, LiveRegion.Off);
            }
        }
    }

    internal void Touch() => _touched.Value = true;

    /// <summary>
    /// A draft in the control is finished: say whether it may be handed over. One that is the field's value is validated first,
    /// as focus leaving the field does, which then doesn't do so again.
    /// </summary>
    /// <param name="leaving">Whether focus leaves the field.</param>
    /// <param name="draft">The signal that holds the draft, or <see langword="null"/> for none.</param>
    /// <param name="heard">Whether the app hears of each edit in another way, and may check what it heard.</param>
    /// <param name="validated">Whether the field was validated. Otherwise it is to be once its value is the new one.</param>
    internal bool Finish(bool leaving, Signal<string>? draft, bool heard, out bool validated)
    {
        validated = Knows(draft, heard);
        if (validated)
        {
            Finished(leaving);
        }

        if (!Refuses(draft, heard))
        {
            return true;
        }

        if (!validated)
        {
            Finished(leaving);
            validated = true;
        }

        Check();
        return false;
    }

    /// <summary>A draft in the control is finished: validate the field as focus leaving it does, which then doesn't do so again.</summary>
    internal void Finished(bool leaving)
    {
        if (!leaving || _within)
        {
            _within &= !leaving;
            Touch();
            Changed(FormValidationTrigger.Blur);
        }
    }

    /// <summary>A draft in the control was edited: what was reported until now is about another text, and refuses this one no more.</summary>
    internal void Outdate() => _outdated = true;

    /// <summary>What was reported for the field goes, as the person has gone on from the value it is about.</summary>
    internal void ForgetReported()
    {
        if (!_messages.Peek().IsEmpty)
        {
            _messages.Value = ImmutableArray<FormMessage>.Empty;
        }
    }

    /// <summary>
    /// Whether a draft is wrong, by the field's own check run now or by what was reported since it was last edited. What is
    /// wrong with the value there was before refuses nothing: the draft may be what puts it right. It is for a field whose owner
    /// is being disposed too, whose <see cref="IsInvalid"/> follows nothing any more.
    /// </summary>
    internal bool Refuses(Signal<string>? draft, bool heard)
    {
        if (Validate is not null && (heard || draft is not null) && Validate() is not null && (heard || Checks(draft!)))
        {
            return true;
        }

        if (_outdated || !Knows(draft, heard))
        {
            return false;
        }

        foreach (var m in _messages.Peek())
        {
            if (m.Severity == MessageSeverity.Error)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the field's value is the draft, as far as can be told, and not only what the app keeps of it.</summary>
    bool Knows(Signal<string>? draft, bool heard) =>
        heard || draft is not null && (_follows.IsDisposed || Graph.Current.Reads(_follows.Id, draft));

    /// <summary>Whether what the field's own check finds is about a draft: whether it read the signal that holds it.</summary>
    bool Checks(Signal<string> draft)
    {
        var graph = Graph.Current;
        var before = graph.BeginWatch(0, default);
        try
        {
            var check = Reactive.Memo(Validate!);
            try
            {
                _ = check.Peek();
                return graph.Reads(check.Id, draft);
            }
            finally { check.Dispose(); }
        }
        finally { graph.EndWatch(0, before); }
    }

    internal void Clean()
    {
        _dirty.Value = false;
        _touched.Value = false;
        _messages.Value = ImmutableArray<FormMessage>.Empty;
        _checks.Value = 0;
    }

    internal void Rebase() => _rebase?.Invoke();

    internal void SetMessages(List<FormMessage>? found, bool reported)
    {
        if (reported)
        {
            ImmutableArray<FormMessage>.Builder? mine = null;
            if (found is not null)
            {
                foreach (var m in found)
                {
                    if (m.FieldName == Name)
                    {
                        (mine ??= ImmutableArray.CreateBuilder<FormMessage>()).Add(m);
                    }
                }
            }

            _messages.Value = mine is null ? ImmutableArray<FormMessage>.Empty : mine.ToImmutable();
            _outdated = false;
        }

        Check();
    }

    /// <summary>What the field's own check says, once it has run; nothing for a field that has left its form.</summary>
    string? Own => _own.IsDisposed ? null : _own.Value;

    /// <summary>Run the field's own check, and keep it following what it reads from now on.</summary>
    void Check() => _checks.Value = _checks.Peek() + 1;

    /// <summary>A validation of the field alone starts: it overtakes the one before, whose source is handed back to cancel.</summary>
    /// <param name="sequence">The validation's place among those asked for.</param>
    /// <param name="source">What cancels it, or <see langword="null"/> when there is no validator to ask.</param>
    /// <param name="before">The source of the one before, if it still runs.</param>
    internal void Begin(int sequence, CancellationTokenSource? source, out CancellationTokenSource? before)
    {
        Latest = sequence;
        before = _pending;
        _pending = source;
    }

    /// <summary>A validation that covers the field ended.</summary>
    internal void End(CancellationTokenSource? source)
    {
        if (ReferenceEquals(_pending, source))
        {
            _pending = null;
        }
    }

    /// <summary>Validation <paramref name="sequence"/> of the whole form, or a reset, overtakes the field's own: hand back its source to cancel.</summary>
    internal CancellationTokenSource? Supersede(int sequence)
    {
        if (sequence <= Latest)
        {
            return null;
        }

        Latest = sequence;
        var pending = _pending;
        _pending = null;
        return pending;
    }

    void Leave()
    {
        _form?.Leave(this);
        var pending = _pending;
        _pending = null;
        pending?.Cancel();
    }

    NodeStates States()
    {
        var s = NodeStates.None;
        if (_dirty.Value)
        {
            s |= NodeStates.Dirty;
        }

        if (_touched.Value)
        {
            s |= NodeStates.Touched;
        }

        if (_filled.Value)
        {
            s |= NodeStates.Filled;
        }

        if (Required)
        {
            s |= NodeStates.Required;
        }

        bool shown = _form is null || _form.IsSubmitted || _touched.Value || _form.Timing == FormValidationTiming.OnChange;
        if (shown && IsInvalid)
        {
            s |= NodeStates.Invalid;
        }
        else if (shown && _touched.Value)
        {
            s |= NodeStates.Valid;
        }

        return s;
    }

    void Changed(FormValidationTrigger trigger)
    {
        if (_form is null)
        {
            Check();
            return;
        }

        if (_form.ValidatesOn(trigger, this))
        {
            Check();
            Form.Observe(_form.ValidateAsync(trigger, Name), _owner);
        }
    }
}
