using System.Diagnostics;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>Specifies how urgently a toast is said to assistive technology.</summary>
/// <remarks><see cref="High"/> interrupts what a screen reader is reading.</remarks>
public enum ToastPriority : byte
{
    /// <summary>Specifies a toast said once whatever is being read is done.</summary>
    Low,
    /// <summary>Specifies a toast said at once, which is a dialog that asks for attention (an alert dialog).</summary>
    High,
}

/// <summary>A toast's button that does something, such as Undo or Retry: its text and what pressing it does.</summary>
/// <param name="Label">The button's text.</param>
/// <param name="OnClick">What pressing the button does.</param>
public sealed record ToastAction(string Label, Action OnClick);

/// <summary>
/// What a toast says and does, for <see cref="Toasts.Add"/> and <see cref="Toasts.Update(string, ToastOptions)"/>.
/// </summary>
/// <remarks>Only what is set is applied: an update that sets the title leaves the description as it was, and setting a
/// value to <see langword="null"/> clears it. A string converts to options for a toast with that description.</remarks>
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

    /// <summary>Initializes a new instance of the <see cref="ToastOptions"/> class.</summary>
    public ToastOptions()
    {
    }

    /// <summary>Gets or initializes the toast's id.</summary>
    /// <value>The id, or <see langword="null"/> for one made up.</value>
    /// <remarks>Adding with the id of a toast still shown updates that toast.</remarks>
    public string? Id { get => _id; init { _id = value; _set |= Field.Id; } }
    /// <summary>Gets or initializes what the toast's title part shows, and the name a screen reader gives it.</summary>
    /// <value>The title, or <see langword="null"/> for none.</value>
    public string? Title { get => _title; init { _title = value; _set |= Field.Title; } }
    /// <summary>Gets or initializes what the toast's description part shows.</summary>
    /// <value>The description, or <see langword="null"/> for none.</value>
    public string? Description { get => _description; init { _description = value; _set |= Field.Description; } }
    /// <summary>Gets or initializes a kind of the app's own for the toast, for styles, such as "success" or "error".</summary>
    /// <value>The kind, or <see langword="null"/> for none.</value>
    /// <remarks>A toast of the kind "loading" stays until it is updated or closed.</remarks>
    public string? Type { get => _type; init { _type = value; _set |= Field.Type; } }
    /// <summary>Gets or initializes how long the toast shows before it closes by itself.</summary>
    /// <value>The time; <see langword="null"/> for the manager's <see cref="Toasts.Timeout"/>, and zero for never.</value>
    public TimeSpan? Timeout { get => _timeout; init { _timeout = value; _set |= Field.Timeout; } }
    /// <summary>Gets or initializes how urgently the toast is said.</summary>
    /// <value>The priority. The default is <see cref="ToastPriority.Low"/>.</value>
    public ToastPriority Priority { get => _priority; init { _priority = value; _set |= Field.Priority; } }
    /// <summary>Gets or initializes the toast's action button's text and what pressing it does.</summary>
    /// <value>The action, or <see langword="null"/> for none.</value>
    public ToastAction? Action { get => _action; init { _action = value; _set |= Field.Action; } }
    /// <summary>Gets or initializes the node the toast is placed beside, by <see cref="Toasts.Positioner"/>.</summary>
    /// <value>The node.</value>
    /// <remarks>An anchored toast isn't swiped away.</remarks>
    public Node Anchor { get => _anchor; init { _anchor = value; _set |= Field.Anchor; } }
    /// <summary>Gets or initializes anything of the app's own that the toast's parts show.</summary>
    /// <value>The data, or <see langword="null"/> for none.</value>
    /// <remarks>An update replaces it whole.</remarks>
    public object? Data { get => _data; init { _data = value; _set |= Field.Data; } }
    /// <summary>Gets or initializes the handler called as the toast starts closing, however it closes.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
    public Action? OnClose { get => _onClose; init { _onClose = value; _set |= Field.OnClose; } }
    /// <summary>Gets or initializes the handler called as the toast leaves, once its exit has run.</summary>
    /// <value>The handler, or <see langword="null"/> for none.</value>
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

    /// <summary>Converts a string to options for a toast with that description.</summary>
    /// <param name="description">The toast's description.</param>
    /// <returns>The options, with only the description set.</returns>
    public static implicit operator ToastOptions(string description) => new() { Description = description };
}

/// <summary>
/// What a toast shows while a task runs (<see cref="Loading"/>), once it finishes (<see cref="Success"/>, given its
/// result) and if it fails (<see cref="Error"/>).
/// </summary>
/// <typeparam name="T">The type of the task's result.</typeparam>
/// <remarks>Each is a <see cref="ToastOptions"/>, so a string gives the toast's description.</remarks>
public sealed class ToastPromiseOptions<T>
{
    /// <summary>Initializes a new instance of the <see cref="ToastPromiseOptions{T}"/> class.</summary>
    public ToastPromiseOptions()
    {
    }

    /// <summary>Gets or initializes what the toast shows while the task runs.</summary>
    /// <value>The options for the toast while it loads.</value>
    public required ToastOptions Loading { get; init; }

    /// <summary>Gets or initializes the function that makes what the toast shows once the task finishes, given its result.</summary>
    /// <value>The function.</value>
    public required Func<T, ToastOptions> Success { get; init; }

    /// <summary>Gets or initializes the function that makes what the toast shows if the task fails, given its exception.</summary>
    /// <value>The function.</value>
    public required Func<Exception, ToastOptions> Error { get; init; }
}

/// <summary>
/// What a toast shows while a task with no result runs (<see cref="Loading"/>), once it finishes (<see cref="Success"/>)
/// and if it fails (<see cref="Error"/>).
/// </summary>
/// <remarks>Each is a <see cref="ToastOptions"/>, so a string gives the toast's description.</remarks>
public sealed class ToastPromiseOptions
{
    /// <summary>Initializes a new instance of the <see cref="ToastPromiseOptions"/> class.</summary>
    public ToastPromiseOptions()
    {
    }

    /// <summary>Gets or initializes what the toast shows while the task runs.</summary>
    /// <value>The options for the toast while it loads.</value>
    public required ToastOptions Loading { get; init; }

    /// <summary>Gets or initializes what the toast shows once the task finishes.</summary>
    /// <value>The options for the toast then.</value>
    public required ToastOptions Success { get; init; }

    /// <summary>Gets or initializes the function that makes what the toast shows if the task fails, given its exception.</summary>
    /// <value>The function.</value>
    public required Func<Exception, ToastOptions> Error { get; init; }
}

/// <summary>One toast, from <see cref="Toasts.Add"/> until it has left.</summary>
/// <remarks>It holds what the toast says, read as signals, and where it is in the stack, for the styles that fan the
/// stack out or fold it.</remarks>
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
    internal long Delay, Remaining, Started;
    internal bool HasTimer, Running;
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

    /// <summary>Gets the toast's id, given or made up.</summary>
    /// <value>The id.</value>
    public string Id { get; }

    /// <summary>Gets what the toast's title part shows.</summary>
    /// <value>The title, or <see langword="null"/> for none.</value>
    /// <remarks>It is read as a signal.</remarks>
    public string? Title => TitleValue.Value;

    /// <summary>Gets what the toast's description part shows.</summary>
    /// <value>The description, or <see langword="null"/> for none.</value>
    /// <remarks>It is read as a signal.</remarks>
    public string? Description => DescriptionValue.Value;

    /// <summary>Gets the app's own kind for the toast, such as "success", "error" or "loading".</summary>
    /// <value>The kind, or <see langword="null"/> for none.</value>
    /// <remarks>It is read as a signal.</remarks>
    public string? Type => TypeValue.Value;

    /// <summary>Gets how urgently the toast is said.</summary>
    /// <value>The priority.</value>
    /// <remarks>It is read as a signal.</remarks>
    public ToastPriority Priority => PriorityValue.Value;

    /// <summary>Gets the toast's action button's text and what pressing it does.</summary>
    /// <value>The action, or <see langword="null"/> for none.</value>
    /// <remarks>It is read as a signal.</remarks>
    public ToastAction? Action => ActionValue.Value;

    /// <summary>Gets the app's own data for the toast.</summary>
    /// <value>The data, or <see langword="null"/> for none.</value>
    /// <remarks>It is read as a signal.</remarks>
    public object? Data => DataValue.Value;

    /// <summary>Gets the node the toast is placed beside, when it is anchored.</summary>
    /// <value>The node, or <see langword="default"/> for a toast that isn't anchored.</value>
    public Node Anchor => AnchorNode;

    /// <summary>Gets where the toast is in its transitions.</summary>
    /// <value><see cref="TransitionStatus.Starting"/> until its root has shown a frame, <see cref="TransitionStatus.Ending"/>
    /// from closing until its exit has run, and <see cref="TransitionStatus.None"/> between.</value>
    /// <remarks>It is read as a signal.</remarks>
    public TransitionStatus Status => StatusValue.Value;

    /// <summary>Gets a value indicating whether the toast is past the manager's <see cref="Toasts.Limit"/>.</summary>
    /// <value><see langword="true"/> if the toast is past the limit; otherwise, <see langword="false"/>.</value>
    /// <remarks>A limited toast is still in the stack but inert, for styles to hide. It is read as a signal.</remarks>
    public bool Limited => LimitedValue.Value;

    /// <summary>Gets where the toast is in the stack.</summary>
    /// <value>The position, the newest 0, counting only toasts that aren't closing; a closing toast keeps its place
    /// counting them all.</value>
    /// <remarks>It is read as a signal.</remarks>
    public int Index => IndexValue.Value;

    /// <summary>Gets a value indicating whether a newer toast that isn't closing is in front of this one.</summary>
    /// <value><see langword="true"/> if a newer toast is in front of it; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Behind => BehindValue.Value;

    /// <summary>Gets the heights of the toasts in front of this one, added up.</summary>
    /// <value>The height in front of it, which is how far down a fanned-out stack puts it.</value>
    /// <remarks>It is read as a signal.</remarks>
    public float OffsetY => OffsetValue.Value;

    /// <summary>Gets the toast root's laid-out height.</summary>
    /// <value>The height; 0 until measured and while it closes.</value>
    /// <remarks>It is read as a signal.</remarks>
    public float Height => HeightValue.Value;

    /// <summary>Gets a value indicating whether the toast is being swiped.</summary>
    /// <value><see langword="true"/> if the toast is being swiped; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Swiping => SwipingValue.Value;

    /// <summary>Gets the direction the toast is being swiped in, or was swiped away in.</summary>
    /// <value>The direction, or <see langword="null"/> otherwise.</value>
    /// <remarks>It is read as a signal.</remarks>
    public SwipeDirection? SwipeDirection => SwipeValue.Value;

    /// <summary>Gets how far the toast has been dragged by a swipe.</summary>
    /// <value>The movement; zero at rest, and where it was let go once swiped away.</value>
    /// <remarks>It is read as a signal.</remarks>
    public Point SwipeMovement => MovementValue.Value;

    /// <summary>Gets where an anchored toast's positioner landed.</summary>
    /// <value>The placement.</value>
    /// <remarks>It is read as a signal.</remarks>
    public AnchorPlacement Placement => PlacementValue.Value;

    /// <summary>Closes the toast, as its close button does.</summary>
    public void Close() => _owner.Close(Id);

    internal bool Ending => StatusValue.Peek() == TransitionStatus.Ending;
}

/// <summary>
/// Toasts: short messages that show in a stack and close by themselves. The manager holds them; anything on the UI
/// thread adds, updates and closes them, and the parts show them.
/// <code>
/// var toasts = new Toasts();
/// toasts.Viewport(Div().Fixed().Right(16).Bottom(16), t => toasts.Root(t, Div().P(12).Children(
///     toasts.Title(t), toasts.Description(t), toasts.Close(t, Div().Label("Close").Child(Text("×"))))));
/// toasts.Add(new ToastOptions { Title = "Saved", Description = "Board.txt is in Documents" });
/// </code>
/// </summary>
/// <remarks>
/// <para>The newest shows in front. Each closes after <see cref="Timeout"/> unless it is loading or its own timeout
/// is zero; the time waits while the pointer is over the stack, while focus from the keyboard is in it, and while the
/// window isn't active. The stack is <see cref="Expanded"/> while hovered or focused (its parts hold
/// <see cref="NodeStates.Open"/>), for styles to fan it out with each toast's <see cref="Toast.OffsetY"/> and fold it
/// with its <see cref="Toast.Index"/>. Past <see cref="Limit"/>, older toasts stay but are inert.</para>
/// <para>A toast closes by its close part, Escape while focus is in it, a swipe, or code. F6 takes focus to the stack
/// from anywhere in the window, and Tab out of it gives focus back. Each toast is said to assistive technology as it
/// shows, at once for a high-priority one.</para>
/// </remarks>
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
    bool _windowActive = true, _paused, _leaveDeferred;
    Node _viewport, _previous;

    /// <summary>The regions there are, the last made last: one in each window the toasts show in.</summary>
    readonly List<Node> _viewports = [];

    Toast? _swiped;

    /// <summary>The pointer that swipes, and a bit for each finger that is down on the stack.</summary>
    byte _swiper;
    uint _touches;
    Point _origin, _baseline, _last, _initial;
    bool _real, _firstMove, _cancelled;
    byte _lock;
    SwipeDirection? _armed;
    float _armedBy;

    /// <summary>Initializes a new instance of the <see cref="Toasts"/> class.</summary>
    /// <remarks>The manager starts with no toasts, closing them after five seconds and showing three at once.</remarks>
    public Toasts() => _ticker = Ticker(Fire);

    /// <summary>Gets or initializes the overlay priority the stack and anchored toasts are drawn at.</summary>
    /// <value>The priority. The default is 2000, above popups and dialogs (1000).</value>
    public int Layer { get; init; } = 2000;

    /// <summary>Gets or sets how long a toast shows before it closes by itself, unless it says otherwise.</summary>
    /// <value>The time. The default is five seconds.</value>
    /// <remarks>Toasts already shown keep theirs.</remarks>
    public TimeSpan Timeout
    {
        get => _timeout;
        set => _timeout = value;
    }

    /// <summary>Gets or sets how many toasts show at once.</summary>
    /// <value>The number of toasts. The default is 3.</value>
    /// <remarks>Older toasts stay in the stack, limited and inert.</remarks>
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

    /// <summary>Gets the toasts, newest first, closing ones included until they have left.</summary>
    /// <value>The toasts.</value>
    /// <remarks>It is read as a signal.</remarks>
    public IReadOnlyList<Toast> List => _list.Value;

    /// <summary>Gets a value indicating whether the stack is open: the pointer is over it, or focus from the keyboard is in it.</summary>
    /// <value><see langword="true"/> if the stack is open; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal.</remarks>
    public bool Expanded => _hovering.Value || _focused.Value;

    /// <summary>Gets the front toast's height once measured: what a folded stack is as tall as.</summary>
    /// <value>The height, or 0 before it is measured.</value>
    /// <remarks>It is read as a signal.</remarks>
    public float FrontmostHeight => _frontHeight.Value;

    /// <summary>Finds the toast with an id.</summary>
    /// <param name="id">The toast's id.</param>
    /// <returns>The toast, or <see langword="null"/> if none has the id.</returns>
    public Toast? Find(string id)
    {
        var list = _list.Peek();
        int at = IndexOf(list, id);
        return at < 0 ? null : list[at];
    }

    /// <summary>Shows a toast.</summary>
    /// <param name="options">What the toast says and does.</param>
    /// <returns>The toast's id.</returns>
    /// <remarks>Given the id of a toast still shown, it updates that one instead, and its time starts again. Given the id
    /// of one closing, that one goes at once (with no <see cref="ToastOptions.OnRemove"/>) and a new one shows.</remarks>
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

    /// <summary>Changes what a toast says or does: only what the changes set.</summary>
    /// <param name="id">The toast's id.</param>
    /// <param name="changes">The changes.</param>
    /// <remarks>Nothing happens to a toast that is closing or gone, so a closed toast stays closed. Its time starts again
    /// when its timeout is set, or when it stops loading.</remarks>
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

    /// <summary>Changes a toast by what a function makes of it, called once.</summary>
    /// <param name="id">The toast's id.</param>
    /// <param name="changes">The function that makes the changes from the toast.</param>
    /// <remarks>Nothing happens, and the function isn't called, for a toast that is closing or gone. A toast the function
    /// closes stays closed.</remarks>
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
            return;
        }

        using (BatchScope())
        {
            Apply(toast, made, upsert: false);
        }
    }

    /// <summary>Closes a toast, or every toast: each plays its exit, then leaves.</summary>
    /// <param name="id">The toast's id, or <see langword="null"/> for every toast.</param>
    /// <remarks>Focus in a toast closed moves to the next one, or back to where it was before F6.</remarks>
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

    /// <summary>Shows a toast while a task runs, then updates it from the task's result or its exception.</summary>
    /// <typeparam name="T">The type of the task's result.</typeparam>
    /// <param name="task">The task.</param>
    /// <param name="options">What the toast shows while the task runs, once it finishes and if it fails.</param>
    /// <returns>A task giving the task's result once the toast shows it.</returns>
    /// <remarks>While the task runs the toast's type is "loading", so it waits; then it is "success" or "error", each with a
    /// timeout of its own or the manager's. A failed task's exception is thrown again. A toast closed meanwhile stays
    /// closed.</remarks>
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

    /// <summary>Shows a toast while a task runs, then updates it when the task has finished or failed.</summary>
    /// <param name="task">The task.</param>
    /// <param name="options">What the toast shows while the task runs, once it finishes and if it fails.</param>
    /// <returns>A task that ends once the toast shows how it went.</returns>
    /// <remarks>
    /// <inheritdoc cref="Promise{T}(Task{T}, ToastPromiseOptions{T})" path="/remarks/node()"/>
    /// <code>
    /// await toasts.Promise(SaveAsync(file), new ToastPromiseOptions
    /// {
    ///     Loading = "Saving…",
    ///     Success = "Saved",
    ///     Error = e =&gt; new ToastOptions { Title = "Not saved", Description = e.Message },
    /// });
    /// </code>
    /// </remarks>
    public async Task Promise(Task task, ToastPromiseOptions options)
    {
        string id = Add(options.Loading.WithType("loading", timeoutSet: false));
        try
        {
            await task;
        }
        catch (Exception e)
        {
            Update(id, options.Error(e).WithType("error", timeoutSet: true));
            throw;
        }

        Update(id, options.Success.WithType("success", timeoutSet: true));
    }

    /// <inheritdoc cref="Promise(Task, ToastPromiseOptions)"/>
    public Task Promise(ValueTask task, ToastPromiseOptions options) => Promise(task.AsTask(), options);

    /// <inheritdoc cref="Promise{T}(Task{T}, ToastPromiseOptions{T})"/>
    public Task<T> Promise<T>(ValueTask<T> task, ToastPromiseOptions<T> options) => Promise(task.AsTask(), options);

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

            if (_leaveDeferred && _touches == 0 && !AnyEnding(list))
            {
                Collapse();
            }
        }
    }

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

    void Derive(Toast[] list, bool limits)
    {
        int visible = 0;
        float offset = 0, front = 0;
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
                if (visible == 0)
                {
                    front = t.HeightValue.Peek();
                }

                if (limits)
                {
                    t.LimitedValue.Value = visible >= _limit;
                }

                visible++;
            }
        }
        _frontHeight.Value = front;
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

    void Enter()
    {
        _leaveDeferred = false;
        Pause();
        _hovering.Value = true;
    }

    void Leave()
    {
        if (_touches != 0 || AnyEnding(_list.Peek()))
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

    bool WindowKey(KeyDownEvent k)
    {
        if (k.Key != Key.F6 || k.Modifiers != Modifiers.None || _list.Peek().Length == 0 || !_viewport.IsAlive)
        {
            return false;
        }

        var focused = _viewport.FocusedInWindow();
        if (focused == _viewport && _focused.Peek())
        {
            return false;
        }

        if (!(focused.IsAlive && _viewport.Contains(focused)))
        {
            _previous = focused;
        }

        Pause();
        _focused.Value = true;
        _viewport.Focus();
        return true;
    }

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

            foreach (var t in _list.Peek())
            {
                if (t.PriorityValue.Peek() == ToastPriority.High && t.StatusValue.Peek() != TransitionStatus.Ending)
                {
                    Announce(t);
                }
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

    void Pointer(WindowPointerEvent e)
    {
        if (_swiped is { } swiped && e.PointerId == _swiper)
        {
            if (e.Phase == PointerPhase.Move)
            {
                SwipeMove(swiped, e.Position);
            }
            else if (e.Phase == PointerPhase.Up && !e.IsCanceled)
            {
                SwipeUp(swiped);
            }
            else if (e.Phase is PointerPhase.Leave or PointerPhase.Up)
            {
                SnapBack(swiped);
            }
        }
        bool inside = e.Target.IsAlive && _viewport.Contains(e.Target);
        switch (e.Phase)
        {
            case PointerPhase.Down:
                if (Pointers.Taps(e.Pointer))
                {
                    if (inside)
                    {
                        _touches |= 1u << e.PointerId;
                        Enter();
                    }
                    else if (_list.Peek().Length > 0)
                    {
                        _hovering.Value = false;
                        _focused.Value = false;
                        Resume();
                    }
                }
                if (inside && e.Button == MouseButton.Left && (_swiped is null || e.PointerId == _swiper))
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
                if (Pointers.Taps(e.Pointer) && _touches != 0)
                {
                    _touches &= ~(1u << e.PointerId);
                    if (_leaveDeferred && _touches == 0 && !AnyEnding(_list.Peek()))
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

        if (toast.Swipe.Length == 0)
        {
            return;
        }
        for (var n = e.Target; n.IsAlive && n != toast.Root; n = n.Parent)
        {
            if (n.IsInteractive())
            {
                return;
            }
        }

        _swiped = toast;
        _swiper = e.PointerId;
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
        if (_firstMove)
        {
            _origin = p;
            _firstMove = false;
        }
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
                    Close(t.Id);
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
        _viewport.Announce(message, t.PriorityValue.Peek() == ToastPriority.High && !_focused.Peek() ? LiveRegion.Assertive : LiveRegion.Polite);
    }

    /// <summary>Makes a node the region the toasts show in: a landmark that F6 reaches, named "Notifications" unless the app names it.</summary>
    /// <param name="node">The region.</param>
    /// <param name="toast">The function that makes a node for each toast: a <see cref="Root"/>, or a <see cref="Positioner"/> holding one.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It holds the toasts' nodes, newest first, and <see cref="NodeStates.Open"/> while the stack is expanded. Place it
    /// yourself (fixed in a corner, say): one that is fixed stands that far from the window's insets and the on-screen
    /// keyboard, unless it says otherwise with <see cref="NodeExtensions.SafeArea"/>. It is drawn above popups and dialogs (an overlay of priority
    /// <see cref="Layer"/>), and a modal dialog leaves it within reach (<see cref="ModalLayers.OverModals"/>): the
    /// pointer, assistive technology and F6 still find it.
    /// </remarks>
    public Node Viewport(Node node, Func<Toast, Node> toast)
    {
        _viewports.Add(node);
        _viewport = node;
        Reactive.OnCleanup(() =>
        {
            _ = _viewports.Remove(node);
            _viewport = _viewports.Count > 0 ? _viewports[^1] : default;
        });
        node.Overlay(Layer).OverModals().DefaultSafeArea(mode: SafeAreaMode.Offset);
        node.Role(Role.Region).DefaultLabel("Notifications").Focusable().TabStop(false);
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
    /// Makes a node a toast: a dialog named by its title and described by its description, and a Tab stop that Escape
    /// closes while focus is in it.
    /// </summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The node.</param>
    /// <param name="swipe">The directions a swipe closes it in, or <see langword="null"/> for down and right.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>A high-priority toast is an alert dialog. The node holds <see cref="NodeStates.Starting"/> for its first frame
    /// and <see cref="NodeStates.Ending"/> from closing until its transitions have run, when it leaves;
    /// <see cref="NodeStates.Open"/> while the stack is expanded; and <see cref="NodeStates.Dragging"/> and
    /// <see cref="NodeStates.Instant"/> while swiped.</para>
    /// <para>A drag of 40 px in one of the directions of <paramref name="swipe"/> closes it; one that turns back, or goes a
    /// way it can't, springs back. An anchored toast isn't swiped. It is inert while <see cref="Toast.Limited"/>, and while
    /// it leaves. A high-priority toast is said at once, so it is hidden from assistive technology until focus is in the
    /// stack; focus leaving the stack while it shows says it again.</para>
    /// </remarks>
    public Node Root(Toast t, Node node, SwipeDirection[]? swipe = null)
    {
        var before = t.Root;
        t.Root = node;
        Reactive.OnCleanup(() =>
        {
            if (t.Root == node)
            {
                t.Root = before.IsAlive ? before : default;
            }
        });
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
        node.Inert(() => t.Limited || t.Status == TransitionStatus.Ending);
        node.AccessibilityHidden(() => t.Priority == ToastPriority.High && !_focused.Value);
        node.State(NodeStates.Open | NodeStates.Dragging | NodeStates.Instant,
            () => (Expanded ? NodeStates.Open : 0) | (t.Swiping ? NodeStates.Dragging | NodeStates.Instant : 0));
        node.OnPan(e => _swiped == t && e.PointerId == _swiper);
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

    /// <summary>Makes a node what the toast holds, holding <see cref="NodeStates.Open"/> while the stack is expanded.</summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The node.</param>
    /// <returns>The node.</returns>
    public Node Content(Toast t, Node node) => node.State(NodeStates.Open, () => Expanded);

    /// <summary>Makes the toast's title, which names it.</summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The node to make the title, or <see langword="null"/> for a text of <see cref="Toast.Title"/>,
    /// hidden while there is none.</param>
    /// <returns>The title's node.</returns>
    public Node Title(Toast t, Node? node = null)
    {
        if (node is not { } given)
        {
            given = Text(() => t.Title ?? "");
            given.PartHidden(() => string.IsNullOrEmpty(t.Title));
        }
        t.TitleNode = given;
        if (t.Root.IsAlive)
        {
            t.Root.LabelledBy(given);
        }

        return given;
    }

    /// <summary>Makes the toast's description, which describes it.</summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The node to make the description, or <see langword="null"/> for a text of
    /// <see cref="Toast.Description"/>, hidden while there is none.</param>
    /// <returns>The description's node.</returns>
    public Node Description(Toast t, Node? node = null)
    {
        if (node is not { } given)
        {
            given = Text(() => t.Description ?? "");
            given.PartHidden(() => string.IsNullOrEmpty(t.Description));
        }
        t.DescriptionNode = given;
        if (t.Root.IsAlive)
        {
            t.Root.DescribedBy(given);
        }

        return given;
    }

    /// <summary>Makes the toast's action button, which runs <see cref="ToastAction.OnClick"/> when pressed.</summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The node to make the button, or <see langword="null"/> for a button showing
    /// <see cref="ToastAction.Label"/>.</param>
    /// <returns>The button's node.</returns>
    /// <remarks>It is hidden while the toast has no action. Pressing it doesn't close the toast. A press runs the action the
    /// button showed as the pointer went down, though the toast is updated before the pointer comes up: a button that says
    /// "Undo" takes back what its toast was about then, not what the press itself set off.</remarks>
    public Node Action(Toast t, Node? node = null)
    {
        var given = node ?? Div().Child(Text(() => t.Action?.Label ?? ""));
        given.PartHidden(() => t.Action is null);
        ToastAction? shown = null, pressed = null;
        Effect(() => shown = t.ActionValue.Value);
        given.OnMouseDown(_ => pressed = shown);
        given.OnClick(e => ((e.Pointer == PointerKind.Keyboard ? null : pressed) ?? t.ActionValue.Peek())?.OnClick());
        return given;
    }

    /// <summary>Makes a node a button that closes the toast.</summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The button.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is hidden from assistive technology while the stack is folded, unless it has focus: a screen reader user
    /// reaches the stack by F6, which opens it.</remarks>
    public Node Close(Toast t, Node node)
    {
        var focused = Signal(false);
        node.OnClick(_ => Close(t.Id));
        node.OnFocus(on => focused.Value = on);
        node.AccessibilityHidden(() => !Expanded && !focused.Value);
        return node;
    }

    /// <summary>
    /// Makes a node the box an anchored toast (<see cref="ToastOptions.Anchor"/>) sits in, holding its
    /// <see cref="Root"/>.
    /// </summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The positioner.</param>
    /// <param name="options">How it is placed beside the anchor, or <see langword="null"/> for the defaults, drawn at
    /// <see cref="Layer"/>.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is fixed against the window, drawn above everything, and placed beside the anchor (above it, centered, by
    /// default) as <paramref name="options"/> say, again in the same frame whenever the anchor moves.</remarks>
    public Node Positioner(Toast t, Node node, PositionerOptions? options = null)
    {
        var o = options ?? new PositionerOptions { Layer = Layer };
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
        var q = new AnchorRequest(at.Box, new Size(size.Width, size.Height), o.BoundaryIn(in at))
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

    /// <summary>
    /// Makes a node an anchored toast's arrow, placed along the side it landed on, across from the anchor's middle as far
    /// as it can be.
    /// </summary>
    /// <param name="t">The toast.</param>
    /// <param name="node">The arrow.</param>
    /// <returns>The node.</returns>
    public Node Arrow(Toast t, Node node)
    {
        t.ArrowNode = node;
        node.Absolute().AccessibilityHidden();
        node.Bind(() => t.Placement, static (n, p) =>
        {
            ref var s = ref n.StyleRef;
            bool across = p.PhysicalSide is Side.Top or Side.Bottom;
            var border = n.Parent.IsAlive ? n.Parent.Style.BorderWidths : Edges.Zero;
            s.Inset.Left = across ? p.ArrowOffset - border.Left : float.NaN;
            s.Inset.Top = across ? float.NaN : p.ArrowOffset - border.Top;
        });
        return node;
    }
}
