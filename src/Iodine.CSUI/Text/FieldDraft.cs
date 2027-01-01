namespace Iodine.CSUI;

/// <summary>
/// What a field that commits needs beside itself: the value it shows, which the app keeps, and how to hand over another. The
/// draft is the field's own text, so typing costs what it costs in any field.
/// </summary>
internal sealed class FieldDraft
{
    readonly Node _field;
    readonly Func<string> _value;
    readonly Action<string> _commit;
    string _shown;
    bool _committing;

    public FieldDraft(Node field, Func<string> value, Action<string> commit)
    {
        (_field, _value, _commit) = (field, value, commit);
        _shown = field.Store.FieldText(field.Id);
        field.Store.EditorRef(field.Id).Draft = this;
        field.OnFocus(FocusMoved).OnKeyDown(Pressed);
        Reactive.Effect(Follow);
        Reactive.Effect(() => UI.OnCleanup(Gone));
    }

    /// <summary>Whether the field holds something else than was last shown in it.</summary>
    bool IsEdited => !_field.Store.FieldHolds(_field.Id, _shown);

    /// <summary>Whether the field is there and this is its last declaration, the one that counts.</summary>
    bool IsCurrent => _field.IsAlive && ReferenceEquals(_field.Store.EditorRef(_field.Id).Draft, this);

    /// <summary>The value changed: show it, unless that would take what the person types from under them.</summary>
    void Follow()
    {
        if (!IsCurrent)
        {
            return;
        }

        string now = _value();
        using (UI.UntrackScope())
        {
            if (!IsEdited)
            {
                if (!_field.Store.EditorRef(_field.Id).Composing)
                {
                    Show(now);
                }
            }
            else if (_field.Store.FieldHolds(_field.Id, now))
            {
                _shown = now;
            }
        }
    }

    /// <summary>Show a text. What the field makes of it, where that is another, is no edit.</summary>
    void Show(string text)
    {
        var store = _field.Store;
        store.SetText(_field, text);
        _shown = store.FieldHolds(_field.Id, text) ? text : store.FieldText(_field.Id);
    }

    void FocusMoved(bool focused)
    {
        if (!focused && IsCurrent)
        {
            Finish(leaving: true);
        }
    }

    bool Pressed(KeyDownEvent e)
    {
        ref var editor = ref _field.Store.EditorRef(_field.Id);
        if (e.Modifiers != Modifiers.None || editor.Composing || !IsCurrent)
        {
            return false;
        }

        if (e.Key == Key.Enter && !editor.Multiline)
        {
            return !Finish(leaving: false);
        }

        if (e.Key != Key.Escape || !IsEdited)
        {
            return false;
        }

        Show(Reactive.Untrack(_value));
        return true;
    }

    /// <summary>The draft is finished: hand it over and show what the app kept of it. False if a form's field refuses it.</summary>
    bool Finish(bool leaving)
    {
        if (_committing)
        {
            return true;
        }

        using (UI.UntrackScope())
        {
            if (IsEdited)
            {
                if (_field.Store.FormFieldOf(_field.Id) is { } field && !field.Finish(leaving))
                {
                    return false;
                }

                if (!_field.Store.FieldHolds(_field.Id, _value()))
                {
                    HandOver();
                }
            }

            if (_field.IsAlive)
            {
                Show(_value());
            }

            return true;
        }
    }

    void HandOver()
    {
        string was = _shown;
        _shown = _field.Store.FieldText(_field.Id);
        _committing = true;
        try
        {
            _commit(_shown);
        }
        catch
        {
            _shown = was;
            throw;
        }
        finally
        {
            _committing = false;
        }
    }

    /// <summary>
    /// The field goes, with its owner. An effect made with it runs this, and not the owner's own cleanup, so that what the app's
    /// functions read, made before the field, is still there.
    /// </summary>
    void Gone()
    {
        if (_committing || !IsCurrent)
        {
            return;
        }

        using (UI.UntrackScope())
        {
            if (IsEdited && _field.Store.FormFieldOf(_field.Id) is not { IsRefused: true })
            {
                HandOver();
            }
        }
    }
}

internal sealed partial class UiStore
{
    Dictionary<int, FormField>? _formFields;

    /// <summary>A form's field has a control: a draft in it asks the field before it is handed over.</summary>
    internal void SetFormField(Node control, FormField field) => (_formFields ??= new())[Check(ControlOf(control))] = field;

    internal FormField? FormFieldOf(int id) => _formFields is { } all && all.TryGetValue(id, out var field) ? field : null;

    /// <summary>Whether a field's text is <paramref name="value"/>, a password's as it was typed.</summary>
    internal bool FieldHolds(int box, ReadOnlySpan<char> value)
    {
        ref var ed = ref EditorRef(box);
        return ed.Secret is { } secret ? secret.Text.SequenceEqual(value) : Holds(ed, value);
    }

    /// <summary>A field's text, a password's as it was typed.</summary>
    internal string FieldText(int box) => EditorRef(box).Secret is { } secret ? secret.Text.ToString() : GetText(NodeOf(box));
}
