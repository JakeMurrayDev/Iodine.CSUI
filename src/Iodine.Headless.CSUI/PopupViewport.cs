using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

/// <summary>
/// The box a popup shared by several triggers shows its content in, built for the trigger it is open on. Moving to
/// another trigger while it shows, the content built for the last one stays a moment, laid over the new one, inert and
/// ending, while the new one starts and the popup's size moves from the one to the other.
/// </summary>
/// <remarks>
/// Made each time the popup's content is built, so what it runs goes with that content. At most two contents show: a
/// move made while one is still leaving drops that one at once, as Base UI does.
/// </remarks>
internal sealed class PopupViewport
{
    sealed class Slot(Node trigger, bool enters)
    {
        public readonly Node Trigger = trigger;
        public readonly bool Enters = enters;
        public readonly Signal<bool> Current = Signal(true);
        public Presence? Presence;
        public Node Node;
        public Size Left;
    }

    readonly Popup _store;
    readonly Signal<ActivationDirection> _direction;
    readonly Func<Node, Node> _content;
    readonly PopupSizes _sizes;
    readonly Signal<IReadOnlyList<Slot>> _slots = Signal<IReadOnlyList<Slot>>(Array.Empty<Slot>());
    readonly FrameCallback _prune;
    Slot? _previous, _current;
    bool _closed;

    PopupViewport(Popup store, Signal<ActivationDirection> direction, Func<Node, Node> content)
    {
        _store = store;
        _direction = direction;
        _content = content;
        _sizes = new PopupSizes(store);
        _prune = EveryFrame(_ => Prune());
        _prune.Pause();
    }

    /// <summary>Makes <paramref name="node"/> the viewport of <paramref name="store"/>'s popup.</summary>
    public static PopupViewport Make(Popup store, Signal<ActivationDirection> direction, Node node, Func<Node, Node> content)
    {
        var viewport = new PopupViewport(store, direction, content);
        if (store.PositionerNode is { IsAlive: true } positioner)
        {
            viewport._sizes.Positioner(positioner);
        }

        node.StyleRef.Position = Position.Relative;
        node.For(viewport._slots, viewport.Build);
        Effect(viewport.Follow);
        OnCleanup(() => direction.Value = ActivationDirection.None);
        return viewport;
    }

    /// <summary>Makes the popup's surface the box whose size moves between contents.</summary>
    public void Popup(Node node) => _sizes.Popup(node);

    void Follow()
    {
        var trigger = _store.ActiveTrigger;
        bool open = _store.Open;
        using (UntrackScope())
        {
            if (!open)
            {
                _closed = true;
                return;
            }

            bool reopened = _closed;
            _closed = false;
            if (_current is { } c && c.Trigger == trigger)
            {
                return;
            }

            if (_current is null || reopened)
            {
                _previous = null;
                _direction.Value = ActivationDirection.None;
                _current = new Slot(trigger, enters: false);
                _slots.Value = new[] { _current };
                return;
            }

            using (BatchScope())
            {
                _direction.Value = Between(_current.Trigger, trigger);
                _sizes.Measure();
                var leaving = _current;
                leaving.Left = leaving.Node.IsAlive ? new Size(leaving.Node.Layout.Width, leaving.Node.Layout.Height) : default;
                leaving.Current.Value = false;
                _previous = leaving;
                _current = new Slot(trigger, enters: true);
                _slots.Value = new[] { leaving, _current };
            }
            _prune.Resume();
        }
    }

    Node Build(Slot slot)
    {
        var presence = slot.Presence = new Presence(() => slot.Current.Value) { AnimateInitialOpen = slot.Enters };
        var node = slot.Node = _content(slot.Trigger);
        var own = node.Style;
        node.Bind(() => !slot.Current.Value, (n, leaving) =>
        {
            ref var s = ref n.StyleRef;
            s.Position = leaving ? Position.Absolute : own.Position;
            s.Inset.Top = leaving ? 0 : own.Inset.Top;
            s.Inset.Left = leaving ? 0 : own.Inset.Left;
            s.Width = leaving && slot.Left.Width > 0 ? Length.Px(slot.Left.Width) : own.Width;
            s.Height = leaving && slot.Left.Height > 0 ? Length.Px(slot.Left.Height) : own.Height;
            n.Inert(leaving);
        });
        return presence.Part(node);
    }

    void Prune()
    {
        if (_previous is { } p && p.Presence is { } presence)
        {
            using (UntrackScope())
            {
                if (presence.Mounted)
                {
                    return;
                }
            }
        }

        _prune.Pause();
        if (_previous is not null && _current is not null)
        {
            _previous = null;
            _slots.Value = new[] { _current };
        }
    }

    static ActivationDirection Between(Node from, Node to)
    {
        if (!from.IsAlive || !to.IsAlive)
        {
            return ActivationDirection.None;
        }

        var a = from.WindowBounds().Box;
        var b = to.WindowBounds().Box;
        float dx = b.X + b.Width / 2 - (a.X + a.Width / 2), dy = b.Y + b.Height / 2 - (a.Y + a.Height / 2);
        if (MathF.Abs(dx) > 5)
        {
            return dx < 0 ? ActivationDirection.Left : ActivationDirection.Right;
        }

        if (MathF.Abs(dy) > 5)
        {
            return dy < 0 ? ActivationDirection.Up : ActivationDirection.Down;
        }

        return ActivationDirection.None;
    }
}
