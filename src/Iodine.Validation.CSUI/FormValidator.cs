using System.Globalization;
using System.Runtime.CompilerServices;
using Iodine.CSUI;

namespace Iodine.Validation.CSUI;

/// <summary>
/// Represents a model's validator as a form's: asked by the form, it validates the model and reports each issue for the
/// field whose name is the issue's path ("Email", "Address.City"), and an issue whose path names no field for the
/// form as a whole. Name each <see cref="FormField"/> after the path its validator reports, or map paths with
/// <see cref="FieldNameOf"/>.
/// </summary>
/// <typeparam name="TModel">The type of the model.</typeparam>
public sealed class FormValidator<TModel> : IFormValidator
{
    readonly Func<TModel> _model;
    readonly Func<TModel, CancellationToken, ValueTask<ValidationResult>> _validate;

    /// <summary>Initializes a new instance of the <see cref="FormValidator{TModel}"/> class.</summary>
    /// <param name="model">The model, read each time the form asks.</param>
    /// <param name="validator">The model's validator.</param>
    public FormValidator(Func<TModel> model, IValidator<TModel> validator)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(validator);
        _model = model;
        _validate = (value, _) => ValueTask.FromResult(validator.Validate(value));
    }

    /// <summary>Initializes a new instance of the <see cref="FormValidator{TModel}"/> class.</summary>
    /// <remarks>A validator with async rules is asked through <see cref="IAsyncValidator{T}.ValidateAsync"/>.</remarks>
    /// <param name="model">The model, read each time the form asks.</param>
    /// <param name="validator">The model's validator.</param>
    [OverloadResolutionPriority(1)]
    public FormValidator(Func<TModel> model, IAsyncValidator<TModel> validator)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(validator);
        _model = model;
        _validate = validator.ValidateAsync;
    }

    /// <summary>Gets or initializes the formatter of the messages, or <see langword="null"/> for each rule's own.</summary>
    /// <value>The formatter, or <see langword="null"/> to use each rule's own message.</value>
    public IValidationMessageFormatter? Formatter { get; init; }

    /// <summary>
    /// Gets or initializes the field an issue's path is shown with: its name, or <see langword="null"/> for the form as
    /// a whole. When not given, the path is the field's name.
    /// </summary>
    /// <value>A function from a path to a field's name, or <see langword="null"/> to use the path as the name.</value>
    public Func<string, string?>? FieldNameOf { get; init; }

    /// <summary>Gets or initializes the handler told of each result, once the form has it.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    public Action<ValidationResult>? OnValidated { get; init; }

    /// <inheritdoc />
    public async ValueTask<FormValidationResult> ValidateAsync(FormValidationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await _validate(_model(), cancellationToken);
        var verdict = new FormValidationResult();
        foreach (var error in result.Errors)
        {
            var severity = error.Severity == Severity.Error ? MessageSeverity.Error : MessageSeverity.Warning;
            string message = error.FormatMessage(Formatter, CultureInfo.CurrentUICulture);
            string? field = FieldNameOf is { } map ? map(error.Path) : error.Path;
            if (string.IsNullOrEmpty(field))
            {
                verdict.AddFormMessage(message, severity);
            }
            else
            {
                verdict.Add(field, message, severity);
            }
        }

        OnValidated?.Invoke(result);
        return verdict;
    }
}

/// <summary>Provides the ways a form takes a model's validator.</summary>
public static class FormValidation
{
    /// <summary>Validates a form with a model's validator, until the registration returned is disposed.</summary>
    /// <typeparam name="TModel">The type of the model.</typeparam>
    /// <param name="form">The form.</param>
    /// <param name="model">The model, read each time the form asks.</param>
    /// <param name="validator">The model's validator.</param>
    /// <returns>The registration.</returns>
    public static IDisposable ValidateWith<TModel>(this IFormValidationHost form, Func<TModel> model, IValidator<TModel> validator)
    {
        ArgumentNullException.ThrowIfNull(form);
        return form.AddValidator(new FormValidator<TModel>(model, validator));
    }

    /// <summary>Validates a form with a model's validator with async rules, until the registration returned is disposed.</summary>
    /// <typeparam name="TModel">The type of the model.</typeparam>
    /// <param name="form">The form.</param>
    /// <param name="model">The model, read each time the form asks.</param>
    /// <param name="validator">The model's validator.</param>
    /// <returns>The registration.</returns>
    [OverloadResolutionPriority(1)]
    public static IDisposable ValidateWith<TModel>(this IFormValidationHost form, Func<TModel> model, IAsyncValidator<TModel> validator)
    {
        ArgumentNullException.ThrowIfNull(form);
        return form.AddValidator(new FormValidator<TModel>(model, validator));
    }
}
