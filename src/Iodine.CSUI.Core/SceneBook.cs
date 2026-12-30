namespace Iodine.CSUI;

/// <summary>The sizes a person can give a scene, in UIKit's points.</summary>
/// <param name="minWidth">The smallest width.</param>
/// <param name="minHeight">The smallest height.</param>
/// <param name="maxWidth">The largest width.</param>
/// <param name="maxHeight">The largest height.</param>
internal readonly struct SceneLimits(double minWidth, double minHeight, double maxWidth, double maxHeight)
{
    public readonly double MinWidth = minWidth, MinHeight = minHeight, MaxWidth = maxWidth, MaxHeight = maxHeight;

    /// <summary>These, with a window's own limits in place of them where it has any.</summary>
    /// <param name="least">The window's smallest size, in logical pixels, or <see langword="null"/>.</param>
    /// <param name="most">Its largest.</param>
    /// <param name="points">How many points a logical pixel is.</param>
    /// <returns>The sizes to give the scene.</returns>
    public SceneLimits With(Size? least, Size? most, float points) => new(
        least is { } a ? a.Width * points : MinWidth, least is { } b ? b.Height * points : MinHeight,
        most is { } c ? c.Width * points : MaxWidth, most is { } d ? d.Height * points : MaxHeight);
}

/// <summary>
/// Which of the app's windows shows in which of the scenes iOS made for it. A scene comes because a window asked for one or
/// because the person opened it, goes and comes back as the system likes, and is at last discarded. It knows no UIKit, so the
/// checks run anywhere.
/// </summary>
/// <typeparam name="T">A window.</typeparam>
internal sealed class SceneBook<T> where T : class
{
    /// <summary>A place for a window: a scene, by the identifier that stays with it from one start of the app to the next.</summary>
    /// <param name="id">The identifier of the scene's session.</param>
    /// <param name="isExternal"><see langword="true"/> for a scene on another display than the device's own.</param>
    internal sealed class Place(string id, bool isExternal)
    {
        /// <summary>The identifier of the scene's session.</summary>
        public string Id { get; } = id;

        /// <summary>Whether it is on another display than the device's own.</summary>
        public bool IsExternal { get; } = isExternal;

        /// <summary>The scene, or 0 while the system has taken it away.</summary>
        public IntPtr Scene { get; set; }

        /// <summary>What the app calls what the window shows, kept by the system.</summary>
        public string? Key { get; set; }

        /// <summary>Whether the person sees it.</summary>
        public bool IsShown { get; set; }

        /// <summary>Whether its window has closed, or closed before it came, so that it goes too unless another window takes it at once.</summary>
        public bool IsLeaving { get; set; }

        /// <summary>Whether the system discarded its session while the scene was still there, so that its window closes once it goes.</summary>
        public bool IsDiscarded { get; set; }

        /// <summary>The window in it, if there is one yet.</summary>
        public T? Window { get; set; }

        /// <summary>The sizes the system itself lets the person give the scene, once a window has put others in their place.</summary>
        public SceneLimits? Own { get; set; }

        /// <summary>What the system asked to open in it before it had a window.</summary>
        public Queue<string> Opens { get; } = new();
    }

    readonly struct Waiting(T window, int ticket, bool isExternal, string? id)
    {
        public readonly T Window = window;
        public readonly int Ticket = ticket;
        public readonly bool IsExternal = isExternal;
        public readonly string? Id = id;
    }

    readonly List<Place> _places = [];
    readonly List<Waiting> _waiting = [];
    int _ticket;

    /// <summary>The scene the app is being asked to open a window in, which the next window takes.</summary>
    public Place? Offered { get; set; }

    /// <summary>
    /// The window on its way to the front, until the person is seen to use one: the app asked for it, or its scene has just come.
    /// </summary>
    public T? Coming { get; set; }

    /// <summary>Whether the app has a window on the device's own display, in a scene or waiting for one.</summary>
    public bool HasWindows => _places.Exists(static p => p is { Window: not null, IsExternal: false }) || WaitsForScene;

    /// <summary>
    /// Finds a scene there already for a new window: the one on offer, the one that had what the window shows, or one that had
    /// nothing in particular. The app's only window takes whichever there is, as the person looks at it.
    /// </summary>
    /// <param name="key">What the app calls what the window shows.</param>
    /// <param name="isExternal"><see langword="true"/> for a window on another display.</param>
    /// <returns>The place, or <see langword="null"/> if a scene has to be asked for.</returns>
    public Place? For(string? key, bool isExternal)
    {
        if (!isExternal && Offered is { Window: null, Scene: not 0 } offered)
        {
            return offered;
        }

        var free = _places.FindAll(p => p.Window is null && p.Scene != 0 && p.IsExternal == isExternal);
        return free.Find(p => key is not null && p.Key == key)
            ?? free.Find(p => p.Key is null || p.IsLeaving)
            ?? (isExternal || !HasWindows ? free.FirstOrDefault() : null);
    }

    /// <summary>Puts a window in a place.</summary>
    public void Put(T window, Place place)
    {
        place.Window = window;
        place.IsLeaving = false;
    }

    /// <summary>Has a window wait for a scene.</summary>
    /// <param name="window">The window.</param>
    /// <param name="isExternal"><see langword="true"/> for a window on another display.</param>
    /// <param name="id">The identifier of the session it asks for, or <see langword="null"/> for a new one.</param>
    /// <returns>A number to ask for the scene with, by which it is known when it comes.</returns>
    public int Wait(T window, bool isExternal, string? id = null)
    {
        _waiting.Add(new Waiting(window, ++_ticket, isExternal, id));
        return _ticket;
    }

    /// <summary>Whether a session has a window or is asked for by one, so that no other window may ask for it.</summary>
    /// <param name="id">The session's identifier.</param>
    /// <returns><see langword="true"/> if it is spoken for.</returns>
    public bool IsTaken(string id) => _places.Exists(p => p.Id == id) || _waiting.Exists(w => w.Id == id);

    /// <summary>A scene came: a new one, or one that was there before.</summary>
    /// <param name="id">The identifier of its session.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="key">What was remembered with it.</param>
    /// <param name="isExternal"><see langword="true"/> if it is on another display.</param>
    /// <param name="ticket">The number it was asked for with, or 0.</param>
    /// <returns>
    /// Its place, with the window it is for: the one that asked, though the person may have been quicker to open it. It has none
    /// if the person opened it, and is leaving if the window that asked has closed since.
    /// </returns>
    public Place Connect(string id, IntPtr scene, string? key, bool isExternal, int ticket)
    {
        var place = _places.Find(p => p.Id == id);
        if (place is null)
        {
            place = new Place(id, isExternal) { Key = key };
            _places.Add(place);
        }

        place.Scene = scene;
        if (place.Window is null)
        {
            int i = _waiting.FindIndex(w => w.IsExternal == isExternal && (isExternal || w.Ticket == ticket || w.Id == id));
            if (i >= 0)
            {
                Put(_waiting[i].Window, place);
                _waiting.RemoveAt(i);
                Coming = isExternal ? Coming : place.Window;
            }
            else if (ticket != 0)
            {
                place.IsLeaving = true;
            }
        }

        return place;
    }

    /// <summary>
    /// The system took a scene away, which it may bring back: a window in it stays, unseen. Another display's doesn't come
    /// back as itself, so its window waits for the next.
    /// </summary>
    /// <returns>The window that was in it.</returns>
    public T? Disconnect(IntPtr scene)
    {
        if (At(scene) is not { } place)
        {
            return null;
        }

        place.Scene = 0;
        place.IsShown = false;
        if (place.Window is null || place.IsExternal)
        {
            _places.Remove(place);
        }

        if (place is { IsExternal: true, Window: { } window })
        {
            Wait(window, isExternal: true);
        }

        return place.Window;
    }

    /// <summary>
    /// The system discarded a session, as it does once the person has closed a scene for good. One whose scene is there keeps
    /// its place until the scene goes: iOS also says so of the session it has just started the app in, before there is a window.
    /// </summary>
    /// <param name="id">The session's identifier.</param>
    /// <returns>The window to close, or <see langword="null"/>. For one that is still there, ask again once its scene has gone.</returns>
    public T? Discard(string id)
    {
        var place = _places.Find(p => p.Id == id);
        if (place is null)
        {
            return null;
        }

        if (place.Scene != 0)
        {
            if (place.Window is not null)
            {
                place.IsDiscarded = true;
            }

            return null;
        }

        _places.Remove(place);
        return place.Window;
    }

    /// <summary>
    /// A window closes: its place is free for a window opened at once, which shows something else, and otherwise goes with it.
    /// </summary>
    /// <returns>The place it had, or <see langword="null"/> if it waited for one.</returns>
    public Place? Release(T window)
    {
        _waiting.RemoveAll(w => Same(w.Window, window));
        Coming = Same(Coming, window) ? null : Coming;
        if (Of(window) is not { } place)
        {
            return null;
        }

        place.Window = null;
        place.Key = null;
        place.IsLeaving = true;
        return place;
    }

    /// <summary>
    /// The window to ask for as another closes, though the person may seem to see it: the system says only about a second after
    /// it covered a window that they don't, and with none asked for it would show its Home Screen.
    /// </summary>
    /// <param name="front">The one in front of those that are left (<see cref="Front"/>).</param>
    /// <returns>The window, or <see langword="null"/> if one waits for a scene, which comes to the front with it.</returns>
    public T? Next(T? front) => WaitsForScene ? null : Coming ?? front;

    /// <summary>Forgets a place nobody is to have.</summary>
    public void Forget(Place place) => _places.Remove(place);

    /// <summary>The next scene the person opened that has no window yet.</summary>
    public Place? NextFree() => _places.Find(static p => p is { Window: null, IsLeaving: false, IsExternal: false, Scene: not 0 });

    /// <summary>The place a window is in.</summary>
    public Place? Of(T window) => _places.Find(p => Same(p.Window, window));

    static bool Same(T? one, T other) => EqualityComparer<T>.Default.Equals(one, other);

    /// <summary>The place that is a scene.</summary>
    public Place? At(IntPtr scene) => scene == 0 ? null : _places.Find(p => p.Scene == scene);

    /// <summary>Whether a window waits for a scene on the device's own display, which comes forward with it.</summary>
    public bool WaitsForScene => _waiting.Exists(static w => !w.IsExternal);

    /// <summary>Whether a window waits for another display.</summary>
    public bool WaitsForDisplay => _waiting.Exists(static w => w.IsExternal);

    /// <summary>Whether a window is for another display, waiting for one or on it.</summary>
    public bool NeedsDisplay => WaitsForDisplay || _places.Exists(static p => p is { Window: not null, IsExternal: true });

    /// <summary>
    /// The window the system shows its own screens over when none is named: of those the person sees the one they used last, or
    /// of all if they see none. A window that takes no input is none of them.
    /// </summary>
    /// <param name="byUse">The windows, the one used last first (<see cref="Use"/>), and those not used yet at the end.</param>
    /// <param name="takesInput">Whether the person can press things in a window.</param>
    /// <param name="isSeen">Whether they see it.</param>
    /// <returns>The window, or <see langword="null"/> if none takes input.</returns>
    public static T? Front(List<T> byUse, Predicate<T> takesInput, Predicate<T> isSeen)
    {
        T? first = null;
        foreach (var window in byUse)
        {
            if (takesInput(window))
            {
                if (isSeen(window))
                {
                    return window;
                }

                first ??= window;
            }
        }

        return first;
    }

    /// <summary>The person turned to a window: it goes before the others.</summary>
    /// <param name="byUse">The windows, the one used last first.</param>
    /// <param name="window">The window.</param>
    public static void Use(List<T> byUse, T window)
    {
        for (int i = 1; i < byUse.Count; i++)
        {
            if (Same(byUse[i], window))
            {
                byUse.RemoveAt(i);
                byUse.Insert(0, window);
                return;
            }
        }
    }
}
