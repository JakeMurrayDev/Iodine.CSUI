using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

public sealed partial class Popup
{
    /// <summary>
    /// Handles a press on trigger <paramref name="t"/>: opens the popup on it, moves it there from another trigger,
    /// closes it, or keeps one the pointer just opened open (<see cref="PatientClick"/>).
    /// </summary>
    /// <param name="t">The trigger pressed.</param>
    /// <param name="click">The press.</param>
    public void Press(PopupTrigger t, in ClickEvent click)
    {
        if (t.IsDisabled)
        {
            return;
        }

        var d = ChangeDetails.From(click, ChangeReason.TriggerPress, t.Node);
        bool open = OpenNow;
        _openTimer.Stop();
        _pending = null;
        if (!open || ActiveNow != t)
        {
            Request(true, ref d);
        }
        else if (HoverOpened && _stick)
        {
            Request(true, ref d, again: true);
        }
        else
        {
            Request(false, ref d);
        }
    }

    /// <summary>Handles a press on a close part: closes the popup, naming the trigger it was open on.</summary>
    /// <param name="click">The press.</param>
    public void ClosePress(in ClickEvent click) => CloseBy(click.Pointer, click.Modifiers);

    void CloseBy(PointerKind pointer, Modifiers modifiers)
    {
        var d = new ChangeDetails(ChangeReason.ClosePress, pointer, modifiers, ActiveNow?.Node ?? default);
        if (OpenNow)
        {
            Request(false, ref d);
        }
        else
        {
            OnChange?.Invoke(false, ref d);
        }
    }

    /// <summary>Makes the node that holds the popup's parts.</summary>
    /// <param name="build">Builds the parts, while the popup shows or closes.</param>
    /// <param name="keepMounted"><see langword="true"/> to build them once and keep them, hidden while closed.</param>
    /// <returns>The portal's node.</returns>
    /// <remarks>
    /// It takes no space where it is: put it just after the trigger, so that Tab goes from the trigger into the popup
    /// and a screen reader finds it there. It hears the window's input for the popup.
    /// </remarks>
    public Node Portal(Func<Node> build, bool keepMounted = false)
    {
        var host = Div().Fixed();
        _host = host;
        host.OnWindowPointer(Pointer).OnWindowKeyDown(Key).OnWindowFocus(Focus);
        host.Store.HoldPopup(host, this);
        _portalOwner = Graph.Current.CurrentOwnerHandle;
        OnCleanup(() =>
        {
            host.Store.DropPopup(host);
            StopWork();
        });
        if (Disabled is not null)
        {
            Effect(FollowDisabled);
        }

        if (TakesFocus)
        {
            Effect(FollowSignal);
        }

        if (!Anchored)
        {
            _parent = ParentDialog.Value;
            if (_parent is { } parent)
            {
                Effect(() => parent.NestedOpened(this, Open ? 1 + _nested.Value : 0));
                Effect(() =>
                {
                    if (parent.Open)
                    {
                        return;
                    }

                    using (UntrackScope())
                    {
                        if (OpenNow)
                        {
                            var reason = parent.ReasonNow;
                            Request(false, new ChangeDetails(reason == ChangeReason.None ? ChangeReason.ImperativeAction : reason));
                        }
                    }
                });
            }
            host.Overlay(Layer, snapToWindow: false);
            host.Store.SetInFront(host);
            host.PartHidden(() => !_presence.Mounted);
            host.InertWithPopups(_closing ??= Closing);
            var content = build;
            build = () => Provide(ParentDialog, this, content);
        }

        var parts = build;
        build = () => Provide(Innermost, this, parts);
        if (Modality != PopupModal.None || ModalLayer is not null)
        {
            host.Modal(LayerMode, Reach);
        }

        if (ClosesWhenAnchorHidden)
        {
            var followed = build;
            build = () =>
            {
                _anchorLost = Signal(false);
                Effect(FollowAnchor);
                OnCleanup(ForgetAnchor);
                return followed();
            };
        }

        if (keepMounted)
        {
            host.Child(build());
        }
        else
        {
            host.Show(() => _presence.Mounted || _kept.Value, build);
        }

        return host;
    }

    /// <summary>
    /// The node that holds a window's tooltip, in no tree until <see cref="WindowTips"/> puts it after a trigger and tells the
    /// popup of the window's input itself. Its parts are built for the trigger's look, and again only for another.
    /// </summary>
    internal Node TipPortal(Func<TipLook, Node> build)
    {
        var host = Div().Fixed();
        _host = host;
        host.Store.HoldPopup(host, this);
        OnCleanup(() => host.Store.DropPopup(host));
        return host.Show(TipLook? () => _presence.Mounted && ActiveTip is { } tip ? tip.Look : null, build);
    }

    /// <summary>
    /// Whether the popup closed and still shows as it animates out. It was answered then: nothing reaches what it holds, so
    /// that a second press, key or assistive technology's action doesn't answer it again.
    /// </summary>
    bool Closing() => !Open && _presence.Mounted;

    readonly Signal<bool> _kept = Signal(false);

    /// <summary>
    /// Builds the popup's content now, if it isn't built, and keeps it from then on, hidden while closed, as
    /// <c>keepMounted</c> does.
    /// </summary>
    /// <remarks>
    /// A select does this as its trigger takes focus, so that typing on the closed trigger finds the options' labels.
    /// </remarks>
    public void KeepMounted() => _kept.Value = true;

    ModalMode LayerMode()
    {
        if (!Open)
        {
            return ModalMode.None;
        }

        if (ModalLayer is { } layer)
        {
            return layer();
        }

        return Modality switch
        {
            PopupModal.Modal => ModalMode.Modal,
            PopupModal.TrapFocus => ModalMode.TrapFocus | ModalMode.HideOthers,
            _ => ModalMode.None,
        };
    }

    void NestedOpened(Popup child, int depth)
    {
        if (depth > 0)
        {
            _nestedFrom = child;
            _nested.Value = depth;
        }
        else if (_nestedFrom == child)
        {
            _nestedFrom = null;
            _nested.Value = 0;
        }
    }

    /// <summary>Gets a value indicating whether the popup was built inside another dialog's popup.</summary>
    /// <value><see langword="true"/> if it is nested; otherwise, <see langword="false"/>.</value>
    /// <remarks>A nested popup closes with the one it was built in, for the same reason.</remarks>
    public bool Nested => _parent is not null;

    /// <summary>Gets how many dialogs are open under the popup, one opened from the next.</summary>
    /// <value>The number of dialogs open. Reading it inside a computation subscribes the computation.</value>
    public int NestedOpen => _nested.Value;

    NodeStates NestStates() => (_parent is not null ? NodeStates.Nested : 0) | (_nested.Value > 0 ? NodeStates.NestedOpen : 0);

    /// <summary>Makes <paramref name="node"/> the box placed beside the trigger, holding the surface.</summary>
    /// <param name="node">The positioner's node.</param>
    /// <param name="options">Where it goes against the trigger, or <see langword="null"/> for the popup's
    /// defaults.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is fixed against the window, drawn above everything, and placed by <see cref="Anchoring"/> as
    /// <paramref name="options"/> say, again in the same frame whenever the trigger moves or its own size changes.
    /// </remarks>
    public Node Positioner(Node node, PositionerOptions? options = null)
    {
        _posOptions = options ?? new PositionerOptions();
        _posRtl = ReadingDirection.Value == TextDirection.RightToLeft;
        _positioner = node;
        node.Fixed().Overlay(_posOptions.Layer);
        node.PartHidden(_notMounted ??= () => !_presence.Mounted);
        node.PointerPassThrough(_passThrough ??= () => !Open || !ReachesPopup);
        node.Store.SetInFront(node);
        node.InertWithPopups(_closing ??= Closing);
        node.OnHover(_onPopupHover ??= on => _overPopup = on);
        node.State(NodeStates.Open | NodeStates.Instant, _partStates ??= PartStates);
        Reactive.Bind(node, this, static (n, p) => p.ApplyPlace(n));
        return node;
    }

    void ApplyPlace(Node n)
    {
        var placed = Place(n, in _posOptions, _posRtl);
        if (!n.IsAlive)
        {
            return;
        }

        placed.At = placed.At with { Available = SameRoom(_placement.Peek().Available, placed.At.Available) };

        ref var s = ref n.StyleRef;
        s.Inset.Left = placed.At.Position.X;
        s.Inset.Top = placed.At.Position.Y;
        using (BatchScope())
        {
            _placement.Value = placed.At;
            _anchor.Value = placed.Anchor;
            if (Placing is not null)
            {
                NoteAnchor(placed.At.AnchorHidden);
            }
        }
    }

    /// <summary>
    /// The room a popup was told, while what is counted now differs by no more than rounding. It is counted from the popup's own
    /// box, so one as high as its room would else take turns between two heights and never settle.
    /// </summary>
    static Size SameRoom(Size told, Size now) => new(Same(told.Width, now.Width), Same(told.Height, now.Height));

    static float Same(float told, float now) => MathF.Abs(told - now) < 0.01f ? told : now;

    (AnchorPlacement At, Bounds Anchor) Place(Node positioner, in PositionerOptions o, bool rtl)
    {
        if (Placing?.Invoke(positioner) is { } placed)
        {
            return (placed, ActiveEntry()?.Node is { IsAlive: true } t ? t.WindowBounds().Box : _anchor.Peek());
        }

        var size = positioner.BoundsIn(positioner);
        WindowBounds anchor;
        if (AnchorsToPoint)
        {
            var at = _point.Value;
            anchor = positioner.WindowBounds() with { Box = at, Clip = Bounds.Infinite };
        }
        else
        {
            var trigger = ActiveEntry()?.Node ?? default;
            if (!trigger.IsAlive)
            {
                return (_placement.Peek(), _anchor.Peek());
            }

            anchor = trigger.WindowBounds();
            if (AnchorToLine)
            {
                anchor = anchor with { Box = LineOf(trigger, anchor.Box, o.Side ?? DefaultSide, rtl) };
            }

            if (TrackCursor != CursorAxis.None && (Open || _presence.Status == TransitionStatus.Ending)
                && _openMethod is { } m && MouseLike(m))
            {
                anchor = anchor with { Box = AtCursor(anchor.Box, _cursor.Value) };
            }
        }
        if (!o.TrackAnchor && _anchor.Peek() is { Width: > 0 } kept)
        {
            anchor = anchor with { Box = kept };
        }

        var arrow = _arrow.IsAlive ? _arrow.BoundsIn(_arrow) : default;
        var q = new AnchorRequest(anchor.Box, new Size(size.Width, size.Height), o.BoundaryIn(in anchor))
        {
            AnchorClip = anchor.Clip,
            Side = o.Side ?? DefaultSide,
            Align = o.Align ?? DefaultAlign,
            SideOffset = o.SideOffset,
            AlignOffset = o.AlignOffset,
            SideOffsetBy = o.SideOffsetBy,
            AlignOffsetBy = o.AlignOffsetBy,
            CollisionPadding = o.CollisionPadding,
            Collision = o.CollisionAvoidance ?? DefaultCollisionAvoidance,
            Sticky = o.Sticky,
            Rtl = rtl,
            Arrow = _arrow.IsAlive ? new Size(arrow.Width, arrow.Height) : null,
            ArrowPadding = o.ArrowPadding,
        };
        return (Anchoring.Place(in q), anchor.Box);
    }

    Bounds LineOf(Node trigger, Bounds box, Side side, bool rtl)
    {
        _lines ??= new Bounds[8];
        int n = trigger.Store.LinesOf(trigger, box, _lines);
        if (n < 2)
        {
            return box;
        }

        var lines = _lines.AsSpan(0, n);
        var point = _lineFor == trigger && _openMethod is { } m && MouseLike(m) ? _linePoint.Value : new Point(float.NaN, float.NaN);
        bool pointed = !float.IsNaN(point.X);
        if (_line >= 0 && _line < n && pointed)
        {
            return lines[_line];
        }

        if (pointed)
        {
            for (int i = 0; i < n; i++)
            {
                var l = lines[i];
                if (point.X >= l.X - 2 && point.X <= l.Right + 2 && point.Y >= l.Y - 2 && point.Y <= l.Bottom + 2)
                {
                    _line = i;
                    return lines[i];
                }
            }

            if (n == 2 && (lines[0].Right <= lines[1].X || lines[1].Right <= lines[0].X))
            {
                return box;
            }
        }

        var physical = side switch
        {
            Side.InlineStart => rtl ? Side.Right : Side.Left,
            Side.InlineEnd => rtl ? Side.Left : Side.Right,
            _ => side,
        };
        if (physical is Side.Top or Side.Bottom)
        {
            var edge = physical == Side.Top ? lines[0] : lines[^1];
            return new Bounds(edge.X, lines[0].Y, edge.Width, lines[^1].Bottom - lines[0].Y);
        }

        float far = physical == Side.Left ? float.MaxValue : float.MinValue;
        foreach (var l in lines)
        {
            far = physical == Side.Left ? MathF.Min(far, l.X) : MathF.Max(far, l.Right);
        }

        Bounds at = default;
        bool any = false;
        foreach (var l in lines)
        {
            if (physical == Side.Left ? l.X == far : l.Right == far)
            {
                at = any ? at.Union(l) : l;
                any = true;
            }
        }

        return at;
    }

    Bounds AtCursor(Bounds trigger, Point at) => TrackCursor switch
    {
        CursorAxis.X => new Bounds(at.X, trigger.Y, 0, trigger.Height),
        CursorAxis.Y => new Bounds(trigger.X, at.Y, trigger.Width, 0),
        _ => new Bounds(at.X, at.Y, 0, 0),
    };

    /// <summary>Makes <paramref name="node"/> the popup's own box, what it shows.</summary>
    /// <param name="node">The surface's node.</param>
    /// <param name="role">The role said to assistive technology, or <see cref="Role.Unknown"/> for none.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// It is named by its <see cref="Title"/>, takes focus without being a Tab stop, holds
    /// <see cref="NodeStates.Starting"/> and <see cref="NodeStates.Ending"/> as it opens and closes, and leaves the
    /// tree once its transitions have run.
    /// </remarks>
    public Node Surface(Node node, Role role) => MakeSurface(node, role, states: true);

    /// <summary>
    /// Makes <paramref name="node"/> the popup's one positioned box: placed beside the trigger as
    /// <see cref="Positioner"/> places it, and what the popup shows, as <see cref="Surface(Node, Role)"/> is.
    /// </summary>
    /// <param name="node">The popover's node.</param>
    /// <param name="role">The role said to assistive technology, or <see cref="Role.Unknown"/> for none.</param>
    /// <param name="options">Where it goes against the trigger, or <see langword="null"/> for the popup's
    /// defaults.</param>
    /// <returns>The node.</returns>
    /// <remarks>Put it in the <see cref="Portal"/>: a picker's or a menu's popup needs no other box. It is named as its
    /// trigger is, unless the app names it with <see cref="NodeExtensions.Label(Node, string)"/> or
    /// <see cref="NodeExtensions.LabelledBy"/>.</remarks>
    public Node Popover(Node node, Role role, PositionerOptions? options = null)
    {
        Positioner(node, options);
        NameAsTrigger(node);
        return MakeSurface(node, role, states: false);
    }

    /// <summary>Names a box by what names its trigger, the trigger's label or its words, unless the app names it.</summary>
    /// <param name="node">The popup part to name.</param>
    public void NameAsTrigger(Node node)
    {
        var store = node.Store;
        var trigger = ActiveTriggerNow is { IsAlive: true } active ? active : _triggers.Count > 0 ? _triggers[0].Node : default;
        if (trigger.IsAlive && !store.LabelledByOf(node.Id).IsAlive)
        {
            store.Link(node, store.LabelledByOf(trigger.Id) is { IsAlive: true } label ? label : trigger, byDefault: true);
        }
    }

    Node MakeSurface(Node node, Role role, bool states)
    {
        _popupNode.Value = node;
        node.Store.Watch(node, this);
        node.Focusable().TabStop(false);
        if (role != Role.Unknown)
        {
            node.Role(role);
        }

        if (states)
        {
            node.State(NodeStates.Open | NodeStates.Instant, _partStates ??= PartStates);
        }

        if (_title.IsAlive)
        {
            node.LabelledBy(_title);
        }

        if (_description.IsAlive)
        {
            node.DescribedBy(_description);
        }

        if (!Anchored)
        {
            node.State(NodeStates.Nested | NodeStates.NestedOpen | NodeStates.Dragging,
                _dialogStates ??= () => NestStates() | (_dragging.Value ? NodeStates.Dragging : 0));
            node.AccessibilityModal(_isModal ??= () => Modality != PopupModal.None && Open);
            using (UntrackScope())
            {
                if (Open)
                {
                    _focusWanted = true;
                }
            }
        }
        if (TakesFocus)
        {
            Reactive.Bind(node, this, static (n, p) =>
            {
                _ = n.BoundsIn(n);
                p.RetryFocus();
            });
        }

        _surfaceCount++;
        Reactive.OnCleanup(this, static s =>
        {
            var p = (Popup)s;
            if (--p._surfaceCount == 0)
            {
                p._popupNode.Value = default;
            }
        });
        return _presence.Part(node);
    }

    /// <summary>
    /// Makes <paramref name="node"/> a part placed along the side the popup landed on, across from the trigger's middle
    /// as far as it can be.
    /// </summary>
    /// <param name="node">The arrow's node.</param>
    /// <returns>The node.</returns>
    public Node Arrow(Node node)
    {
        _arrow = node;
        node.Absolute().AccessibilityHidden();
        node.State(NodeStates.Open | NodeStates.Instant, _partStates ??= PartStates);
        node.Bind(_placement, static (n, p) =>
        {
            ref var s = ref n.StyleRef;
            bool across = p.PhysicalSide is Side.Top or Side.Bottom;
            var border = n.Parent.IsAlive ? n.Parent.Style.BorderWidths : Edges.Zero;
            s.Inset.Left = across ? p.ArrowOffset - border.Left : float.NaN;
            s.Inset.Top = across ? float.NaN : p.ArrowOffset - border.Top;
        });
        return node;
    }

    /// <summary>
    /// Makes <paramref name="node"/> a box over the window under the popup, shown while the popup is.
    /// </summary>
    /// <param name="node">The backdrop's node.</param>
    /// <param name="passThrough">Computes whether the pointer passes through it, or <see langword="null"/> for
    /// never.</param>
    /// <param name="always"><see langword="true"/> to draw a nested popup's backdrop over the window too; by default it
    /// is left out, as the one under it already covers the window.</param>
    /// <returns>The node.</returns>
    public Node Backdrop(Node node, Func<bool>? passThrough = null, bool always = false)
    {
        _backdrop = node;
        node.Fixed().Left(0).Top(0).Right(0).Bottom(0);
        if (!Anchored && !always)
        {
            node.PartHidden(_backdropHidden ??= () => !_presence.Mounted || _parent is not null);
        }
        else if (!Anchored)
        {
            node.PartHidden(_notMounted ??= () => !_presence.Mounted);
        }
        else
        {
            node.Overlay(999).PartHidden(_notMounted ??= () => !_presence.Mounted);
        }

        if (passThrough is not null)
        {
            node.PointerPassThrough(passThrough);
        }

        node.State(CoverMask, _coverStates ??= CoverStates);
        return node;
    }

    /// <summary>
    /// Makes <paramref name="node"/> a box over the whole window that holds the surface of a popup over the window, to
    /// place it, and to scroll it when it is taller than the window.
    /// </summary>
    /// <param name="node">The viewport's node.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// What it holds keeps clear of the window's insets and the on-screen keyboard, unless the app says otherwise with
    /// <see cref="NodeExtensions.SafeArea"/>.
    /// </remarks>
    public Node Viewport(Node node)
    {
        _viewport = node;
        node.Fixed().Left(0).Top(0).Right(0).Bottom(0).DefaultSafeArea();
        node.State(CoverMask, _coverStates ??= CoverStates);
        return node;
    }

    const NodeStates CoverMask = NodeStates.Open | NodeStates.Starting | NodeStates.Ending | NodeStates.Nested
        | NodeStates.NestedOpen | NodeStates.Dragging | NodeStates.Instant;

    NodeStates CoverStates() => (Open ? NodeStates.Open : 0) | NestStates()
        | (_dragging.Value ? NodeStates.Dragging | NodeStates.Instant : 0) | _presence.Status switch
        {
            TransitionStatus.Starting => NodeStates.Starting,
            TransitionStatus.Ending => NodeStates.Ending,
            _ => NodeStates.None,
        };

    /// <summary>Makes <paramref name="node"/> a part that closes the popup when pressed.</summary>
    /// <param name="node">The close part's node.</param>
    /// <returns>The node.</returns>
    /// <remarks>It is counted in <see cref="CloseParts"/> while it is in the popup.</remarks>
    public Node Close(Node node)
    {
        node.OnClick(this, static (p, e) => p.ClosePress(in e));
        CountClosePart();
        return node;
    }

    void CountClosePart()
    {
        using (UntrackScope())
        {
            _closeParts.Value++;
        }

        Reactive.OnCleanup(this, static s => ((Popup)s)._closeParts.Value--);
    }

    /// <summary>Makes <paramref name="node"/> the part whose text names the surface for assistive technology.</summary>
    /// <param name="node">The title's node.</param>
    /// <returns>The node.</returns>
    public Node Title(Node node)
    {
        _title = node;
        if (_popupNode.Peek() is { IsAlive: true } popup)
        {
            popup.LabelledBy(node);
        }

        return node;
    }

    /// <summary>
    /// Makes <paramref name="node"/> the part whose text describes the surface for assistive technology.
    /// </summary>
    /// <param name="node">The description's node.</param>
    /// <returns>The node.</returns>
    public Node Description(Node node)
    {
        _description = node;
        if (_popupNode.Peek() is { IsAlive: true } popup)
        {
            popup.DescribedBy(node);
        }

        return node;
    }
}
