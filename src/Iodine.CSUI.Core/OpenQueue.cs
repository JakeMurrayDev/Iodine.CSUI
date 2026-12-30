namespace Iodine.CSUI;

/// <summary>Something the system asked the app to open.</summary>
/// <param name="Location">The URL of a link, or the path of a document, which the app may read until it ends.</param>
/// <param name="Window">
/// The window it is for: on iPhone and iPad, the one whose scene the system chose; elsewhere <see langword="null"/>, as the
/// system asks the app and not a window.
/// </param>
public readonly record struct OpenRequest(string Location, PlatformWindow? Window);

/// <summary>What the system asked the app to open, kept until something in the app listens.</summary>
/// <param name="post">Runs an action after the code that is running now.</param>
internal sealed class OpenQueue(Action<Action> post)
{
    readonly Queue<OpenRequest> _waiting = new();
    Action<OpenRequest>? _handlers;

    /// <summary>Adds a handler, which is soon told of what waited for one.</summary>
    /// <param name="handler">Opens a link or a file.</param>
    public void Add(Action<OpenRequest>? handler)
    {
        _handlers += handler;
        if (_waiting.Count > 0)
        {
            post(Deliver);
        }
    }

    /// <summary>Removes a handler.</summary>
    /// <param name="handler">The handler.</param>
    public void Remove(Action<OpenRequest>? handler) => _handlers -= handler;

    /// <summary>Hands something to the handlers, or keeps it for the first.</summary>
    /// <param name="request">What to open.</param>
    public void Open(OpenRequest request)
    {
        _waiting.Enqueue(request);
        Deliver();
    }

    void Deliver()
    {
        while (_handlers is { } handlers && _waiting.TryDequeue(out var request))
        {
            handlers(request);
        }
    }
}
