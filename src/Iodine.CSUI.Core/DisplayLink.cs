namespace Iodine.CSUI;

/// <summary>
/// Starts a phone window's frames with the display's refreshes. A frame asked for while nothing moves is drawn at once.
/// After it, the next waits for the display to say it is ready, so input is read as late as it can be and no frame waits
/// for a surface on the app's thread. The link stops soon after the last frame, and an app that does nothing costs nothing.
/// </summary>
internal abstract class DisplayLink : IDisposable
{
    RefreshPacer _pacer;
    bool _running, _fast;

    /// <summary>Determines whether the next frame should wait for the display.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    /// <returns><see langword="true"/> from a frame until the refresh after it.</returns>
    public bool Holds(long now)
    {
        Hear();
        return _pacer.Holds(now);
    }

    /// <summary>Gets when the next frame may begin if no refresh comes before.</summary>
    /// <value>A <see cref="Clock.Now"/> value: 0 when it may begin at once.</value>
    public long Due
    {
        get
        {
            Hear();
            return _pacer.Due;
        }
    }

    /// <summary>Notes that a frame was presented: the next waits for a refresh.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    public void Presented(long now)
    {
        _pacer.Presented(now);
        bool fast = _pacer.IsLively(now, SystemPower.Now.IsScarce);
        if (fast != _fast)
        {
            _fast = fast;
            Hurry(fast);
        }

        if (!_running)
        {
            _running = true;
            Run(true);
        }
    }

    /// <summary>Notes that a finger touched or moved: what follows it should be as smooth as the display can be.</summary>
    /// <param name="now">The time now, as a <see cref="Clock.Now"/> value.</param>
    public void Touched(long now) => _pacer.Touched(now);

    /// <summary>Notes that the display is ready for a frame, on the app's thread.</summary>
    protected void Refresh()
    {
        if (_running && !_pacer.Refreshed())
        {
            Stop();
        }
    }

    /// <summary>Stops the link until the next frame, as when the app goes to the background.</summary>
    public void Stop()
    {
        _pacer.Rest();
        if (_running)
        {
            _running = false;
            Run(false);
        }
    }

    /// <summary>Gets a value indicating whether the link is telling of refreshes, for checks.</summary>
    /// <value><see langword="true"/> while frames are being drawn; otherwise, <see langword="false"/>.</value>
    internal bool IsRunning => _running;

    /// <summary>Has the display tell of its refreshes, or no longer.</summary>
    protected abstract void Run(bool on);

    /// <summary>Takes a refresh that another thread heard of since the last time, for a display that tells one.</summary>
    protected virtual void Hear()
    {
    }

    /// <summary>Asks a fast display for its full rate, or leaves the rate to the system, as while power is scarce.</summary>
    protected virtual void Hurry(bool fast)
    {
    }

    public abstract void Dispose();
}
