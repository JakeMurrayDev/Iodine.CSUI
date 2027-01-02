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
/// by what closes the popup, as by a button that tries again and fails again, leaves it open with that value.</para>
/// </remarks>
public abstract class PopupSubject<T>
    where T : notnull
{
    T _last;
    bool _has, _had;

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

    internal abstract bool TryRead(out T value);

    internal abstract void Clear();

    internal PopupSubject<T> Start()
    {
        UI.Effect(Follow);
        return this;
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
            Clear();
        }
        else if (open != has)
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

        internal override void Clear() => value.Value = null;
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

        internal override void Clear() => value.Value = null;
    }
}
