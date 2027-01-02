using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>Specifies what a screen of a <see cref="ScreenStack"/> is doing.</summary>
public enum ScreenState : byte
{
    /// <summary>
    /// Specifies a screen under another: it keeps what is on it, and isn't drawn, laid out, pressed, reached by Tab or heard by
    /// assistive technology.
    /// </summary>
    Covered,

    /// <summary>Specifies a screen on its way in, by a push, by going back to it, or beneath one being swiped away.</summary>
    Arriving,

    /// <summary>Specifies the screen the person sees, alone and still.</summary>
    Shown,

    /// <summary>Specifies a screen on its way out. It can't be pressed any more.</summary>
    Leaving,
}

/// <summary>Represents one screen of a <see cref="ScreenStack"/>, from the push that made it until it is left.</summary>
public abstract class Screen
{
    static readonly Context<Screen?> s_around = new(null);

    readonly Signal<ScreenState> _state = Signal(ScreenState.Covered);
    readonly Signal<int> _index = Signal(0);
    readonly Signal<Screen?> _below = Signal<Screen?>(null);
    internal Owner Owner;
    internal Node Node, Focused;

    /// <summary>Whether building it failed the last time it was tried.</summary>
    internal bool HasFailed;

    private protected Screen(ScreenStack stack) => Stack = stack;

    /// <summary>Gets the screen that what is being built is on.</summary>
    /// <value>The screen, or <see langword="null"/> outside a <see cref="ScreenStack"/>.</value>
    /// <remarks>Read it while building, so a component far down in a screen can go back or have a say in leaving.</remarks>
    public static Screen? Current => s_around.Value;

    /// <summary>Gets the stack the screen is in.</summary>
    /// <value>The stack.</value>
    public ScreenStack Stack { get; }

    /// <summary>Gets the screen's place in its path.</summary>
    /// <value>The place, 0 for the root. Reading it inside a computation subscribes the computation.</value>
    public int Index
    {
        get => _index.Value;
        internal set => _index.Value = value;
    }

    /// <summary>Gets the screen under this one in the path, which going back from it leads to.</summary>
    /// <value>The screen, built or not, or <see langword="null"/> for the root. A screen that has left the path and slides away keeps the one it had. Reading it inside a computation subscribes the computation.</value>
    public Screen? Below
    {
        get => _below.Value;
        internal set => _below.Value = value;
    }

    /// <summary>Gets what the screen is doing.</summary>
    /// <value>The state. Reading it inside a computation subscribes the computation.</value>
    public ScreenState State
    {
        get => _state.Value;
        internal set => _state.Value = value;
    }

    /// <summary>Gets the screen's name, from <see cref="ScreenStack{T}.Title"/>.</summary>
    /// <value>The name, or <see langword="null"/> if the stack names none. Reading it inside a computation subscribes the computation to what the name is made of.</value>
    /// <remarks>A screen that hasn't been built yet has one too, so a back button can name where it goes: <c>stack.Front.Below?.Title</c>.</remarks>
    public abstract string? Title { get; }

    /// <summary>Gets or sets what is asked before the screen is left for good: by going back from it, or to a path without it.</summary>
    /// <value>A handler that keeps the person here by canceling the details, or <see langword="null"/>, the default, to let them go.</value>
    /// <remarks>
    /// Going on to another screen doesn't ask, as this one stays under it. A swipe back asks as the finger lifts, and springs
    /// back if it is refused. An app that asks "Discard changes?" cancels, asks, and goes back itself once that is confirmed.
    /// </remarks>
    public ScreenLeaving? OnLeaving { get; set; }

    internal bool IsBuilt => Node.IsAlive;

    internal void Build(UiStore store)
    {
        var owner = store.Graph.CreateBranch();
        HasFailed = true;
        var node = store.Build(owner, this, static s => Provide(s_around, s, s.BuildHolder));
        if (Stack.IsClosed)
        {
            var thrown = default(Thrown);
            store.Discard(owner, node, ref thrown);
            thrown.Throw();
            return;
        }

        (Owner, Node, HasFailed) = (owner, node, false);
        store.Share(node);
    }

    private protected abstract Node BuildContent();

    Node BuildHolder()
    {
        var node = Div().Absolute().Top(0).Left(0).Right(0).Bottom(0).FlexCol().OverflowHidden().Focusable().TabStop(false).FocusRing(false);
        if (Title != null)
        {
            node.Role(Role.Group).Label(() => Title ?? "");
        }

        return node.Child(BuildContent());
    }
}

/// <summary>Represents a handler asked before a screen is left for good.</summary>
/// <param name="screen">The screen.</param>
/// <param name="details">Why it would be left. Canceling keeps the person on it.</param>
public delegate void ScreenLeaving(Screen screen, ref ChangeDetails details);

/// <summary>Represents one screen of a <see cref="ScreenStack{T}"/>, from the push that made it until it is left.</summary>
/// <typeparam name="T">The type of the values that say which screen.</typeparam>
public sealed class Screen<T> : Screen where T : notnull
{
    readonly ScreenStack<T> _stack;

    internal Screen(ScreenStack<T> stack, T value) : base(stack) => (_stack, Value) = (stack, value);

    /// <summary>Gets which screen it is.</summary>
    /// <value>What the path holds for it.</value>
    public T Value { get; }

    /// <inheritdoc/>
    public override string? Title => _stack.Title?.Invoke(Value);

    private protected override Node BuildContent() => _stack.BuildScreen(this);
}
