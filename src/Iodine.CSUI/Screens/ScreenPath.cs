using System.Collections.Immutable;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// Represents where a person is in an app that goes from screen to screen: the screens they came through, the first of
/// them the root and the last the one they see.
/// </summary>
/// <remarks>
/// <para>The app makes it and keeps it, and any code changes it: <see cref="Push(T)"/> goes on, <see cref="Pop()"/> goes
/// back, <see cref="PopToRoot()"/> goes all the way back, and <see cref="Set(ReadOnlySpan{T})"/> puts another path in its
/// place, for a link that opens three screens deep or to carry on where the app was ended. A
/// <see cref="ScreenStack{T}"/> shows it. A path outlives the stack that shows it, so each tab of a tab bar can have one.</para>
/// <para>What a screen is, is up to the app: a record for each kind, an enum, a string. Two screens may be equal: a person
/// can come to the same place twice.</para>
/// </remarks>
/// <typeparam name="T">The type of the values that say which screen, compared by their equality.</typeparam>
/// <example>
/// <code>
/// var path = new ScreenPath&lt;Page&gt;(new Page.Inbox());
/// path.Push(new Page.Message(42));
/// path.Pop();
/// </code>
/// </example>
public sealed class ScreenPath<T> where T : notnull
{
    readonly Signal<ImmutableArray<T>> _screens;
    readonly Signal<T> _current;
    readonly Signal<bool> _canGoBack;
    readonly List<ScreenStack<T>> _stacks = [];

    /// <summary>Initializes a new instance of the <see cref="ScreenPath{T}"/> class.</summary>
    /// <param name="screens">The screens to start with: the root, then any above it.</param>
    /// <exception cref="ArgumentException"><paramref name="screens"/> is empty.</exception>
    public ScreenPath(params ReadOnlySpan<T> screens)
    {
        ThrowIfEmpty(screens);
        _screens = Signal(ImmutableArray.Create(screens));
        _current = Signal(screens[^1]);
        _canGoBack = Signal(screens.Length > 1);
    }

    /// <summary>Gets or initializes what is asked before the path changes, and told as it does.</summary>
    /// <value>A handler given the screens the path would have. It keeps the path as it is by canceling the details.</value>
    /// <remarks>
    /// It hears of every change, the app's own included: <see cref="ChangeDetails.Reason"/> tells them apart. A screen that has
    /// something to lose can say so itself, with <see cref="Screen.OnLeaving"/>.
    /// </remarks>
    public ChangeHandler<ReadOnlySpan<T>>? OnChange { get; init; }

    /// <summary>Gets the screens, the root first.</summary>
    /// <value>The screens; at least one. Reading it inside a computation subscribes the computation.</value>
    public ImmutableArray<T> Screens => _screens.Value;

    /// <summary>Gets the screen the person sees, the last of the path.</summary>
    /// <value>The screen. Reading it inside a computation subscribes the computation.</value>
    public T Current => _current.Value;

    /// <summary>Gets a value indicating whether there is a screen to go back to.</summary>
    /// <value><see langword="true"/> if the path has more than its root; otherwise, <see langword="false"/>. Reading it inside a computation subscribes the computation.</value>
    public bool CanGoBack => _canGoBack.Value;

    /// <summary>Goes on to a screen.</summary>
    /// <param name="screen">The screen.</param>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if it was refused.</returns>
    public bool Push(T screen)
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return Push(screen, ref details);
    }

    /// <summary>Goes on to a screen, saying why.</summary>
    /// <param name="screen">The screen.</param>
    /// <param name="details">Why the path changes; canceled if that was refused.</param>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if it was refused.</returns>
    public bool Push(T screen, ref ChangeDetails details) => Change(_screens.Peek().Add(screen), ref details);

    /// <summary>Goes back one screen.</summary>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if it is at its root or was refused.</returns>
    public bool Pop()
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return Pop(ref details);
    }

    /// <summary>Goes back one screen, saying why.</summary>
    /// <param name="details">Why the path changes; canceled if that was refused.</param>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if it is at its root or was refused.</returns>
    public bool Pop(ref ChangeDetails details) => PopTo(_screens.Peek().Length - 2, ref details);

    /// <summary>Goes back to the root.</summary>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if it was at its root or was refused.</returns>
    public bool PopToRoot() => PopTo(0);

    /// <summary>Goes back to a screen further down, dropping those above it.</summary>
    /// <param name="index">The screen's place in <see cref="Screens"/>, 0 for the root.</param>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if there is no such screen below the last or it was refused.</returns>
    public bool PopTo(int index)
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return PopTo(index, ref details);
    }

    /// <summary>Goes back to a screen further down, dropping those above it and saying why.</summary>
    /// <param name="index">The screen's place in <see cref="Screens"/>, 0 for the root.</param>
    /// <param name="details">Why the path changes; canceled if that was refused.</param>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if there is no such screen below the last or it was refused.</returns>
    public bool PopTo(int index, ref ChangeDetails details)
    {
        var screens = _screens.Peek();
        return index >= 0 && index < screens.Length - 1 && Change(screens[..(index + 1)], ref details);
    }

    /// <summary>Puts another path in place of this one.</summary>
    /// <param name="screens">The screens, the root first. Those the path had already keep what is on them.</param>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if it was the same or was refused.</returns>
    /// <exception cref="ArgumentException"><paramref name="screens"/> is empty.</exception>
    public bool Set(params ReadOnlySpan<T> screens)
    {
        var details = new ChangeDetails(ChangeReason.ImperativeAction);
        return Set(screens, ref details);
    }

    /// <summary>Puts another path in place of this one, saying why.</summary>
    /// <param name="screens">The screens, the root first. Those the path had already keep what is on them.</param>
    /// <param name="details">Why the path changes; canceled if that was refused.</param>
    /// <returns><see langword="true"/> if the path changed; <see langword="false"/> if it was the same or was refused.</returns>
    /// <exception cref="ArgumentException"><paramref name="screens"/> is empty.</exception>
    public bool Set(ReadOnlySpan<T> screens, ref ChangeDetails details)
    {
        ThrowIfEmpty(screens);
        return !_screens.Peek().AsSpan().SequenceEqual(screens) && Change(ImmutableArray.Create(screens), ref details);
    }

    internal void Shown(ScreenStack<T> stack) => _stacks.Add(stack);

    internal void NotShown(ScreenStack<T> stack) => _stacks.Remove(stack);

    internal ImmutableArray<T> Now => _screens.Peek();

    bool Change(ImmutableArray<T> next, ref ChangeDetails details)
    {
        using (UntrackScope())
        {
            OnChange?.Invoke(next.AsSpan(), ref details);
            for (int i = 0; i < _stacks.Count && !details.IsCanceled; i++)
            {
                _stacks[i].AskToLeave(next, ref details);
            }
        }

        if (details.IsCanceled)
        {
            return false;
        }

        using (BatchScope())
        {
            _screens.Value = next;
            _current.Value = next[^1];
            _canGoBack.Value = next.Length > 1;
        }

        return true;
    }

    static void ThrowIfEmpty(ReadOnlySpan<T> screens)
    {
        if (screens.IsEmpty)
        {
            throw new ArgumentException("Iodine: a path has at least one screen, its root.", nameof(screens));
        }
    }
}
