namespace Iodine.CSUI;

/// <summary>
/// Specifies what a modal layer holds of its window while it is on.
/// </summary>
/// <remarks>
/// A layer is made with <see cref="ModalLayers.Modal"/>. Each part is held by the newest layer to come on with it: a
/// dialog opened from a dialog holds what it asks for, and its parent the rest.
/// </remarks>
[Flags]
public enum ModalMode : byte
{
    /// <summary>Specifies no modality: the window works as it would without the layer.</summary>
    None = 0,

    /// <summary>
    /// Specifies that Tab and Shift+Tab move among the layer's Tab stops only, wrapping at either end; with none, they
    /// do nothing.
    /// </summary>
    TrapFocus = 1,

    /// <summary>Specifies that assistive technology finds nothing in the window but the layer and the boxes that hold it.</summary>
    HideOthers = 2,

    /// <summary>
    /// Specifies that the pointer reaches nothing outside the layer, as if a sheet lay over the rest of the window.
    /// </summary>
    /// <remarks>
    /// A press, hover or the wheel outside the layer finds no node. Window pointer handlers still hear a press, with no
    /// target. The wheel in the layer moves nothing outside it.
    /// </remarks>
    BlockPointer = 4,

    /// <summary>Specifies all three parts together, as a modal dialog holds its window.</summary>
    Modal = TrapFocus | HideOthers | BlockPointer,
}

/// <summary>
/// Provides layers that hold their window while they show: dialogs, sheets and modal menus.
/// </summary>
public static class ModalLayers
{
    /// <summary>
    /// Makes a node and what it holds a modal layer while <paramref name="mode"/> says so.
    /// </summary>
    /// <param name="node">The node to make a layer.</param>
    /// <param name="mode">
    /// A function read as a signal that gives what the layer holds: focus kept in it, the rest of the window hidden from
    /// assistive technology, the pointer kept from the rest, or any of these. <see cref="ModalMode.None"/> takes the layer off.
    /// </param>
    /// <param name="reachable">
    /// A function read as a signal that names a node outside the layer that the pointer still reaches, such as the
    /// button that opened a modal menu, pressed again to close it; or <see langword="null"/> for none.
    /// </param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// A layer coming on is newer than any on already, and a node that is freed takes its layer off. Each test a window
    /// makes against the layers is a test of a count while no layer is on, so a window without one pays nothing.
    /// </remarks>
    public static Node Modal(this Node node, Func<ModalMode> mode, Func<Node>? reachable = null)
    {
        node.Store.Check(node);
        if (reachable is null)
        {
            node.Declare(Declared.Modal, mode, static (n, m) => n.Store.SetModal(n, m, default));
        }
        else
        {
            node.Declare(Declared.Modal, () => (mode(), reachable()), static (n, v) => n.Store.SetModal(n, v.Item1, v.Item2));
        }

        return node;
    }

    /// <summary>
    /// Keeps a node and what it holds within reach while a modal layer holds its window: the pointer reaches it,
    /// assistive technology finds it, and Tab moves among its stops.
    /// </summary>
    /// <param name="node">The node to keep within reach.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <remarks>
    /// For what has to stay usable over a modal dialog, as a stack of notifications does: draw it above the layer too
    /// (<see cref="NodeDrawing.Overlay"/> at a higher priority). It doesn't take focus by itself; focus sent into it stays
    /// there until Tab leaves it. A node that is freed stops being kept.
    /// </remarks>
    public static Node OverModals(this Node node)
    {
        node.Store.AddOverModal(node);
        return node;
    }
}

internal sealed partial class UiStore
{
    List<Node>? _overModals;

    /// <summary>Changes each time a node is kept over the modal layers or stops being, so the accessibility tree is gathered again.</summary>
    internal int OverModalVersion;

    internal void AddOverModal(Node node)
    {
        SetInFront(node);
        (_overModals ??= new()).Add(node);
        OverModalVersion++;
        foreach (var window in _windows.Values)
        {
            window.ModalChanged();
        }
    }

    /// <summary>The nodes kept over the modal layers, the freed ones dropped.</summary>
    internal List<Node>? OverModalNodes
    {
        get
        {
            if (_overModals is { } list && list.RemoveAll(static n => !n.IsAlive) > 0)
            {
                OverModalVersion++;
            }

            return _overModals is { Count: > 0 } ? _overModals : null;
        }
    }

    /// <summary>The node kept over the modal layers that holds <paramref name="id"/>, or 0.</summary>
    internal int OverModalAround(int id)
    {
        if (OverModalNodes is not { } list)
        {
            return 0;
        }

        foreach (var n in list)
        {
            if (Within(id, n.Id))
            {
                return n.Id;
            }
        }

        return 0;
    }

    struct ModalEntry
    {
        public int Id, Gen;
        public ModalMode Mode;
        public Node Reach;
    }

    ModalEntry[] _modals = [];
    int _modalCount;
    ModalWatch? _modalWatch;

    /// <summary>Takes a modal layer off when its node is freed, so no window goes on treating the rest as outside it.</summary>
    sealed class ModalWatch(UiStore store) : IFreeWatcher
    {
        public void Freed(Node node) => store.SetModal(node, ModalMode.None, default);
    }

    internal bool HasModals => _modalCount != 0;

    /// <summary>Whether a node on this store's thread was ever made a place that drags its window, so windows answer their host's hit test.</summary>
    internal bool HasWindowDrag;

    /// <summary>Whether a node of this store was ever made sticky, so painting looks for sticky nodes.</summary>
    internal bool HasSticky;

    /// <summary>Whether a node of this store was ever drawn over the nodes that follow it.</summary>
    internal bool HasOver;

    /// <summary>Whether a node of this store was ever either, so painting looks for nodes to draw after the rest.</summary>
    internal bool HasLate;

    /// <summary>Whether a node of this store ever took the pointer beyond its box, so painting asks each node it leaves a hitbox for.</summary>
    internal bool HasHitOutset;

    /// <summary>Whether any node has asked an iPad's pointer to do something with it.</summary>
    internal bool HasPointerEffect;

    /// <summary>Whether any node has a native menu of its own, so a right click looks for one.</summary>
    internal bool HasNodeMenu;

    /// <summary>What makes a node's own native menu.</summary>
    internal Func<NativeMenu?>? MenuOf(int id)
    {
        ref var input = ref InputOf(id);
        return System.Runtime.CompilerServices.Unsafe.IsNullRef(ref input) ? null : input.Menu;
    }

    /// <summary>What an iPad's pointer does with a node.</summary>
    internal PointerEffect PointerEffectOf(int id)
    {
        ref var input = ref InputOf(id);
        return System.Runtime.CompilerServices.Unsafe.IsNullRef(ref input) ? PointerEffect.None : input.PointerEffect;
    }

    /// <summary>A node's box with the room round it that takes the pointer too.</summary>
    internal Bounds HitBoundsOf(int id, in Bounds box)
    {
        ref var input = ref InputOf(id);
        return System.Runtime.CompilerServices.Unsafe.IsNullRef(ref input) || input.HitOutset == default ? box
            : new Bounds(box.X - input.HitOutset.Width, box.Y - input.HitOutset.Height, box.Width + (2 * input.HitOutset.Width), box.Height + (2 * input.HitOutset.Height));
    }

    /// <summary>Whether the node drags its window.</summary>
    internal bool IsWindowDrag(int id)
    {
        ref var input = ref InputOf(id);
        return !System.Runtime.CompilerServices.Unsafe.IsNullRef(ref input) && input.WindowDrag;
    }

    /// <summary>Put a layer on (newest, or as it was if it is on already with another mode), or take it off.</summary>
    internal void SetModal(Node node, ModalMode mode, Node reach)
    {
        int at = -1;
        for (int i = 0; i < _modalCount; i++)
        {
            if (_modals[i].Id == node.Id && _modals[i].Gen == node.Gen)
            {
                at = i;
                break;
            }
        }

        _modalWatch ??= new ModalWatch(this);
        if (at >= 0 && mode == ModalMode.None)
        {
            Array.Copy(_modals, at + 1, _modals, at, _modalCount - at - 1);
            _modals[--_modalCount] = default;
            Unwatch(node, _modalWatch);
        }
        else if (at >= 0)
        {
            _modals[at].Mode = mode;
            _modals[at].Reach = reach;
        }
        else if (mode != ModalMode.None)
        {
            if (_modalCount == _modals.Length)
            {
                Array.Resize(ref _modals, Math.Max(4, _modalCount * 2));
            }

            _modals[_modalCount++] = new ModalEntry { Id = node.Id, Gen = node.Gen, Mode = mode, Reach = reach };
            Watch(node, _modalWatch);
        }
        else
        {
            return;
        }

        foreach (var window in _windows.Values)
        {
            window.ModalChanged();
        }
    }

    /// <summary>
    /// The newest layer on in the window rooted at <paramref name="root"/> that holds <paramref name="part"/>: its
    /// node's id, or 0 for none, and the node outside it the pointer still reaches. One that is itself out of reach, as on a
    /// screen another comes in over, keeps nothing from the rest.
    /// </summary>
    internal int ModalLayer(int root, ModalMode part, out Node reach)
    {
        for (int i = _modalCount - 1; i >= 0; i--)
        {
            ref readonly var e = ref _modals[i];
            if ((e.Mode & part) == 0 || Tree.StyleOf(e.Id).Hidden || !IsReachedFrom(root, e.Id))
            {
                continue;
            }

            reach = e.Reach;
            return e.Id;
        }
        reach = default;
        return 0;
    }

    bool IsReachedFrom(int root, int id)
    {
        int top = 0;
        bool front = false;
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (CutsOff(n, ref front))
            {
                return false;
            }

            top = n;
        }

        return top == root;
    }

    List<Node>? _fronts;

    /// <summary>Whether a node of this store was ever drawn over its window, as a popup is.</summary>
    internal bool HasFronts => _fronts is { Count: > 0 };

    /// <summary>A node is drawn over the window: an inert part it was built in doesn't take it along.</summary>
    internal void SetInFront(Node node)
    {
        ref var e = ref EffectsRef(Check(node));
        if (e.InFront)
        {
            return;
        }

        e.InFront = true;
        _fronts ??= [];
        if (_fronts.Count == _fronts.Capacity)
        {
            _fronts.RemoveAll(static n => !n.IsAlive);
        }

        _fronts.Add(node);
    }

    /// <summary>Whether a node inside <paramref name="id"/> is drawn over the window, and shows.</summary>
    internal bool HasFrontIn(int id)
    {
        if (_fronts is null)
        {
            return false;
        }

        foreach (var front in _fronts)
        {
            if (front.IsAlive && !Tree.StyleOf(front.Id).Hidden && front.Id != id && Within(front.Id, id))
            {
                return true;
            }
        }

        return false;
    }

    internal bool IsInertWithPopups(int id) => (Ui[id].Flags & UiFlags.Effects) != 0 && EffectsOf(id).InertWithPopups;

    internal bool IsInFront(int id) => (Ui[id].Flags & UiFlags.Effects) != 0 && EffectsOf(id).InFront;

    /// <summary>
    /// Whether <paramref name="n"/> is inert for what a walk up the tree came from. The walk keeps in <paramref name="front"/>
    /// whether it has passed something drawn over the window: an inert part around that keeps it from nobody.
    /// </summary>
    internal bool CutsOff(int n, ref bool front)
    {
        if ((Ui[n].Flags & UiFlags.Effects) == 0)
        {
            return false;
        }

        ref var e = ref EffectsOf(n);
        if (e.Inert && (!front || e.InertWithPopups))
        {
            return true;
        }

        front |= e.InFront;
        return false;
    }

    /// <summary>Whether <paramref name="id"/>, or a node it is in up to <paramref name="top"/>, puts it out of reach.</summary>
    internal bool IsInertWithin(int id, int top = 0)
    {
        bool front = false;
        for (int n = id; n != 0; n = n == top ? 0 : Tree.Parent(n))
        {
            if (CutsOff(n, ref front))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether what a node drawn over the window was built in keeps the pointer from it all the same.</summary>
    internal bool PointerPassesAround(int front)
    {
        for (int n = Tree.Parent(front); n != 0; n = Tree.Parent(n))
        {
            if ((Ui[n].Flags & UiFlags.Effects) != 0 && EffectsOf(n) is { PassThrough: true } or { InertWithPopups: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether <paramref name="id"/> is <paramref name="layer"/> or inside it.</summary>
    internal bool Within(int id, int layer)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (n == layer)
            {
                return true;
            }
        }

        return false;
    }
}
