using System.Diagnostics;

namespace Iodine.CSUI;

/// <summary>
/// When the input being delivered happened, where the platform says. Events wait for the frame before them, so the time
/// one is handled is later than the time it happened, by more for some than for others: a speed measured from when they
/// are handled jumps about, and a list let go would coast at the wrong one.
/// </summary>
internal static class InputTime
{
    [ThreadStatic] static long t_now;

    /// <summary>Gets when the event being delivered on this thread happened.</summary>
    /// <value>The time in <see cref="Stopwatch"/> ticks, as <see cref="Dispatcher.Now"/> counts it, or 0 where nothing says, as between events.</value>
    internal static long Now => t_now;

    /// <summary>Says when the events delivered until the scope is disposed happened.</summary>
    /// <param name="ticks">The time in <see cref="Stopwatch"/> ticks, or 0 when it isn't known.</param>
    /// <returns>The scope: dispose it once the event has been delivered.</returns>
    internal static Scope At(long ticks)
    {
        var scope = new Scope(t_now);
        t_now = ticks;
        return scope;
    }

    /// <summary>The time events are delivered with, until it is disposed.</summary>
    internal readonly ref struct Scope(long before)
    {
        /// <summary>Puts back the time that was set before.</summary>
        public void Dispose() => t_now = before;
    }
}
