namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>The nodes under a place the system asks about, outermost first: kept apart from the path of the pointer's own events.</summary>
    readonly List<(int Id, int Gen)> _asked = [];

    Bounds WholeWindow => new(0, 0, _lastViewport.Width, _lastViewport.Height);

    /// <summary>What the system was last told of its pointer.</summary>
    PointerLook _look;

    PointerLook IWindowContent.PointerAt(Point at) => PointerAt(at);

    /// <summary>Back is Escape on a phone: it closes the menu or the dialog in front, and then leaves the page (<see cref="PlatformConventions.EscapeGoesBack"/>).</summary>
    bool IWindowContent.GoBack() => Dispatch(new KeyDownEvent(Key.Escape));

    PointerLook PointerAt(Point at) => _look = LookAt(at);

    PointerLook LookAt(Point at)
    {
        if (_disposed)
        {
            return default;
        }

        if (_dndActive)
        {
            return new PointerLook(long.MaxValue, WholeWindow, CursorStyle.Grabbing, PointerEffect.None, 0, 0);
        }

        PointerLook look = default;
        if (HeldNode is { IsAlive: true } held)
        {
            var tree = _store.Tree;
            for (int id = held.Id; id != 0 && look.Node == 0; id = id == _root.Id ? 0 : tree.Parent(id))
            {
                look = LookOf(_store.NodeOf(id));
            }

            return look.Effect != PointerEffect.None || look.Node == 0 ? look : look with { Region = WholeWindow };
        }

        HitTest(at, _asked);
        for (int i = _asked.Count - 1; i >= 0 && look.Node == 0; i--)
        {
            if (At(_asked, i) is { IsAlive: true } n)
            {
                look = LookOf(n);
            }
        }

        return look;
    }

    /// <summary>What a node itself asks of the system's pointer, or the default if it asks nothing.</summary>
    PointerLook LookOf(Node n)
    {
        var effect = _store.HasPointerEffect && !_store.IsDisabled(n.Id) ? _store.PointerEffectOf(n.Id) : PointerEffect.None;
        var cursor = CursorOf(n.Id);
        if (effect == PointerEffect.None && cursor == CursorStyle.Auto)
        {
            return default;
        }

        Seen(n, out var region, out float radius);
        float line = cursor == CursorStyle.Text ? _store.ResolveTextStyle(n.Id).LineBoxHeight : 0;
        return new PointerLook(KeyOf(n), region, cursor, effect, radius, line);
    }

    /// <summary>What of a node is in sight, and how round its corners are; <see langword="false"/> if nothing is.</summary>
    bool Seen(Node n, out Bounds region, out float radius)
    {
        var place = _store.PlaceOf(n.Id);
        region = place.Drawn.Intersect(place.Clip);
        var corners = _store.Tree.StyleOf(n.Id).CornerRadii;
        radius = MathF.Max(MathF.Max(corners.TopLeft, corners.TopRight), MathF.Max(corners.BottomLeft, corners.BottomRight));
        radius = MathF.Min(radius, MathF.Min(region.Width, region.Height) / 2);
        return region.Width > 0 && region.Height > 0;
    }

    /// <summary>A node as a number: its place in the store and which of the nodes that had it, one after another, it is.</summary>
    static long KeyOf(Node n) => ((long)n.Gen << 32) | (uint)n.Id;

    /// <summary>Runs what the system calls for as an event's handlers run: in one batch, with an error going to the boundary around the node it came from.</summary>
    TResult Answer<TState, TResult>(TState state, Func<SignalWindow, TState, TResult> answer, TResult otherwise)
    {
        if (_disposed)
        {
            return otherwise;
        }

        using var _ = Reactive.BatchScope();
        _handlerNode = default;
        try { return answer(this, state); }
        catch (Exception error)
        {
            if (!Routed(error))
            {
                throw;
            }

            return otherwise;
        }
    }

    /// <summary>Whether the system picks a node up, rather than the window: what can leave the app, where the system has such drags from the start.</summary>
    bool SystemDrags(int id) => _windowHost is { TakesHolds: true } && _store.DragSourceOf(id)?.Out != null;

    /// <summary>Whether holding a node still is the system's to act on, so that nothing around the node may.</summary>
    bool SystemHolds(int id) => SystemDrags(id) || _windowHost is { TakesHolds: true } && _store.MenuOf(id) != null;

    /// <summary>The press nearest a place the system asks about, or null if nothing presses.</summary>
    PointerPress? PressNear(Point at)
    {
        PointerPress? nearest = null;
        float least = float.MaxValue;
        foreach (var p in Presses)
        {
            if (p is { IsDown: true } && (p.At - at) is var by && by.X * by.X + by.Y * by.Y is var far && far < least)
            {
                (nearest, least) = (p, far);
            }
        }

        return nearest;
    }

    SystemDragItem? IWindowContent.DragAt(Point at) => Answer(at, static (w, at) => w.DragAt(at), null);

    SystemDragItem? DragAt(Point at)
    {
        var press = PressNear(at);
        if (_dndActive || press is not null && (press.Dragging || press.Contest.Owner.Kind != DragKind.None))
        {
            return null;
        }

        bool touch = press?.Touches ?? true;
        HitTest(at, _asked);
        for (int i = _asked.Count - 1; i >= 0; i--)
        {
            var n = At(_asked, i);
            if (!n.IsAlive || _store.IsDisabled(n.Id))
            {
                continue;
            }

            if (_store.DragSourceOf(n.Id) is { } source)
            {
                return source.Out is null || touch && _store.LongPressHandler(n.Id) != null ? null : Lift(n, source);
            }

            if ((_store.Ui[n.Id].Flags & (UiFlags.Editor | UiFlags.Selectable)) != 0
                || (touch ? _store.LongPressHandler(n.Id) != null : _store.PanHandlerOf(n.Id) != null))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>What a node gives the system's drag, its payload made as if inside the code that made it draggable.</summary>
    SystemDragItem? Lift(Node n, DragSource source)
    {
        if (!Seen(n, out var region, out float radius))
        {
            return null;
        }

        _handlerNode = n;
        var made = new Lifted();
        _store.Graph.RunAs(source.Home, static a =>
        {
            a.made.Payload = a.source.Payload();
            a.made.Data = a.source.Out!(a.made.Payload);
        }, (source, made));
        return made is { Payload: { } payload, Data: { } data } ? new SystemDragItem(KeyOf(n), source.Type, payload, data, region, radius) : null;
    }

    sealed class Lifted
    {
        public object? Payload;
        public DragData? Data;
    }

    bool IWindowContent.DragOver(Point at, IReadOnlyList<SystemDragItem> own, bool files, bool texts) =>
        Answer((at, own, files, texts), static (w, s) => w.DragOver(s.at, s.own, s.files, s.texts), false);

    bool DragOver(Point at, IReadOnlyList<SystemDragItem> own, bool files, bool texts)
    {
        HitTestPastBars(at, _asked);
        Node target = default;
        for (int i = _asked.Count - 1; i >= 0 && !target.IsAlive; i--)
        {
            var n = At(_asked, i);
            if (n.IsAlive && !_store.IsDisabled(n.Id) && _store.DropTargetOf(n.Id) is { } takes && Takes(takes, own, files, texts))
            {
                target = n;
            }
        }

        SetDropTarget(target);
        return target.IsAlive;
    }

    static bool Takes(DropTarget target, IReadOnlyList<SystemDragItem> own, bool files, bool texts)
    {
        for (int i = 0; i < own.Count; i++)
        {
            var item = own[i];
            if (target.Find(item.Type, item.Payload) != null)
            {
                return true;
            }

            texts |= item.Data.PlainText != null;
            files |= item.Data.FilePaths != null || item.Data.PromisedFile != null;
        }

        return files && target.Takes(TypeKey<DroppedFile>.Id) || texts && target.Takes(TypeKey<DroppedText>.Id);
    }

    void IWindowContent.DragLeft()
    {
        if (!_dndActive && !_disposed)
        {
            using var _ = Reactive.BatchScope();
            SetDropTarget(default);
        }
    }

    bool IWindowContent.DropOwn(Point at, SystemDragItem item) => Answer((at, item), static (w, s) => w.DropOwn(s.at, s.item), true);

    bool DropOwn(Point at, SystemDragItem item)
    {
        HitTestPastBars(at, _asked);
        for (int i = _asked.Count - 1; i >= 0; i--)
        {
            var n = At(_asked, i);
            if (n.IsAlive && !_store.IsDisabled(n.Id) && _store.DropTargetOf(n.Id)?.Find(item.Type, item.Payload) is { } drop)
            {
                _handlerNode = n;
                drop(item.Payload, at);
                return true;
            }
        }

        return false;
    }

    Action<string>? IWindowContent.TakerAt(Point at, bool file)
    {
        if (_disposed)
        {
            return null;
        }

        int type = file ? TypeKey<DroppedFile>.Id : TypeKey<DroppedText>.Id;
        HitTestPastBars(at, _asked);
        List<Node>? takers = null;
        for (int i = _asked.Count - 1; i >= 0; i--)
        {
            var n = At(_asked, i);
            if (n.IsAlive && !_store.IsDisabled(n.Id) && _store.DropTargetOf(n.Id)?.Takes(type) == true)
            {
                (takers ??= []).Add(n);
            }
        }

        return takers is null ? null
            : came => Answer((takers, at, type, payload: file ? new DroppedFile(came) : (object)new DroppedText(came)),
                static (w, s) => w.Deliver(s.takers, s.at, s.type, s.payload), true);
    }

    /// <summary>Gives what arrived to the innermost of the nodes it was dropped on that still takes it.</summary>
    bool Deliver(List<Node> takers, Point at, int type, object payload)
    {
        foreach (var n in takers)
        {
            if (n.IsAlive && !_store.IsDisabled(n.Id) && _store.DropTargetOf(n.Id)?.Find(type, payload) is { } drop)
            {
                _handlerNode = n;
                drop(payload, at);
                return true;
            }
        }

        return false;
    }

    SystemMenu? IWindowContent.MenuAt(Point at) => Answer(at, static (w, at) =>
    {
        var press = w.PressNear(at);
        return press is not null && (press.Dragging || press.Contest.Owner.Kind != DragKind.None) ? null : w.MenuAt(at, press?.Touches ?? true);
    }, null);

    SystemMenu? MenuAt(Point at, bool touch) => HolderAt(at, touch) is { IsAlive: true } n ? MenuOf(n, _store.MenuOf(n.Id)!) : null;

    /// <summary>
    /// The innermost node at a place that says what is to happen there, if that is to open its menu: for a finger, which holds, a node with a
    /// long press or a drag of its own does. For a mouse's button only one that hears both does, as a menu the app draws.
    /// </summary>
    Node HolderAt(Point at, bool touch)
    {
        if (_dndActive)
        {
            return default;
        }

        HitTest(at, _asked);
        for (int i = _asked.Count - 1; i >= 0; i--)
        {
            var n = At(_asked, i);
            if (!n.IsAlive || _store.IsDisabled(n.Id))
            {
                continue;
            }

            bool holds = _store.LongPressHandler(n.Id) != null;
            if (_store.MenuOf(n.Id) is not null)
            {
                return holds && touch ? default : n;
            }

            holds &= touch || _store.MouseDownHandler(n.Id) != null;
            if (holds || (_store.Ui[n.Id].Flags & (UiFlags.Editor | UiFlags.Selectable)) != 0 || touch && _store.DragSourceOf(n.Id) is { Out: null })
            {
                return default;
            }
        }

        return default;
    }

    /// <summary>A node's menu with the state of its items now, or null if it has nothing to show.</summary>
    SystemMenu? MenuOf(Node n, Func<NativeMenu?> make)
    {
        _handlerNode = n;
        if (!Seen(n, out var region, out float radius) || make() is not { } menu)
        {
            return null;
        }

        var items = ItemsOf(menu, n);
        return items.Count == 0 ? null : new SystemMenu(KeyOf(n), region, radius, menu.Title, items);
    }

    /// <summary>A menu's items as the system shows them: with no line first, last or twice in a row, and none of the menu bar's own.</summary>
    List<SystemMenuItem> ItemsOf(NativeMenu menu, Node n)
    {
        var items = new List<SystemMenuItem>();
        var owner = (_store.MenuOf(n.Id)?.Target as IRowMenus)?.Opened;
        bool line = false;
        foreach (var item in menu.Items)
        {
            if (item.Kind == NativeMenuItem.ItemKind.Role)
            {
                continue;
            }

            if (item.Kind == NativeMenuItem.ItemKind.Separator)
            {
                line = items.Count > 0;
                continue;
            }

            List<SystemMenuItem>? inner = null;
            if (item.Kind == NativeMenuItem.ItemKind.Submenu)
            {
                inner = item.SubmenuNow() is { } submenu ? ItemsOf(submenu, n) : [];
                if (inner.Count == 0)
                {
                    continue;
                }
            }

            if (line)
            {
                items.Add(new SystemMenuItem { Separator = true });
                line = false;
            }

            var (enabled, on, label) = item.StateIn(this, n);
            items.Add(new SystemMenuItem
            {
                Of = item,
                Label = label,
                Symbol = item.SymbolName,
                Enabled = enabled,
                Checked = on,
                Destructive = item.IsDestructive,
                Items = inner,
                Run = inner is null ? () => Answer((item, n, owner), static (w, s) => w.Choose(s.item, s.owner is null ? s.n : s.owner.Now), false) : null,
            });
        }

        return items;
    }

    /// <summary>
    /// Does what an item of a node's menu does, unless the node went while the menu was open: it would be done to another. The menu
    /// of a list's row is its item's (<see cref="ItemInList"/>), which may have got another row.
    /// </summary>
    bool Choose(NativeMenuItem item, Node n)
    {
        _handlerNode = n;
        return n.IsAlive && item.Invoke(this, n);
    }

    bool IWindowContent.PlaceOf(long node, out Bounds region, out float radius)
    {
        var n = new Node(_store, (int)node, (int)(node >> 32));
        if (!_disposed && n.IsAlive)
        {
            return Seen(n, out region, out radius);
        }

        (region, radius) = (default, 0);
        return false;
    }

    void IWindowContent.PressTaken() => Answer(true, static (w, _) => w.PressTaken(), true);

    bool PressTaken()
    {
        if (PressOf(0) is { IsDown: true } mouse)
        {
            AbandonPress(mouse, mouse.At, Modifiers.None);
        }

        return true;
    }

    /// <summary>
    /// A right click where a node has a native menu: has the host show it, unless the system asks for menus itself. A press that closes a drawn menu finds
    /// no node, as that one's layer goes only once the press was handled.
    /// </summary>
    bool ShowMenuAt(Point at, PointerKind by) =>
        _windowHost is { TakesHolds: false } host && MenuAt(at, PlatformConventions.Current.Touches(by)) is { } menu && Show(host, menu, at, by);

    /// <summary>The key for menus went down: shows the one of the focused node, or of the nearest around it that has one, below it.</summary>
    bool ShowMenuOfFocused() => _windowHost is { } host && HolderAroundFocused() is { IsAlive: true } n && MenuOf(n, _store.MenuOf(n.Id)!) is { } menu
        && Show(host, menu, new Point(menu.Region.X, menu.Region.Y + menu.Region.Height), PointerKind.Keyboard);

    Node HolderAroundFocused()
    {
        for (int id = Focused.IsAlive ? Focused.Id : 0; id != 0; id = id == _root.Id ? 0 : _store.Tree.Parent(id))
        {
            if (_store.MenuOf(id) is not null && !_store.IsDisabled(id))
            {
                return _store.NodeOf(id);
            }
        }

        return default;
    }

    /// <summary>Whether what is being handled is to open a native menu of something in a node: the system's, or one that is drawn.</summary>
    internal bool OpensNativeMenu(Node around, Point at, PointerKind by)
    {
        if (_windowHost is not { } host)
        {
            return false;
        }

        bool key = by == PointerKind.Keyboard;
        var n = key ? MenuForKeyIn(around) : MenuForPressIn(around, at, PlatformConventions.Current.Touches(by));
        return n.IsAlive && (host.ShowsMenus || (host.TakesHolds ? !key : _store.MenuDrawerAround(n.Id) is not null));
    }

    Node MenuForKeyIn(Node around)
    {
        for (var n = Focused; n.IsAlive; n = n.Parent)
        {
            if (_store.RowMenusOf(n) is { TakesMenuKey: true })
            {
                return _store.Within(n.Id, around.Id) ? n : default;
            }

            if (_store.MenuOf(n.Id) is not null && !_store.IsDisabled(n.Id))
            {
                return n != around && _store.Within(n.Id, around.Id) ? n : default;
            }
        }

        return default;
    }

    Node MenuForPressIn(Node around, Point at, bool touch)
    {
        for (var n = PressTarget; n.IsAlive; n = n.Parent)
        {
            _store.RowMenusOf(n)?.HoldPressed();
        }

        return _store.HasNodeMenu && HolderAt(at, touch) is { IsAlive: true } holder && holder != around && _store.Within(holder.Id, around.Id) ? holder : default;
    }

    /// <summary>Opens a node's menu: the host's own, or one that is drawn in the window where the host has none and doesn't ask for them itself.</summary>
    bool Show(IWindowHost host, SystemMenu menu, Point at, PointerKind by)
    {
        if (!host.ShowMenu(menu, at) && (host.TakesHolds || !DrawMenu(menu, at, by)))
        {
            return false;
        }

        return PressTaken();
    }
}
