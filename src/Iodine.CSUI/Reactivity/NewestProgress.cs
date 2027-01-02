using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>A progress of an <see cref="AsyncContext"/>, which keeps those with something untold in a row.</summary>
internal abstract class ContextProgress(AsyncContext context)
{
    /// <summary>Tells everything the context has untold: made once, so that a report makes nothing.</summary>
    internal readonly Action Message = context.TellAnnounced;

    /// <summary>The one that had something to tell before this, while this has.</summary>
    internal ContextProgress? Before;

    /// <summary>Tells the newest value, on the UI thread.</summary>
    internal abstract void Tell();
}

/// <summary>
/// What <see cref="AsyncContext.Progress{T}"/> gives. It has three places for a value: one that is written, one that the UI
/// thread reads, and between them the newest. Each side swaps its own with the newest in one step, so no value is seen half
/// written, nothing is made for one, and the UI thread never waits for a thread that is reporting, which may be one of low
/// priority that isn't running. The same step says whether the newest was still to be told. If it was, the context knows,
/// and whatever tells that one finds this one. The context is told under the lock of those that report, as work that
/// reported after another thread did could otherwise be over before the context knew.
/// </summary>
internal sealed class NewestProgress<T> : ContextProgress, IProgress<T>
{
    /// <summary>Set in <see cref="_newest"/> while the value there hasn't been told.</summary>
    const int Untold = 4;

    readonly AsyncContext _context;
    readonly Owner _owner;
    readonly Action<T> _told;
    readonly Lock _reporting = new();
    readonly T[] _values = new T[3];
    int _written, _newest = 1, _read = 2;

    internal NewestProgress(AsyncContext context, Owner owner, Action<T> told)
        : base(context)
    {
        _context = context;
        _owner = owner;
        _told = told;
    }

    public void Report(T value)
    {
        if (_context.CancellationToken.IsCancellationRequested)
        {
            return;
        }

        bool first;
        lock (_reporting)
        {
            _values[_written] = value;
            int before = Interlocked.Exchange(ref _newest, _written | Untold);
            _written = before & ~Untold;
            Forget(_written);
            first = (before & Untold) == 0;
            if (first)
            {
                _context.Keep(this);
            }
        }

        if (first)
        {
            _context.Announce(Message);
        }
    }

    internal override void Tell()
    {
        _read = Interlocked.Exchange(ref _newest, _read) & ~Untold;
        var value = _values[_read];
        Forget(_read);
        if (!_context.CancellationToken.IsCancellationRequested)
        {
            Graph.Current.RunAs(_owner, _told, value);
        }
    }

    /// <summary>Lets go of what a value that was told or overtaken refers to.</summary>
    void Forget(int place)
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            _values[place] = default!;
        }
    }
}
