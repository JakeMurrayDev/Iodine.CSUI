namespace Iodine.CSUI;

/// <summary>
/// Whether Android lets the window draw. It takes the window's surface when the app is put away and gives another as it comes
/// back, on its own thread, and the old one is dead as soon as that thread goes on: configuring it for wgpu ends the process.
/// So Android's thread waits here until the app's thread has let go of what it made on the surface.
/// </summary>
internal static class AndroidSurface
{
    /// <summary>How long Android's thread waits for the app's, in milliseconds. A thread that is late finds <see cref="IsHere"/> false, and draws no more.</summary>
    const int LongestWaitMs = 2_000, LookMs = 50;

    static readonly Lock s_gate = new();
    static readonly ManualResetEventSlim s_free = new(true);
    static volatile bool s_here;

    /// <summary>Gets a value indicating whether there is a surface to draw on.</summary>
    /// <value><see langword="true"/> from <see cref="Came"/> until <see cref="Goes"/>; otherwise, <see langword="false"/>.</value>
    internal static bool IsHere => s_here;

    /// <summary>Notes that Android made a surface, and wakes the app's thread to draw on it.</summary>
    internal static void Came()
    {
        lock (s_gate)
        {
            s_here = true;
        }

        Platform.Wake();
    }

    /// <summary>Android is about to take the surface: waits until the app's thread has let go of it.</summary>
    /// <param name="isAlive">Whether the app's thread still runs. One that ended lets go of nothing.</param>
    internal static void Goes(Func<bool> isAlive)
    {
        lock (s_gate)
        {
            s_here = false;
        }

        Platform.Wake();
        for (int waited = 0; waited < LongestWaitMs && !s_free.Wait(LookMs) && isAlive(); waited += LookMs)
        {
        }
    }

    /// <summary>Makes something on the surface, which Android then waits for.</summary>
    /// <param name="make">Makes it, and returns whether it did.</param>
    /// <returns><see langword="false"/> if there is no surface now, or it wasn't made.</returns>
    internal static bool TryHold(Func<bool> make)
    {
        lock (s_gate)
        {
            if (!s_here || !make())
            {
                return false;
            }

            s_free.Reset();
            return true;
        }
    }

    /// <summary>The app's thread has let go of what it made on the surface.</summary>
    internal static void LetGo() => s_free.Set();
}
