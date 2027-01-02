namespace Iodine.CSUI;

/// <summary>Represents an owner of child computations and cleanups.</summary>
/// <remarks>
/// It is a handle into the graph: copy it freely. <see cref="Dispose"/> can be called more than once.
/// </remarks>
public readonly struct Owner : IEquatable<Owner>
{
    internal readonly int Id, Gen;
    internal Owner(int id, int gen) { Id = id; Gen = gen; }

    /// <summary>Gets a value indicating whether the owner has been disposed.</summary>
    /// <value><see langword="true"/> if the owner is gone; otherwise, <see langword="false"/>.</value>
    /// <exception cref="InvalidOperationException">Asked on a thread with no UI.</exception>
    public bool IsDisposed => Id == 0 || !Graph.ForHandle.IsLive(Id, Gen);

    /// <summary>Disposes the owner, with everything it made, and runs its cleanups.</summary>
    /// <remarks>Disposing it again does nothing. Each cleanup runs even if one before it throws; the error is thrown
    /// once all have run, or an <see cref="AggregateException"/> when more than one threw.</remarks>
    /// <exception cref="InvalidOperationException">Called on a thread with no UI.</exception>
    public void Dispose()
    {
        if (Id != 0)
        {
            Graph.ForHandle.Dispose(Id, Gen);
        }
    }

    /// <summary>As <see cref="Dispose"/>, for one of several things that go together: what it throws is added to <paramref name="thrown"/>.</summary>
    internal void DisposeInto(ref Thrown thrown)
    {
        if (Id != 0)
        {
            Graph.ForHandle.Dispose(Id, Gen, ref thrown);
        }
    }

    /// <inheritdoc />
    public bool Equals(Owner o) => Id == o.Id && Gen == o.Gen;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Owner o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}

/// <summary>Represents a side effect that runs again when its dependencies change.</summary>
/// <remarks>It is a handle into the graph: copy it freely.</remarks>
public readonly struct Effect : IEquatable<Effect>
{
    internal readonly int Id, Gen;
    internal Effect(int id, int gen) { Id = id; Gen = gen; }

    /// <summary>Gets a value indicating whether the effect has been disposed.</summary>
    /// <value><see langword="true"/> if the effect is gone; otherwise, <see langword="false"/>.</value>
    /// <exception cref="InvalidOperationException">Asked on a thread with no UI.</exception>
    public bool IsDisposed => Id == 0 || !Graph.ForHandle.IsLive(Id, Gen);

    /// <summary>Disposes the effect, so that it never runs again, with what it made.</summary>
    /// <remarks>Disposing it again does nothing.</remarks>
    /// <exception cref="InvalidOperationException">Called on a thread with no UI.</exception>
    public void Dispose()
    {
        if (Id != 0)
        {
            Graph.ForHandle.Dispose(Id, Gen);
        }
    }

    /// <summary>Gives the effect a name for DevTools' graph view.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The effect.</returns>
    public Effect Named(string name)
    {
        var g = Graph.Current;
        if (g.IsLive(Id, Gen))
        {
            g.NotesNow.Name(Id, Gen, name);
        }

        return this;
    }

    /// <inheritdoc />
    public bool Equals(Effect o) => Id == o.Id && Gen == o.Gen;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Effect o && Equals(o);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Id, Gen);
}
