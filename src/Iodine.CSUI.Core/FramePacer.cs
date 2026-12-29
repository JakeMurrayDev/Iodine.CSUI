namespace Iodine.CSUI;

/// <summary>When a window that draws one frame after another may begin the next.</summary>
/// <remarks>
/// A window that begins a frame as soon as the last is presented reads its input, then waits for a surface the
/// compositor still holds. On Linux NVIDIA's driver sleeps 10 ms in that wait, however soon the surface is free, so
/// frames come two at a time and their input is old when they do. Frames that begin a refresh apart find a surface free
/// and don't wait. They keep to a grid, so the timer's own lateness doesn't add up to missed refreshes.
/// </remarks>
internal struct FramePacer
{
    long _due;

    /// <summary>Determines whether the next frame should wait.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    /// <returns><see langword="true"/> until <see cref="Due"/>.</returns>
    internal readonly bool Holds(long now) => _due > now;

    /// <summary>Gets when the next frame may begin, as a <see cref="Clock.Now"/> value: 0 or in the past when it may at once.</summary>
    internal readonly long Due => _due;

    /// <summary>Notes a frame that was presented, and works out when the next may begin.</summary>
    /// <remarks>
    /// A wait says that the compositor lets surfaces go about when the frame asked. The next frame then begins a quarter
    /// of a refresh past a later release: a step that tries four places in the refresh before it comes back to one.
    /// </remarks>
    /// <param name="began">When the frame began, before it drew.</param>
    /// <param name="asked">When it asked for its surface.</param>
    /// <param name="got">When it got it.</param>
    /// <param name="interval">The display's refresh interval in the clock's ticks, or 0 to let every frame begin at once.</param>
    internal void Presented(long began, long asked, long got, long interval)
    {
        if (interval <= 0)
        {
            _due = 0;
            return;
        }

        long waited = got - asked;
        if (waited > interval / 8)
        {
            _due = asked + (waited / interval * interval) + interval + (interval / 4);
            return;
        }

        long next = _due + interval;
        _due = next > began && next <= asked + interval ? next : began + interval;
    }
}
