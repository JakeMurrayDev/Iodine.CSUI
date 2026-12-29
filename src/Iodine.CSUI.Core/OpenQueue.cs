namespace Iodine.CSUI;

/// <summary>What the system asked the app to open, kept until something in the app listens.</summary>
/// <param name="post">Runs an action after the code that is running now.</param>
internal sealed class OpenQueue(Action<Action> post)
{
    readonly Queue<string> _waiting = new();
    Action<string>? _handlers;

    /// <summary>Adds a handler, which is soon told of what waited for one.</summary>
    /// <param name="handler">Opens a link or a file.</param>
    public void Add(Action<string>? handler)
    {
        _handlers += handler;
        if (_waiting.Count > 0)
        {
            post(Deliver);
        }
    }

    /// <summary>Removes a handler.</summary>
    /// <param name="handler">The handler.</param>
    public void Remove(Action<string>? handler) => _handlers -= handler;

    /// <summary>Hands something to the handlers, or keeps it for the first.</summary>
    /// <param name="what">A URL or a path.</param>
    public void Open(string what)
    {
        _waiting.Enqueue(what);
        Deliver();
    }

    void Deliver()
    {
        while (_handlers is { } handlers && _waiting.TryDequeue(out var what))
        {
            handlers(what);
        }
    }
}
