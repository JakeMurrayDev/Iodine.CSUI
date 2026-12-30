namespace Iodine.CSUI;

/// <summary>
/// Counts a finger's taps, as an OS counts a mouse's clicks: a tap soon after the last and near it makes a double tap,
/// then a triple. A platform that reports touches gives no count of its own. One counter serves a window, whichever of
/// its fingers taps.
/// </summary>
/// <remarks>
/// A finger that lands while another is down, that lifts far from where it landed or that the platform takes back is no
/// tap, so what follows it counts from 1 again: neither a two-finger touch nor a quick scroll makes a double tap.
/// </remarks>
internal struct TapCounter
{
    /// <summary>The longest wait from one tap's lift to the next one's landing.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(350);

    /// <summary>How far from the tap before the next may land, and how far a finger may stray and still tap, in logical pixels.</summary>
    internal const float Apart = 40, Stray = 10;

    Point _at;
    long _lifted;
    int _count, _down;
    byte _finger;

    /// <summary>A finger landed.</summary>
    /// <param name="finger">The finger.</param>
    /// <param name="at">Where it landed, in logical pixels.</param>
    /// <param name="now">When, in stopwatch ticks.</param>
    /// <returns>The click count of its press: 1, or one more than the tap it follows.</returns>
    internal int Down(byte finger, Point at, long now)
    {
        bool follows = _down == 0 && _count > 0 && now - _lifted <= Dispatcher.Ticks(Wait) && Near(at, _at, Apart);
        _count = follows ? _count + 1 : 1;
        _down++;
        (_finger, _at) = (finger, at);
        return _count;
    }

    /// <summary>A finger lifted.</summary>
    /// <param name="finger">The finger.</param>
    /// <param name="at">Where it lifted, in logical pixels.</param>
    /// <param name="now">When, in stopwatch ticks.</param>
    /// <param name="canceled">Whether the platform took the touch back.</param>
    internal void Up(byte finger, Point at, long now, bool canceled = false)
    {
        _down = Math.Max(0, _down - 1);
        if (canceled || finger != _finger || _down > 0 || !Near(at, _at, Stray))
        {
            _count = 0;
            return;
        }

        _lifted = now;
    }

    static bool Near(Point a, Point b, float within) => MathF.Abs(a.X - b.X) <= within && MathF.Abs(a.Y - b.Y) <= within;
}
