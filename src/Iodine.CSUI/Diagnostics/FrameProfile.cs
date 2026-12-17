namespace Iodine.CSUI;

/// <summary>Specifies the work observed during a window's draw attempt.</summary>
public enum FrameOutcome : byte
{
    /// <summary>Specifies that nothing needed presenting.</summary>
    Skipped,
    /// <summary>Specifies that the window presented the retained scene without restyling a queued box.</summary>
    Retained,
    /// <summary>Specifies that the window updated queued boxes in the retained scene.</summary>
    Restyled,
    /// <summary>Specifies that the window painted the scene again.</summary>
    Repainted,
    /// <summary>Specifies that the frame threw before completing.</summary>
    Failed,
}

/// <summary>Specifies requests and decisions observed since the preceding draw attempt.</summary>
[Flags]
public enum FrameReason
{
    /// <summary>Specifies no observed reason.</summary>
    None = 0,
    /// <summary>Specifies a node requesting a repaint.</summary>
    NodePaint = 1 << 0,
    /// <summary>Specifies a window marked for repaint.</summary>
    WindowPaint = 1 << 1,
    /// <summary>Specifies a layout invalidation or invalid layout.</summary>
    Layout = 1 << 2,
    /// <summary>Specifies a queued box change.</summary>
    Box = 1 << 3,
    /// <summary>Specifies a bound background change.</summary>
    Background = 1 << 4,
    /// <summary>Specifies a viewport resize.</summary>
    Viewport = 1 << 5,
    /// <summary>Specifies a scale change.</summary>
    Scale = 1 << 6,
    /// <summary>Specifies an atlas change.</summary>
    Atlas = 1 << 7,
    /// <summary>Specifies a change in reserved focus rings.</summary>
    FocusRing = 1 << 8,
    /// <summary>Specifies hover processing that required paint.</summary>
    Hover = 1 << 9,
    /// <summary>Specifies a caret change requiring paint.</summary>
    Caret = 1 << 10,
    /// <summary>Specifies scrolling to a requested position.</summary>
    Scroll = 1 << 11,
    /// <summary>Specifies a drag preview needing layout.</summary>
    Preview = 1 << 12,
    /// <summary>Specifies a layer that could not be updated in place.</summary>
    LayerFallback = 1 << 13,
    /// <summary>Specifies a quad that could not be updated in place.</summary>
    QuadFallback = 1 << 14,
    /// <summary>Specifies a box needing a new quad.</summary>
    MissingQuad = 1 << 15,
    /// <summary>Specifies an outline needing a repaint.</summary>
    OutlineFallback = 1 << 16,
    /// <summary>Specifies text that could not be recolored in place.</summary>
    TextFallback = 1 << 17,
    /// <summary>Specifies a presentation requested by the host on an unchanged window.</summary>
    Host = 1 << 18,
    /// <summary>Specifies animation work in this draw.</summary>
    Animation = 1 << 19,
    /// <summary>Specifies a scrollbar update due at the frame decision.</summary>
    Scrollbar = 1 << 20,
    /// <summary>Specifies a caret blink due at the frame decision.</summary>
    Blink = 1 << 21,
}

/// <summary>Represents one observed source of frame work. Handles belong to the recorded window's thread.</summary>
/// <param name="Slot">The node slot.</param>
/// <param name="Generation">The node generation at the time of the request.</param>
/// <param name="Reason">The request or fallback.</param>
/// <param name="Computation">The active reactive listener slot, or zero outside tracking.</param>
/// <param name="ComputationGeneration">The listener's generation, or zero when absent.</param>
/// <param name="Requests">The number of matching observations.</param>
public readonly record struct FrameSource(int Slot, int Generation, FrameReason Reason,
    int Computation, int ComputationGeneration, int Requests)
{
    /// <summary>Checks a node from the recorded window against this source.</summary>
    /// <param name="node">The handle to compare on the recording thread.</param>
    /// <returns>Whether the slot and generation match a live node in this thread's store.</returns>
    public bool Matches(Node node) => node.IsAlive && node.Id == Slot && node.Gen == Generation &&
        ReferenceEquals(node.Store, UiStore.Current);
}

/// <summary>Represents one draw attempt, including work before the window starts timing layout.</summary>
/// <param name="Sequence">The one-based attempt number since profiling began.</param>
/// <param name="Outcome">How the frame ended.</param>
/// <param name="Reasons">All observed reasons, including those whose sources did not fit.</param>
/// <param name="LayoutPasses">The number of root layout computations.</param>
/// <param name="PaintPasses">The number of full scene paint attempts, including retries.</param>
/// <param name="SourceCount">The number of recorded sources.</param>
/// <param name="DroppedSources">The number of additional observations that did not fit.</param>
/// <param name="ElapsedMs">The elapsed milliseconds inside frame processing, including host presentation.</param>
/// <param name="Stats">The presented frame's statistics, or <see langword="null"/> for skipped and failed frames.</param>
public readonly record struct ProfiledFrame(long Sequence, FrameOutcome Outcome, FrameReason Reasons,
    int LayoutPasses, int PaintPasses, int SourceCount, int DroppedSources, double ElapsedMs, FrameStats? Stats);

/// <summary>Records a fixed number of recent draw attempts for one window on its UI thread.</summary>
/// <remarks>Dispose to stop recording. The retained samples remain readable. Each frame holds up to eight distinct
/// sources. Repeated observations of a source are counted. Recording stores no node or signal values.</remarks>
public sealed class FrameProfile : IDisposable
{
    const int SourceLimit = 8;
    SignalWindow? _window;
    readonly ProfiledFrame[] _frames;
    readonly FrameSource[] _sources;
    readonly FrameSource[] _pending = new FrameSource[SourceLimit];
    int _used, _lost, _layout, _paint;
    long _total;
    FrameReason _reasons;
    internal bool Restyled;
    internal bool Painted => _paint != 0;

    internal FrameProfile(SignalWindow window, int capacity)
    {
        _window = window;
        _frames = new ProfiledFrame[capacity];
        _sources = new FrameSource[capacity * SourceLimit];
    }

    /// <summary>Gets the number of retained attempts.</summary>
    /// <value>The number of frames available to read.</value>
    public int Count => (int)Math.Min(_total, _frames.Length);

    /// <summary>Gets the number of older attempts overwritten by later ones.</summary>
    /// <value>The number of attempts no longer available.</value>
    public long DroppedFrames => _total - Count;

    int Slot(int index)
    {
        if ((uint)index >= (uint)Count) { throw new ArgumentOutOfRangeException(nameof(index), "Iodine: Frame outside the retained range."); }
        return (int)((DroppedFrames + index) % _frames.Length);
    }

    /// <summary>Gets a retained frame, oldest first.</summary>
    /// <param name="index">The zero-based index.</param>
    /// <value>The recorded attempt.</value>
    public ProfiledFrame this[int index] => _frames[Slot(index)];

    /// <summary>Reads the sources of a retained frame in order of first observation.</summary>
    /// <param name="index">The zero-based frame index, oldest first.</param>
    /// <returns>A view valid until the frame is overwritten.</returns>
    public ReadOnlySpan<FrameSource> Sources(int index)
    {
        int slot = Slot(index);
        return _sources.AsSpan(slot * SourceLimit, _frames[slot].SourceCount);
    }

    internal void Reason(FrameReason reason) => _reasons |= reason;
    internal void Layout() => _layout++;
    internal void Paint() => _paint++;

    internal void Source(int id, int generation, FrameReason reason, Graph graph)
    {
        _reasons |= reason;
        int c = graph.Listener, gen = c == 0 ? 0 : graph.Nodes[c].Gen;
        for (int i = 0; i < _used; i++)
        {
            ref var item = ref _pending[i];
            if (item.Slot == id && item.Generation == generation && item.Reason == reason &&
                item.Computation == c && item.ComputationGeneration == gen)
            {
                item = item with { Requests = item.Requests + 1 };
                return;
            }
        }
        if (_used == SourceLimit) { _lost++; return; }
        _pending[_used++] = new FrameSource(id, generation, reason, c, gen, 1);
    }

    internal void Finish(FrameOutcome outcome, long start, FrameStats? stats)
    {
        int slot = (int)(_total % _frames.Length);
        _frames[slot] = new ProfiledFrame(++_total, outcome, _reasons, _layout, _paint, _used, _lost,
            Clock.Between(start, Clock.Now), stats);
        _pending.AsSpan(0, _used).CopyTo(_sources.AsSpan(slot * SourceLimit));
        _used = _lost = _layout = _paint = 0;
        _reasons = FrameReason.None;
        Restyled = false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _window?.StopProfile();
        _window = null;
    }
}

public sealed partial class SignalWindow
{
    internal FrameProfile? Profile;

    /// <summary>Starts recording this window's draw attempts and invalidations on its UI thread.</summary>
    /// <param name="capacity">How many attempts to retain, from 1 to 4096.</param>
    /// <returns>The recording. Dispose it on the same thread to stop.</returns>
    /// <remarks>Only one recording can be active per window. Earlier requests may have lost their node identity.</remarks>
    public FrameProfile StartFrameProfile(int capacity = 120)
    {
        if (!_dispatcher.CheckAccess() || _disposed || Profile != null)
        {
            throw new InvalidOperationException("Iodine: Start one profile on a live window on its UI thread.");
        }
        if (capacity is < 1 or > 4096) { throw new ArgumentOutOfRangeException(nameof(capacity), "Iodine: Use 1 to 4096 frames."); }
        Profile = new FrameProfile(this, capacity);
        _store.StartProfiling();
        return Profile;
    }

    internal void StopProfile()
    {
        if (!_dispatcher.CheckAccess()) { throw new InvalidOperationException("Iodine: Stop profiling on the window's thread."); }
        Profile = null;
        _store.StopProfiling();
    }

    bool DrawProfiled(FrameProfile profile)
    {
        long start = Clock.Now;
        try
        {
            bool drew = DrawFrame();
            var outcome = !drew ? FrameOutcome.Skipped : profile.Painted ? FrameOutcome.Repainted :
                profile.Restyled ? FrameOutcome.Restyled : FrameOutcome.Retained;
            profile.Finish(outcome, start, drew ? LastStats : null);
            return drew;
        }
        catch
        {
            profile.Finish(FrameOutcome.Failed, start, null);
            throw;
        }
    }

    void RecordReasons(Size vp, float scale, FrameProfile profile)
    {
        if (_repaint) { profile.Reason(FrameReason.WindowPaint); }
        if ((_store.Ui[_root.Id].Flags & UiFlags.PaintDirty) != 0) { profile.Reason(FrameReason.NodePaint); }
        if (NeedsLayout) { profile.Reason(FrameReason.Layout); }
        if (vp != _lastViewport) { profile.Reason(FrameReason.Viewport); }
        if (scale != _lastScale) { profile.Reason(FrameReason.Scale); }
        if (AtlasStale) { profile.Reason(FrameReason.Atlas); }
        if (_ringsReserved != RingShowsHere()) { profile.Reason(FrameReason.FocusRing); }
        if (BlinkDue) { profile.Reason(FrameReason.Blink); }
        if (BarsDue) { profile.Reason(FrameReason.Scrollbar); }
    }
}

internal sealed partial class UiStore
{
    int _profiles;

    internal void StartProfiling()
    {
        if (++_profiles == 1) { Tree.Dirtied = RecordLayout; }
    }

    internal void StopProfiling()
    {
        if (--_profiles == 0) { Tree.Dirtied = null; }
    }

    void RecordLayout(int id) => RecordSource(RootOf(id), id, FrameReason.Layout);

    void RecordSource(int root, int id, FrameReason reason)
    {
        if (_windows.TryGetValue(root, out var window)) { window.Profile?.Source(id, Tree.Generation(id), reason, Graph); }
    }
}
