using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A bar of menus, as at the top of an app's window: File, Edit, View.
/// <code>
/// var bar = new Menubar();
/// var file = new Menu&lt;string&gt;(fileItems) { Bar = bar };
/// var edit = new Menu&lt;string&gt;(editItems) { Bar = bar };
/// bar.Root(Div().FlexRow().Children(
///     file.Trigger(Div().Child(Text("File"))), file.Popover(() =&gt; FileMenu(file)),
///     edit.Trigger(Div().Child(Text("Edit"))), edit.Popover(() =&gt; EditMenu(edit))));
/// </code>
/// </summary>
/// <remarks>
/// <para>It is one Tab stop; the arrow keys along it move between its triggers, and the arrow toward its menus opens
/// one (Up opens it on its last item). While one of its menus is open, the pointer moving onto another trigger opens
/// that menu instead, at once, and so does the keyboard: the arrows along the bar that a menu's items don't use go on to
/// the next menu.</para>
/// <para>Make each menu with <see cref="Menu.Bar"/> set to it, and give the bar's node to <see cref="Root"/>.</para>
/// </remarks>
public sealed class Menubar
{
    readonly Composite _list = new() { HomeAndEnd = true };
    readonly List<Menu> _menus = new();
    Orientation _orientation = Iodine.CSUI.Orientation.Horizontal;
    Node _root;
    readonly FocusMemory _before = new();
    bool _switches, _nothing;

    /// <summary>Initializes a new instance of the <see cref="Menubar"/> class.</summary>
    /// <remarks>Make it where its triggers are made, so it reads the <see cref="UI.ReadingDirection"/> there.</remarks>
    public Menubar() => _list.Orientation = Iodine.CSUI.Orientation.Horizontal;

    /// <summary>Gets or initializes which way the bar runs.</summary>
    /// <value>
    /// The orientation: horizontal, with its menus opening below it, or vertical, with them opening beside it. The
    /// default is <see cref="Iodine.CSUI.Orientation.Horizontal"/>.
    /// </value>
    public Orientation Orientation
    {
        get => _orientation;
        init
        {
            _orientation = value;
            _list.Orientation = value;
        }
    }

    /// <summary>Gets or initializes a value indicating whether the arrow keys go from the last trigger to the first and back.</summary>
    /// <value><see langword="true"/> if they go round; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    public bool Loop { get => _list.Loop; init => _list.Loop = value; }

    /// <summary>Gets or initializes which way the layout reads, for the arrow keys.</summary>
    /// <value>The reading direction. The default is <see cref="UI.ReadingDirection"/> where the bar is made.</value>
    public TextDirection Direction { get => _list.Direction; init => _list.Direction = value; }

    /// <summary>Gets or initializes a value indicating whether the bar's open menu holds the window, however it was opened.</summary>
    /// <value><see langword="true"/> if it holds the window; otherwise, <see langword="false"/>. The default is <see langword="true"/>.</value>
    /// <remarks>While it holds the window, the pointer reaches nothing but the menu and the bar, and a press elsewhere only closes it.</remarks>
    public bool Modal { get; init; } = true;

    /// <summary>Gets or initializes a function, read as a signal, that says whether the whole bar is disabled.</summary>
    /// <value>A function returning <see langword="true"/> while the bar is disabled, or <see langword="null"/> if it never is.</value>
    /// <remarks>None of a disabled bar's menus open.</remarks>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Gets a value indicating whether one of the bar's menus is open.</summary>
    /// <value><see langword="true"/> if one is open; otherwise, <see langword="false"/>.</value>
    /// <remarks>It is read as a signal: a binding that reads it runs again when it changes.</remarks>
    public bool HasOpenMenu
    {
        get
        {
            foreach (var m in _menus)
            {
                if (m.Open)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Makes a node the bar: a menubar to assistive technology, holding the menus' triggers.</summary>
    /// <param name="node">The bar.</param>
    /// <returns>The node.</returns>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.MenuBar).AccessOrientation(_orientation);
        node.OnWindowFocus(Focused);
        return _list.Root(node);
    }

    internal Node RootNode => _root;

    /// <summary>Whether a node is in the bar or in one of its menus.</summary>
    internal bool Holds(Node node)
    {
        if (_root.IsAlive && _root.Contains(node))
        {
            return true;
        }

        foreach (var m in _menus)
        {
            if (m.Holds(node))
            {
                return true;
            }
        }

        return false;
    }

    internal bool IsDisabled
    {
        get
        {
            using (UntrackScope())
            {
                return Disabled is { } d && d();
            }
        }
    }

    internal bool IsDisabledTracked => Disabled is { } d && d();

    internal void Add(Menu menu, Node trigger, Func<bool>? disabled)
    {
        _menus.Add(menu);
        _list.Item(trigger, disabled);
        OnCleanup(() => _menus.Remove(menu));
    }

    /// <summary>What had focus before the bar and its menus took it, which the menus act on as a native bar's do; the default node if nothing had.</summary>
    internal Node FocusBefore => _before.Node;

    void NoteFocus(Node now)
    {
        if (_switches)
        {
            return;
        }

        if (now.IsAlive && !Holds(now))
        {
            _before.Note(now);
        }
        else if ((_nothing || !now.IsAlive) && OpenMenu() is null)
        {
            _before.Clear();
        }

        _nothing = !now.IsAlive;
    }

    Menu? OpenMenu()
    {
        foreach (var m in _menus)
        {
            if (m.IsOpenNow)
            {
                return m;
            }
        }

        return null;
    }

    Menu? MenuOf(Node trigger)
    {
        foreach (var m in _menus)
        {
            if (m.TriggerNode == trigger)
            {
                return m;
            }
        }

        return null;
    }

    internal bool Switching(Menu to)
    {
        _switches = true;
        try
        {
            foreach (var m in _menus)
            {
                if (m != to && m.IsOpenNow && !m.CloseFor(ChangeReason.SiblingOpen))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            _switches = false;
        }
    }

    void SwitchTo(Menu m, ChangeReason reason, PointerKind pointer)
    {
        if (!Switching(m))
        {
            return;
        }

        _list.MakeTabStop(m.TriggerNode);
        m.OpenFor(reason, pointer);
    }

    internal bool IsMainKey(Key key, out bool forward)
    {
        forward = _list.IsForward(key);
        return forward || _list.IsBackward(key);
    }

    internal bool Relay(Menu from, bool forward)
    {
        var order = _list.Ordered();
        int i = order.IndexOf(from.TriggerNode), n = order.Count;
        if (i < 0)
        {
            return false;
        }

        for (int step = 1; step < n; step++)
        {
            int j = forward ? i + step : i - step;
            if (!Loop && (j < 0 || j >= n))
            {
                return true;
            }

            j = ((j % n) + n) % n;
            var node = order[j];
            if (!node.CanFocus || MenuOf(node) is not { } m)
            {
                continue;
            }

            SwitchTo(m, ChangeReason.ListNavigation, PointerKind.Keyboard);
            return true;
        }
        return true;
    }

    internal void PointerMoved(Menu menu, in WindowPointerEvent e)
    {
        var trigger = menu.TriggerNode;
        if (!Pointers.Hovers(e.Pointer) || menu.IsOpenNow || !trigger.IsAlive || !e.Target.IsAlive || !trigger.Contains(e.Target))
        {
            return;
        }

        if (OpenMenu() is null || IsDisabled || trigger.IsDisabled || !Switching(menu))
        {
            return;
        }
        _list.MakeTabStop(trigger);
        trigger.Focus();
        menu.OpenFor(ChangeReason.TriggerHover, e.Pointer);
    }

    void Focused(Node to)
    {
        NoteFocus(to);
        if (!to.IsAlive || OpenMenu() is not { } open)
        {
            return;
        }

        if (MenuOf(to) is not { } m || m == open || !to.IsFocusVisible() || to.IsDisabled)
        {
            return;
        }

        SwitchTo(m, ChangeReason.TriggerFocus, PointerKind.Keyboard);
    }
}
