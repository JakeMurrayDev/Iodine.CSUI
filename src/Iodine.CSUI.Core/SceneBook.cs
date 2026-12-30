namespace Iodine.CSUI;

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

        /// <summary>Whether its window has closed, so that it goes too unless another window takes it at once.</summary>
        public bool IsLeaving { get; set; }

        /// <summary>The window in it, if there is one yet.</summary>
        public T? Window { get; set; }

        /// <summary>What the system asked to open in it before it had a window.</summary>
        public Queue<string> Opens { get; } = new();
    }

    readonly struct Waiting(T window, int ticket, bool isExternal)
    {
        public readonly T Window = window;
        public readonly int Ticket = ticket;
        public readonly bool IsExternal = isExternal;
    }

    readonly List<Place> _places = [];
    readonly List<Waiting> _waiting = [];
    int _ticket;

    /// <summary>The scene the app is being asked to open a window in, which the next window takes.</summary>
    public Place? Offered { get; set; }

    /// <summary>Whether the app has a window on the device's own display, in a scene or waiting for one.</summary>
    public bool HasWindows => _places.Exists(static p => p is { Window: not null, IsExternal: false }) || _waiting.Exists(static w => !w.IsExternal);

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
    /// <returns>A number to ask for the scene with, by which it is known when it comes.</returns>
    public int Wait(T window, bool isExternal)
    {
        _waiting.Add(new Waiting(window, ++_ticket, isExternal));
        return _ticket;
    }

    /// <summary>A scene came: a new one, or one that was there before.</summary>
    /// <param name="id">The identifier of its session.</param>
    /// <param name="scene">The scene.</param>
    /// <param name="key">What was remembered with it.</param>
    /// <param name="isExternal"><see langword="true"/> if it is on another display.</param>
    /// <param name="ticket">The number it was asked for with, or 0.</param>
    /// <returns>Its place, with the window it is for, or with none if the person opened it.</returns>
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
            int i = _waiting.FindIndex(w => w.IsExternal == isExternal && (isExternal || w.Ticket == ticket));
            if (i >= 0)
            {
                Put(_waiting[i].Window, place);
                _waiting.RemoveAt(i);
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

    /// <summary>The person closed a scene for good.</summary>
    /// <returns>The window to close.</returns>
    public T? Discard(string id)
    {
        var place = _places.Find(p => p.Id == id);
        if (place is null)
        {
            return null;
        }

        _places.Remove(place);
        return place.Window;
    }

    /// <summary>A window closes: its place is free for a window opened at once, and otherwise goes with it.</summary>
    /// <returns>The place it had, or <see langword="null"/> if it waited for one.</returns>
    public Place? Release(T window)
    {
        _waiting.RemoveAll(w => Same(w.Window, window));
        if (Of(window) is not { } place)
        {
            return null;
        }

        place.Window = null;
        place.IsLeaving = true;
        return place;
    }

    /// <summary>Forgets a place nobody is to have.</summary>
    public void Forget(Place place) => _places.Remove(place);

    /// <summary>The next scene the person opened that has no window yet.</summary>
    public Place? NextFree() => _places.Find(static p => p is { Window: null, IsLeaving: false, IsExternal: false, Scene: not 0 });

    /// <summary>The place a window is in.</summary>
    public Place? Of(T window) => _places.Find(p => Same(p.Window, window));

    static bool Same(T? one, T other) => EqualityComparer<T>.Default.Equals(one, other);

    /// <summary>The place that is a scene.</summary>
    public Place? At(IntPtr scene) => scene == 0 ? null : _places.Find(p => p.Scene == scene);

    /// <summary>Whether a window waits for another display.</summary>
    public bool WaitsForDisplay => _waiting.Exists(static w => w.IsExternal);
}
