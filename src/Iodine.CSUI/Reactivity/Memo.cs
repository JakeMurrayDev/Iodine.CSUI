namespace Iodine.CSUI;

/// <summary>Represents a cached derived value, computed again only when it is read after an input changed.</summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <remarks>It is a handle into the graph: copy it freely.</remarks>
public readonly struct Memo<T> : IEquatable<Memo<T>>
{
    internal readonly int Id, Gen;
    internal Memo(int id, int gen) { Id = id; Gen = gen; }

    /// <summary>Gets the memo's value, computing it first if an input changed.</summary>
    /// <value>The value. Reading it inside a computation subscribes the computation.</value>
    /// <exception cref="InvalidOperationException">Read on a thread with no UI.</exception>
    public T Value => Graph.ForHandle.ReadMemo<T>(Id, Gen, track: true);

    /// <summary>Reads the memo's value without subscribing the running computation.</summary>
    /// <returns>The value, brought up to date first if an input changed.</returns>
    /// <exception cref="InvalidOperationException">Read on a thread with no UI.</exception>
    public T Peek() => Graph.ForHandle.ReadMemo<T>(Id, Gen, track: false);

    /// <summary>Gets a value indicating whether the memo has been disposed.</summary>
    /// <value><see langword="true"/> if the memo is gone; otherwise, <see langword="false"/>.</value>
    /// <exception cref="InvalidOperationException">Asked on a thread with no UI.</exception>
    public bool IsDisposed => Id == 0 || !Graph.ForHandle.IsLive(Id, Gen);

    /// <summary>Disposes the memo.</summary>
    /// <remarks>Disposing it again does nothing.</remarks>
    /// <exception cref="InvalidOperationException">Called on a thread with no UI.</exception>
    public void Dispose()
    {
        if (Id != 0)
        {
            Graph.ForHandle.Dispose(Id, Gen);
        }
    }

    /// <summary>Gives the memo a name for DevTools' graph view.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The memo.</returns>
    public Memo<T> Named(string name)
    {
        var g = Graph.Current;
        if (g.IsLive(Id, Gen))
        {
            g.NotesNow.Name(Id, Gen, name);
        }

        return this;
    }

    /// <inheritdoc />
    public bool Equals(Memo<T> o) => Id == o.Id && Gen == o.Gen;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Memo<T> o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}
