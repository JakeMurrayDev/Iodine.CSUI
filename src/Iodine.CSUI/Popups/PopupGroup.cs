using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>Represents popups that show one after another without waiting, as tooltips do.</summary>
/// <remarks>
/// Once one of the group has shown, moving to another's trigger shows it at once, without its transition
/// (<see cref="PopupInstant.Delay"/>), and closes the one that was open, while one is open and for
/// <see cref="Timeout"/> after the last closes.
/// </remarks>
public class PopupGroup
{
    readonly Ticker _timer;
    Popup? _open;
    bool _warm;

    /// <summary>Initializes a new instance of the <see cref="PopupGroup"/> class.</summary>
    /// <remarks>
    /// The group starts with nothing open. Make it where its popups are made: its timer belongs to the owner there.
    /// </remarks>
    public PopupGroup() => _timer = Ticker(() => _warm = false);

    /// <summary>
    /// Gets or initializes how long the pointer rests on a trigger before its popup shows, for triggers that don't say.
    /// </summary>
    /// <value>The delay, or <see langword="null"/> for the popup's.</value>
    public TimeSpan? Delay { get; init; }

    /// <summary>
    /// Gets or initializes how long after the pointer leaves a trigger its popup closes, for triggers that don't say.
    /// </summary>
    /// <value>The delay, or <see langword="null"/> for the popup's.</value>
    public TimeSpan? CloseDelay { get; init; }

    /// <summary>Gets or initializes how long after the group's last popup closes another still shows at once.</summary>
    /// <value>The time; 400 milliseconds by default.</value>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Whether a popup of the group shows at once now.</summary>
    internal bool InstantPhase => _open is not null || _warm;

    internal void Opened(Popup store)
    {
        _timer.Stop();
        _warm = false;
        var was = _open;
        _open = store;
        if (was is not null && was != store)
        {
            was.CloseForGroup();
        }
    }

    internal void Closed(Popup store)
    {
        if (_open != store)
        {
            return;
        }

        _open = null;
        _warm = true;
        _timer.Start(Timeout);
    }
}
