namespace Iodine.CSUI;

public sealed partial class Popup
{
    /// <summary>
    /// Makes a function that gives what <paramref name="value"/> gives while the popup is open, and the last of it while the
    /// popup closes: for words that would go, or change, before the popup has faded.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">Gives the value, read as a signal while the popup is open and not after.</param>
    /// <returns>The function, for a binding in the popup's portal.</returns>
    /// <remarks>
    /// <code>
    /// var said = alert.WhileOpen(() =&gt; trouble.Value?.Message ?? "");
    /// alert.Portal(() =&gt; alert.Popup(Div().Child(alert.Description(Text(said)))))
    /// </code>
    /// Make it beside the popup, as here, rather than in the portal, which would make it again at each opening.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public Func<T> WhileOpen<T>(Func<T> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        bool had = false;
        T last = default!;
        return () =>
        {
            if (Open || !had)
            {
                last = value();
                had = true;
            }

            return last;
        };
    }
}
