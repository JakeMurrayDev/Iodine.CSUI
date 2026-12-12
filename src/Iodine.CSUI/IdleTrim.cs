namespace Iodine.CSUI;

/// <summary>
/// Give memory back when the UI has shrunk and gone quiet. A thread keeps its node, text and binding arrays at
/// the size its largest UI needed, so a window that comes back, or a list that grows again, costs no gen-2
/// collections. Once the thread has drawn nothing, taken no input and closed no window for
/// <see cref="Delay"/>, and its arrays are mostly empty, it trims them (<see cref="UI.TrimExcess"/>).
/// <para>Frames only note the time: one timer waits out the delay, and an idle app wakes once, not on a
/// period.</para>
/// </summary>
public static class IdleTrim
{
    sealed class State
    {
        public TimeSpan Delay = TimeSpan.FromSeconds(30);
        public long MinBytes = 4 << 20;
        public long Last;
        public bool Armed;
        public int Trims;
        public readonly Action Fire, TrimNow;
        public State() { Fire = OnTimer; TrimNow = Trim; }
    }

    [ThreadStatic] static State? t_state;
    static State S => t_state ??= new State();

    /// <summary>
    /// How long the thread's UI must be quiet before it trims (30 s by default). <see cref="Timeout.InfiniteTimeSpan"/>
    /// turns idle trimming off, for apps that call <see cref="UI.TrimExcess"/> themselves.
    /// </summary>
    public static TimeSpan Delay
    {
        get => S.Delay;
        set => S.Delay = value;
    }

    /// <summary>
    /// Trim only when the thread keeps at least this many bytes (4 MB by default) and more than half its node
    /// slots are empty; smaller savings are not worth growing again for.
    /// </summary>
    public static long MinBytes
    {
        get => S.MinBytes;
        set => S.MinBytes = value;
    }

    /// <summary>How many times this thread has trimmed while idle.</summary>
    public static int Count => S.Trims;

    /// <summary>Told after an idle trim, with the bytes the thread kept before and after.</summary>
    [ThreadStatic] static Action<long, long>? t_trimmed;
    public static event Action<long, long>? Trimmed
    {
        add => t_trimmed += value;
        remove => t_trimmed -= value;
    }

    /// <summary>The UI on this thread did something (drew, took input, closed a window): start the quiet period again.</summary>
    internal static void Touch()
    {
        var s = S;
        if (s.Delay == Timeout.InfiniteTimeSpan)
        {
            return;
        }

        var d = Dispatcher.Current;
        s.Last = d.Now;
        if (s.Armed)
        {
            return;
        }

        s.Armed = true;
        d.Schedule(s.Last + Dispatcher.Ticks(s.Delay), 0, s.Fire);
    }

    static void OnTimer()
    {
        var s = S;
        s.Armed = false;
        if (s.Delay == Timeout.InfiniteTimeSpan)
        {
            return;
        }

        var d = Dispatcher.Current;
        long due = s.Last + Dispatcher.Ticks(s.Delay);
        // Something happened since the timer was set: wait out the rest.
        if (d.Now < due)
        {
            s.Armed = true;
            d.Schedule(due, 0, s.Fire);
            return;
        }
        // Timers run in the dispatcher's batch, and a trim cannot: trim as the batch ends.
        var g = Graph.Current;
        if (g.BatchDepth != 0)
        {
            g.AfterBatch = s.TrimNow;
        }
        else
        {
            Trim();
        }
    }

    static void Trim()
    {
        var s = S;
        var g = Graph.Current;
        if (g.Listener != 0 || g.CurrentOwner != 0 || g.BatchDepth != 0)
        {
            return;
        }

        long before = UI.ReservedBytes;
        if (before < s.MinBytes || !MostlyEmpty())
        {
            return;
        }

        UI.TrimExcess();
        s.Trims++;
        t_trimmed?.Invoke(before, UI.ReservedBytes);
    }

    /// <summary>Whether more than half the slots of the store or the graph are empty, so a trim can give some back.</summary>
    static bool MostlyEmpty()
    {
        var store = UiStore.Current;
        var g = Graph.Current;
        return store.Tree.Capacity > 2 * store.Tree.LiveCount + 1024 || g.Nodes.Length > 2 * g.LiveNodes + 1024;
    }
}
