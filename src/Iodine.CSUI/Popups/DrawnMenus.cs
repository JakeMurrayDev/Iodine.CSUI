namespace Iodine.CSUI;

/// <summary>Represents a node's native menu that the app draws, where the system shows none: what <see cref="NodeExtensions.DrawsMenus"/> is given.</summary>
/// <remarks>
/// Make a menu of its <see cref="Items"/>, <see cref="Place"/> the menu's portal, then open it where it was asked for. All that is made
/// while drawing belongs to this one opening, and goes once the menu has closed.
/// </remarks>
public sealed class DrawnMenu : IFreeWatcher
{
    readonly UiStore _store;
    readonly Node _into;
    Owner _owner;
    Popup? _popup;
    Node _portal;
    bool _drawing;

    static readonly Action<object> s_takeDown = static menu => ((DrawnMenu)menu).TakeDown();

    internal DrawnMenu(UiStore store, NativeMenuItems items, Node into, Point at, PointerKind pointer)
    {
        (_store, _into, Items, At, Pointer) = (store, into, items, at, pointer);
    }

    /// <summary>Gets the menu's items, with their submenus as they were made for this opening.</summary>
    /// <value>
    /// The items. What one does is done to the node the menu is of, or, for a menu of a list's rows, to the item it opened for, whichever row
    /// shows that by then.
    /// </value>
    public NativeMenuItems Items { get; }

    /// <summary>Gets where the menu opens.</summary>
    /// <value>The point in window coordinates: the pointer's, or the bottom left corner of the node if a key asked.</value>
    public Point At { get; }

    /// <summary>Gets what asked for the menu.</summary>
    /// <value>The kind of pointer whose button is being handled, or <see cref="PointerKind.Keyboard"/> for a key.</value>
    public PointerKind Pointer { get; }

    /// <summary>Gets a value indicating whether it was drawn and its menu opened.</summary>
    internal bool HasOpened { get; private set; }

    /// <summary>Puts the menu's portal in the window. Do it before the menu opens, which notes then what to give focus back to.</summary>
    /// <remarks>
    /// The portal goes in the popup or dialog that holds the node the menu is of, so that the menu doesn't close that one, or else in the node
    /// that draws menus. It isn't put beside the node itself, which a list may take for another item, or free, while the menu is open.
    /// </remarks>
    /// <param name="portal">The portal: what <see cref="Popup.Portal"/>, or the <c>Popover</c> of a menu of the headless package, made.</param>
    /// <exception cref="ArgumentException"><paramref name="portal"/> is no popup's portal.</exception>
    /// <exception cref="InvalidOperationException">The menu has a place already, or isn't being drawn any more.</exception>
    public void Place(Node portal)
    {
        if (!_drawing || _popup is not null)
        {
            throw new InvalidOperationException("Iodine: A drawn menu is placed once, while it is being drawn.");
        }

        _popup = _store.PopupOf(portal)
            ?? throw new ArgumentException("Iodine: Only a popup's portal can be a drawn menu: what Popup.Portal, or a menu's Popover, makes.", nameof(portal));
        _portal = portal;
        _store.Graph.AddCleanup(_owner.Id, s_takeDown, this);
        _store.AddChild(_into, portal);
        _store.Watch(portal, this);
    }

    internal void Draw(MenuDrawer drawer)
    {
        _owner = _store.Graph.CreateOwner(drawer.Home.Id);
        _drawing = true;
        try
        {
            _store.Build(_owner, (Menu: this, Drawer: drawer), static a =>
            {
                a.Drawer.Draw(a.Menu);
                return a.Menu._portal;
            });
        }
        finally { _drawing = false; }

        HasOpened = _popup is { IsOpenNow: true };
        if (HasOpened)
        {
            _popup!.Drawn = this;
        }
        else
        {
            _owner.Dispose();
        }
    }

    /// <summary>The menu has closed and shows no more: all that was made for it goes.</summary>
    internal void Closed() => _owner.Dispose();

    void IFreeWatcher.Freed(Node node) => _owner.Dispose();

    void TakeDown()
    {
        _store.Unwatch(_portal, this);
        if (_portal.IsAlive)
        {
            _store.TakeOut(_portal);
            _store.FreeSubtree(_portal.Id);
        }
    }
}

public static partial class NodeExtensions
{
    /// <summary>Has the native menus of a node, and of all it holds, drawn in the window where the system has no such menus, as on Linux.</summary>
    /// <remarks>
    /// <para>They are the menus of <see cref="NativeContextMenu(Node, Func{NativeMenu})"/> and a list's <see cref="SelectableList{TKey}.RowMenu"/>. The <c>Root</c> of each
    /// skin sets this, so an app that has one needs nothing more. Where the system shows the menu, <paramref name="draw"/> isn't called. Of two such
    /// nodes around a menu's, the inner draws it. Without one, such a menu doesn't open there.</para>
    /// <para>It costs nothing until a menu opens. By then the row it is for is selected. With a menu of the headless package:</para>
    /// <code>
    /// page.DrawsMenus(static asked =&gt;
    /// {
    ///     var menu = new ContextMenu&lt;NativeMenuItem&gt;(asked.Items);
    ///     asked.Place(menu.Popover(() =&gt; Surface(menu, asked.Items)));
    ///     menu.ShowAt(asked.At, asked.Pointer);
    /// });
    /// </code>
    /// </remarks>
    /// <param name="node">The node, such as the one that holds the window's content.</param>
    /// <param name="draw">Draws a menu and opens it. It runs each time one is asked for, with the contexts seen here. If it opens none, the press or the key
    /// goes on as if the node had no menu.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="draw"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="node"/> is text, which has no room for a menu.</exception>
    public static Node DrawsMenus(this Node node, Action<DrawnMenu> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        node.Store.SetMenuDrawer(node, draw);
        return node;
    }

    /// <summary>
    /// Returns a value indicating whether the press, the release or the key being handled opens the native menu of something in a node, such as a row of a
    /// list (<see cref="SelectableList{TKey}.RowMenu"/>), so that a menu the app opens itself over the node gives way to it.
    /// </summary>
    /// <remarks>
    /// The native menu is the system's, or one drawn where something draws them (<see cref="DrawsMenus"/>). Where neither would show, and for a menu of the node
    /// itself, it is <see langword="false"/>. The context menus of the headless package and the skins ask it, so that one menu opens where an app has both.
    /// </remarks>
    /// <param name="node">The node the app's own menu is over.</param>
    /// <param name="at">Where the pointer is, in window coordinates. A key has no use for it.</param>
    /// <param name="by">What asks for a menu.</param>
    /// <returns><see langword="true"/> if the native menu is to open, unless it says it has nothing to show; otherwise, <see langword="false"/>.</returns>
    public static bool OpensNativeMenu(this Node node, Point at, PointerKind by) =>
        node.Store.FindWindow(node.Store.Check(node)) is { } window && window.OpensNativeMenu(node, at, by);
}

/// <summary>A node that draws the native menus of what it holds.</summary>
internal sealed class MenuDrawer(Node node, Owner home, Action<DrawnMenu> draw) : IFreeWatcher
{
    public Node Node => node;

    /// <summary>What ran as the node was made one, whose contexts a menu is drawn with.</summary>
    public Owner Home => home;

    public Action<DrawnMenu> Draw => draw;

    void IFreeWatcher.Freed(Node freed) => node.Store.Forget(this);
}

internal sealed partial class UiStore
{
    /// <summary>The nodes that draw native menus. A table of its own, since a window has one or two, and looked in only as a menu opens.</summary>
    Dictionary<int, MenuDrawer>? _menuDrawers;

    internal void SetMenuDrawer(Node node, Action<DrawnMenu> draw)
    {
        int id = Check(node);
        if ((Ui[id].Flags & UiFlags.Text) != 0)
        {
            throw new ArgumentException("Iodine: Text can't draw menus: give DrawsMenus to a box around it.", nameof(node));
        }

        if (_menuDrawers is not null && _menuDrawers.TryGetValue(id, out var before))
        {
            Unwatch(before.Node, before);
        }

        var drawer = new MenuDrawer(node, Graph.CurrentOwnerHandle, draw);
        (_menuDrawers ??= [])[id] = drawer;
        Watch(node, drawer);
    }

    internal void Forget(MenuDrawer drawer) => _menuDrawers!.Remove(drawer.Node.Id);

    /// <summary>The innermost node at or around one that draws its native menu, or null.</summary>
    internal MenuDrawer? MenuDrawerAround(int id)
    {
        for (; id != 0 && _menuDrawers is { Count: > 0 } drawers; id = Tree.Parent(id))
        {
            if (drawers.TryGetValue(id, out var drawer))
            {
                return drawer;
            }
        }

        return null;
    }

    /// <summary>Where a node's drawn menu goes: in the surface of the popup around the node, if that is inside the one that draws, or else in that one.</summary>
    internal Node PlaceForMenu(int id, Node drawer)
    {
        for (; id != 0 && id != drawer.Id; id = Tree.Parent(id))
        {
            if (_popups is not null && _popups.TryGetValue(id, out var held) && held.Host.IsAlive && held.Popup.SurfaceNode is { IsAlive: true } surface)
            {
                return surface;
            }
        }

        return drawer;
    }

    /// <summary>The popup whose portal a node is, or null.</summary>
    internal Popup? PopupOf(Node portal) =>
        portal.IsAlive && _popups is not null && _popups.TryGetValue(portal.Id, out var held) && held.Host == portal ? held.Popup : null;
}

public sealed partial class SignalWindow
{
    /// <summary>Has the app draw a menu that the host doesn't show, if something around its node does. Returns whether it opened.</summary>
    bool DrawMenu(SystemMenu menu, Point at, PointerKind by)
    {
        var n = new Node(_store, (int)menu.Node, (int)(menu.Node >> 32));
        if (_store.MenuDrawerAround(n.Id) is not { } drawer || IsKeptBack(n.Id))
        {
            return false;
        }

        var items = new NativeMenuItems(menu.Items, n, (_store.MenuOf(n.Id)?.Target as IRowMenus)?.Opened);
        var drawn = new DrawnMenu(_store, items, _store.PlaceForMenu(n.Id, drawer.Node), at, by);
        _store.Graph.RunAs(drawer.Home, static a => a.drawn.Draw(a.drawer), (drawn, drawer));
        return drawn.HasOpened;
    }

    /// <summary>Whether a modal layer keeps a node from the person, as an open menu keeps the page that it is over: the key for menus opens no second one there.</summary>
    bool IsKeptBack(int id) =>
        _store.HasModals && _store.ModalLayer(_root.Id, ModalMode.BlockPointer, out var reach) is var layer and not 0
        && !_store.Within(id, layer) && !(reach.IsAlive && _store.Within(id, reach.Id)) && _store.OverModalAround(id) == 0;
}
