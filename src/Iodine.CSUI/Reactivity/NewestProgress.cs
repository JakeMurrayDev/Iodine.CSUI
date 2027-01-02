using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// What <see cref="AsyncContext.Progress{T}"/> gives. It has three places for a value: one that is written, one that the UI
/// thread reads, and between them the newest. Each side swaps its own with the newest in one step, so no value is seen half
/// written, nothing is made for one, and the UI thread never waits for a thread that is reporting, which may be one of low
/// priority that isn't running. The same step says whether the newest was still to be told. If it was, a message is on
/// its way already and will find this one, so there is one at the most.
/// </summary>
internal sealed class NewestProgress<T> : IProgress<T>
{
    /// <summary>Set in <see cref="_newest"/> while the value there hasn't been told.</summary>
    const int Untold = 4;

    readonly Dispatcher _dispatcher;
    readonly Owner _owner;
    readonly CancellationToken _cancel;
    readonly Action<T> _told;
    readonly Action _tell;
    readonly Lock _reporting = new();
    readonly T[] _values = new T[3];
    int _written, _newest = 1, _read = 2;

    internal NewestProgress(Dispatcher dispatcher, Owner owner, CancellationToken cancel, Action<T> told)
    {
        _dispatcher = dispatcher;
        _owner = owner;
        _cancel = cancel;
        _told = told;
        _tell = Tell;
    }

    public void Report(T value)
    {
        if (_cancel.IsCancellationRequested)
        {
            return;
        }

        int before;
        lock (_reporting)
        {
            _values[_written] = value;
            before = Interlocked.Exchange(ref _newest, _written | Untold);
            _written = before & ~Untold;
            Forget(_written);
        }

        if ((before & Untold) == 0)
        {
            _dispatcher.Post(_tell);
        }
    }

    void Tell()
    {
        _read = Interlocked.Exchange(ref _newest, _read) & ~Untold;
        var value = _values[_read];
        Forget(_read);
        if (!_cancel.IsCancellationRequested)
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
