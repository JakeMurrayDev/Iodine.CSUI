using System.Collections.Immutable;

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
    CancellationTokenSource? _running;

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

    /// <summary>Gets or initializes what submitting does once nothing reports an error.</summary>
    /// <value>The submit action, or <see langword="null"/> for none.</value>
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

    /// <summary>Returns a field of the form.</summary>
    /// <param name="name">The field's name.</param>
    /// <returns>The field, or <see langword="null"/> when there is none.</returns>
    public FormField? FieldNamed(string name) => _fields.GetValueOrDefault(name);

    /// <summary>Makes a node the form: it takes the form role and becomes the scope the fields built inside it join.</summary>
    /// <param name="node">The node.</param>
    /// <param name="content">Builds what the form holds, inside its scope.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Root(Node node, Func<Node> content)
    {
        node.Role(Role.Form);
        return node.Child(UI.Provide(Scope, this, content));
    }

    /// <summary>Makes a node the form's submit button: Enter presses it, and pressing it submits.</summary>
    /// <param name="node">The node.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node SubmitButton(Node node) => node.DefaultButton().OnClick(_ => Submit());

    void Submit() => _ = SubmitAsync().AsTask();

    /// <inheritdoc />
    public IDisposable AddValidator(IFormValidator validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        _validators.Add(validator);
        return new Registration(this, validator);
    }

    /// <summary>Submits the form, running <see cref="OnSubmit"/> once no validator reports an error.</summary>
    /// <remarks>
    /// Every field is touched, and every validator is asked about the whole form. When an error is reported, focus moves
    /// to the first invalid field. A call while a submit is running does nothing and returns <see langword="false"/>.
    /// </remarks>
    /// <returns><see langword="true"/> if the form was valid and submitted; otherwise, <see langword="false"/>.</returns>
    public async ValueTask<bool> SubmitAsync()
    {
        if (_submitting.Value)
        {
            return false;
        }

        using (Reactive.BatchScope())
        {
            _submitted.Value = true;
            foreach (var field in _fields.Values)
            {
                field.Touch();
            }
        }

        _submitting.Value = true;
        try
        {
            await ValidateAsync(FormValidationTrigger.Submit, null);
            if (!IsValid)
            {
                FocusFirstInvalid();
                return false;
            }

            if (OnSubmit is { } submit)
            {
                await submit(CancellationToken.None);
            }

            return true;
        }
        finally
        {
            _submitting.Value = false;
        }
    }

    /// <summary>Makes every field clean and untouched, clears every message, and runs <see cref="OnReset"/>.</summary>
    public void Reset()
    {
        _running?.Cancel();
        using (Reactive.BatchScope())
        {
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
    /// <remarks>A validation of the whole form cancels the one before it, whose result is then dropped.</remarks>
    /// <param name="trigger">What asks.</param>
    /// <param name="fieldName">The field, or <see langword="null"/> for the whole form.</param>
    /// <returns>A task that ends once every validator has answered.</returns>
    public async ValueTask ValidateAsync(FormValidationTrigger trigger, string? fieldName)
    {
        CancellationTokenSource? source = null;
        if (fieldName is null)
        {
            _running?.Cancel();
            _running = source = new CancellationTokenSource();
        }

        var token = source?.Token ?? CancellationToken.None;
        var request = new FormValidationRequest(trigger, fieldName);
        var found = new List<FormMessage>();
        foreach (var validator in _validators.ToArray())
        {
            var result = await validator.ValidateAsync(request, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            found.AddRange(result.Messages);
        }

        Apply(fieldName, found);
    }

    internal void Join(FormField field) => _fields[field.Name] = field;

    internal void Leave(FormField field)
    {
        if (_fields.TryGetValue(field.Name, out var held) && ReferenceEquals(held, field))
        {
            _fields.Remove(field.Name);
        }
    }

    internal bool ValidatesOn(FormValidationTrigger trigger, FormField field) => Timing switch
    {
        FormValidationTiming.OnChange => trigger is FormValidationTrigger.Change or FormValidationTrigger.Blur,
        FormValidationTiming.OnBlur => trigger == FormValidationTrigger.Blur || (trigger == FormValidationTrigger.Change && field.IsTouched),
        _ => trigger == FormValidationTrigger.Change && _submitted.Value,
    };

    void Apply(string? fieldName, List<FormMessage> found)
    {
        using (Reactive.BatchScope())
        {
            if (fieldName is not null)
            {
                if (_fields.TryGetValue(fieldName, out var only))
                {
                    only.SetMessages(found, fieldName);
                }

                return;
            }

            var rest = ImmutableArray.CreateBuilder<FormMessage>();
            foreach (var m in found)
            {
                if (m.FieldName is null || !_fields.ContainsKey(m.FieldName))
                {
                    rest.Add(m);
                }
            }

            _formMessages.Value = rest.ToImmutable();
            foreach (var (name, field) in _fields)
            {
                field.SetMessages(found, name);
            }
        }
    }

    void FocusFirstInvalid()
    {
        foreach (var field in _fields.Values)
        {
            if (field.IsInvalid && field.ControlNode.IsAlive)
            {
                field.ControlNode.Focus();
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
    readonly Signal<string?> _own = new(null);
    Action? _rebase;

    /// <summary>Initializes a new instance of the <see cref="FormField"/> class.</summary>
    /// <remarks>
    /// The field joins the form being built around it (<see cref="Form.Current"/>), and leaves it when its owner is
    /// disposed.
    /// </remarks>
    /// <param name="name">The field's name, as validators report messages for it.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public FormField(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
        _form = Form.Current;
        _form?.Join(this);
        UI.OnCleanup(() => _form?.Leave(this));
    }

    /// <summary>Gets the field's name.</summary>
    /// <value>The name validators report messages for.</value>
    public string Name { get; }

    /// <summary>Gets or initializes the field's own check of its value.</summary>
    /// <value>
    /// A function that returns an error's text, or <see langword="null"/> when the value is valid; or
    /// <see langword="null"/> for no check of its own.
    /// </value>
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
            return _own.Value is { } own ? reported.Insert(0, new FormMessage(Name, own, MessageSeverity.Error)) : reported;
        }
    }

    /// <summary>Gets a value indicating whether an error is shown with the field.</summary>
    /// <value><see langword="true"/> if the field has an error; otherwise, <see langword="false"/>.</value>
    public bool IsInvalid
    {
        get
        {
            if (_own.Value is not null)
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
            if (_own.Value is { } own)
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

    internal Node ControlNode { get; private set; }

    /// <summary>Makes a node the field's control, following the value it edits.</summary>
    /// <remarks>
    /// The value's changes make the field dirty and filled and validate it as the form's timing says, and focus leaving
    /// the node touches it. The node's states and its invalid and required flags follow the field.
    /// </remarks>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="node">The control.</param>
    /// <param name="value">The value it edits, read as a signal.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Control<T>(Node node, Func<T> value)
    {
        ControlNode = node;
        var first = Reactive.Untrack(value);
        bool started = false;
        _rebase = () => first = Reactive.Untrack(value);
        Reactive.Effect(() =>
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
                    Changed(FormValidationTrigger.Change);
                }

                started = true;
            }
        });
        node.OnFocus(f =>
        {
            if (!f)
            {
                Touch();
                Changed(FormValidationTrigger.Blur);
            }
        });
        node.State(NodeStates.Dirty | NodeStates.Touched | NodeStates.Filled | NodeStates.Invalid | NodeStates.Valid | NodeStates.Required, States);
        return node;
    }

    /// <summary>Makes a node the field's label, naming its control.</summary>
    /// <param name="node">The label.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Label(Node node)
    {
        if (ControlNode.IsAlive)
        {
            ControlNode.LabelledBy(node);
        }

        return node.State(NodeStates.Invalid, () => IsInvalid);
    }

    /// <summary>Makes a node the field's description, describing its control.</summary>
    /// <param name="node">The description.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node Description(Node node)
    {
        if (ControlNode.IsAlive)
        {
            ControlNode.DescribedBy(node);
        }

        return node;
    }

    /// <summary>Makes a node show the field's first error, hidden while there is none.</summary>
    /// <remarks>The node also describes the field's control.</remarks>
    /// <param name="node">The node, which holds the text.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public Node ErrorText(Node node)
    {
        if (ControlNode.IsAlive)
        {
            ControlNode.DescribedBy(node);
        }

        return node.Hidden(() => Error is null).Child(UI.Text(() => Error ?? ""));
    }

    internal void Touch() => _touched.Value = true;

    internal void Clean()
    {
        _dirty.Value = false;
        _touched.Value = false;
        _messages.Value = ImmutableArray<FormMessage>.Empty;
        _own.Value = null;
    }

    internal void Rebase() => _rebase?.Invoke();

    internal void SetMessages(List<FormMessage> found, string name)
    {
        var mine = ImmutableArray.CreateBuilder<FormMessage>();
        foreach (var m in found)
        {
            if (m.FieldName == name)
            {
                mine.Add(m);
            }
        }

        _messages.Value = mine.Count == 0 ? ImmutableArray<FormMessage>.Empty : mine.ToImmutable();
        _own.Value = Validate?.Invoke();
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
            _own.Value = Validate?.Invoke();
            return;
        }

        if (_form.ValidatesOn(trigger, this))
        {
            _own.Value = Validate?.Invoke();
            _ = _form.ValidateAsync(trigger, Name);
        }
    }
}
