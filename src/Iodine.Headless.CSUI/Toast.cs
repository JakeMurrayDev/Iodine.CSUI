using System.Diagnostics;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>How urgently a toast is said: <see cref="High"/> interrupts what a screen reader is reading.</summary>
public enum ToastPriority : byte
{
    /// <summary>Said once whatever is being read is done.</summary>
    Low,
    /// <summary>Said at once, and the toast is a dialog that asks for attention (an alert dialog).</summary>
    High,
}

/// <summary>A toast's button that does something (Undo, Retry): its text and what pressing it does.</summary>
public sealed record ToastAction(string Label, Action OnClick);

/// <summary>
/// What a toast says and does, for <see cref="Toasts.Add"/> and <see cref="Toasts.Update(string, ToastOptions)"/>. Only
/// what is set is applied: an update that sets the title leaves the description as it was, and setting a value to null
/// clears it. A string is a toast with that description.
/// </summary>
public sealed class ToastOptions
{
    [Flags]
    internal enum Field : ushort
    {
        Id = 1, Title = 2, Description = 4, Type = 8, Timeout = 16, Priority = 32, Action = 64, Anchor = 128, Data = 256,
        OnClose = 512, OnRemove = 1024,
    }

    Field _set;
    string? _id, _title, _description, _type;
    TimeSpan? _timeout;
    ToastPriority _priority;
    ToastAction? _action;
    Node _anchor;
    object? _data;
    Action? _onClose, _onRemove;

    /// <summary>Its id: adding with the id of a toast still shown updates that toast. Made up when not given.</summary>
    public string? Id { get => _id; init { _id = value; _set |= Field.Id; } }
    /// <summary>What its title part shows, and the name a screen reader gives it.</summary>
    public string? Title { get => _title; init { _title = value; _set |= Field.Title; } }
    /// <summary>What its description part shows.</summary>
    public string? Description { get => _description; init { _description = value; _set |= Field.Description; } }
    /// <summary>A kind of the app's own, for styles ("success", "error"); "loading" keeps it until it is updated or closed.</summary>
    public string? Type { get => _type; init { _type = value; _set |= Field.Type; } }
    /// <summary>How long it shows before it closes by itself: null for the manager's <see cref="Toasts.Timeout"/>, zero for never.</summary>
    public TimeSpan? Timeout { get => _timeout; init { _timeout = value; _set |= Field.Timeout; } }
    /// <summary>How urgently it is said. Low by default.</summary>
    public ToastPriority Priority { get => _priority; init { _priority = value; _set |= Field.Priority; } }
    /// <summary>Its action button's text and what pressing it does.</summary>
    public ToastAction? Action { get => _action; init { _action = value; _set |= Field.Action; } }
    /// <summary>The node it is placed beside (<see cref="Toasts.Positioner"/>): an anchored toast isn't swiped away.</summary>
    public Node Anchor { get => _anchor; init { _anchor = value; _set |= Field.Anchor; } }
    /// <summary>Anything of the app's own that its parts show, replaced whole by an update.</summary>
    public object? Data { get => _data; init { _data = value; _set |= Field.Data; } }
    /// <summary>Called as it starts closing, however it closes.</summary>
    public Action? OnClose { get => _onClose; init { _onClose = value; _set |= Field.OnClose; } }
    /// <summary>Called as it leaves, once its exit has run.</summary>
    public Action? OnRemove { get => _onRemove; init { _onRemove = value; _set |= Field.OnRemove; } }

    internal bool Has(Field f) => (_set & f) != 0;

    /// <summary>A copy with <paramref name="type"/> set, and the timeout marked set (for a promise's later states).</summary>
    internal ToastOptions WithType(string type, bool timeoutSet)
    {
        var o = (ToastOptions)MemberwiseClone();
        o._type = type;
        o._set |= Field.Type;
        if (timeoutSet)
        {
            o._set |= Field.Timeout;
        }

        return o;
    }

    /// <summary>A toast with <paramref name="description"/> as its description.</summary>
    public static implicit operator ToastOptions(string description) => new() { Description = description };
}

/// <summary>
/// What a toast shows while a task runs (<see cref="Loading"/>), once it finishes (<see cref="Success"/>, given its
/// result) and if it fails (<see cref="Error"/>). A string is the toast's description.
/// </summary>
public sealed class ToastPromiseOptions<T>
{
    public required ToastOptions Loading { get; init; }
    public required Func<T, ToastOptions> Success { get; init; }
    public required Func<Exception, ToastOptions> Error { get; init; }
}

/// <summary>
/// One toast, from <see cref="Toasts.Add"/> until it has left: what it says, read as signals, and where it is in the
/// stack, for the styles that fan the stack out or fold it.
/// </summary>
public sealed class Toast
{
    readonly Toasts _owner;
    internal readonly Signal<string?> TitleValue, DescriptionValue, TypeValue;
    internal readonly Signal<ToastAction?> ActionValue;
    internal readonly Signal<ToastPriority> PriorityValue;
    internal readonly Signal<object?> DataValue;
    internal readonly Signal<TransitionStatus> StatusValue = Signal(TransitionStatus.Starting);
    internal readonly Signal<bool> LimitedValue = Signal(false), BehindValue = Signal(false), SwipingValue = Signal(false);
    internal readonly Signal<int> IndexValue = Signal(0);
    internal readonly Signal<float> OffsetValue = Signal(0f), HeightValue = Signal(0f);
    internal readonly Signal<Point> MovementValue = Signal(default(Point));
    internal readonly Signal<SwipeDirection?> SwipeValue = Signal<SwipeDirection?>(null);
    internal readonly Signal<AnchorPlacement> PlacementValue = Signal(default(AnchorPlacement));
    internal TimeSpan? TimeoutValue;
    internal Action? OnClose, OnRemove;
    internal readonly Node AnchorNode;
    internal readonly bool Anchored;
    internal int UpdateKey, VisibleIndex;
    // Its auto-dismiss timer, in dispatcher ticks: the full delay, what is left, when it last started, and whether it runs.
    internal long Delay, Remaining, Started;
    internal bool HasTimer, Running;
    // Its parts, once built.
    internal Node Root, TitleNode, DescriptionNode, ArrowNode;
    internal SwipeDirection[] Swipe = [];

    internal Toast(Toasts owner, string id, ToastOptions o)
    {
        _owner = owner;
        Id = id;
        TitleValue = Signal(o.Title);
        DescriptionValue = Signal(o.Description);
        TypeValue = Signal(o.Type);
        ActionValue = Signal(o.Action);
        PriorityValue = Signal(o.Priority);
        DataValue = Signal(o.Data);
        TimeoutValue = o.Timeout;
        OnClose = o.OnClose;
        OnRemove = o.OnRemove;
        AnchorNode = o.Anchor;
        Anchored = o.Has(ToastOptions.Field.Anchor);
    }

    /// <summary>Its id, given or made up.</summary>
    public string Id { get; }
    /// <summary>What its title part shows. Read as a signal.</summary>
    public string? Title => TitleValue.Value;
    /// <summary>What its description part shows. Read as a signal.</summary>
    public string? Description => DescriptionValue.Value;
    /// <summary>The app's own kind for it ("success", "error", "loading"). Read as a signal.</summary>
    public string? Type => TypeValue.Value;
    /// <summary>How urgently it is said. Read as a signal.</summary>
    public ToastPriority Priority => PriorityValue.Value;
    /// <summary>Its action button's text and what pressing it does. Read as a signal.</summary>
    public ToastAction? Action => ActionValue.Value;
    /// <summary>The app's own data for it. Read as a signal.</summary>
    public object? Data => DataValue.Value;
    /// <summary>The node it is placed beside, when it is anchored.</summary>
    public Node Anchor => AnchorNode;
    /// <summary>
    /// Starting until its root has shown a frame, Ending from closing until its exit has run, None between. Read as a signal.
    /// </summary>
    public TransitionStatus Status => StatusValue.Value;
    /// <summary>
    /// Whether it is past the manager's <see cref="Toasts.Limit"/>: still in the stack but inert, for styles to hide. Read
    /// as a signal.
    /// </summary>
    public bool Limited => LimitedValue.Value;
    /// <summary>
    /// Where it is in the stack, the newest 0, counting only toasts that aren't closing; a closing toast keeps its place
    /// counting them all. Read as a signal.
    /// </summary>
    public int Index => IndexValue.Value;
    /// <summary>Whether a newer toast that isn't closing is in front of it. Read as a signal.</summary>
    public bool Behind => BehindValue.Value;
    /// <summary>The heights of the toasts in front of it, added up: how far down a fanned-out stack puts it. Read as a signal.</summary>
    public float OffsetY => OffsetValue.Value;
    /// <summary>Its root's laid-out height, 0 until measured and while it closes. Read as a signal.</summary>
    public float Height => HeightValue.Value;
    /// <summary>Whether it is being swiped. Read as a signal.</summary>
    public bool Swiping => SwipingValue.Value;
    /// <summary>The direction it is being swiped in, or was swiped away in; null otherwise. Read as a signal.</summary>
    public SwipeDirection? SwipeDirection => SwipeValue.Value;
    /// <summary>How far it has been dragged by a swipe; zero at rest, and where it was let go once swiped away. Read as a signal.</summary>
    public Point SwipeMovement => MovementValue.Value;
    /// <summary>Where an anchored toast's positioner landed. Read as a signal.</summary>
    public AnchorPlacement Placement => PlacementValue.Value;

    /// <summary>Close it, as its close button does.</summary>
    public void Close() => _owner.Close(Id);

    internal bool Ending => StatusValue.Peek() == TransitionStatus.Ending;
}

/// <summary>
/// Toasts: short messages that show in a stack and close by themselves. The manager holds them; anything on the UI
/// thread adds, updates and closes them, and the parts show them:
/// <code>
/// var toasts = new Toasts();
/// toasts.Viewport(Div().Fixed().Right(16).Bottom(16), t => toasts.Root(t, Div().P(12).Children(
///     toasts.Title(t), toasts.Description(t), toasts.Close(t, Div().Label("Close").Child(Text("×"))))));
/// toasts.Add(new ToastOptions { Title = "Saved", Description = "Board.txt is in Documents" });
/// </code>
/// <para>The newest shows in front. Each closes after <see cref="Timeout"/> unless it is loading or its own timeout
/// is zero; the time waits while the pointer is over the stack, while focus from the keyboard is in it, and while the
/// window isn't active. The stack is <see cref="Expanded"/> while hovered or focused (its parts hold
/// <see cref="NodeStates.Open"/>), for styles to fan it out with each toast's <see cref="Toast.OffsetY"/> and fold it
/// with its <see cref="Toast.Index"/>. Past <see cref="Limit"/>, older toasts stay but are inert. A toast closes by its
/// close part, Escape while focus is in it, a swipe, or code. F6 takes focus to the stack from anywhere in the window,
/// and Tab out of it gives focus back. Each toast is said to assistive technology as it shows, at once for a
/// high-priority one.</para>
/// </summary>
public sealed class Toasts
{
    static readonly SwipeDirection[] DefaultSwipe = [SwipeDirection.Down, SwipeDirection.Right];
    const float SwipeThreshold = 40, ReverseCancel = 10;

    readonly Signal<Toast[]> _list = Signal(Array.Empty<Toast>());
    readonly Signal<bool> _hovering = Signal(false), _focused = Signal(false);
    readonly Signal<float> _frontHeight = Signal(0f);
    readonly Ticker _ticker;
    TimeSpan _timeout = TimeSpan.FromSeconds(5);
    int _limit = 3, _counter;
    bool _windowActive = true, _paused, _touch, _leaveDeferred;
    Node _viewport, _previous;

    // A swipe in progress: the toast, where the drag is measured from, the baseline a turn back is measured from, the
    // last position, the offset it started at, and what the gesture has decided so far.
    Toast? _swiped;
    Point _origin, _baseline, _last, _initial;
    bool _real, _firstMove, _cancelled;
    byte _lock;   // 0 none, 1 horizontal, 2 vertical
    SwipeDirection? _armed;
    float _armedBy;

    /// <summary>A manager with no toasts, closing them after five seconds and showing three at once.</summary>
    public Toasts() => _ticker = Ticker(Fire);

    /// <summary>How long a toast shows before it closes by itself, unless it says otherwise. Toasts already shown keep theirs.</summary>
    public TimeSpan Timeout
    {
        get => _timeout;
        set => _timeout = value;
    }

    /// <summary>How many toasts show at once: older ones stay in the stack, limited and inert. Three by default.</summary>
    public int Limit
    {
        get => _limit;
        set
        {
            if (_limit == value)
            {
                return;
            }

            _limit = value;
            using (BatchScope())
            {
                Derive(_list.Peek(), limits: true);
            }
        }
    }

    /// <summary>The toasts, newest first, closing ones included until they have left. Read as a signal.</summary>
    public IReadOnlyList<Toast> List => _list.Value;

    /// <summary>Whether the stack is open: the pointer is over it, or focus from the keyboard is in it. Read as a signal.</summary>
    public bool Expanded => _hovering.Value || _focused.Value;

    /// <summary>The front toast's height once measured, else 0: what a folded stack is as tall as. Read as a signal.</summary>
    public float FrontmostHeight => _frontHeight.Value;

    /// <summary>The toast with <paramref name="id"/>, or null.</summary>
    public Toast? Find(string id)
    {
        var list = _list.Peek();
        int at = IndexOf(list, id);
        return at < 0 ? null : list[at];
    }

    // ---------------------------------------------------------------- adding, updating, closing

    /// <summary>
    /// Show a toast and return its id. Given the id of a toast still shown, updates that one instead, and its time
    /// starts again; given the id of one closing, that one goes at once (with no <see cref="ToastOptions.OnRemove"/>)
    /// and a new one shows.
    /// </summary>
    public string Add(ToastOptions options)
    {
        string id = string.IsNullOrEmpty(options.Id) ? $"toast-{++_counter}" : options.Id;
        var list = _list.Peek();
        int at = IndexOf(list, id);
        using (BatchScope())
        {
            if (at >= 0)
            {
                var shown = list[at];
                if (!shown.Ending)
                {
                    Apply(shown, options, upsert: true);
                    return id;
                }
                list = Without(list, at);
            }
            var toast = new Toast(this, id, options);
            var next = new Toast[list.Length + 1];
            next[0] = toast;
            list.CopyTo(next, 1);
            _list.Value = next;
            Derive(next, limits: true);
            Schedule(toast);
            Announce(toast);
        }
        return id;
    }

    /// <summary>
    /// Change what the toast with <paramref name="id"/> says or does: only what <paramref name="changes"/> sets. Nothing
    /// happens to a toast that is closing or gone, so a closed toast stays closed. Its time starts again when its timeout
    /// is set, or it stops loading.
    /// </summary>
    public void Update(string id, ToastOptions changes)
    {
        var list = _list.Peek();
        int at = IndexOf(list, id);
        if (at < 0 || list[at].Ending)
        {
            return;
        }

        using (BatchScope())
        {
            Apply(list[at], changes, upsert: false);
        }
    }

    /// <summary>
    /// Change the toast with <paramref name="id"/> by what <paramref name="changes"/> makes of it, called once. Nothing
    /// happens, and the function isn't called, for a toast that is closing or gone.
    /// </summary>
    public void Update(string id, Func<Toast, ToastOptions> changes)
    {
        var toast = Find(id);
        if (toast is null || toast.Ending)
        {
            return;
        }

        var made = changes(toast);
        if (toast.Ending || IndexOf(_list.Peek(), id) < 0)
        {
            return;   // closed inside the function: stays closed
        }

        using (BatchScope())
        {
            Apply(toast, made, upsert: false);
        }
    }

    /// <summary>
    /// Close the toast with <paramref name="id"/>, or every toast when it is null: each plays its exit, then leaves. Focus
    /// in the toast closed moves to the next one, or back to where it was before F6.
    /// </summary>
    public void Close(string? id = null)
    {
        var list = _list.Peek();
        if (id is null)
        {
            CloseAll(list);
            return;
        }
        int at = IndexOf(list, id);
        if (at < 0 || list[at].Ending)
        {
            return;
        }

        var toast = list[at];
        using (BatchScope())
        {
            StopTimer(toast);
            toast.StatusValue.Value = TransitionStatus.Ending;
            toast.HeightValue.Value = 0;
            Derive(list, limits: true);
            if (!AnyOpen(list))
            {
                ClearInteraction();
            }

            toast.OnClose?.Invoke();
            HandOff(list, at);
        }
    }

    void CloseAll(Toast[] list)
    {
        using (BatchScope())
        {
            bool focusInside = FocusInside();
            foreach (var t in list)
            {
                t.HasTimer = t.Running = false;
            }

            _paused = false;
            _ticker.Stop();
            Span<bool> was = list.Length <= 64 ? stackalloc bool[list.Length] : new bool[list.Length];
            for (int i = 0; i < list.Length; i++)
            {
                was[i] = list[i].Ending;
                list[i].StatusValue.Value = TransitionStatus.Ending;
                list[i].HeightValue.Value = 0;
            }
            Derive(list, limits: true);
            ClearInteraction();
            for (int i = 0; i < list.Length; i++)
            {
                if (!was[i])
                {
                    list[i].OnClose?.Invoke();
                }
            }

            if (focusInside)
            {
                ReturnFocus();
            }
        }
    }

    /// <summary>
    /// Show a toast while <paramref name="task"/> runs (its type "loading", so it waits), then update it from its result
    /// (type "success") or its exception (type "error"), each with a timeout of its own or the manager's. Returns the
    /// task's result once the toast shows it; a failed task's exception is thrown again. A toast closed meanwhile stays
    /// closed.
    /// </summary>
    public async Task<T> Promise<T>(Task<T> task, ToastPromiseOptions<T> options)
    {
        string id = Add(options.Loading.WithType("loading", timeoutSet: false));
        T value;
        try
        {
            value = await task;
        }
        catch (Exception e)
        {
            Update(id, options.Error(e).WithType("error", timeoutSet: true));
            throw;
        }
        Update(id, options.Success(value).WithType("success", timeoutSet: true));
        return value;
    }

    void Apply(Toast t, ToastOptions o, bool upsert)
    {
        string? type = t.TypeValue.Peek();
        long duration = Duration(t);
        bool said = false;
        if (o.Has(ToastOptions.Field.Title)) { said |= t.TitleValue.Peek() != o.Title; t.TitleValue.Value = o.Title; }
        if (o.Has(ToastOptions.Field.Description)) { said |= t.DescriptionValue.Peek() != o.Description; t.DescriptionValue.Value = o.Description; }
        if (o.Has(ToastOptions.Field.Type))
        {
            t.TypeValue.Value = o.Type;
        }

        if (o.Has(ToastOptions.Field.Timeout))
        {
            t.TimeoutValue = o.Timeout;
        }

        if (o.Has(ToastOptions.Field.Priority))
        {
            t.PriorityValue.Value = o.Priority;
        }

        if (o.Has(ToastOptions.Field.Action))
        {
            t.ActionValue.Value = o.Action;
        }

        if (o.Has(ToastOptions.Field.Data))
        {
            t.DataValue.Value = o.Data;
        }

        if (o.Has(ToastOptions.Field.OnClose))
        {
            t.OnClose = o.OnClose;
        }

        if (o.Has(ToastOptions.Field.OnRemove))
        {
            t.OnRemove = o.OnRemove;
        }

        t.UpdateKey++;
        long next = Duration(t);
        bool timed = !t.Ending && t.TypeValue.Peek() != "loading" && next > 0;
        if (timed && (!t.HasTimer || next != duration || o.Has(ToastOptions.Field.Timeout) || type == "loading" || upsert))
        {
            Schedule(t);
        }
        else if (!timed && t.HasTimer)
        {
            StopTimer(t);
        }

        if (said)
        {
            Announce(t);
        }
    }

    /// <summary>Its root's exit has run: it leaves the list, and is told.</summary>
    internal void Remove(Toast t)
    {
        var list = _list.Peek();
        int at = Array.IndexOf(list, t);
        if (at < 0)
        {
            return;
        }

        using (BatchScope())
        {
            t.OnRemove?.Invoke();
            list = _list.Peek();
            at = Array.IndexOf(list, t);
            if (at < 0)
            {
                return;
            }

            list = Without(list, at);
            _list.Value = list;
            Derive(list, limits: false);
            if (list.Length == 0)
            {
                ClearInteraction();
            }

            if (_leaveDeferred && !_touch && !AnyEnding(list))
            {
                Collapse();
            }
        }
    }

    // ---------------------------------------------------------------- the list and what each toast reads from it

    static int IndexOf(Toast[] list, string id)
    {
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    static Toast[] Without(Toast[] list, int at)
    {
        var next = new Toast[list.Length - 1];
        Array.Copy(list, 0, next, 0, at);
        Array.Copy(list, at + 1, next, at, list.Length - at - 1);
        return next;
    }

    static bool AnyOpen(Toast[] list)
    {
        foreach (var t in list)
        {
            if (!t.Ending)
            {
                return true;
            }
        }

        return false;
    }

    static bool AnyEnding(Toast[] list)
    {
        foreach (var t in list)
        {
            if (t.Ending)
            {
                return true;
            }
        }

        return false;
    }

    // Each toast's place in the stack, the heights in front of it and, after an add, a close or a new limit, whether it
    // is past the limit: the first Limit toasts that aren't closing aren't, the rest are, closing ones keep theirs.
    void Derive(Toast[] list, bool limits)
    {
        int visible = 0;
        float offset = 0;
        for (int i = 0; i < list.Length; i++)
        {
            var t = list[i];
            bool ending = t.Ending;
            t.VisibleIndex = ending ? -1 : visible;
            t.IndexValue.Value = ending ? i : visible;
            t.BehindValue.Value = !ending && visible > 0;
            t.OffsetValue.Value = offset;
            offset += t.HeightValue.Peek();
            if (!ending)
            {
                if (limits)
                {
                    t.LimitedValue.Value = visible >= _limit;
                }

                visible++;
            }
        }
        float front = list.Length > 0 ? list[0].HeightValue.Peek() : 0;
        _frontHeight.Value = front > 0 ? front : 0;
    }

    void Measured(Toast t, float height)
    {
        if (t.Ending || t.HeightValue.Peek() == height)
        {
            return;
        }

        using (BatchScope())
        {
            t.HeightValue.Value = height;
            Derive(_list.Peek(), limits: false);
        }
    }

    // ---------------------------------------------------------------- timers: one ticker for the soonest

    long Duration(Toast t) => Dispatcher.Ticks(t.TimeoutValue ?? _timeout) is var d and > 0 ? d : 0;

    bool Waiting => _hovering.Peek() || _focused.Peek() || !_windowActive;

    void Schedule(Toast t)
    {
        long d = t.TypeValue.Peek() == "loading" ? 0 : Duration(t);
        if (d <= 0)
        {
            StopTimer(t);
            return;
        }
        t.HasTimer = true;
        t.Delay = t.Remaining = d;
        t.Started = Dispatcher.Current.Now;
        // Made while the stack waits: it starts, from its full time, when the stack stops waiting.
        if (Waiting)
        {
            t.Running = false;
            _paused = true;
        }
        else
        {
            t.Running = true;
        }

        Rearm();
    }

    void StopTimer(Toast t)
    {
        if (!t.HasTimer)
        {
            return;
        }

        t.HasTimer = t.Running = false;
        if (!AnyTimer())
        {
            _paused = false;
        }

        Rearm();
    }

    bool AnyTimer()
    {
        foreach (var t in _list.Peek())
        {
            if (t.HasTimer)
            {
                return true;
            }
        }

        return false;
    }

    void Pause()
    {
        if (_paused)
        {
            return;
        }

        _paused = true;
        long now = Dispatcher.Current.Now;
        foreach (var t in _list.Peek())
        {
            if (t.HasTimer && t.Running)
            {
                t.Remaining = Math.Max(t.Remaining - (now - t.Started), 0);
                t.Running = false;
            }
        }

        _ticker.Stop();
    }

    void Resume()
    {
        if (!_paused)
        {
            return;
        }

        _paused = false;
        long now = Dispatcher.Current.Now;
        foreach (var t in _list.Peek())
        {
            if (t.HasTimer)
            {
                // Out of time while waiting (a sleeping machine, a clock that jumped): it starts again rather than closing at once.
                if (t.Remaining <= 0)
                {
                    t.Remaining = t.Delay;
                }

                t.Started = now;
                t.Running = true;
            }
        }

        Rearm();
    }

    void Rearm()
    {
        long soonest = long.MaxValue;
        foreach (var t in _list.Peek())
        {
            if (t.HasTimer && t.Running)
            {
                soonest = Math.Min(soonest, t.Started + t.Remaining);
            }
        }

        if (soonest == long.MaxValue)
        {
            _ticker.Stop();
            return;
        }
        long wait = Math.Max(soonest - Dispatcher.Current.Now, 0);
        _ticker.Start(TimeSpan.FromSeconds((double)wait / Stopwatch.Frequency));
    }

    void Fire()
    {
        long now = Dispatcher.Current.Now;
        var list = _list.Peek();
        using (BatchScope())
        {
            foreach (var t in list)
            {
                if (t.HasTimer && t.Running && t.Started + t.Remaining <= now)
                {
                    t.HasTimer = t.Running = false;
                    Close(t.Id);
                }
            }

            if (!AnyTimer())
            {
                _paused = false;
            }

            Rearm();
        }
    }

    // ---------------------------------------------------------------- the stack opening and waiting

    void Enter()
    {
        _leaveDeferred = false;
        Pause();
        _hovering.Value = true;
    }

    // The pointer left: while a toast closes or a finger is down, the stack stays open until that is over.
    void Leave()
    {
        if (_touch || AnyEnding(_list.Peek()))
        {
            _leaveDeferred = true;
            return;
        }
        Collapse();
    }

    void Collapse()
    {
        _leaveDeferred = false;
        _hovering.Value = false;
        if (!_focused.Peek() && _windowActive)
        {
            Resume();
        }
    }

    void ClearInteraction()
    {
        _hovering.Value = false;
        _focused.Value = false;
    }

    // ---------------------------------------------------------------- focus

    bool FocusInside()
    {
        if (!_viewport.IsAlive)
        {
            return false;
        }

        var focused = _viewport.FocusedInWindow();
        return focused.IsAlive && _viewport.Contains(focused) && focused.IsFocusVisible();
    }

    void ReturnFocus()
    {
        var to = _previous;
        _previous = default;
        if (to.IsAlive && to.IsInWindow())
        {
            to.Focus();
        }
    }

    // The toast at `at` closed: focus from the keyboard in the stack goes to the nearest open toast after it, else
    // before it, else back to where it was before F6.
    void HandOff(Toast[] list, int at)
    {
        if (!FocusInside())
        {
            return;
        }

        for (int i = at + 1; i < list.Length; i++)
        {
            if (Takes(list[i])) { list[i].Root.Focus(); return; }
        }

        for (int i = at - 1; i >= 0; i--)
        {
            if (Takes(list[i])) { list[i].Root.Focus(); return; }
        }

        ReturnFocus();
    }

    static bool Takes(Toast t) => !t.Ending && !t.LimitedValue.Peek() && t.Root.IsAlive;

    Node FirstToast()
    {
        foreach (var t in _list.Peek())
        {
            if (Takes(t))
            {
                return t.Root;
            }
        }

        return default;
    }

    // F6 from anywhere in the window: focus to the stack, which opens and waits, remembering where focus was.
    bool WindowKey(KeyDownEvent k)
    {
        if (k.Key != Key.F6 || k.Modifiers != Modifiers.None || _list.Peek().Length == 0 || !_viewport.IsAlive)
        {
            return false;
        }

        var focused = _viewport.FocusedInWindow();
        if (focused == _viewport)
        {
            return false;
        }

        _previous = focused;
        Pause();
        _focused.Value = true;
        _viewport.Focus();
        return true;
    }

    // Tab in the stack: from the viewport into the first toast, and, after F6, out of the stack back to where focus was.
    bool ViewportKey(KeyDownEvent k)
    {
        if (k.Key != Key.Tab || (k.Modifiers & ~Modifiers.Shift) != 0)
        {
            return false;
        }

        bool back = (k.Modifiers & Modifiers.Shift) != 0;
        var focused = _viewport.FocusedInWindow();
        if (focused == _viewport)
        {
            var first = back ? default : FirstToast();
            if (first.IsAlive)
            {
                first.Focus();
            }
            else
            {
                ReturnFocus();
            }

            return true;
        }
        if (!_previous.IsAlive || !focused.IsAlive)
        {
            return false;
        }

        var next = focused.NextTabStop(back);
        if (next.IsAlive && next != _viewport && _viewport.Contains(next))
        {
            return false;
        }

        ReturnFocus();
        return true;
    }

    // Focus from the keyboard coming into the stack opens it and makes it wait; focus leaving it lets it go on.
    void FocusMoved(Node now)
    {
        if (now.IsAlive && _viewport.Contains(now))
        {
            if (!_focused.Peek() && now.IsFocusVisible())
            {
                Pause();
                _focused.Value = true;
            }
        }
        else if (_focused.Peek())
        {
            _focused.Value = false;
            if (!_hovering.Peek() && _windowActive)
            {
                Resume();
            }
        }
    }

    void WindowActive(bool active)
    {
        _windowActive = active;
        if (!active)
        {
            Pause();
        }
        else if (!_hovering.Peek() && !_focused.Peek())
        {
            Resume();
        }
    }

    // ---------------------------------------------------------------- the pointer, and swiping

    void Pointer(WindowPointerEvent e)
    {
        if (_swiped is { } swiped)
        {
            if (e.Phase == PointerPhase.Move)
            {
                SwipeMove(swiped, e.Position);
            }
            else if (e.Phase == PointerPhase.Up)
            {
                SwipeUp(swiped);
            }
            else if (e.Phase == PointerPhase.Leave)
            {
                SnapBack(swiped);
            }
        }
        bool inside = e.Target.IsAlive && _viewport.Contains(e.Target);
        switch (e.Phase)
        {
            case PointerPhase.Down:
                if (e.Pointer == PointerKind.Touch)
                {
                    if (inside)
                    {
                        _touch = true;
                    }
                    else if (_list.Peek().Length > 0)
                    {
                        // A finger down elsewhere: the stack folds and goes on, as a phone's would.
                        _hovering.Value = false;
                        _focused.Value = false;
                        Resume();
                    }
                }
                if (inside && e.Button == MouseButton.Left)
                {
                    SwipeDown(in e);
                }

                break;
            case PointerPhase.Move:
                if (inside && !_hovering.Peek())
                {
                    Enter();
                }

                break;
            case PointerPhase.Up:
                if (e.Pointer == PointerKind.Touch && _touch)
                {
                    _touch = false;
                    if (_leaveDeferred && !AnyEnding(_list.Peek()))
                    {
                        Collapse();
                    }
                }
                break;
        }
    }

    void SwipeDown(in WindowPointerEvent e)
    {
        Toast? toast = null;
        foreach (var t in _list.Peek())
        {
            if (t.Root.IsAlive && t.Root.Contains(e.Target)) { toast = t; break; }
        }

        if (toast is null || toast.Ending)
        {
            return;
        }

        if (e.Pointer == PointerKind.Touch)
        {
            Pause();
        }

        if (toast.Swipe.Length == 0)
        {
            return;
        }
        // A press on what takes presses of its own (a button, a link, a field) is that, not a swipe.
        for (var n = e.Target; n.IsAlive && n != toast.Root; n = n.Parent)
        {
            if (n.IsInteractive())
            {
                return;
            }
        }

        _swiped = toast;
        _origin = _baseline = _last = e.Position;
        _initial = toast.MovementValue.Peek();
        _real = _cancelled = false;
        _firstMove = true;
        _lock = 0;
        _armed = null;
        Enter();
        toast.SwipingValue.Value = true;
    }

    static float Displacement(SwipeDirection d, float dx, float dy) => d switch
    {
        SwipeDirection.Up => -dy,
        SwipeDirection.Down => dy,
        SwipeDirection.Left => -dx,
        _ => dx,
    };

    static bool Allows(SwipeDirection[] list, SwipeDirection d) => Array.IndexOf(list, d) >= 0;

    void SwipeMove(Toast t, Point p)
    {
        // The first move measures from where it is, so the time between press and move isn't counted.
        if (_firstMove)
        {
            _origin = p;
            _firstMove = false;
        }
        // Moving back toward the baseline moves it: a turn back is measured from the furthest point reached.
        float mx = p.X - _last.X, my = p.Y - _last.Y;
        if (my < 0 && p.Y > _baseline.Y || my > 0 && p.Y < _baseline.Y)
        {
            _baseline = _baseline with { Y = p.Y };
        }

        if (mx < 0 && p.X > _baseline.X || mx > 0 && p.X < _baseline.X)
        {
            _baseline = _baseline with { X = p.X };
        }

        _last = p;
        float dx = p.X - _origin.X, dy = p.Y - _origin.Y;
        float cx = p.X - _baseline.X, cy = p.Y - _baseline.Y;
        var allowed = t.Swipe;
        bool xAxis = Allows(allowed, SwipeDirection.Left) || Allows(allowed, SwipeDirection.Right);
        bool yAxis = Allows(allowed, SwipeDirection.Up) || Allows(allowed, SwipeDirection.Down);
        if (!_real && dx * dx + dy * dy >= 1)
        {
            _real = true;
            if (xAxis && yAxis)
            {
                _lock = MathF.Abs(dx) > MathF.Abs(dy) ? (byte)1 : (byte)2;
            }
        }
        if (_armed is null)
        {
            SwipeDirection? candidate = _lock switch
            {
                2 => dy > 0 ? SwipeDirection.Down : dy < 0 ? SwipeDirection.Up : null,
                1 => dx > 0 ? SwipeDirection.Right : dx < 0 ? SwipeDirection.Left : null,
                _ => MathF.Abs(dx) >= MathF.Abs(dy) ? (dx > 0 ? SwipeDirection.Right : SwipeDirection.Left)
                    : dy > 0 ? SwipeDirection.Down : SwipeDirection.Up,
            };
            if (candidate is { } c && Allows(allowed, c))
            {
                _armed = c;
                _armedBy = Displacement(c, cx, cy);
                t.SwipeValue.Value = c;
            }
        }
        else
        {
            var armed = _armed.Value;
            float now = Displacement(armed, cx, cy);
            if (now > SwipeThreshold)
            {
                _cancelled = false;
                t.SwipeValue.Value = armed;
            }
            else if (!(Allows(allowed, SwipeDirection.Left) && Allows(allowed, SwipeDirection.Right))
                && !(Allows(allowed, SwipeDirection.Up) && Allows(allowed, SwipeDirection.Down))
                && _armedBy - now >= ReverseCancel)
            {
                _cancelled = true;
            }
        }
        // A way it can't be swiped resists: it moves by the root of how far the pointer went.
        float ox = dx > 0 && !Allows(allowed, SwipeDirection.Right) || dx < 0 && !Allows(allowed, SwipeDirection.Left)
            ? MathF.Sign(dx) * MathF.Sqrt(MathF.Abs(dx)) : dx;
        float oy = dy > 0 && !Allows(allowed, SwipeDirection.Down) || dy < 0 && !Allows(allowed, SwipeDirection.Up)
            ? MathF.Sign(dy) * MathF.Sqrt(MathF.Abs(dy)) : dy;
        t.MovementValue.Value = new Point(
            _initial.X + (_lock != 2 && xAxis ? ox : 0),
            _initial.Y + (_lock != 1 && yAxis ? oy : 0));
    }

    void SwipeUp(Toast t)
    {
        _swiped = null;
        using (BatchScope())
        {
            t.SwipingValue.Value = false;
            if (_cancelled)
            {
                SnapBackNow(t);
                return;
            }
            var moved = t.MovementValue.Peek();
            float dx = moved.X - _initial.X, dy = moved.Y - _initial.Y;
            foreach (var d in t.Swipe)
            {
                if (Displacement(d, dx, dy) > SwipeThreshold)
                {
                    t.SwipeValue.Value = d;
                    Close(t.Id);   // its movement stays where it was let go, for the exit to go on from
                    return;
                }
            }

            SnapBackNow(t);
        }
    }

    void SnapBack(Toast t)
    {
        _swiped = null;
        using (BatchScope())
        {
            t.SwipingValue.Value = false;
            SnapBackNow(t);
        }
    }

    void SnapBackNow(Toast t)
    {
        t.MovementValue.Value = _initial;
        t.SwipeValue.Value = null;
    }

    // ---------------------------------------------------------------- saying it

    void Announce(Toast t)
    {
        if (!_viewport.IsAlive || !_viewport.IsInWindow())
        {
            return;
        }

        string? title = t.TitleValue.Peek(), description = t.DescriptionValue.Peek();
        string message = string.IsNullOrEmpty(title) ? description ?? ""
            : string.IsNullOrEmpty(description) ? title : $"{title}. {description}";
        if (message.Length == 0)
        {
            return;
        }
        // A high-priority toast interrupts, unless focus is in the stack: then it is read with the rest, politely.
        _viewport.Announce(message, t.PriorityValue.Peek() == ToastPriority.High && !_focused.Peek() ? LiveRegion.Assertive : LiveRegion.Polite);
    }

    // ---------------------------------------------------------------- parts

    /// <summary>
    /// The region the toasts show in: a landmark named "Notifications" that F6 reaches, holding a node made by
    /// <paramref name="toast"/> for each toast (a <see cref="Root"/>, or a <see cref="Positioner"/> holding one), newest
    /// first. Holds <see cref="NodeStates.Open"/> while the stack is expanded. Place it yourself (fixed in a corner,
    /// say).
    /// </summary>
    public Node Viewport(Node node, Func<Toast, Node> toast)
    {
        _viewport = node;
        node.Role(Role.Region).Label("Notifications").Focusable().TabStop(false);
        node.State(NodeStates.Open, () => Expanded);
        node.OnHover(on =>
        {
            if (on)
            {
                Enter();
            }
            else
            {
                Leave();
            }
        });
        node.OnKeyDown(ViewportKey);
        node.OnWindowKeyDown(WindowKey);
        node.OnWindowFocus(FocusMoved);
        node.OnWindowActive(WindowActive);
        node.OnWindowPointer(Pointer);
        node.For<Toast>(() => _list.Value, toast);
        return node;
    }

    /// <summary>
    /// A toast: a dialog (an alert dialog when its priority is high) named by its title and described by its description,
    /// a Tab stop that Escape closes while focus is in it. It holds <see cref="NodeStates.Starting"/> for its first frame
    /// and <see cref="NodeStates.Ending"/> from closing until its transitions have run, when it leaves; Open while the
    /// stack is expanded; and Dragging and Instant while swiped. A drag of 40 px in one of <paramref name="swipe"/> (down
    /// and right by default) closes it; one that turns back, or goes a way it can't, springs back. An anchored toast
    /// isn't swiped. Inert while <see cref="Toast.Limited"/>, and while it leaves.
    /// </summary>
    public Node Root(Toast t, Node node, SwipeDirection[]? swipe = null)
    {
        t.Root = node;
        t.Swipe = t.Anchored ? [] : swipe ?? DefaultSwipe;
        node.Bind(() => t.Priority, static (n, p) => n.Role(p == ToastPriority.High ? Role.AlertDialog : Role.Dialog)).Focusable();
        if (t.TitleNode.IsAlive)
        {
            node.LabelledBy(t.TitleNode);
        }

        if (t.DescriptionNode.IsAlive)
        {
            node.DescribedBy(t.DescriptionNode);
        }
        // Past the limit, or on its way out: drawn, and passed by.
        node.Inert(() => t.Limited || t.Status == TransitionStatus.Ending);
        // A high-priority toast was said at once; read in the stack only once focus is there.
        node.AccessibilityHidden(() => t.Priority == ToastPriority.High && !_focused.Value);
        node.State(NodeStates.Open | NodeStates.Dragging | NodeStates.Instant,
            () => (Expanded ? NodeStates.Open : 0) | (t.Swiping ? NodeStates.Dragging | NodeStates.Instant : 0));
        node.OnKeyDown(k =>
        {
            if (k.Key != Key.Escape || k.Modifiers != Modifiers.None)
            {
                return false;
            }

            Close(t.Id);
            return true;
        });
        var presence = new Presence(() => t.StatusValue.Value != TransitionStatus.Ending)
        {
            AnimateInitialOpen = true,
            Completed = opened => { if (!opened) { Remove(t); } },
        };
        presence.Part(node);
        Effect(() =>
        {
            if (presence.Status != TransitionStatus.Starting && t.StatusValue.Peek() == TransitionStatus.Starting)
            {
                t.StatusValue.Value = TransitionStatus.None;
            }
        });
        node.Bind(() => node.BoundsIn(node).Height, (_, h) => Measured(t, h));
        return node;
    }

    /// <summary>What the toast holds; Open while the stack is expanded.</summary>
    public Node Content(Toast t, Node node) => node.State(NodeStates.Open, () => Expanded);

    /// <summary>
    /// The toast's title, which names it: <paramref name="node"/>, or a text of <see cref="Toast.Title"/>, hidden while
    /// there is none.
    /// </summary>
    public Node Title(Toast t, Node? node = null)
    {
        if (node is not { } given)
        {
            given = Text(() => t.Title ?? "");
            given.Hidden(() => string.IsNullOrEmpty(t.Title));
        }
        t.TitleNode = given;
        if (t.Root.IsAlive)
        {
            t.Root.LabelledBy(given);
        }

        return given;
    }

    /// <summary>
    /// The toast's description, which describes it: <paramref name="node"/>, or a text of <see cref="Toast.Description"/>,
    /// hidden while there is none.
    /// </summary>
    public Node Description(Toast t, Node? node = null)
    {
        if (node is not { } given)
        {
            given = Text(() => t.Description ?? "");
            given.Hidden(() => string.IsNullOrEmpty(t.Description));
        }
        t.DescriptionNode = given;
        if (t.Root.IsAlive)
        {
            t.Root.DescribedBy(given);
        }

        return given;
    }

    /// <summary>
    /// The toast's action button, running <see cref="ToastAction.OnClick"/> when pressed; it doesn't close the toast. With
    /// no node given, a button showing <see cref="ToastAction.Label"/>, hidden while the toast has no action.
    /// </summary>
    public Node Action(Toast t, Node? node = null)
    {
        if (node is not { } given)
        {
            given = Div().Child(Text(() => t.Action?.Label ?? ""));
            given.Hidden(() => t.Action is null);
        }
        given.OnClick(_ => t.ActionValue.Peek()?.OnClick());
        return given;
    }

    /// <summary>
    /// A button that closes the toast. Hidden from assistive technology while the stack is folded, unless it has focus:
    /// a screen reader user reaches the stack by F6, which opens it.
    /// </summary>
    public Node Close(Toast t, Node node)
    {
        var focused = Signal(false);
        node.OnClick(_ => Close(t.Id));
        node.OnFocus(on => focused.Value = on);
        node.AccessibilityHidden(() => !Expanded && !focused.Value);
        return node;
    }

    /// <summary>
    /// The box an anchored toast (<see cref="ToastOptions.Anchor"/>) sits in, holding its <see cref="Root"/>: fixed
    /// against the window, drawn above everything, and placed beside the anchor (above it, centred, by default) as
    /// <paramref name="options"/> say, again in the same frame whenever the anchor moves.
    /// </summary>
    public Node Positioner(Toast t, Node node, PositionerOptions? options = null)
    {
        var o = options ?? new PositionerOptions();
        bool rtl = ReadingDirection.Value == TextDirection.RightToLeft;
        node.Fixed().Overlay(o.Layer);
        node.Bind(() => Place(t, node, o, rtl), static (n, at) =>
        {
            ref var s = ref n.StyleRef;
            s.Inset.Left = at.Position.X;
            s.Inset.Top = at.Position.Y;
        });
        return node;
    }

    static AnchorPlacement Place(Toast t, Node positioner, PositionerOptions o, bool rtl)
    {
        var anchor = t.AnchorNode;
        if (!anchor.IsAlive)
        {
            return t.PlacementValue.Peek();
        }

        var at = anchor.WindowBounds();
        var size = positioner.BoundsIn(positioner);
        var arrow = t.ArrowNode.IsAlive ? t.ArrowNode.BoundsIn(t.ArrowNode) : default;
        var q = new AnchorRequest(at.Box, new Size(size.Width, size.Height), new Bounds(0, 0, at.Window.Width, at.Window.Height))
        {
            AnchorClip = at.Clip,
            Side = o.Side ?? Side.Top,
            Align = o.Align ?? Alignment.Center,
            SideOffset = o.SideOffset,
            AlignOffset = o.AlignOffset,
            SideOffsetBy = o.SideOffsetBy,
            AlignOffsetBy = o.AlignOffsetBy,
            CollisionPadding = o.CollisionPadding,
            Collision = o.CollisionAvoidance ?? new CollisionAvoidance(),
            Sticky = o.Sticky,
            Rtl = rtl,
            Arrow = t.ArrowNode.IsAlive ? new Size(arrow.Width, arrow.Height) : null,
            ArrowPadding = o.ArrowPadding,
        };
        var placed = Anchoring.Place(in q);
        using (UntrackScope())
        {
            t.PlacementValue.Value = placed;
        }

        return placed;
    }

    /// <summary>An anchored toast's arrow, placed along the side it landed on, across from the anchor's middle as far as it can be.</summary>
    public Node Arrow(Toast t, Node node)
    {
        t.ArrowNode = node;
        node.Absolute().AccessibilityHidden();
        node.Bind(() => t.Placement, static (n, p) =>
        {
            ref var s = ref n.StyleRef;
            bool across = p.PhysicalSide is Side.Top or Side.Bottom;
            s.Inset.Left = across ? p.ArrowOffset : float.NaN;
            s.Inset.Top = across ? float.NaN : p.ArrowOffset;
        });
        return node;
    }
}
