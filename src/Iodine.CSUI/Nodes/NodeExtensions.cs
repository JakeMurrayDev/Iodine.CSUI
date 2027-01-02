using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>Declare properties as a binding, in place of what was declared for them before.</summary>
    internal static Node Declare<T>(this Node node, Declared properties, Func<T> compute, Action<Node, T> apply)
    {
        node.Store.Declare(node, properties, compute, apply);
        return node;
    }

    /// <summary>
    /// Binds any property: <paramref name="apply"/> runs now and whenever <paramref name="compute"/>'s inputs change.
    /// </summary>
    /// <typeparam name="T">The type of the computed value.</typeparam>
    /// <param name="node">The node the value is applied to.</param>
    /// <param name="compute">Computes the value; what it reads is tracked.</param>
    /// <param name="apply">Applies the value to the node it is given. Make it a <c>static</c> lambda.</param>
    /// <returns>The node.</returns>
    public static Node Bind<T>(this Node node, Func<T> compute, Action<Node, T> apply)
    {
        Reactive.Bind(node, compute, apply);
        return node;
    }

    /// <summary>
    /// Binds a property straight to a signal: <paramref name="apply"/> runs now and whenever the signal changes.
    /// </summary>
    /// <typeparam name="T">The type of the signal's value.</typeparam>
    /// <param name="node">The node the value is applied to.</param>
    /// <param name="source">The signal to follow.</param>
    /// <param name="apply">Applies the value to the node it is given. Make it a <c>static</c> lambda.</param>
    /// <returns>The node.</returns>
    public static Node Bind<T>(this Node node, Signal<T> source, Action<Node, T> apply)
    {
        Reactive.Bind(node, source, apply);
        return node;
    }

    /// <summary>
    /// Binds the node's background to <paramref name="color"/>: <c>.Bg(() => selected.Value ? accent : surface)</c>.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the background colour.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A bound background lives on the node, so changing it never copies a shared style. It replaces the background
    /// declared before it, and a binding that set one never runs again.
    /// </remarks>
    public static T Bg<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.Background, color, static (n, c) => n.SetBackground(c));
        return node;
    }

    /// <summary>Binds the node's background to a signal.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">The signal holding the background colour.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A bound background lives on the node, so changing it never copies a shared style. It replaces the background
    /// declared before it, and a binding that set one never runs again.
    /// </remarks>
    public static T Bg<T>(this T node, Signal<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.Background, color, static (n, c) => n.SetBackground(c));
        return node;
    }

    /// <summary>
    /// Binds the node's background to whether <paramref name="key"/> is selected in <paramref name="selector"/>,
    /// without allocating a closure.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <typeparam name="TKey">The type of the selector's keys.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="selector">The selector to follow.</param>
    /// <param name="key">The key whose selection picks between <paramref name="selected"/> and <paramref name="otherwise"/>.</param>
    /// <param name="selected">The background colour while <paramref name="key"/> is selected.</param>
    /// <param name="otherwise">The background colour while <paramref name="key"/> is not selected.</param>
    /// <returns>The node.</returns>
    public static T Bg<T, TKey>(this T node, Selector<TKey> selector, TKey key, Rgba selected, Rgba otherwise)
        where T : IStyledNode where TKey : notnull
    {
        node.Node.Store.DeclareSelectorBg(node.Node, selector, key, selected, otherwise);
        return node;
    }

    /// <summary>
    /// Binds the node's background to <paramref name="color"/>, passing <paramref name="state"/> so that a
    /// <c>static</c> lambda needs no closure.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <typeparam name="TState">The type of the state.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="state">The object passed to <paramref name="color"/>.</param>
    /// <param name="color">Computes the background colour from <paramref name="state"/>.</param>
    /// <returns>The node.</returns>
    public static T Bg<T, TState>(this T node, TState state, Func<TState, Rgba> color)
        where T : IStyledNode where TState : class
    {
        node.Node.Store.DeclareStateBg(node.Node, state, color);
        return node;
    }

    /// <summary>Binds the node's text colour to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the text colour, which the text under the node draws with.</param>
    /// <returns>The node.</returns>
    /// <remarks>A bound text colour lives on the node, so changing it never copies a shared style.</remarks>
    public static T TextColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.TextColor, color, static (n, c) => n.SetTextColor(c));
        return node;
    }

    /// <summary>Binds the node's border colour, on every side, to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the border colour.</param>
    /// <returns>The node.</returns>
    public static T BorderColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.BorderColors, color, static (n, c) => n.SetBorderColor(c));
        return node;
    }

    /// <summary>
    /// Hides the node while <paramref name="hidden"/> is <see langword="true"/>: no space, no paint, no events, and out
    /// of the accessibility tree.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to hide.</param>
    /// <param name="hidden">Computes whether the node is hidden.</param>
    /// <returns>The node.</returns>
    public static T Hidden<T>(this T node, Func<bool> hidden) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.Hidden, hidden, static (n, h) => n.SetHidden(h));
        return node;
    }

    /// <summary>
    /// Hides the node while a signal holds <see langword="true"/>: no space, no paint, no events, and out of the
    /// accessibility tree.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to hide.</param>
    /// <param name="hidden">The signal holding whether the node is hidden.</param>
    /// <returns>The node.</returns>
    public static T Hidden<T>(this T node, Signal<bool> hidden) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.Hidden, hidden, static (n, h) => n.SetHidden(h));
        return node;
    }

    /// <summary>
    /// Hides a part of a control while <paramref name="hidden"/> is <see langword="true"/>, whatever the app says of the
    /// node with <see cref="Hidden{T}(T, Func{bool})"/>.
    /// </summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The part, which the app made.</param>
    /// <param name="hidden">Computes whether the control hides it: a popup's positioner, while the popup is closed.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is for a library that makes controls of the app's nodes. The node is hidden while either says so, in whichever
    /// order they were given, so an app can hide a part further but not show one its control hides. Like any property, the last
    /// <c>PartHidden</c> given to a node replaces the one before.
    /// </remarks>
    public static T PartHidden<T>(this T node, Func<bool> hidden) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.PartHidden, hidden, static (n, h) => n.Store.SetPartHidden(n, h));
        return node;
    }

    /// <summary>
    /// Gives the node one child per item of a keyed list, made once per item and moved or freed as the list changes.
    /// </summary>
    /// <typeparam name="T">The type of the items, each its own key.</typeparam>
    /// <param name="node">The node holding the children.</param>
    /// <param name="each">Computes the list; the children follow it as it changes.</param>
    /// <param name="map">Builds an item's child. It runs once per item, under an owner of its own that is disposed when
    /// the item leaves.</param>
    /// <returns>The node.</returns>
    /// <remarks>Children added before or after keep their place around the list's.</remarks>
    public static Node For<T>(this Node node, Func<IReadOnlyList<T>> each, Func<T, Node> map) where T : notnull
    {
        var seg = new ForSegment<T>(node, map);
        node.Store.AddSegment(node, seg);
        seg.Start(each);
        return node;
    }

    /// <summary>
    /// Gives the node one child per item of a keyed list held in a signal, made once per item and moved or freed as the
    /// list changes.
    /// </summary>
    /// <typeparam name="T">The type of the items, each its own key.</typeparam>
    /// <param name="node">The node holding the children.</param>
    /// <param name="each">The signal holding the list.</param>
    /// <param name="map">Builds an item's child. It runs once per item, under an owner of its own that is disposed when
    /// the item leaves.</param>
    /// <returns>The node.</returns>
    public static Node For<T>(this Node node, Signal<IReadOnlyList<T>> each, Func<T, Node> map) where T : notnull
    {
        var seg = new ForSegment<T>(node, map);
        node.Store.AddSegment(node, seg);
        seg.Start(each);
        return node;
    }

    /// <summary>Gives the node a child built by <paramref name="then"/> while <paramref name="when"/> is <see langword="true"/>.</summary>
    /// <param name="node">The node holding the child.</param>
    /// <param name="when">Computes whether the child shows.</param>
    /// <param name="then">Builds the child.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Each time the condition comes to hold, the child is built again under an owner of its own. When it stops holding, the
    /// child is disposed and freed.
    /// </remarks>
    public static Node Show(this Node node, Func<bool> when, Func<Node> then) => node.Show(when, then, null);

    /// <summary>
    /// Gives the node a child built by <paramref name="then"/> while <paramref name="when"/> is <see langword="true"/>,
    /// and one built by <paramref name="otherwise"/> while it is <see langword="false"/>.
    /// </summary>
    /// <param name="node">The node holding the child.</param>
    /// <param name="when">Computes which branch shows.</param>
    /// <param name="then">Builds the branch shown while <paramref name="when"/> is <see langword="true"/>.</param>
    /// <param name="otherwise">Builds the branch shown while it is <see langword="false"/>, or <see langword="null"/>
    /// for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Each time the condition changes, the branch shown is built again under an owner of its own, and the one it
    /// replaces is disposed and freed.
    /// </remarks>
    public static Node Show(this Node node, Func<bool> when, Func<Node> then, Func<Node>? otherwise)
    {
        var seg = new ShowSegment(node, then, otherwise);
        node.Store.AddSegment(node, seg);
        seg.Start(when);
        return node;
    }

    /// <summary>Gives the node a child built from a value, and built again for another value, while there is one.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="node">The node holding the child.</param>
    /// <param name="value">Computes the value, or <see langword="null"/> for no child.</param>
    /// <param name="then">Builds the child shown for the value it is given.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A value equal to the last, by its type's own equality, leaves the child as it is,
    /// with its state and focus. For one that differs, <paramref name="then"/> builds another under an owner of its own, and
    /// the child it replaces is disposed and freed. What <paramref name="then"/> reads of other signals doesn't build the
    /// child again; its bindings follow them.
    /// </remarks>
    public static Node Show<T>(this Node node, Func<T?> value, Func<T, Node> then) => ShowValue(node, value, then, null);

    /// <summary>Gives the node a child built from a value, and built again for another value, or one for when there is none.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="node">The node holding the child.</param>
    /// <param name="value">Computes the value, or <see langword="null"/> for none.</param>
    /// <param name="then">Builds the child shown for the value it is given.</param>
    /// <param name="otherwise">Builds the child shown while there is no value, or <see langword="null"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks><inheritdoc cref="Show{T}(Node, Func{T}, Func{T, Node})" path="/remarks/node()"/></remarks>
    public static Node Show<T>(this Node node, Func<T?> value, Func<T, Node> then, Func<Node>? otherwise) => ShowValue(node, value, then, otherwise);

    /// <inheritdoc cref="Show{T}(Node, Func{T}, Func{T, Node})"/>
    [OverloadResolutionPriority(1)]
    public static Node Show<T>(this Node node, Func<T?> value, Func<T, Node> then) where T : struct => ShowValue<T?>(node, value, v => then(v!.Value), null);

    /// <inheritdoc cref="Show{T}(Node, Func{T}, Func{T, Node}, Func{Node})"/>
    [OverloadResolutionPriority(1)]
    public static Node Show<T>(this Node node, Func<T?> value, Func<T, Node> then, Func<Node>? otherwise) where T : struct =>
        ShowValue<T?>(node, value, v => then(v!.Value), otherwise);

    /// <summary>Gives the node a child built once while there is a value, which follows the value as it changes.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="node">The node holding the child.</param>
    /// <param name="value">Computes the value, or <see langword="null"/> for no child.</param>
    /// <param name="then">Builds the child. It reads the value from the memo it is given.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>It is for what stays as its subject changes, such as a pane with the details of the item selected: going from one
    /// item to the next keeps its scroll position, its focus and every node, and writes only what differs.
    /// <see cref="Show{T}(Node, Func{T}, Func{T, Node})"/> builds another child for another value.</para>
    /// <para>The memo always has a value. Once there is none, it keeps the last while the child leaves.</para>
    /// <code>
    /// pane.ShowFollowing(() =&gt; list.Selected, item =&gt; Text(() =&gt; item.Value.Name), () =&gt; Text("Nothing selected"))
    /// </code>
    /// </remarks>
    public static Node ShowFollowing<T>(this Node node, Func<T?> value, Func<Memo<T>, Node> then) where T : class =>
        node.ShowFollowing(value, then, null);

    /// <summary>
    /// Gives the node a child built once while there is a value, which follows the value as it changes, and another for when
    /// there is none.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="node">The node holding the child.</param>
    /// <param name="value">Computes the value, or <see langword="null"/> for none.</param>
    /// <param name="then">Builds the child. It reads the value from the memo it is given.</param>
    /// <param name="otherwise">Builds the child shown while there is no value, or <see langword="null"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks><inheritdoc cref="ShowFollowing{T}(Node, Func{T}, Func{Memo{T}, Node})" path="/remarks/node()"/></remarks>
    public static Node ShowFollowing<T>(this Node node, Func<T?> value, Func<Memo<T>, Node> then, Func<Node>? otherwise) where T : class
    {
        var now = UI.Memo(value);
        return node.Show(() => now.Value is not null, () =>
        {
            T last = now.Peek()!;
            return then(UI.Memo(() => last = now.Value ?? last));
        }, otherwise);
    }

    /// <inheritdoc cref="ShowFollowing{T}(Node, Func{T}, Func{Memo{T}, Node})"/>
    public static Node ShowFollowing<T>(this Node node, Func<T?> value, Func<Memo<T>, Node> then) where T : struct =>
        node.ShowFollowing(value, then, null);

    /// <inheritdoc cref="ShowFollowing{T}(Node, Func{T}, Func{Memo{T}, Node}, Func{Node})"/>
    public static Node ShowFollowing<T>(this Node node, Func<T?> value, Func<Memo<T>, Node> then, Func<Node>? otherwise) where T : struct
    {
        var now = UI.Memo(value);
        return node.Show(() => now.Value is not null, () =>
        {
            T last = now.Peek()!.Value;
            return then(UI.Memo(() => last = now.Value ?? last));
        }, otherwise);
    }

    static Node ShowValue<T>(Node node, Func<T?> value, Func<T, Node> then, Func<Node>? otherwise)
    {
        var seg = new ShowSegment<T>(node, then, otherwise);
        node.Store.AddSegment(node, seg);
        seg.Start(value);
        return node;
    }
}
