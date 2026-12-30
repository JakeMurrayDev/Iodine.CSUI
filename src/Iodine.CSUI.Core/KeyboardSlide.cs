using System.Diagnostics;

namespace Iodine.CSUI;

/// <summary>
/// Where the on-screen keyboard shows, read at each frame from when the system says it will move until it has stood still for a
/// while. The slide begins only once the pass that caused it is over, which may take long as the first keyboard loads: until
/// then each read finds it where it was, so how long it stood still doesn't tell without how often it was looked at.
/// </summary>
internal struct KeyboardSlide
{
    /// <summary>How many reads in a row must find it in one place.</summary>
    internal const int Reads = 10;

    /// <summary>How long those must span.</summary>
    internal static readonly long Quiet = Stopwatch.Frequency / 5;

    int _still;
    long _since;

    /// <summary>Gets how far up the keyboard reaches, as it was last read.</summary>
    /// <value>The height, in UIKit's points.</value>
    public float Height { get; private set; }

    /// <summary>Gets a value indicating whether to read it again at the next frame.</summary>
    /// <value><see langword="true"/> until it has come to rest.</value>
    public bool Moves { get; private set; }

    /// <summary>Notes that the system is about to move it.</summary>
    public void Begin() => (Moves, _still) = (true, 0);

    /// <summary>Notes where it shows now.</summary>
    /// <param name="height">How far up it reaches, in UIKit's points.</param>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    public void Shows(float height, long now)
    {
        if (height != Height || _still == 0)
        {
            (Height, _still, _since) = (height, 1, now);
        }
        else if (++_still > Reads && now - _since > Quiet)
        {
            Moves = false;
        }
    }
}
