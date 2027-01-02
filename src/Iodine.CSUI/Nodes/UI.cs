using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Provides the factories for nodes and controls, and the reactive helpers components use.</summary>
/// <remarks>
/// Import it with <c>using static Iodine.CSUI.UI;</c>. It repeats what components use from <see cref="Reactive"/>, which
/// has the rest.
/// </remarks>
public static partial class UI
{
    /// <summary>Creates a box node with the default style and no children.</summary>
    /// <returns>The new node.</returns>
    public static Node Div() => UiStore.Current.NewNode();

    /// <summary>Creates a text node showing <paramref name="text"/>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The new node.</returns>
    public static Node Text(string text) => UiStore.Current.NewText(text);

    /// <summary>
    /// Creates a text node showing <paramref name="value"/>, formatted straight into the node: <c>Text(row.Id)</c>
    /// makes no string.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="value">The value to show.</param>
    /// <param name="format">The format, or <see langword="null"/> for the value's default.</param>
    /// <returns>The new node.</returns>
    public static Node Text<T>(T value, string? format = null) where T : ISpanFormattable => UiStore.Current.NewText(value, format);

    /// <summary>
    /// Creates a text node written by <paramref name="write"/>, now and whenever anything it reads changes:
    /// <c>Text(t => t.Append($"Clicks: {count.Value}"))</c>.
    /// </summary>
    /// <param name="write">Writes the text into the builder it is given.</param>
    /// <returns>The new node.</returns>
    /// <remarks>
    /// The characters go straight into the node's storage, so a change makes no string, and text that comes out the
    /// same changes nothing.
    /// </remarks>
    public static Node Text(Action<TextBuilder> write)
    {
        var node = UiStore.Current.NewText("");
        Reactive.BindText(node, write);
        return node;
    }

    /// <summary>
    /// Creates a text node bound to <paramref name="text"/>, now and whenever anything it reads changes.
    /// </summary>
    /// <param name="text">Computes the text.</param>
    /// <returns>The new node.</returns>
    public static Node Text(Func<string> text)
    {
        var node = UiStore.Current.NewText("");
        Reactive.Bind(node, text, static (n, s) => n.Text = s);
        return node;
    }

    /// <summary>Creates a text node bound to a signal, with no closure.</summary>
    /// <param name="text">The signal holding the text.</param>
    /// <returns>The new node.</returns>
    public static Node Text(Signal<string> text)
    {
        var node = UiStore.Current.NewText(text.Peek());
        Reactive.BindTextSignal(node, text);
        return node;
    }

    /// <summary>
    /// Creates text made of parts that run on one after the other and wrap together, each with its own style:
    /// <c>Text("Agree to the ", Text("terms").Underline().Role(Role.Link).OnClick(Open), ".")</c>.
    /// </summary>
    /// <param name="parts">The parts, in order: strings, and text nodes.</param>
    /// <returns>The new node.</returns>
    /// <remarks>
    /// <para>
    /// A part is a text node like any other. It has the text style of the text around it and can set its own: its colour,
    /// font, size, letter spacing and lines. It can have a background, corners, a border, an outline and opacity too, which
    /// are drawn in each stretch of a line it covers, and it can be bound, take the pointer and focus, and have a role. Text
    /// in which no part has a role is read out as one sentence.
    /// </para>
    /// <para>
    /// What lays a box out does nothing on a part: its size, padding, margin, alignment, wrapping and line limit. Set those
    /// on the text around it. More parts can be added to any text node with <see cref="Node.Child(Node)"/>, and
    /// with <c>For</c> and <c>Show</c>.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">A part is not a text node, is selectable by itself, or is in a parent already.</exception>
    public static Node Text(params ReadOnlySpan<TextPart> parts)
    {
        var store = UiStore.Current;
        var node = store.NewText("");
        store.MakeInline(node.Id);
        foreach (var part in parts)
        {
            store.AddChild(node, part.ToNode(store));
        }

        return node;
    }

    /// <inheritdoc cref="Reactive.Signal{T}(T, IEqualityComparer{T}, string, int)"/>
    public static Signal<T> Signal<T>(T initial, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => new(initial, eq, file, line);
    /// <inheritdoc cref="Reactive.Memo{T}(Func{T}, IEqualityComparer{T}, string, int)"/>
    public static Memo<T> Memo<T>(Func<T> fn, IEqualityComparer<T>? eq = null,
        [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) => Reactive.Memo(fn, eq, file, line);
    /// <inheritdoc cref="Reactive.Effect(Action, string, int)"/>
    public static Effect Effect(Action fn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        Reactive.Effect(fn, file, line);

    /// <inheritdoc cref="Reactive.Watch{T}(Signal{T}, Action{T})"/>
    public static Effect Watch<T>(Signal<T> source, Action<T> action) => Reactive.Watch(source, action);

    /// <inheritdoc cref="Reactive.Watch{T}(Func{T}, Action{T})"/>
    public static Effect Watch<T>(Func<T> source, Action<T> action) => Reactive.Watch(source, action);

    /// <inheritdoc cref="Reactive.Batch"/>
    public static void Batch(Action fn) => Reactive.Batch(fn);

    /// <inheritdoc cref="Reactive.BatchScope"/>
    public static Reactive.BatchHandle BatchScope() => Reactive.BatchScope();

    /// <inheritdoc cref="Reactive.UntrackScope"/>
    public static Reactive.UntrackHandle UntrackScope() => Reactive.UntrackScope();

    /// <inheritdoc cref="Reactive.Untrack{T}(Func{T})"/>
    public static T Untrack<T>(Func<T> fn) => Reactive.Untrack(fn);

    /// <inheritdoc cref="Reactive.Untrack(Action)"/>
    public static void Untrack(Action fn) => Reactive.Untrack(fn);

    /// <inheritdoc cref="Reactive.OnCleanup(Action)"/>
    public static void OnCleanup(Action fn) => Reactive.OnCleanup(fn);

    /// <inheritdoc cref="Reactive.Root{T}(Func{Owner, T})"/>
    public static T Root<T>(Func<Owner, T> fn) => Reactive.Root(fn);

    /// <summary>
    /// Gives back the memory this thread keeps for UI it no longer has: node, text and binding records above the
    /// highest live one, the arena past the last text in use, and the textures its windows blurred with that their last
    /// frames did without.
    /// </summary>
    /// <remarks>
    /// <para>After the last window on a thread closes, that is all of it. Live nodes and bindings keep their slots, so
    /// their handles stay valid, and handles to slots given back stay stale.</para>
    /// <para>Closing a window does not do this by itself. The arrays for a window of any size are on the large object
    /// heap; giving them back and growing them again when a similar window opens costs gen-2 collections, which is
    /// exactly what keeping them avoids. Call it when the UI has shrunk for good: after closing a large window that
    /// will not come back soon, or when the app goes idle.</para>
    /// <para>Call it between updates on the UI thread, not inside an effect or a batch.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">It is called inside an effect, a computation or a batch.</exception>
    public static void TrimExcess()
    {
        var g = Graph.Current;
        if (g.Listener != 0 || g.CurrentOwner != 0 || g.BatchDepth != 0)
        {
            throw new InvalidOperationException("Iodine: UI.TrimExcess cannot run inside an effect, a computation or a batch.");
        }

        UiStore.Current.TrimExcess();
        UiStore.Current.LetGo(all: false);
        g.TrimExcess();
        ForScratch.TrimAll();
    }

    /// <summary>Gets the bytes in this thread's UI and reactive graph arrays, used or not.</summary>
    /// <value>What the thread keeps for its windows, not counting the objects (handlers, closures, signals) those
    /// arrays point to.</value>
    public static long ReservedBytes => UiStore.Current.ReservedBytes + Graph.Current.ReservedBytes;

    /// <summary>Gets the live UI nodes, style entries, text runs and bound backgrounds on this thread.</summary>
    /// <value>The counts, for leak checks.</value>
    public static (int Nodes, int Styles, int TextRuns, int Backgrounds) LiveCounts => UiStore.Current.LiveCounts;
}
