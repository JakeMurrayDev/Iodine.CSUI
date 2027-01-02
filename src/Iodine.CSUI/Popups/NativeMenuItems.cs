namespace Iodine.CSUI;

/// <summary>
/// Represents the items of a <see cref="NativeMenu"/> as a menu the app draws shows them, so that an app writes its items once for
/// the menu bar, the system's own menus and drawn ones.
/// </summary>
/// <remarks>
/// <para>The menus of the skins take a <see cref="NativeMenu"/> and make this themselves. For a menu drawn by the app, give it to a menu of
/// the headless package as its items: that menu makes them as it opens, runs the one chosen and opens submenus made over
/// <see cref="SubmenuAt"/>. What is left is a row for each item:</para>
/// <code>
/// var items = new NativeMenuItems(() =&gt; new NativeMenu("", NativeMenuItem.For("Copy", new CopyHash(commit)), …));
/// var menu = new ContextMenu&lt;NativeMenuItem&gt;(items);
/// menu.Popover(() =&gt; surface.For(() =&gt; items.Items, item =&gt; menu.Item(Row(items, item), item)))
/// </code>
/// <para>Lines that would be first, last or twice in a row are left out, and so are submenus with nothing in them. Of the standard items
/// (<see cref="NativeMenuItem.Standard"/>), a menu shows Quit, Minimize, Zoom and Full Screen; the others are macOS's own. A context menu
/// shows none, as a node's native menu doesn't.</para>
/// <para>What the items say of themselves, their labels, whether they are enabled and whether they are checked, is read as a signal while
/// the menu is open, and stays as it was while the menu closes. An index is a place among the items as last made.</para>
/// </remarks>
public sealed class NativeMenuItems : IKeyedCollection<NativeMenuItem>
{
    [Flags]
    enum Has : byte { Line = 1, Enabled = 2, IsOff = 4, Checked = 8, IsOn = 16 }

    struct State
    {
        public Has Has;
        public string? Label;
        public NativeMenuItems? Inner;
        public SystemMenuItem? Asked;
    }

    sealed class Made(NativeMenuItem[] items, State[] states)
    {
        public readonly NativeMenuItem[] Items = items;
        public readonly State[] States = states;
    }

    static readonly Made s_none = new([], []);

    readonly NativeMenu? _menu;
    readonly Func<NativeMenu?>? _make;
    readonly IReadOnlyList<SystemMenuItem>? _asked;
    readonly Node _node;
    readonly ItemInList? _item;
    readonly Signal<Made> _made = UI.Signal(s_none);
    Popup? _popup;
    Node _area;

    /// <summary>Initializes a new instance of the <see cref="NativeMenuItems"/> class.</summary>
    /// <param name="menu">The menu. Its title isn't shown.</param>
    /// <exception cref="ArgumentNullException"><paramref name="menu"/> is <see langword="null"/>.</exception>
    public NativeMenuItems(NativeMenu menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        _menu = menu;
    }

    /// <summary>Initializes a new instance of the <see cref="NativeMenuItems"/> class.</summary>
    /// <remarks>The menu is made each time it opens.</remarks>
    /// <param name="menu">Makes the menu as it opens, or gives <see langword="null"/> for none now.</param>
    /// <exception cref="ArgumentNullException"><paramref name="menu"/> is <see langword="null"/>.</exception>
    public NativeMenuItems(Func<NativeMenu?> menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        _make = menu;
    }

    /// <summary>
    /// The items of a node's native menu that the window was asked for, which is drawn: they are made already, and act on the node, or on the item of a
    /// list whose row it was.
    /// </summary>
    internal NativeMenuItems(IReadOnlyList<SystemMenuItem> asked, Node node, ItemInList? item) => (_asked, _node, _item) = (asked, node, item);

    /// <summary>Gets the items that show, without the lines between them.</summary>
    /// <remarks>Read in a binding, it follows the items.</remarks>
    /// <value>The items, in order: another list each time they are made, and none before the first.</value>
    public IReadOnlyList<NativeMenuItem> Items => _made.Value.Items;

    /// <inheritdoc />
    public int Count => _made.Value.Items.Length;

    /// <summary>
    /// Makes the items as their menu opens, which a menu of the headless package does itself. They stand for what they were until the
    /// next time.
    /// </summary>
    /// <param name="popup">The popup that shows them; for a submenu, the one of the menu it was opened from first.</param>
    /// <param name="area">The area of a context menu, which its actions go from unless what has focus is in it; the default node for none.</param>
    /// <returns><see langword="true"/> if there is anything to show; otherwise, <see langword="false"/>: keep the menu closed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="popup"/> is <see langword="null"/>.</exception>
    public bool Make(Popup popup, Node area = default)
    {
        ArgumentNullException.ThrowIfNull(popup);
        if (_asked is not null)
        {
            _popup = popup;
            _made.Value = MadeOf(_asked);
            return true;
        }

        NativeMenu? menu;
        using (UI.UntrackScope())
        {
            menu = _make is null ? _menu : _make();
        }

        int count = 0;
        if (menu is not null)
        {
            foreach (var item in menu.Items)
            {
                count += Shows(item, popup.AnchorsToPoint) ? 1 : 0;
            }
        }

        if (count == 0)
        {
            return false;
        }

        var items = new NativeMenuItem[count];
        var states = new State[count];
        int at = 0;
        bool line = false;
        foreach (var item in menu!.Items)
        {
            if (item.Kind == NativeMenuItem.ItemKind.Separator)
            {
                line = at > 0;
            }
            else if (Shows(item, popup.AnchorsToPoint))
            {
                items[at] = item;
                states[at++].Has = line ? Has.Line : 0;
                line = false;
            }
        }

        (_popup, _area) = (popup, area);
        _made.Value = new Made(items, states);
        return true;
    }

    static Made MadeOf(IReadOnlyList<SystemMenuItem> asked)
    {
        int count = 0;
        foreach (var item in asked)
        {
            count += item.Separator ? 0 : 1;
        }

        var items = new NativeMenuItem[count];
        var states = new State[count];
        int at = 0;
        bool line = false;
        foreach (var item in asked)
        {
            if (!item.Separator)
            {
                items[at] = (NativeMenuItem)item.Of!;
                states[at++] = new State { Asked = item, Has = line ? Has.Line : 0 };
            }

            line = item.Separator;
        }

        return new Made(items, states);
    }

    static bool Shows(NativeMenuItem item, bool atPoint)
    {
        if (item.Kind == NativeMenuItem.ItemKind.Role)
        {
            return !atPoint && StandardItems.Runs(item.Role);
        }

        if (item.Kind == NativeMenuItem.ItemKind.Separator)
        {
            return false;
        }

        if (item.Submenu is not { } submenu)
        {
            return true;
        }

        foreach (var inner in submenu.Items)
        {
            if (Shows(inner, atPoint))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public NativeMenuItem KeyAt(int index) => _made.Value.Items[index];

    /// <inheritdoc />
    public int IndexOf(NativeMenuItem key)
    {
        var items = _made.Value.Items;
        for (int i = 0; i < items.Length; i++)
        {
            if (ReferenceEquals(items[i], key))
            {
                return i;
            }
        }

        return -1;
    }

    /// <inheritdoc />
    /// <remarks>It is the item's label, as it is now (<see cref="NativeMenuItem.Label"/>).</remarks>
    public string? TextAt(int index)
    {
        var made = _made.Value;
        var item = made.Items[index];
        if (item.LabelOf is not { } label)
        {
            return item.Text;
        }

        bool open = IsOpen;
        ref var state = ref made.States[index];
        if (open || state.Label is null)
        {
            state.Label = label();
        }

        return state.Label;
    }

    /// <inheritdoc />
    /// <remarks>It is what the item says of itself (<see cref="NativeMenuItem.Enabled"/>), or else whether its action would find no
    /// handler.</remarks>
    public bool IsDisabled(int index)
    {
        var made = _made.Value;
        var item = made.Items[index];
        if (item.EnabledWhen is null && item.Kind is not (NativeMenuItem.ItemKind.Action or NativeMenuItem.ItemKind.Press))
        {
            return false;
        }

        bool open = IsOpen;
        ref var state = ref made.States[index];
        if (open || (state.Has & Has.Enabled) == 0)
        {
            var from = Source;
            state.Has = state.Has & ~Has.IsOff | Has.Enabled | (item.EnabledIn(WindowOf(from), from, Focused) ? 0 : Has.IsOff);
        }

        return (state.Has & Has.IsOff) != 0;
    }

    /// <summary>Returns a value indicating whether an item is one that is checked or not (<see cref="NativeMenuItem.Checked"/>).</summary>
    /// <param name="index">The item's index.</param>
    /// <returns><see langword="true"/> if the item can have a check mark; otherwise, <see langword="false"/>.</returns>
    public bool IsCheckable(int index) => _made.Value.Items[index].CheckedWhen is not null;

    /// <summary>Returns a value indicating whether an item has its check mark.</summary>
    /// <param name="index">The item's index.</param>
    /// <returns><see langword="true"/> if the item is checked; otherwise, <see langword="false"/>.</returns>
    public bool IsChecked(int index)
    {
        var made = _made.Value;
        if (made.Items[index].CheckedWhen is not { } when)
        {
            return false;
        }

        bool open = IsOpen;
        ref var state = ref made.States[index];
        if (open || (state.Has & Has.Checked) == 0)
        {
            state.Has = state.Has & ~Has.IsOn | Has.Checked | (when() ? Has.IsOn : 0);
        }

        return (state.Has & Has.IsOn) != 0;
    }

    /// <summary>Returns a value indicating whether an item deletes something or can't be undone (<see cref="NativeMenuItem.Destructive"/>).</summary>
    /// <param name="index">The item's index.</param>
    /// <returns><see langword="true"/> if the item is marked as destructive; otherwise, <see langword="false"/>.</returns>
    public bool IsDestructive(int index) => _made.Value.Items[index].IsDestructive;

    /// <summary>Returns a value indicating whether a line comes before an item, which starts another group.</summary>
    /// <param name="index">The item's index.</param>
    /// <returns><see langword="true"/> if a line comes before the item; otherwise, <see langword="false"/>.</returns>
    public bool HasLineBefore(int index) => (_made.Value.States[index].Has & Has.Line) != 0;

    /// <summary>
    /// Returns the keys that do what an item does: those it was given (<see cref="NativeMenuItem.Shortcut"/>), those it presses, or those
    /// the window's keymap has for its action.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The keystrokes, pressed one after another, or <see langword="null"/> for none.</returns>
    /// <remarks>It is read as a signal, as <see cref="NodeExtensions.BindingFor"/> is.</remarks>
    public IReadOnlyList<Keystroke>? KeysAt(int index)
    {
        var item = _made.Value.Items[index];
        return item.ActionValue is { } action && item.ShortcutKeys is null ? (Source is { IsAlive: true } from ? from.BindingFor(action) : Keymap.Default.BindingFor(action))?.Keystrokes : item.OwnKeys;
    }

    /// <summary>Returns the items of the submenu an item opens, to give to the menu that shows them.</summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The submenu's items, made as it opens, or <see langword="null"/> for an item that opens none.</returns>
    public NativeMenuItems? SubmenuAt(int index)
    {
        var made = _made.Value;
        var item = made.Items[index];
        ref var state = ref made.States[index];
        if (state.Asked is { } asked)
        {
            return state.Inner ??= asked.Items is { } inner ? new(inner, _node, _item) : null;
        }

        return state.Inner ??= item.MakeSubmenu is { } make ? new(make) : item.Submenu is { } submenu ? new(submenu) : null;
    }

    /// <summary>
    /// Does what an item does, while its menu is still open: dispatches its action from what the menu is about
    /// (<see cref="Popup.ActionSource"/>), runs its function, or gives focus back and presses its keys there.
    /// </summary>
    /// <param name="index">The item's index.</param>
    /// <returns><see langword="true"/> if something took it; otherwise, <see langword="false"/>, as for an item that is disabled, or for a
    /// menu about an item of a list that has gone from the list since.</returns>
    public bool Run(int index)
    {
        using var untracked = UI.UntrackScope();
        if (IsDisabled(index))
        {
            return false;
        }

        var item = _made.Value.Items[index];
        var from = Source;
        if (!from.IsAlive)
        {
            return false;
        }

        var window = WindowOf(from);
        if (item.Kind == NativeMenuItem.ItemKind.Role)
        {
            return StandardItems.Run(item.Role, window?.Host as PlatformWindow);
        }

        if (item.Kind == NativeMenuItem.ItemKind.Press)
        {
            Focused.Focus();
        }

        if (_made.Value.States[index].Asked is { Run: { } run })
        {
            run();
            return true;
        }

        return item.Invoke(window, from);
    }

    bool IsOpen => _popup!.Open;

    /// <summary>What the menu is about, now.</summary>
    Node Source => _asked is null ? _popup!.ActionSource(_area) : _item is null ? _node : _item.Now;

    /// <summary>What the keys of an item are pressed in: what had focus, wherever that is, as it is for a native menu.</summary>
    Node Focused => _popup!.AnchorsToPoint && _popup.FocusBefore is { IsAlive: true } focused ? focused : Source;

    static SignalWindow? WindowOf(Node node) => node.IsAlive ? node.Store.WindowOf(node.Id) : null;
}
