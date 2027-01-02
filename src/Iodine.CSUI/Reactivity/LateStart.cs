namespace Iodine.CSUI;

/// <summary>
/// A memo a model object keeps, such as a collection's index. Made where an owner runs, it belongs to that owner, as any
/// memo does. Made outside every owner, as a model kept in an app's own fields is, it waits for its first read and
/// joins the outermost owner around that, the window's root, so it goes when that window goes. Anything elsewhere that
/// read it runs again then, and the next read makes it again. Read first where no owner is around, as in an event's
/// handler, it joins the window that last took input; read by a cleanup, as a window that closes saves what was typed, it
/// goes once the cleanups have run; with no window open, it is made outside every owner and lives on, as a memo made
/// outside one does.
/// </summary>
internal sealed class LateMemo<T>
{
    readonly Func<T> _fn;
    readonly Owner _under;
    Memo<T> _memo;
    bool _late;

    internal LateMemo(Func<T> fn)
    {
        _fn = fn;
        if (Graph.Current.CurrentOwner != 0)
        {
            _memo = Reactive.Memo(fn);
        }
        else
        {
            _late = true;
        }
    }

    /// <summary>A memo made at its first read under <paramref name="under"/>, which the model it belongs to reserved (<see cref="Graph.Reserve"/>), whatever reads it first; or, with none, under the outermost owner around that read.</summary>
    internal LateMemo(Func<T> fn, Owner under)
    {
        _fn = fn;
        _under = under;
        _late = true;
    }

    internal T Value
    {
        get
        {
            if (_late && _memo.IsDisposed)
            {
                Make();
            }

            return _memo.Value;
        }
    }

    internal T Peek()
    {
        if (_late && _memo.IsDisposed)
        {
            Make();
        }

        return _memo.Peek();
    }

    void Make()
    {
        var g = Graph.Current;
        if (g.IsGoing(_memo.Id, _memo.Gen))
        {
            return;
        }

        var owner = _under.Id != 0 ? _under : g.LastingOwner();
        bool passes = owner.Id == 0 && g.IsDisposing;
        if (passes)
        {
            g.CheckPassing();
        }

        if (!passes && (owner.Id == 0 || _under.Id != 0))
        {
            _late = false;
        }

        g.RunAs(owner, static late => late._memo = Reactive.Memo(late._fn), this);
        if (passes)
        {
            g.DropWithDisposed(_memo.Id, _memo.Gen);
        }

        if (_late)
        {
            g.Nodes[_memo.Id].Marks |= Graph.NodeMarks.Late;
        }
    }
}

/// <summary>
/// Starts the effects, memos and frame callbacks a reusable part runs for the window that shows it, such as a group
/// keeping its Tab stop, so that a part an app keeps in a field doesn't keep them, and the app, alive for good.
/// </summary>
/// <remarks>
/// <para>It waits for the first <see cref="Ensure"/>, by when the part's own <c>init</c> properties are set: a
/// constructor runs before they are. Made where an owner runs (inside a window's build, an effect or
/// <see cref="Reactive.Root{T}"/>), what it makes belongs to that owner, as anything made there does, and goes as if it had been
/// made with the part: a branch built after the part, and the first to use it, can still read it as it goes.</para>
/// <para>Made outside every owner, as a part kept in an app's own field is, the first <see cref="Ensure"/> starts it
/// under the outermost owner around that call, through any list rows and branches: the window's root, or a
/// root the app made. What it made goes when that window goes, and an <see cref="Ensure"/> after that starts it again.
/// Call <see cref="Ensure"/> from each method that builds a node of the part, and before reading a memo it made; called as the
/// part itself goes, by a cleanup of its own, it does nothing. Where
/// no owner is around even then, as in an event's handler, it starts under the root of the window that last took input,
/// and with no window open outside every owner, where it lives on, as an effect made outside one does. What a cleanup
/// starts as its window closes goes once the cleanups have run. A
/// part shown in two windows at once runs under the first; once that window closes, it starts again the next time the
/// other builds a node of it.</para>
/// <para>The function runs untracked, and runs again each time it starts: it should only make computations and keep
/// their handles, holding its state elsewhere.</para>
/// <example>
/// <code>
/// public Tabs()
/// {
///     _start = new LateStart(() => Effect(Follow));
/// }
///
/// public Node List(Node node)
/// {
///     _start.Ensure();
///     return node.Role(Role.TabList);
/// }
/// </code>
/// </example>
/// <para>Use it on the UI thread, as every handle.</para>
/// </remarks>
public sealed class LateStart
{
    readonly Action _start;
    Owner _under;
    bool _late, _started;

    /// <summary>Initializes a new instance of the <see cref="LateStart"/> class.</summary>
    /// <param name="start">Makes the part's effects, memos and frame callbacks, at the first <see cref="Ensure"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="start"/> is <see langword="null"/>.</exception>
    public LateStart(Action start)
    {
        ArgumentNullException.ThrowIfNull(start);
        _start = start;
        var g = Graph.Current;
        _under = g.Reserve(g.RunningOwner());
        _late = _under.Id == 0;
    }

    /// <summary>
    /// Starts it, if it has not started, or if it was made outside every owner and what it started has gone with its
    /// window.
    /// </summary>
    public void Ensure()
    {
        var g = Graph.Current;
        if (!_late)
        {
            if (!_started)
            {
                _started = true;
                g.RunAs(_under, static start => start(), _start);
            }

            return;
        }

        if (!_under.IsDisposed || g.IsGoing(_under.Id, _under.Gen))
        {
            return;
        }

        _under = g.Reserve(g.LastingOwner());
        if (_under.Id == 0 && g.IsDisposing)
        {
            g.CheckPassing();
            _under = g.CreateRoot();
            g.DropWithDisposed(_under.Id, _under.Gen);
        }
        else if (_under.Id == 0)
        {
            (_late, _started) = (false, true);
        }

        g.RunAs(_under, static start => start(), _start);
    }
}
