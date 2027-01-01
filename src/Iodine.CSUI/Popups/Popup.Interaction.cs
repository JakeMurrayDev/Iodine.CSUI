using System.Diagnostics;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

public sealed partial class Popup
{
    TimeSpan OpenDelay(PopupTrigger t) =>
        Group is { InstantPhase: true } || OpensAtOnceWhileShown && _presence.Mounted ? TimeSpan.Zero
            : t.Delay ?? Group?.Delay ?? HoverDelay;

    TimeSpan CloseDelay(PopupTrigger t) => _pointer == PointerKind.Touch ? TimeSpan.Zero
        : t.CloseDelay ?? Group?.CloseDelay ?? HoverCloseDelay;

    TimeSpan PopupCloseDelay() => _pointer == PointerKind.Touch ? TimeSpan.Zero : ActiveNow?.CloseDelay ?? HoverCloseDelay;

    static bool MouseLike(PointerKind k) => k is PointerKind.Mouse or PointerKind.Pen;

    bool HoverOpened
    {
        get
        {
            using (UntrackScope())
            {
                return _reason.Value == ChangeReason.TriggerHover;
            }
        }
    }

    void StartOpen(PopupTrigger t, TimeSpan delay, ChangeReason reason)
    {
        _pending = t;
        _pendingReason = reason;
        _openTimer.Start(delay);
    }

    void OpenTick()
    {
        var t = _pending;
        _pending = null;
        if (t is null || !t.Node.IsAlive || t.IsDisabled || OpenNow)
        {
            return;
        }

        if (_pendingReason == ChangeReason.TriggerHover ? _seen != t : _focused != t || _focusBlock == t)
        {
            return;
        }

        Request(true, new ChangeDetails(_pendingReason, _pendingReason == ChangeReason.TriggerHover ? _pointer : PointerKind.Keyboard, trigger: t.Node));
    }

    /// <summary>Whether the person went on from this popup into one that takes focus: the pointer going there isn't leaving.</summary>
    bool IsHeldFromInside => Tips is null && _host.IsAlive && _host.Store.OpenedIn(this) is { } inside && inside.Exists(static p => p.TakesFocus);

    /// <summary>The pointer is back: the popup stays, unless it is to close because the node it is beside is gone.</summary>
    void StopClosing()
    {
        if (!_anchorGone)
        {
            _closeTimer.Stop();
        }
    }

    void ScheduleClose(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            CloseTick();
        }
        else
        {
            _closeTimer.Start(delay);
        }
    }

    void CloseTick()
    {
        if (_anchorGone)
        {
            _anchorGone = false;
            Request(false, new ChangeDetails(ChangeReason.Missing));
            return;
        }

        if (OpenNow && HoverOpened && !IsHeldFromInside)
        {
            Request(false, new ChangeDetails(ChangeReason.TriggerHover, _pointer));
        }
    }

    /// <summary>Gives the popup what the pointer does anywhere in the window, as the portal hears it.</summary>
    /// <param name="e">The pointer event.</param>
    /// <remarks>
    /// Another node that hears for the popup calls this when the popup has no portal of its own, such as a navigation
    /// menu's viewport in place.
    /// </remarks>
    public void Pointer(WindowPointerEvent e)
    {
        if (e.Phase != PointerPhase.Leave)
        {
            _pointer = e.Pointer;
        }

        switch (e.Phase)
        {
            case PointerPhase.Down: Down(in e); break;
            case PointerPhase.Up: Up(in e); break;
            default: Move(in e); break;
        }
    }

    void Move(in WindowPointerEvent e)
    {
        if (_hovered is { } h && !h.Node.IsAlive)
        {
            _hovered = null;
        }

        var now = e.Phase == PointerPhase.Leave ? null : _hovered;
        bool polygonRan = false;
        if (now != _seen)
        {
            var was = _seen;
            _seen = now;
            if (was is not null)
            {
                polygonRan = TriggerLeave(was, in e);
            }

            if (now is not null)
            {
                TriggerEnter(now, in e);
            }
        }
        else if (now is not null && e.Phase == PointerPhase.Move)
        {
            TriggerMove(now, in e);
        }

        bool inPopup = _overPopup && _positioner.IsAlive && e.Phase != PointerPhase.Leave;
        if (inPopup != _popupSeen)
        {
            _popupSeen = inPopup;
            if (inPopup)
            {
                StopClosing();
            }
            else if (!_polygon)
            {
                PopupLeave();
            }
        }
        if (_polygon && !polygonRan)
        {
            PolygonMove(in e, leave: false);
        }

        _lastMove = e.Position;
        if (AnchorToLine && now is not null && e.Phase == PointerPhase.Move && (!OpenNow || ActiveNow != now))
        {
            _lineFor = now.Node;
            _line = -1;
            _linePoint.Value = e.Position;
        }

        if (TrackCursor != CursorAxis.None && e.Phase == PointerPhase.Move && MouseLike(e.Pointer))
        {
            FollowCursor(e.Position);
        }
    }

    void FollowCursor(Point at)
    {
        bool shown = OpenNow || _presence.Status == TransitionStatus.Ending;
        if (!shown || _openMethod is { } m && MouseLike(m) && !_overPopup)
        {
            _cursor.Value = at;
        }
    }

    void TriggerEnter(PopupTrigger t, in WindowPointerEvent e)
    {
        _moveBlocked = false;
        if (!t.OpensOnHover || t.IsDisabled || !MouseLike(e.Pointer))
        {
            return;
        }
        if (CrossedTriggersWait && _polygon && OpenNow && ActiveNow != t)
        {
            return;
        }

        _polygon = false;
        _intentTimer.Stop();
        StopClosing();
        if (OpenNow)
        {
            if (ActiveNow != t)
            {
                Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
            }

            return;
        }
        if (_presence.Status == TransitionStatus.Ending && HoverOpened)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
            return;
        }
        var delay = OpenDelay(t);
        if (delay <= TimeSpan.Zero)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, e.Pointer, e.Modifiers, t.Node));
        }
        else
        {
            StartOpen(t, delay, ChangeReason.TriggerHover);
        }
    }

    void TriggerMove(PopupTrigger t, in WindowPointerEvent e)
    {
        if (!HoverRest || _moveBlocked || !t.OpensOnHover || !MouseLike(e.Pointer) || OpenNow || t.IsDisabled)
        {
            return;
        }

        if (_openTimer.IsRunning && _pending == t)
        {
            float dx = e.Position.X - _lastMove.X, dy = e.Position.Y - _lastMove.Y;
            if (dx * dx + dy * dy < 2)
            {
                return;
            }
        }
        var delay = OpenDelay(t);
        if (delay > TimeSpan.Zero)
        {
            StartOpen(t, delay, ChangeReason.TriggerHover);
        }
    }

    bool TriggerLeave(PopupTrigger t, in WindowPointerEvent e)
    {
        if (_pending == t && _pendingReason == ChangeReason.TriggerHover)
        {
            _openTimer.Stop();
            _pending = null;
        }
        _moveBlocked = false;
        if (_focusBlock == t)
        {
            _focusBlock = null;
        }
        if (!OpenNow || ActiveNow != t || !HoverOpened || !LeaveCloses && !CorridorTarget.IsAlive)
        {
            return false;
        }
        if (!CrossedTriggersWait && _hovered is { } next && next != t && next.OpensOnHover && !next.IsDisabled)
        {
            return false;
        }

        if (ReachesPopup && CorridorTo.IsAlive && e.Phase == PointerPhase.Move)
        {
            _polygon = true;
            _landed = false;
            _hasLast = false;
            _leave = e.Position;
            _intentTimer.Stop();
            PolygonMove(in e, leave: true);
            return true;
        }
        ScheduleClose(CloseDelay(t));
        return false;
    }

    void PopupLeave()
    {
        if (!ReachesPopup || !OpenNow || !HoverOpened || !LeaveCloses)
        {
            return;
        }

        if (_hovered is { } t && t.OpensOnHover && !t.IsDisabled)
        {
            return;
        }

        ScheduleClose(PopupCloseDelay());
    }

    void Down(in WindowPointerEvent e)
    {
        _outsideDown &= e.PointerId != 0;
        if (TriggerAround(e.Target) is { } t)
        {
            TriggerPress(t);
            return;
        }
        if (!Anchored)
        {
            DialogDown(in e);
            return;
        }
        if (!OpenNow || IgnoreOutsidePress)
        {
            return;
        }

        if (Holds(_positioner, e.Target))
        {
            return;
        }

        if (ClosesOnClickOutside && e.Pointer != PointerKind.Touch)
        {
            _outsideDown = e.Button == MouseButton.Left;
            return;
        }
        Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
    }

    void Up(in WindowPointerEvent e)
    {
        if (!_outsideDown || e.PointerId != 0)
        {
            return;
        }

        _outsideDown = false;
        if (!OpenNow || e.IsCanceled || e.Button != MouseButton.Left || TriggerAround(e.Target) is not null)
        {
            return;
        }

        if (!Anchored ? !DismissedBy(in e) : Holds(_positioner, e.Target))
        {
            return;
        }

        Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
    }

    void DialogDown(in WindowPointerEvent e)
    {
        bool under = _childDown;
        _childDown = false;
        if (!OpenNow)
        {
            return;
        }

        if (_parent is { } parent)
        {
            parent._childDown = true;
        }

        if (under || e.Button != MouseButton.Left || !DismissedBy(in e))
        {
            return;
        }

        if (Modality == PopupModal.TrapFocus || e.Pointer == PointerKind.Touch)
        {
            Request(false, new ChangeDetails(ChangeReason.OutsidePress, e.Pointer, e.Modifiers));
        }
        else
        {
            _outsideDown = true;
        }
    }

    bool DismissedBy(in WindowPointerEvent e)
    {
        if (!PointerDismissal || Alert)
        {
            return false;
        }

        var popup = _popupNode.Peek();
        if (Holds(popup, e.Target))
        {
            return false;
        }

        if (Modality != PopupModal.Modal)
        {
            return true;
        }

        if (!e.Target.IsAlive)
        {
            return e.BlockedBy == _host;
        }

        return _backdrop.IsAlive && _backdrop.Contains(e.Target) || _host.Contains(e.Target) && popup.IsAlive && e.Target.Contains(popup);
    }

    void TriggerPress(PopupTrigger t)
    {
        if (!t.ClosesOnPress)
        {
            return;
        }

        if (OpenNow)
        {
            if (ActiveNow == t)
            {
                Request(false, new ChangeDetails(ChangeReason.TriggerPress, _pointer, trigger: t.Node));
            }

            return;
        }
        _openTimer.Stop();
        _pending = null;
        _moveBlocked = true;
        _focusBlock = t;
    }

    internal bool Key(KeyDownEvent k)
    {
        if (k.Key is Iodine.CSUI.Key.Enter or Iodine.CSUI.Key.Space && OpenNow && !k.IsRepeat
            && (k.Modifiers & (Modifiers.Control | Modifiers.Alt | Modifiers.Super)) == 0
            && _focused is { ClosesOnPress: true } pressed && ActiveNow == pressed)
        {
            Request(false, new ChangeDetails(ChangeReason.TriggerPress, PointerKind.Keyboard, k.Modifiers, trigger: pressed.Node));
            _focusBlock = pressed;
            return false;
        }

        if (k.Key != Iodine.CSUI.Key.Escape || !OpenNow || _host.IsAlive && _host.Store.OpenedIn(this) is not null)
        {
            return false;
        }

        var d = ChangeDetails.From(k, ChangeReason.EscapeKey);
        Request(false, ref d);
        if (!d.IsCanceled && _focused is { } f)
        {
            _focusBlock = f;
        }

        return !d.IsPropagationAllowed;
    }

    internal void Focus(Node focused)
    {
        var prev = _focused;
        var now = Find(focused);
        _focused = now;
        if (prev is not null && prev != now)
        {
            TriggerBlur(prev, focused, now);
        }

        if (now is not null && now != prev)
        {
            TriggerFocus(now, focused, prev);
        }

        if (TakesFocus)
        {
            FocusOut(focused);
        }
    }

    void TriggerBlur(PopupTrigger t, Node to, PopupTrigger? next)
    {
        if (_focusBlock == t)
        {
            _focusBlock = null;
        }

        if (_pending == t && _pendingReason == ChangeReason.TriggerFocus)
        {
            _openTimer.Stop();
            _pending = null;
        }
        if (!OpensOnFocus || !OpenNow || ActiveNow != t)
        {
            return;
        }
        if (!to.IsAlive)
        {
            return;
        }

        if (_positioner.IsAlive && _positioner.Contains(to))
        {
            return;
        }

        if (next is not null && !next.IsDisabled)
        {
            return;
        }

        Request(false, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard));
    }

    void TriggerFocus(PopupTrigger t, Node node, PopupTrigger? prev)
    {
        if (!OpensOnFocus || t.IsDisabled || _focusBlock == t)
        {
            return;
        }

        if (OpenNow)
        {
            if (ActiveNow != t && prev is not null)
            {
                Request(true, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard, trigger: t.Node));
            }

            return;
        }
        if (!node.IsFocusVisible())
        {
            return;
        }

        var delay = FocusOpenWaits ? OpenDelay(t) : TimeSpan.Zero;
        if (delay <= TimeSpan.Zero)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerFocus, PointerKind.Keyboard, trigger: t.Node));
        }
        else
        {
            StartOpen(t, delay, ChangeReason.TriggerFocus);
        }
    }

    void FocusOut(Node to)
    {
        if (!to.IsAlive || !OpenNow || HoverOpened && !FocusOutAlwaysCloses || _focusWanted && to.Store.FocusGoesBack)
        {
            return;
        }

        if (Inside is { } inside && inside(to))
        {
            return;
        }

        if (!Anchored && (Modality != PopupModal.None || Alert))
        {
            return;
        }

        if (Holds(Holder, to))
        {
            return;
        }

        if (TriggerAround(to) is { } t && (t == ActiveNow || !to.IsFocusVisible()))
        {
            return;
        }

        Request(false, new ChangeDetails(ChangeReason.FocusOut));
    }

    Node Holder => Anchored ? _positioner : _host;

    /// <summary>
    /// Whether a node is in <paramref name="part"/> of this popup, or in a popup open beside a node in it, and so on inward:
    /// a menu opened from a popover belongs to the popover, wherever its portal is.
    /// </summary>
    bool Holds(Node part, Node node)
    {
        for (int hops = 0; part.IsAlive && node.IsAlive && hops < MostHops; hops++)
        {
            if (part.Contains(node))
            {
                return true;
            }

            if (node.Store.PopupAround(node.Id) is not { Anchored: true } around || around == this)
            {
                return false;
            }

            node = around.ActiveTriggerNow;
        }

        return false;
    }

    const int MostHops = 64;

    bool _closesInside;

    /// <summary>Whether the popup is open beside a node in <paramref name="other"/>, with its own parts elsewhere.</summary>
    internal bool IsOpenedIn(Popup other) => other != this && Anchored && Tips is null && OpenNow && other.Holder is { IsAlive: true } holder
        && ActiveTriggerNow is { IsAlive: true } beside && holder.Contains(beside) && !holder.Contains(_host);

    /// <summary>Closes the popups open beside a node in this one, for the same reason, before it closes. Those built in it go with it.</summary>
    void CloseOpenedInside(ChangeReason reason)
    {
        if (_closesInside || !_host.IsAlive || _host.Store.OpenedIn(this) is not { } inside)
        {
            return;
        }

        _closesInside = true;
        try
        {
            foreach (var popup in inside)
            {
                popup.Request(false, new ChangeDetails(reason == ChangeReason.None ? ChangeReason.ImperativeAction : reason));
            }
        }
        finally
        {
            _closesInside = false;
        }
    }

    internal void RetryFocus()
    {
        if (_focusWanted && InitialFocus())
        {
            _focusWanted = false;
        }
    }

    bool InitialFocus()
    {
        var popup = _popupNode.Peek();
        if (!OpenNow)
        {
            return true;
        }

        if (!popup.IsInWindow() || Holder.IsAlive && Holder.Style.Hidden)
        {
            return false;
        }

        var focused = popup.FocusedInWindow();
        if (focused.IsAlive && popup.Contains(focused))
        {
            return true;
        }

        if (InitialFocusTo is { } pick)
        {
            var to = pick(_openMethod);
            if (to.IsAlive)
            {
                to.Focus();
            }

            return true;
        }
        if (_openMethod == PointerKind.Touch || !popup.FocusFirst())
        {
            popup.Focus();
        }

        return true;
    }

    void ReturnFocus(ChangeReason openedBy, in ChangeDetails closed)
    {
        MoveFocusBack(openedBy, in closed);
        if (Holder is { IsAlive: true } holder && holder.FocusedInWindow() is { IsAlive: true } focused && holder.Contains(focused))
        {
            focused.Store.ClearFocusIn(focused.Id);
        }
    }

    void MoveFocusBack(ChangeReason openedBy, in ChangeDetails closed)
    {
        _focusWanted = false;
        if (!TakesFocus || closed.Reason is ChangeReason.FocusOut or ChangeReason.TriggerHover)
        {
            return;
        }

        if (FocusReturn == PopupFocusReturn.UnlessClosedByPointer)
        {
            if (closed.Reason is ChangeReason.OutsidePress or ChangeReason.CancelOpen or ChangeReason.SiblingOpen)
            {
                return;
            }
        }
        else if (openedBy == ChangeReason.TriggerHover)
        {
            return;
        }

        Node to;
        if (FinalFocusTo is { } pick)
        {
            to = pick(closed.Pointer);
        }
        else
        {
            to = ActiveNow?.Node ?? default;
            if (!CanTakeFocus(to) && FocusBackToPrevious)
            {
                to = _focusBefore;
            }
        }
        _focusBefore = default;
        if (!CanTakeFocus(to))
        {
            to = FocusAfterTriggerGone();
        }

        if (!to.IsAlive)
        {
            return;
        }

        var focused = to.FocusedInWindow();
        if (focused.IsAlive && focused != to && !(Holder.IsAlive && Holder.Contains(focused)))
        {
            return;
        }

        var store = to.Store;
        bool before = store.FocusGoesBack;
        store.FocusGoesBack = true;
        try
        {
            to.Focus();
        }
        finally
        {
            store.FocusGoesBack = before;
        }
    }

    static bool CanTakeFocus(Node n) => n.IsAlive && n.Store.InWindow(n.Id) && n.Store.CanFocus(n.Id);

    /// <summary>
    /// Where focus goes when the node it would return to is gone or can't take it: the node that had focus most
    /// recently and still can, outside the popup, else the popup's nearest ancestor that can.
    /// </summary>
    Node FocusAfterTriggerGone()
    {
        var holder = Holder;
        var near = holder.IsAlive ? holder : _host;
        if (!near.IsAlive)
        {
            return default;
        }

        var recent = near.Store.RecentFocusIn(near.Id, holder);
        if (recent.IsAlive)
        {
            return recent;
        }

        for (var n = near.Parent; n.IsAlive; n = n.Parent)
        {
            if (n.Store.CanFocus(n.Id))
            {
                return n;
            }
        }

        return default;
    }

    void PolygonMove(in WindowPointerEvent e, bool leave)
    {
        _intentTimer.Stop();
        var trigger = ActiveNow?.Node ?? default;
        var to = CorridorTo;
        if (!to.IsAlive || !trigger.IsAlive)
        {
            _polygon = false;
            return;
        }
        var c = e.Position;
        if (to.Contains(e.Target))
        {
            _landed = true;
            return;
        }
        if (e.Phase == PointerPhase.Leave)
        {
            PolygonClose();
            return;
        }
        var refRect = trigger.WindowBounds().Box;
        var rect = to.WindowBounds().Box;
        var side = _positioner.IsAlive ? _placement.Peek().PhysicalSide : SideToward(refRect, rect);
        float x = _leave.X, y = _leave.Y;
        bool fromRight = x > rect.Right - rect.Width / 2, fromBottom = y > rect.Bottom - rect.Height / 2;
        bool wider = rect.Width > refRect.Width, taller = rect.Height > refRect.Height;
        var narrow = wider ? refRect : rect;
        var shorter = taller ? refRect : rect;
        float left = narrow.X, right = narrow.Right, top = shorter.Y, bottom = shorter.Bottom;
        if ((side == Side.Top && y >= refRect.Bottom - 1) || (side == Side.Bottom && y <= refRect.Y + 1)
            || (side == Side.Left && x >= refRect.Right - 1) || (side == Side.Right && x <= refRect.X + 1))
        {
            PolygonClose();
            return;
        }
        Quad trough = side switch
        {
            Side.Top => new(new(left, refRect.Y + 1), new(left, rect.Bottom - 1), new(right, rect.Bottom - 1), new(right, refRect.Y + 1)),
            Side.Bottom => new(new(left, rect.Y + 1), new(left, refRect.Bottom - 1), new(right, refRect.Bottom - 1), new(right, rect.Y + 1)),
            Side.Left => new(new(rect.Right - 1, bottom), new(rect.Right - 1, top), new(refRect.X + 1, top), new(refRect.X + 1, bottom)),
            _ => new(new(refRect.Right - 1, bottom), new(refRect.Right - 1, top), new(rect.X + 1, top), new(rect.X + 1, bottom)),
        };
        if (trough.Contains(c))
        {
            return;
        }

        if (_landed && !(c.X >= refRect.X && c.X <= refRect.Right && c.Y >= refRect.Y && c.Y <= refRect.Bottom))
        {
            PolygonClose();
            return;
        }
        if (!leave && MovingSlowly(c))
        {
            PolygonClose();
            return;
        }
        if (!Corridor(side, x, y, fromRight, fromBottom, wider, taller, rect).Contains(c))
        {
            PolygonClose();
        }
        else if (!_landed)
        {
            _intentTimer.Start(Intent);
        }
    }

    static Quad Corridor(Side side, float x, float y, bool fromRight, bool fromBottom, bool wider, bool taller, Bounds rect)
    {
        switch (side)
        {
            case Side.Top:
            case Side.Bottom:
                {
                    float p1 = wider ? x + Buffer / 2 : fromRight ? x + Buffer * 4 : x - Buffer * 4;
                    float p2 = wider ? x - Buffer / 2 : fromRight ? x + Buffer * 4 : x - Buffer * 4;
                    bool top = side == Side.Top;
                    float py = top ? y + Buffer + 1 : y - Buffer;
                    float near = top ? rect.Bottom - Buffer : rect.Y + Buffer, far = top ? rect.Y : rect.Bottom;
                    return new(new(p1, py), new(p2, py),
                        new(rect.X, fromRight ? near : wider ? near : far),
                        new(rect.Right, fromRight ? (wider ? near : far) : near));
                }
            default:
                {
                    float p1 = taller ? y + Buffer / 2 : fromBottom ? y + Buffer * 4 : y - Buffer * 4;
                    float p2 = taller ? y - Buffer / 2 : fromBottom ? y + Buffer * 4 : y - Buffer * 4;
                    bool left = side == Side.Left;
                    float px = left ? x + Buffer + 1 : x - Buffer;
                    float near = left ? rect.Right - Buffer : rect.X + Buffer, far = left ? rect.X : rect.Right;
                    var a = new Point(fromBottom ? near : taller ? near : far, rect.Y);
                    var b = new Point(fromBottom ? (taller ? near : far) : near, rect.Bottom);
                    return left ? new(a, b, new(px, p1), new(px, p2)) : new(new(px, p1), new(px, p2), a, b);
                }
        }
    }

    bool MovingSlowly(Point c)
    {
        long now = Dispatcher.Current.Now;
        double ms = (now - _lastAt) * 1000.0 / Stopwatch.Frequency;
        if (!_hasLast || ms <= 0)
        {
            _hasLast = true;
            _last = c;
            _lastAt = now;
            return false;
        }
        float dx = c.X - _last.X, dy = c.Y - _last.Y;
        _last = c;
        _lastAt = now;
        double limit = ms * SlowSpeed;
        return dx * dx + dy * dy < limit * limit;
    }

    void PolygonClose()
    {
        _intentTimer.Stop();
        if (!_polygon)
        {
            return;
        }

        _polygon = false;
        if (CrossedTriggersWait && OpenNow && _hovered is { } next && next != ActiveNow && next.OpensOnHover
            && !next.IsDisabled && next.Node.IsAlive)
        {
            Request(true, new ChangeDetails(ChangeReason.TriggerHover, _pointer, trigger: next.Node));
            return;
        }
        if (OpenNow && HoverOpened && LeaveCloses && ActiveNow is { } t)
        {
            ScheduleClose(CloseDelay(t));
        }
    }

    static Side SideToward(Bounds from, Bounds to)
    {
        float dx = to.X + to.Width / 2 - (from.X + from.Width / 2), dy = to.Y + to.Height / 2 - (from.Y + from.Height / 2);
        if (MathF.Abs(dx) >= MathF.Abs(dy))
        {
            return dx >= 0 ? Side.Right : Side.Left;
        }

        return dy >= 0 ? Side.Bottom : Side.Top;
    }

    readonly record struct Quad(Point A, Point B, Point C, Point D)
    {
        public bool Contains(Point p)
        {
            bool inside = false;
            Edge(A, D, p, ref inside);
            Edge(B, A, p, ref inside);
            Edge(C, B, p, ref inside);
            Edge(D, C, p, ref inside);
            return inside;
        }

        static void Edge(Point i, Point j, Point p, ref bool inside)
        {
            if ((i.Y >= p.Y) != (j.Y >= p.Y) && p.X <= (j.X - i.X) * (p.Y - i.Y) / (j.Y - i.Y) + i.X)
            {
                inside = !inside;
            }
        }
    }
}
