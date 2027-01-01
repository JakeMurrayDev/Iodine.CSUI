using System.Collections.Immutable;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>Specifies where on a screen a finger's swipe can begin to go back.</summary>
public enum BackSwipe : byte
{
    /// <summary>
    /// Specifies anywhere, giving way to what takes a sideways drag itself: a slider, a sideways list, a row's own swipe. A swipe
    /// from the edge gives way to nothing. UIKit does this from iOS 26.
    /// </summary>
    Anywhere,

    /// <summary>Specifies the edge where reading starts only, as UIKit did before iOS 26.</summary>
    Edge,

    /// <summary>Specifies nowhere.</summary>
    None,
}

/// <summary>
/// Shows the screens of a path one at a time, and moves between them: a push brings one in over another, and going back, by a
/// swipe that follows the finger among other ways, uncovers the one beneath.
/// </summary>
/// <remarks>
/// <para>It is behaviour alone. What a bar shows is up to the app or a skin, which reads <see cref="Front"/>, <see cref="Behind"/>
/// and <see cref="Cover"/> to move a title with the finger, and makes its back button with <see cref="Back"/>.</para>
/// <para>Make one with <see cref="ScreenStack{T}"/>.</para>
/// </remarks>
public abstract partial class ScreenStack
{
    readonly Signal<Screen> _front;
    readonly Signal<Screen?> _behind = Signal<Screen?>(null);
    readonly Signal<bool> _goesBack = Signal(false), _swiping = Signal(false);
    readonly Animated<float> _cover = new(1f);
    readonly List<Node> _backs = [];

    private protected ScreenStack() => _front = Signal<Screen>(null!);

    /// <summary>Gets or sets how the stack moves from one screen to another.</summary>
    /// <value>The motion, or <see langword="null"/>, the default, for <see cref="ScreenMotion.Default"/>. A person who asks for less motion gets <see cref="ScreenMotion.Fade"/> unless it <see cref="ScreenMotion.IsCalm">is calm</see>.</value>
    public ScreenMotion? Motion { get; set; }

    /// <summary>Gets or sets how the screens follow a swipe back, and how they end it.</summary>
    /// <value>The motion, or <see langword="null"/>, the default, for <see cref="Motion"/>, or <see cref="ScreenMotion.Slide"/> if that is calm or not set.</value>
    public ScreenMotion? SwipeMotion { get; set; }

    /// <summary>Gets or sets where a swipe back can begin.</summary>
    /// <value>The place; <see cref="BackSwipe.Anywhere"/> by default. Two fingers on a trackpad swipe from anywhere unless it is <see cref="BackSwipe.None"/>.</value>
    public BackSwipe Swipe { get; set; }

    /// <summary>Gets the screen in front: the one the person sees, or the one that comes in or goes out over <see cref="Behind"/>.</summary>
    /// <value>The screen. Reading it inside a computation subscribes the computation.</value>
    public Screen Front => _front.Value;

    /// <summary>Gets the screen behind the front one while the stack moves.</summary>
    /// <value>The screen, or <see langword="null"/> while the stack is still. Reading it inside a computation subscribes the computation.</value>
    public Screen? Behind => _behind.Value;

    /// <summary>Gets how far <see cref="Front"/> covers <see cref="Behind"/>.</summary>
    /// <value>
    /// From 0, where it is gone, to 1, where it covers it wholly, as it does while the stack is still. It rises in a push and
    /// falls as one goes back, and follows a finger's swipe. Reading it inside a computation subscribes the computation, which
    /// then runs with every frame of a transition: bind a transform or an opacity to it, which cost no layout.
    /// </value>
    public float Cover => Math.Clamp(_cover.Value, 0, 1);

    /// <summary>Gets a value indicating whether the stack is between two screens.</summary>
    /// <value><see langword="true"/> while a screen comes in or goes out, or a finger swipes; otherwise, <see langword="false"/>. Reading it inside a computation subscribes the computation.</value>
    public bool IsMoving => _behind.Value != null;

    /// <summary>Gets a value indicating whether a finger holds the screens between two.</summary>
    /// <value><see langword="true"/> during a swipe back; otherwise, <see langword="false"/>. Reading it inside a computation subscribes the computation.</value>
    public bool IsSwiping => _swiping.Value;

    /// <summary>Gets the screen on its way in.</summary>
    /// <value>The screen, or <see langword="null"/> while the stack is still. During a swipe it is the one beneath, until the swipe is given up.</value>
    public Screen? Arriving => _behind.Value is { } behind ? _goesBack.Value ? behind : _front.Value : null;

    /// <summary>Gets the screen on its way out, or being covered.</summary>
    /// <value>The screen, or <see langword="null"/> while the stack is still.</value>
    public Screen? Leaving => _behind.Value is { } behind ? _goesBack.Value ? _front.Value : behind : null;

    /// <summary>Gets a value indicating whether there is a screen to go back to.</summary>
    /// <value><see langword="true"/> if the path has more than its root; otherwise, <see langword="false"/>. Reading it inside a computation subscribes the computation.</value>
    public abstract bool CanGoBack { get; }

    /// <summary>Goes back one screen, asking first.</summary>
    /// <param name="details">Why; canceled if that was refused.</param>
    /// <returns><see langword="true"/> if the stack goes back; <see langword="false"/> if it is at its root or that was refused.</returns>
    public abstract bool GoBack(ref ChangeDetails details);

    /// <summary>Goes back to the root, asking the screens that would be left first.</summary>
    /// <param name="details">Why; canceled if that was refused.</param>
    /// <returns><see langword="true"/> if the stack goes back; <see langword="false"/> if it is at its root or that was refused.</returns>
    /// <remarks>It is what pressing the chosen tab of a tab bar does to the stack in it.</remarks>
    public abstract bool GoToRoot(ref ChangeDetails details);

    /// <summary>Makes a node a back button: pressing it goes back, and it is disabled where there is nothing to go back to.</summary>
    /// <param name="node">The button's node. It gets the role of a button and can take focus.</param>
    /// <returns>The node.</returns>
    /// <remarks>It has no name of its own: give it one with text or a label.</remarks>
    public Node Back(Node node)
    {
        _backs.RemoveAll(static back => !back.IsAlive);
        _backs.Add(node);
        return node.Role(Role.Button).Focusable().Disabled(() => !CanGoBack).OnClick(this, static (stack, click) =>
        {
            var details = ChangeDetails.From(click, ChangeReason.ClosePress, stack._store.HandlerNodeIn(stack._host.Id));
            stack.GoBack(ref details);
        });
    }
}

/// <summary>Shows the screens of a <see cref="ScreenPath{T}"/> one at a time, and moves between them.</summary>
/// <remarks>
/// <para><see cref="ScreenStack.Host"/> makes a node show it. Each screen fills that node, is built when it is first shown and once, and keeps
/// its state, how far it is scrolled and what is in its fields until it is left. Under another it is taken out of the tree, so it
/// costs no layout, no drawing and no frame, and nothing on it can be pressed, reached by Tab or heard by assistive technology.</para>
/// <para>Going back works by a swipe from the edge or across the screen, by two fingers on an iPad's trackpad, by a mouse's back
/// button, by the platform's keys (<see cref="PlatformConventions.BackKey"/>), and on a phone by VoiceOver's scrub, each of which
/// goes to a dialog or a menu first. Each asks the path, and the screen that would be left (<see cref="Screen.OnLeaving"/>).</para>
/// </remarks>
/// <typeparam name="T">The type of the values that say which screen.</typeparam>
/// <example>
/// <code>
/// var path = new ScreenPath&lt;string&gt;("Inbox");
/// var stack = new ScreenStack&lt;string&gt;(path, screen =&gt;
///     Div().SizeFull().P(20).Child(Div().OnClick(_ =&gt; path.Push("Message")).Child(Text(screen.Value))));
/// return stack.Host(Div().SizeFull());
/// </code>
/// </example>
public sealed class ScreenStack<T> : ScreenStack where T : notnull
{
    readonly Func<Screen<T>, Node> _build;
    readonly List<Screen<T>> _screens = [];

    /// <summary>Initializes a new instance of the <see cref="ScreenStack{T}"/> class.</summary>
    /// <param name="path">The path to show.</param>
    /// <param name="build">Builds a screen, the first time it is shown. Its node should fill the stack: <c>SizeFull()</c>.</param>
    public ScreenStack(ScreenPath<T> path, Func<Screen<T>, Node> build)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(build);
        (Path, _build) = (path, build);
        Take(path.Now, [], out _);
        Start(_screens[^1]);
    }

    /// <summary>Gets the path the stack shows.</summary>
    /// <value>The path.</value>
    public ScreenPath<T> Path { get; }

    /// <summary>Gets or initializes what names a screen, for assistive technology and for a bar that reads <see cref="Screen.Title"/>.</summary>
    /// <value>The function, or <see langword="null"/>, the default, for screens without names. It can read signals.</value>
    public Func<T, string>? Title { get; init; }

    /// <inheritdoc cref="ScreenStack.Front"/>
    public new Screen<T> Front => (Screen<T>)base.Front;

    /// <inheritdoc cref="ScreenStack.Behind"/>
    public new Screen<T>? Behind => (Screen<T>?)base.Behind;

    /// <inheritdoc cref="ScreenStack.Arriving"/>
    public new Screen<T>? Arriving => (Screen<T>?)base.Arriving;

    /// <inheritdoc cref="ScreenStack.Leaving"/>
    public new Screen<T>? Leaving => (Screen<T>?)base.Leaving;

    /// <inheritdoc/>
    public override bool CanGoBack => Path.CanGoBack;

    /// <inheritdoc/>
    public override bool GoBack(ref ChangeDetails details) => Path.Pop(ref details);

    /// <inheritdoc/>
    public override bool GoToRoot(ref ChangeDetails details) => Path.PopTo(0, ref details);

    internal Node BuildScreen(Screen<T> screen) => _build(screen);

    /// <summary>The path would change to <paramref name="next"/>: ask the screens that would be left, the last first.</summary>
    internal void AskToLeave(ImmutableArray<T> next, ref ChangeDetails details)
    {
        var kept = new List<Screen<T>>();
        Match(next, kept);
        for (int i = _screens.Count - 1; i >= 0 && !details.IsCanceled; i--)
        {
            var screen = _screens[i];
            if (screen.OnLeaving is { } ask && !kept.Contains(screen))
            {
                ask(screen, ref details);
            }
        }
    }

    private protected override void Follow()
    {
        Path.Shown(this);
        Reactive.OnCleanup(this, static s => ((ScreenStack<T>)s).Path.NotShown((ScreenStack<T>)s));
        Reactive.Bind(this, () => Path.Screens, static (stack, screens) => Reactive.Untrack((stack, screens), static s => s.stack.Follow(s.screens)));
    }

    private protected override Screen? Beneath => _screens.Count > 1 ? _screens[^2] : null;

    private protected override void ForEach(Action<Screen> action)
    {
        for (int i = _screens.Count - 1; i >= 0 && i < _screens.Count; i--)
        {
            action(_screens[i]);
        }
    }

    private protected override bool Holds(Screen screen) => _screens.Contains((Screen<T>)screen);

    void Follow(ImmutableArray<T> next)
    {
        var last = _screens[^1];
        var gone = new List<Screen>();
        Take(next, gone, out bool had);
        Go(last, _screens[^1], back: had, gone);
    }

    /// <summary>Have a screen for each of the path's, those there were already among them. <paramref name="had"/> says whether the last is one.</summary>
    void Take(ImmutableArray<T> next, List<Screen> gone, out bool had)
    {
        var kept = new List<Screen<T>>(next.Length);
        Match(next, kept);
        foreach (var screen in _screens)
        {
            if (!kept.Contains(screen))
            {
                gone.Add(screen);
            }
        }

        had = kept[^1] is not null;
        _screens.Clear();
        for (int i = 0; i < next.Length; i++)
        {
            var screen = kept[i] ?? new Screen<T>(this, next[i]);
            (screen.Index, screen.Below) = (i, i > 0 ? _screens[i - 1] : null);
            _screens.Add(screen);
        }
    }

    /// <summary>
    /// The screens there are for a path, with a gap for each there isn't one for: as many as go on being the same from the root
    /// up, then any left that is equal. Two that are equal are taken one after the other.
    /// </summary>
    void Match(ImmutableArray<T> next, List<Screen<T>> kept)
    {
        var equal = EqualityComparer<T>.Default;
        int same = 0;
        while (same < next.Length && same < _screens.Count && equal.Equals(_screens[same].Value, next[same]))
        {
            kept.Add(_screens[same++]);
        }

        for (int i = same; i < next.Length; i++)
        {
            Screen<T>? found = null;
            for (int j = same; j < _screens.Count && found is null; j++)
            {
                if (equal.Equals(_screens[j].Value, next[i]) && !kept.Contains(_screens[j]))
                {
                    found = _screens[j];
                }
            }

            kept.Add(found!);
        }
    }
}
