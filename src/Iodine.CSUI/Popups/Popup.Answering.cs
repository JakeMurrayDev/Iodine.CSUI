using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

public sealed partial class Popup
{
    Signal<Form?>? _form;
    List<Form>? _forms;
    List<SubmitPart>? _submits;
    Signal<Func<CancellationToken, ValueTask<bool>>?>? _waitsFor;
    CancellationTokenSource? _work;
    Func<CancellationToken, ValueTask<bool>>? _workOf;
    Owner _portalOwner;

    /// <summary>A part that submits the form: what it does once the form has been submitted, and where an error of that goes.</summary>
    sealed class SubmitPart(Func<CancellationToken, ValueTask<bool>>? closing, Owner owner)
    {
        public Func<CancellationToken, ValueTask<bool>>? Closing => closing;

        public Owner Owner => owner;
    }

    /// <summary>The part that submits the form: the last that is built, or null for none.</summary>
    SubmitPart? Submits => _submits is { Count: > 0 } parts ? parts[^1] : null;

    /// <summary>Gets a value indicating whether the popup waits to close: what a close part does runs, or the submit of its form.</summary>
    /// <value><see langword="true"/> while it waits; otherwise, <see langword="false"/>. Reading it inside a computation
    /// subscribes the computation.</value>
    public bool Waiting => WaitsFor is not null || IsSubmitting && Submits is not null;

    Func<CancellationToken, ValueTask<bool>>? WaitsFor => (_waitsFor ??= new(null)).Value;

    bool IsSubmitting => (_form ??= new(null)).Value is { IsSubmitting: true };

    /// <summary>Gets a value indicating whether a form is built in the popup, the one its <see cref="Submit"/> part submits.</summary>
    /// <value><see langword="true"/> if there is one; otherwise, <see langword="false"/>. Reading it inside a computation
    /// subscribes the computation.</value>
    public bool HasForm => (_form ??= new(null)).Value is not null;

    /// <summary>
    /// Makes <paramref name="node"/> a part that does something first when pressed, and closes the popup if that says so.
    /// </summary>
    /// <param name="node">The close part's node.</param>
    /// <param name="closing">Does what the press asks, and returns whether the popup closes. It can wait, as for a server:
    /// the popup stays meanwhile and is <see cref="Waiting"/>. Its token is cancelled when the person closes the popup
    /// another way, or presses another such part, before it ends.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the part is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>The part is disabled while it waits, and keeps focus. An error it ends with goes to the nearest error boundary
    /// around the part, and the popup stays.</para>
    /// <para>It is counted in <see cref="CloseParts"/> while it is in the popup.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="closing"/> is <see langword="null"/>.</exception>
    public Node Answer(Node node, Func<CancellationToken, ValueTask<bool>> closing, Func<bool>? disabled = null)
    {
        ArgumentNullException.ThrowIfNull(closing);
        var owner = Graph.Current.CurrentOwnerHandle;
        node.OnClick(e => CloseWith(closing, owner, e.Pointer, e.Modifiers));
        CountClosePart();
        return node.Disabled(() => WaitsFor == closing || disabled is not null && disabled()).FocusableWhenDisabled();
    }

    /// <summary>
    /// Makes <paramref name="node"/> the part that submits the form in the popup, and closes the popup once the form has
    /// been submitted.
    /// </summary>
    /// <param name="node">The part's node, inside the form or not.</param>
    /// <param name="closing">What to do then, which returns whether the popup closes, as for <see cref="Answer"/>; or
    /// <see langword="null"/> to only close.</param>
    /// <param name="disabled">A function, read as a signal, that says whether the part is disabled, or <see langword="null"/> if it never is.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>The form is the last <see cref="Form"/> built in the popup, and the one before it again once that is gone. One
    /// in another popup, opened from this one, is that popup's. The popup stays while a field is wrong and while the submit
    /// runs, when the part is disabled and keeps focus. It closes too when the form is submitted another way, as by Enter in
    /// its one field. The person closing the popup meanwhile cancels the submit.</para>
    /// <para>Without a form in the popup, the part is a close part. A popup has one such part: a second one takes its
    /// place for as long as it is there, as the button of a dialog's next step does.</para>
    /// </remarks>
    public Node Submit(Node node, Func<CancellationToken, ValueTask<bool>>? closing = null, Func<bool>? disabled = null)
    {
        var owner = Graph.Current.CurrentOwnerHandle;
        var (parts, part) = (_submits ??= [], new SubmitPart(closing, owner));
        parts.Add(part);
        OnCleanup(() => parts.Remove(part));
        node.OnClick(e =>
        {
            if (_form?.Peek() is { } form)
            {
                Form.Observe(form.SubmitAsync(), owner);
            }
            else
            {
                CloseWith(closing, owner, e.Pointer, e.Modifiers);
            }
        });
        CountClosePart();
        return node.Disabled(() => IsSubmitting || closing is not null && WaitsFor == closing || disabled is not null && disabled())
            .FocusableWhenDisabled();
    }

    /// <summary>
    /// Does what a part made with <see cref="Answer"/> does when pressed, and closes the popup if it says so: for a key
    /// that stands for the part.
    /// </summary>
    /// <param name="closing">What the part does first, or <see langword="null"/> to only close. Nothing happens while it
    /// runs already.</param>
    /// <param name="pointer">What asked.</param>
    /// <remarks>An error it ends with goes to the nearest error boundary around the popup's portal.</remarks>
    public void CloseWith(Func<CancellationToken, ValueTask<bool>>? closing, PointerKind pointer = PointerKind.Keyboard) =>
        CloseWith(closing, _portalOwner, pointer, Modifiers.None);

    void CloseWith(Func<CancellationToken, ValueTask<bool>>? closing, Owner owner, PointerKind pointer, Modifiers modifiers)
    {
        if (closing is null)
        {
            CloseBy(pointer, modifiers);
        }
        else if (_work is null || _workOf != closing)
        {
            StopWork();
            Form.Observe(Work(closing, pointer, modifiers), owner);
        }
    }

    async ValueTask Work(Func<CancellationToken, ValueTask<bool>> closing, PointerKind pointer, Modifiers modifiers)
    {
        var work = new CancellationTokenSource();
        (_work, _workOf) = (work, closing);
        bool closes = false;
        try
        {
            var answer = closing(work.Token);
            if (!answer.IsCompleted && _work == work)
            {
                (_waitsFor ??= new(null)).Value = closing;
            }

            closes = await answer;
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
        }
        finally
        {
            closes &= _work == work;
            if (_work == work)
            {
                ForgetWork();
            }

            work.Dispose();
        }

        if (closes)
        {
            CloseBy(pointer, modifiers);
        }
    }

    void ForgetWork()
    {
        (_work, _workOf) = (null, null);
        if (_waitsFor is { } waits)
        {
            waits.Value = null;
        }
    }

    void StopWork()
    {
        if (_work is { } work)
        {
            ForgetWork();
            work.Cancel();
        }
    }

    /// <summary>The popup closes: what it waited for doesn't close it again, and is told to stop if the person ended it.</summary>
    void StopWaiting(ChangeReason reason)
    {
        bool byPerson = reason is ChangeReason.EscapeKey or ChangeReason.ClosePress or ChangeReason.OutsidePress
            or ChangeReason.TriggerPress or ChangeReason.FocusOut or ChangeReason.Swipe;
        if (Submits is not null)
        {
            _form?.Peek()?.DialogCloses(byPerson);
        }

        if (byPerson)
        {
            StopWork();
        }
        else if (_work is not null)
        {
            ForgetWork();
        }
    }

    /// <summary>The popup that what is built now is in, beside its trigger or over the window, or null.</summary>
    internal static Popup? Around => Innermost.Value;

    /// <summary>
    /// A form is built in the popup. It is the popup's until what built it goes or another is built, and again once that one
    /// is gone.
    /// </summary>
    internal void Hold(Form form)
    {
        var (held, forms) = (_form ??= new(null), _forms ??= []);
        forms.Add(form);
        held.Value = form;
        OnCleanup(() =>
        {
            forms.Remove(form);
            held.Value = forms.Count > 0 ? forms[^1] : null;
        });
    }

    /// <summary>The popup's form was submitted, by its submit part or another way.</summary>
    internal void Submitted(Form form)
    {
        if (Submits is { } part && OpenNow && _form?.Peek() == form)
        {
            CloseWith(part.Closing, part.Owner, PointerKind.Keyboard, Modifiers.None);
        }
    }
}
