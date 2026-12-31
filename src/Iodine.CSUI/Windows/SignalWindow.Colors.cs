namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    Signal<ScreenColors>? _screenColors;

    /// <summary>Gets what of the window's colors its screen can show now.</summary>
    /// <value>
    /// Whether colors beyond sRGB show, and how much brighter than white the screen can go: <see cref="ScreenColors.Standard"/>
    /// in a window that asked for no more. Reading it inside a computation subscribes the computation.
    /// </value>
    /// <remarks>
    /// The window asks with <see cref="PlatformWindow.ColorRange"/>. A component reads its own window's with
    /// <see cref="NodeLayout.ScreenColors"/>.
    /// </remarks>
    public ScreenColors ScreenColors => (_screenColors ??= new(ColorsNow)).Value;

    /// <summary>What the window's tree was told of the screen: the host's, as of this frame.</summary>
    internal ScreenColors ColorsNow { get; private set; } = ScreenColors.Standard;

    ScreenColors HostColors => _windowHost is { } host ? host.ScreenColors : ScreenColors.Standard;

    /// <summary>Follow what the host says of the screen, before styles are worked out: what reads it changes them.</summary>
    void TakeColors()
    {
        var now = HostColors;
        if (now == ColorsNow)
        {
            return;
        }

        ColorsNow = now;
        if (_screenColors is { } told)
        {
            told.Value = now;
        }

        _store.ColorsChanged();
    }
}
