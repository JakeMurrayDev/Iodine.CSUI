using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// A bar of menus, as at the top of an app's window: File, Edit, View. It is one Tab stop; the arrow keys along it move
/// between its triggers, and the arrow toward its menus opens one (Up opens it on its last item). While one of its
/// menus is open the pointer moving onto another trigger opens that menu instead, at once, and so does the keyboard:
/// the arrows along the bar its items don't use go on to the next menu. Make each menu with <see cref="Menu.Bar"/> set
/// to it and give the bar's node to <see cref="Root"/>.
/// <code>
/// var bar = new Menubar();
/// var file = new Menu { Bar = bar };
/// var edit = new Menu { Bar = bar };
/// bar.Root(Div().FlexRow().Children(
///     file.Trigger(Div().Child(Text("File"))), file.Portal(() => FileMenu(file)),
///     edit.Trigger(Div().Child(Text("Edit"))), edit.Portal(() => EditMenu(edit))));
/// </code>
/// </summary>
public sealed class Menubar
{
    readonly Composite _list = new() { HomeAndEnd = true };
    readonly List<Menu> _menus = new();
    Orientation _orientation = Iodine.CSUI.Orientation.Horizontal;
    Node _root;

    /// <summary>Make a bar. Build it where its triggers are built, so it reads the <see cref="UI.ReadingDirection"/> there.</summary>
    public Menubar() => _list.Orientation = Iodine.CSUI.Orientation.Horizontal;

    /// <summary>Which way the bar runs: horizontal (the default; its menus open below) or vertical (they open beside it).</summary>
    public Orientation Orientation
    {
        get => _orientation;
        init
        {
            _orientation = value;
            _list.Orientation = value;
        }
    }

    /// <summary>Whether the arrow keys go from the last trigger to the first and back. On by default.</summary>
    public bool Loop { get => _list.Loop; init => _list.Loop = value; }

    /// <summary>Which way the layout reads; read from <see cref="UI.ReadingDirection"/> where the bar is made.</summary>
    public TextDirection Direction { get => _list.Direction; init => _list.Direction = value; }

    /// <summary>
    /// Whether its open menu holds the window, however it was opened: the pointer reaches nothing but the menu and the
    /// bar, and a press elsewhere only closes it. On by default.
    /// </summary>
    public bool Modal { get; init; } = true;

    /// <summary>Whether the whole bar is disabled: none of its menus open. Read as a signal.</summary>
    public Func<bool>? Disabled { get; init; }

    /// <summary>Whether one of its menus is open. Read as a signal.</summary>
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

    /// <summary>Make <paramref name="node"/> the bar: a menubar to assistive technology, holding the menus' triggers.</summary>
    public Node Root(Node node)
    {
        _root = node;
        node.Role(Role.MenuBar).AccessOrientation(_orientation);
        node.OnWindowFocus(Focused);
        return _list.Root(node);
    }

    internal Node RootNode => _root;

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

    // One of its menus is about to open: the open one closes first, giving way to it. If it refuses, neither changes,
    // so the bar never has two open.
    internal bool Switching(Menu to)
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

    // An arrow along the bar pressed in an open menu: the next menu along (or the one before) opens in its place, on
    // its first item.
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

    // While one of its menus is open, the pointer moving onto another trigger opens that one in its place, focus on
    // its trigger.
    internal void PointerMoved(Menu menu, in WindowPointerEvent e)
    {
        var trigger = menu.TriggerNode;
        if (e.Pointer == PointerKind.Touch || menu.IsOpenNow || !trigger.IsAlive || !e.Target.IsAlive || !trigger.Contains(e.Target))
        {
            return;
        }

        if (OpenMenu() is null || IsDisabled || trigger.IsDisabled || !Switching(menu))
        {
            return;
        }
        // The open one has given way (focus moving first would close it as focus leaving, past its say).
        _list.MakeTabStop(trigger);
        trigger.Focus();
        menu.OpenFor(ChangeReason.TriggerHover, e.Pointer);
    }

    // While one of its menus is open, the keyboard moving focus to another trigger opens that one in its place.
    void Focused(Node to)
    {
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
