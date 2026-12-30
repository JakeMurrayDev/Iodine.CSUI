namespace Iodine.CSUI;

/// <summary>
/// Gives memory back when the UI on a thread closes a window or shrinks and goes quiet.
/// </summary>
/// <remarks>
/// <para>Closing a window automatically reclaims unused thread-local UI and reactive graph capacity when
/// <see cref="TrimOnClose"/> is enabled and occupancy falls below its watermark. When a window stays open and shrinks
/// (such as clearing a large list), once the thread has drawn nothing, taken no input and closed no window for
/// <see cref="Delay"/>, and its arrays are mostly empty, it trims them, as <see cref="UI.TrimExcess"/> does. Textures
/// that the last frames did without go then in any case.</para>
/// <para>Frames only note the time: one timer waits out the delay, and an idle app wakes once, not on a period. The
/// trim runs after the dispatcher's batch has finished, never inside an effect or a build. Every setting here is per
/// thread.</para>
/// </remarks>
public static class IdleTrim
{
    sealed class State
    {
        public TimeSpan Delay = TimeSpan.FromSeconds(30);
        public long MinBytes = 4 << 20;
        public bool TrimOnClose = true;
        public long Last;
        public bool Armed;
        public int Trims;
        public readonly Action Fire, TrimNow, CloseTrimNow;
        public State() { Fire = OnTimer; TrimNow = Trim; CloseTrimNow = CloseTrim; }
    }

    const long CloseFloor = 256 << 10;

    [ThreadStatic] static State? t_state;
    static State S => t_state ??= new State();

    /// <summary>
    /// Gets or sets how long the thread's UI must be quiet before it trims.
    /// </summary>
    /// <value>The quiet period; 30 seconds by default. <see cref="Timeout.InfiniteTimeSpan"/> turns idle trimming off,
    /// for apps that call <see cref="UI.TrimExcess"/> themselves.</value>
    public static TimeSpan Delay
    {
        get => S.Delay;
        set => S.Delay = value;
    }

    /// <summary>
    /// Gets or sets the fewest bytes the thread must keep before an idle trim gives any back.
    /// </summary>
    /// <value>The threshold in bytes; 4 MB by default.</value>
    /// <remarks>
    /// The thread trims only when it keeps at least this many bytes and more than half of its node slots are empty.
    /// Smaller savings are not worth growing the arrays again for.
    /// </remarks>
    public static long MinBytes
    {
        get => S.MinBytes;
        set => S.MinBytes = value;
    }

    /// <summary>
    /// Gets or sets a value indicating whether closing a window automatically trims unused capacity on this thread.
    /// </summary>
    /// <value><see langword="true"/> to reclaim unused capacity on window close; <see langword="false"/> to keep it
    /// until idle or an explicit <see cref="UI.TrimExcess"/>. <see langword="true"/> by default.</value>
    public static bool TrimOnClose
    {
        get => S.TrimOnClose;
        set => S.TrimOnClose = value;
    }

    /// <summary>
    /// Gets how many times this thread has trimmed while idle.
    /// </summary>
    /// <value>The number of idle trims on the calling thread.</value>
    public static int Count => S.Trims;

    [ThreadStatic] static Action<long, long>? t_trimmed;

    /// <summary>
    /// Occurs after an idle trim on this thread, with the bytes the thread kept before and after it.
    /// </summary>
    /// <remarks>
    /// Handlers are kept per thread: one added on a thread hears only that thread's trims.
    /// </remarks>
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

    static bool s_following;

    /// <summary>Trims when the system is short of memory, however much is in use: a phone ends apps that hold on to it.</summary>
    internal static void FollowSystem()
    {
        if (!s_following)
        {
            s_following = true;
            Platform.MemoryLow += OnMemoryLow;
        }
    }

    /// <summary>The system is short of memory: give back everything this thread can make again.</summary>
    internal static void OnMemoryLow() => Trim(worthwhile: false);

    /// <summary>A window closed on this thread: reclaim unused capacity now if safe and worthwhile, else defer.</summary>
    internal static void OnWindowClosed(UiStore store)
    {
        var s = S;
        if (!s.TrimOnClose)
        {
            Touch();
            return;
        }

        var g = Graph.Current;
        if (g.Listener != 0 || g.CurrentOwner != 0 || g.BatchDepth != 0 || g.IsFlushing)
        {
            if (g.BatchDepth != 0 && g.AfterBatch is null)
            {
                g.AfterBatch = s.CloseTrimNow;
            }
            else
            {
                Touch();
            }

            return;
        }

        CloseTrimCore(store, g, s);
    }

    static void CloseTrim()
    {
        var s = S;
        if (!s.TrimOnClose)
        {
            Touch();
            return;
        }

        var g = Graph.Current;
        if (g.Listener != 0 || g.CurrentOwner != 0 || g.BatchDepth != 0 || g.IsFlushing)
        {
            Touch();
            return;
        }

        CloseTrimCore(UiStore.Current, g, s);
    }

    static void CloseTrimCore(UiStore store, Graph g, State s)
    {
        long before = UI.ReservedBytes;
        bool shouldTrim = store.WindowCount == 0
            ? before >= CloseFloor && (store.Tree.LiveCount == 0 || MostlyEmpty())
            : before >= s.MinBytes && MostlyEmpty();
        if (!shouldTrim)
        {
            Touch();
            return;
        }

        store.TrimExcess();
        g.TrimExcess();
        ForScratch.TrimLarge(2048);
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
        if (d.Now < due)
        {
            s.Armed = true;
            d.Schedule(due, 0, s.Fire);
            return;
        }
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

    static void Trim() => Trim(worthwhile: true);

    static void Trim(bool worthwhile)
    {
        var s = S;
        var g = Graph.Current;
        if (g.Listener != 0 || g.CurrentOwner != 0 || g.BatchDepth != 0 || g.IsFlushing)
        {
            return;
        }

        UiStore.Current.LetGo(all: !worthwhile);
        long before = UI.ReservedBytes;
        if (worthwhile && (before < s.MinBytes || !MostlyEmpty()))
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
