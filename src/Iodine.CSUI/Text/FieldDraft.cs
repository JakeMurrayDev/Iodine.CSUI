using System.Runtime.ExceptionServices;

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
    bool _committing, _open, _missed;
    int _failedIn = -1;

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
                else
                {
                    _missed = true;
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
        _missed = false;
        Close();
    }

    /// <summary>The field may hold a draft from now on, until it shows the value again: it is among those the store finishes when asked to.</summary>
    internal void Open()
    {
        if (!_open)
        {
            _open = true;
            _field.Store.Drafts.Add(this);
        }
    }

    void Close()
    {
        if (_open)
        {
            _open = false;
            _field.Store.Drafts.Remove(this);
        }
    }

    /// <summary>The person edited the field, which the app hears next.</summary>
    internal void Edited()
    {
        Open();
        _field.Store.FormFieldOf(_field.Id)?.Outdate();
    }

    /// <summary>The person edited a field whose text the app isn't given: what was reported for the value there was goes, as where a value changes.</summary>
    internal void ForgetReported() => _field.Store.FormFieldOf(_field.Id)?.ForgetReported();

    /// <summary>An input method's text in progress has ended, over which a value that changed meanwhile couldn't show.</summary>
    internal void CatchUp()
    {
        if (_missed && IsCurrent && !IsEdited)
        {
            Show(Reactive.Untrack(_value));
        }
    }

    /// <summary>Whether the nearest form around the field is <paramref name="form"/>.</summary>
    internal bool IsIn(Form form) => IsCurrent && ReferenceEquals(_field.Store.FormAround(_field.Id), form);

    /// <summary>Whether the field is in <paramref name="id"/>.</summary>
    internal bool IsWithin(int id) => IsCurrent && _field.Store.Within(_field.Id, id);

    void FocusMoved(bool focused)
    {
        if (!focused && IsCurrent && !JustFailed)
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

    /// <summary>
    /// The form around the field is about to be submitted: the draft is finished as Enter finishes it, unless an input method is
    /// in the middle of a word. Returns whether the app was given it.
    /// </summary>
    internal bool Submit() => IsEdited && !_field.Store.EditorRef(_field.Id).Composing && Finish(leaving: false);

    /// <summary>
    /// The draft is finished: hand it over and show what the app kept of it. False if a form's field refuses it, which it does
    /// only for what is wrong with the draft itself. Where the form knows only the value the app keeps, it checks that after.
    /// </summary>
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
                bool validated = true;
                var field = _field.Store.FormFieldOf(_field.Id);
                if (field is not null)
                {
                    ref var ed = ref _field.Store.EditorRef(_field.Id);
                    if (!field.Finish(leaving, ed.Value, ed.Changed is not null, out validated))
                    {
                        return false;
                    }
                }

                if (!_field.Store.FieldHolds(_field.Id, _value()))
                {
                    HandOver();
                }

                if (!validated && !leaving)
                {
                    field!.Finished(leaving: false);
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
            _failedIn = _field.Store.Graph.Flushes;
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
        Close();
        if (_committing || !IsCurrent)
        {
            return;
        }

        using (UI.UntrackScope())
        {
            HandOverLast();
        }
    }

    /// <summary>
    /// The row the field is in is about to show another item: the draft goes to the one it was typed for, and the field shows
    /// its value again, so that what the row shows next never has the draft. What the app writes is heard once the list has
    /// given its rows their items.
    /// </summary>
    internal void Leave()
    {
        if (_committing)
        {
            return;
        }

        var graph = _field.Store.Graph;
        var before = graph.BeginWatch(0, default);
        try
        {
            _field.Store.CommitComposition(_field.Id);
            HandOverLast();
            if (_field.IsAlive)
            {
                Show(_value());
            }
        }
        finally { graph.EndWatch(0, before); }
    }

    /// <summary>Whether the app threw as it was given the draft, and what that set off runs now, such as a boundary that takes the field away: it isn't asked again.</summary>
    bool JustFailed => _failedIn == _field.Store.Graph.Flushes;

    bool IsRefused()
    {
        ref var ed = ref _field.Store.EditorRef(_field.Id);
        return _field.Store.FormFieldOf(_field.Id) is { } field && field.Refuses(ed.Value, ed.Changed is not null);
    }

    /// <summary>
    /// Hand over the draft as the field goes, unless a form's field refuses it. It is one of several things that go, which an
    /// error doesn't stop: the boundary around has it, or it is thrown when they are done.
    /// </summary>
    void HandOverLast()
    {
        var store = _field.Store;
        try
        {
            if (IsEdited && !JustFailed && !IsRefused())
            {
                HandOver();
            }
        }
        catch (Exception error)
        {
            if (!store.RouteHandlerError(_field, error))
            {
                var held = ExceptionDispatchInfo.Capture(error);
                Dispatcher.Current.Post(held.Throw);
            }
        }
    }
}

internal sealed partial class UiStore
{
    Dictionary<int, FormField>? _formFields;

    /// <summary>The drafts that fields hold: seldom more than the one of the field that has focus.</summary>
    internal List<FieldDraft> Drafts { get; } = [];

    /// <summary>A virtual list's row, <paramref name="id"/>, is about to show another item or none: the drafts in it go to the item it still shows.</summary>
    internal void LeaveDrafts(int id)
    {
        for (int i = Drafts.Count - 1; i >= 0; i--)
        {
            if (i < Drafts.Count && Drafts[i] is var draft && draft.IsWithin(id))
            {
                draft.Leave();
            }
        }
    }

    /// <summary>Finishes the drafts in a form that is about to be submitted. Returns whether the app was given one.</summary>
    internal bool FinishDrafts(Form form)
    {
        bool given = false;
        for (int i = Drafts.Count - 1; i >= 0; i--)
        {
            given |= i < Drafts.Count && Drafts[i] is var draft && draft.IsIn(form) && draft.Submit();
        }

        return given;
    }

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
