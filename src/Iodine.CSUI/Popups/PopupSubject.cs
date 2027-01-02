namespace Iodine.CSUI;

/// <summary>
/// Represents what a popup is about, which says by being there whether the popup is open: an error to tell, files to
/// delete, a person to show. Make one with <see cref="PopupSubject.Of{T}(Signal{T})"/>.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>
/// <para>The app keeps one signal, and no flag beside it. Setting a value opens the popup; another value shows in the open
/// popup; and the signal is cleared as the popup closes, however it does. Clearing the signal closes the popup.</para>
/// <code>
/// var about = PopupSubject.Of(chosen);
/// Ios.Sheet(about.Open, () =&gt; Details(() =&gt; about.Value))
/// </code>
/// <para>What is in the popup reads <see cref="Value"/>, which keeps the last value while the popup closes. A new value set
/// by what closes the popup, as by a button that tries again and fails again, leaves it open with that value. Where that can
/// equal the value before, the button goes through <see cref="Answer(Action{T})"/>.</para>
/// </remarks>
public abstract class PopupSubject<T>
    where T : notnull
{
    T _last;
    bool _has, _had, _answering;

    private protected PopupSubject(bool has, T value)
    {
        (_has, _had, _last) = (has, has, value);
        Open = new Signal<bool>(has);
    }

    /// <summary>Gets the signal that holds whether there is a value, for the popup to open and close by.</summary>
    /// <value>The signal. Setting it to <see langword="false"/> clears the value; setting it to <see langword="true"/> while
    /// there is none does nothing.</value>
    public Signal<bool> Open { get; }

    /// <summary>Gets the value, or the last one while there is none, read as a signal.</summary>
    /// <value>The value. What reads it in the popup keeps what it shows while the popup closes.</value>
    /// <exception cref="InvalidOperationException">There has been no value yet.</exception>
    public T Value => TryRead(out var now) ? now
        : _had ? _last
        : throw new InvalidOperationException("Iodine: What a popup is about can't be read before there is a value. Read it in what the popup shows.");

    /// <summary>
    /// Does what a button of the popup does with the value, which is cleared first: a value that <paramref name="answer"/> sets is another
    /// one, even where it equals this.
    /// </summary>
    /// <param name="answer">What the button does, given the value, or <see langword="null"/> for nothing.</param>
    /// <returns><see langword="true"/> if the popup is to close; <see langword="false"/> if <paramref name="answer"/> set another value, for
    /// the popup to stay open with.</returns>
    /// <remarks>
    /// <para>Use it in a button that closes the popup, so that one that tries again and fails in the same way shows the error again:</para>
    /// <code>
    /// dialog.Close(Button("Try Again").OnClick(_ =&gt; about.Answer(Retry)))
    /// </code>
    /// <para>If <paramref name="answer"/> throws, the value is put back, for as long as the popup stays open. A button that waits
    /// before it answers uses <see cref="Answer(T, Action{T})"/>, as the value can change meanwhile.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">There has been no value yet.</exception>
    public bool Answer(Action<T>? answer)
    {
        using var untracked = UI.UntrackScope();
        return Answer(Value, answer);
    }

    /// <summary>
    /// Does what a button of the popup does with the value the user was asked about, which may not be the one there now: a button that
    /// waits keeps the value it was pressed with.
    /// </summary>
    /// <param name="asked">The value as the button was pressed.</param>
    /// <param name="answer">What the button does, given <paramref name="asked"/>, or <see langword="null"/> for nothing.</param>
    /// <returns><see langword="true"/> if the popup is to close; <see langword="false"/> if there is another value, which came meanwhile or
    /// which <paramref name="answer"/> set, for the popup to stay open with.</returns>
    /// <remarks>
    /// <code>
    /// dialog.Answer(Button("Delete"), async stop =&gt;
    /// {
    ///     var asked = about.Value;
    ///     return await store.CanDelete(asked, stop) &amp;&amp; about.Answer(asked, store.Delete);
    /// })
    /// </code>
    /// <para>A value that came meanwhile is neither given to <paramref name="answer"/> nor cleared, as the user hasn't answered it. It is
    /// otherwise as <see cref="Answer(Action{T})"/>.</para>
    /// </remarks>
    public bool Answer(T asked, Action<T>? answer)
    {
        using var untracked = UI.UntrackScope();
        bool clears = TryRead(out var now) && EqualityComparer<T>.Default.Equals(now, asked);
        _answering = true;
        try
        {
            using var batch = UI.BatchScope();
            if (clears)
            {
                _has = false;
                Set(asked, there: false);
            }

            try
            {
                answer?.Invoke(asked);
            }
            catch when (clears && !TryRead(out _))
            {
                _has = true;
                Set(asked, there: true);
                throw;
            }
        }
        finally
        {
            _answering = false;
        }

        return !TryRead(out _);
    }

    internal abstract bool TryRead(out T value);

    /// <summary>Gives the signal a value, or clears it.</summary>
    internal abstract void Set(T value, bool there);

    internal PopupSubject<T> Start()
    {
        UI.Effect(Follow);
        Reactive.OnCleanup(this, static s => ((PopupSubject<T>)s).Leave());
        return this;
    }

    /// <summary>The view goes: a popup closed in the same batch as that has not cleared its value yet.</summary>
    void Leave()
    {
        using var _ = UI.UntrackScope();
        if (_has && !Open.Value && TryRead(out var now) && EqualityComparer<T>.Default.Equals(now, _last))
        {
            Set(now, there: false);
        }
    }

    void Follow()
    {
        bool has = TryRead(out var now), open = Open.Value;
        using var _ = UI.UntrackScope();
        if (has != _has || has && !EqualityComparer<T>.Default.Equals(now, _last))
        {
            _has = has;
            if (has)
            {
                (_had, _last) = (true, now);
            }

            Open.Value = has;
        }
        else if (has && !open)
        {
            _has = false;
            Set(now, there: false);
        }
        else if (open != has && !_answering)
        {
            Open.Value = false;
        }
    }
}

/// <summary>Provides what popups are about, made from the signals that hold it.</summary>
public static class PopupSubject
{
    /// <summary>Makes what a popup is about from a signal that holds it, or <see langword="null"/> while the popup is closed.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The signal, which is cleared as the popup closes.</param>
    /// <returns>What the popup is about.</returns>
    /// <remarks>Make it where the popup is built: it goes with the owner that is running.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static PopupSubject<T> Of<T>(Signal<T?> value)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Reference<T>(value).Start();
    }

    /// <inheritdoc cref="Of{T}(Signal{T})"/>
    public static PopupSubject<T> Of<T>(Signal<T?> value)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Plain<T>(value).Start();
    }

    sealed class Reference<T>(Signal<T?> value) : PopupSubject<T>(IsThere(value.Peek()), value.Peek()!)
        where T : class
    {
        static bool IsThere(T? value) => !EqualityComparer<T?>.Default.Equals(value, null);

        internal override bool TryRead(out T now)
        {
            now = value.Value!;
            return IsThere(now);
        }

        internal override void Set(T now, bool there) => value.Value = there ? now : null;
    }

    sealed class Plain<T>(Signal<T?> value) : PopupSubject<T>(value.Peek() is not null, value.Peek().GetValueOrDefault())
        where T : struct
    {
        internal override bool TryRead(out T now)
        {
            var read = value.Value;
            now = read.GetValueOrDefault();
            return read.HasValue;
        }

        internal override void Set(T now, bool there) => value.Value = there ? now : null;
    }
}
