namespace Iodine.CSUI;

/// <summary>When a window's next frame may begin where the display says when it is ready for one, as iOS does.</summary>
/// <remarks>
/// A frame asked for while nothing moves is drawn at once. The next waits for the refresh after it, so input is read as
/// late as it can be and no frame waits for a surface. The refreshes are asked for only while frames follow one another.
/// </remarks>
internal struct RefreshPacer
{
    /// <summary>How many refreshes go by with nothing drawn before no more are asked for, so that a short pause doesn't stop and start them.</summary>
    internal const int Rests = 3;

    /// <summary>How long a frame waits for a refresh that doesn't come before it is drawn anyway.</summary>
    internal static readonly long Patience = System.Diagnostics.Stopwatch.Frequency / 10;

    /// <summary>How long after a touch the display goes on at its fastest: about as long as a flung list coasts.</summary>
    internal static readonly long Lively = System.Diagnostics.Stopwatch.Frequency * 3;

    bool _waits;
    int _rests;
    long _drawn, _touched;

    /// <summary>Determines whether the next frame should wait for a refresh.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    /// <returns><see langword="true"/> from a frame until the refresh after it.</returns>
    internal readonly bool Holds(long now) => now < Due;

    /// <summary>Gets when the next frame may begin if no refresh comes before, as a <see cref="Clock.Now"/> value: 0 when it may at once.</summary>
    internal readonly long Due => _waits ? _drawn + Patience : 0;

    /// <summary>Notes a frame that was presented: the next waits for a refresh.</summary>
    /// <param name="now">The time now.</param>
    internal void Presented(long now)
    {
        _waits = true;
        _rests = 0;
        _drawn = now;
    }

    /// <summary>Notes that the display is ready for a frame.</summary>
    /// <returns><see langword="true"/> to be told of the next refresh too; <see langword="false"/> when nothing has been drawn for a while.</returns>
    internal bool Refreshed()
    {
        if (_waits)
        {
            _waits = false;
            return true;
        }

        return ++_rests < Rests;
    }

    /// <summary>Notes that a finger touched or moved.</summary>
    /// <param name="now">The time now.</param>
    internal void Touched(long now) => _touched = now;

    /// <summary>
    /// Determines whether frames should come as fast as the display can show them. The full rate costs battery, so only
    /// what a finger moves gets it, and nothing while power is scarce.
    /// </summary>
    /// <param name="now">The time now.</param>
    /// <param name="scarce">Whether the person saves power or the device is hot.</param>
    /// <returns><see langword="true"/> for a while after a touch; otherwise, <see langword="false"/>.</returns>
    internal readonly bool IsLively(long now, bool scarce) => !scarce && _touched != 0 && now - _touched < Lively;

    /// <summary>Forgets the last frame, as when the app goes to the background: the next may begin at once.</summary>
    internal void Rest()
    {
        _waits = false;
        _rests = 0;
    }
}
