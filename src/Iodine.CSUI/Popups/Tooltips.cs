using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// Represents how tooltips look and where they go: what <see cref="NodeExtensions.Tooltip(Node, TooltipStyle, string)"/>
/// shows a node's text in. A skin has one, and every tooltip shares it.
/// </summary>
/// <remarks>
/// <code>
/// static readonly TooltipStyle Hint = new(static tip =&gt; Div().P(6).Rounded(4).Bg(static t =&gt; t.Text)
///     .Child(Text(() =&gt; tip.Text)).Opacity(() =&gt; tip.Status is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, 80))
/// {
///     Place = new PositionerOptions { Side = Side.Top, SideOffset = 6 },
/// };
///
/// Div().Flex1().Tooltip(Hint, () =&gt; $"{month.Name}: {month.Total}");
/// </code>
/// </remarks>
public sealed class TooltipStyle
{
    internal readonly Func<ShownTooltip, Node> Surface;

    /// <summary>Initializes a new instance of the <see cref="TooltipStyle"/> class.</summary>
    /// <param name="surface">Builds the tooltip's box for what it shows. It runs as a tooltip opens; while the pointer goes
    /// from one node to the next, the box stays and what it reads of the <see cref="ShownTooltip"/> changes.</param>
    public TooltipStyle(Func<ShownTooltip, Node> surface) => Surface = surface;

    /// <summary>Gets or initializes where a tooltip goes against its node.</summary>
    /// <value>The placement; centred over the node by default.</value>
    public PositionerOptions Place { get; init; } = new();

    /// <summary>Gets or initializes how long the pointer rests on a node before its tooltip opens.</summary>
    /// <value>The delay, or <see langword="null"/>, the default, for the platform's.</value>
    public TimeSpan? Delay { get; init; }
}

/// <summary>Represents the tooltip a window shows now, for a <see cref="TooltipStyle"/> to build its box from. Its properties are read as signals.</summary>
public sealed class ShownTooltip
{
    readonly Popup _popup;
    readonly Memo<string> _text;
    string _last = "";

    internal ShownTooltip(Popup popup)
    {
        _popup = popup;
        _text = Memo(Say);
    }

    /// <summary>Gets what the tooltip says.</summary>
    /// <value>The text of the node it is open on; the last one while it closes.</value>
    public string Text => _text.Value;

    /// <summary>Gets where the tooltip is in opening or closing.</summary>
    /// <value>The transition status.</value>
    public TransitionStatus Status => _popup.Status;

    /// <summary>Gets where the tooltip was placed.</summary>
    /// <value>The side and alignment it took, the room it has and its transform origin.</value>
    public AnchorPlacement Placement => _popup.Placement;

    /// <summary>Gets the node the tooltip is open on.</summary>
    /// <value>The node, or <see langword="default"/> while it is closed.</value>
    public Node Trigger => _popup.ActiveTrigger;

    string Say() => _popup.ActiveTip?.Say() is { Length: > 0 } text ? _last = text : _last;
}

public static partial class NodeExtensions
{
    /// <summary>Gives a node a tooltip: a few words beside it once the pointer rests on it, or as it takes focus from the keyboard.</summary>
    /// <remarks>
    /// <para>The node stays as it is, in its place, and hundreds of them cost little: a window has one tooltip, made the
    /// first time one opens, which goes from node to node. Going straight from one to the next shows the next at once.</para>
    /// <para>It closes as the pointer leaves the node and the tooltip, as focus leaves, on Escape, on a press, and once the
    /// node is hidden, scrolled out of sight or disabled. Of two nodes that have one, the inner shows. A disabled node shows
    /// none, and a finger opens none. It adds nothing for
    /// assistive technology: name the node itself (<see cref="Label(Node, string)"/>). For a tooltip with more in it than
    /// words, <c>Iodine.Headless.CSUI</c> has <c>Tooltip</c>.</para>
    /// </remarks>
    /// <param name="node">The node.</param>
    /// <param name="style">How the tooltip looks. Keep one for all of them: another for each would be built again at each node.</param>
    /// <param name="text">What it says. An empty one shows no tooltip.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Tooltip(this Node node, TooltipStyle style, string text)
    {
        node.Store.SetTip(node, style, text);
        return node;
    }

    /// <summary>Gives a node a tooltip whose words are worked out while it shows.</summary>
    /// <remarks><inheritdoc cref="Tooltip(Node, TooltipStyle, string)" path="/remarks/node()"/></remarks>
    /// <param name="node">The node.</param>
    /// <param name="style">How the tooltip looks. Keep one for all of them: another for each would be built again at each node.</param>
    /// <param name="text">Computes what it says, read as a signal while the tooltip is open and not before. An empty text
    /// shows no tooltip, and closes one that is open.</param>
    /// <returns><paramref name="node"/>, for chaining.</returns>
    public static Node Tooltip(this Node node, TooltipStyle style, Func<string> text)
    {
        node.Store.SetTip(node, style, text);
        return node;
    }
}

/// <summary>A node with a tooltip: the trigger of its window's one tooltip, with what it says there and how it looks.</summary>
internal sealed class TipTrigger : PopupTrigger
{
    public readonly TooltipStyle Style;
    readonly object _says;
    readonly Owner _owner;

    public TipTrigger(Node node, TooltipStyle style, object says, Owner owner) : base(node)
    {
        (Style, _says, _owner) = (style, says, owner);
        OpensOnHover = ClosesOnPress = true;
    }

    /// <summary>What the node's tooltip says now, worked out with the contexts the node was made in.</summary>
    public string Say() => _says as string ?? Graph.Current.SeenFrom(_owner, (Func<string>)_says);

    public TipLook Look => new(Style, Graph.Current.FrameAt(_owner.IsDisposed ? 0 : _owner.Id));
}

/// <summary>What a tooltip's box is built for: nodes with the same look, in the same contexts, share one.</summary>
internal readonly record struct TipLook(TooltipStyle Style, ContextFrame? Seen);

/// <summary>
/// The one tooltip of a window, made once the pointer or focus first comes to a node that has one. Its parts go just after
/// the node it is open on, as a popup of that node's own would be, so what holds the node holds them: a dialog, a popover a
/// press outside closes, a view the wheel scrolls.
/// </summary>
internal sealed class WindowTips : IFreeWatcher
{
    readonly SignalWindow _window;
    readonly UiStore _store;
    readonly Popup _popup;
    readonly ShownTooltip _shown;
    readonly Node _host;
    readonly Owner _owner;
    Node _beside, _seen;

    public static WindowTips Make(SignalWindow window, UiStore store, Owner windowOwner)
    {
        var owner = store.Graph.CreateOwner(windowOwner.Id);
        return store.Graph.RunWithOwner(owner, (window, store, owner), static a => new WindowTips(a.window, a.store, a.owner));
    }

    WindowTips(SignalWindow window, UiStore store, Owner owner)
    {
        (_window, _store, _owner) = (window, store, owner);
        _popup = new Popup(Signal(false))
        {
            Tips = this,
            DefaultSide = Side.Top,
            OpensOnFocus = true,
            Instants = PopupInstants.Hint,
            OnChange = Asked,
        };
        _shown = new ShownTooltip(_popup);
        _host = _popup.TipPortal(Build);
        store.Watch(_host, this);
        Effect(CloseOnNothing);
        OnCleanup(Close);
    }

    /// <summary>What the tooltip says while it is open, or null, for tests.</summary>
    internal string? Said => _popup.IsOpenNow ? _shown.Text : null;

    /// <summary>Whether a node is the tooltip's own, shown now.</summary>
    public bool Holds(int id) => _beside != default && _store.Within(id, _host.Id);

    public void Pointer(TipTrigger? over, in WindowPointerEvent e)
    {
        Ready(over);
        _popup.Hovering(over);
        _popup.Pointer(e);
    }

    public void Focus(Node focused)
    {
        Ready(_store.TipOf(focused));
        _popup.Focus(focused);
    }

    public bool Key(in KeyDownEvent k) => _popup.Key(k);

    /// <summary>The trigger that is <paramref name="node"/>, as the popup asks.</summary>
    public PopupTrigger? Find(Node node) => _store.TipOf(node);

    /// <summary>The nearest trigger that is or holds <paramref name="node"/>, as the popup asks.</summary>
    public PopupTrigger? Around(Node node)
    {
        for (int id = node.Id; id != 0; id = _store.Tree.Parent(id))
        {
            if (_store.TipOf(id) is { } tip)
            {
                return tip;
            }
        }

        return null;
    }

    /// <summary>The tooltip opens on <paramref name="trigger"/>, or goes to it: its parts go after that node.</summary>
    public void Beside(Node trigger)
    {
        if (_beside == trigger)
        {
            return;
        }

        Leave();
        _store.Follow(trigger, _host);
        _beside = trigger;
        _store.ReshapeBelow(_host.Id);
    }

    /// <summary>The tooltip has closed: its parts are in no tree until it opens again.</summary>
    public void Leave()
    {
        if (_beside == default)
        {
            return;
        }

        _store.Unfollow(_beside, _host);
        _beside = default;
    }

    /// <summary>The node the tooltip was open on was freed, and with it the tooltip's parts: the next to open makes another.</summary>
    void IFreeWatcher.Freed(Node node) => _owner.Dispose();

    void Close()
    {
        _window.Forget(this);
        _store.Unwatch(_host, this);
        _store.UnwatchAnchor(_popup);
        if (_host.IsAlive)
        {
            Leave();
            _store.FreeSubtree(_host.Id);
        }
    }

    void Ready(TipTrigger? tip)
    {
        if (tip is not null)
        {
            _popup.HoverDelay = tip.Style.Delay ?? PlatformConventions.Current.TooltipDelay;
        }
    }

    /// <summary>A node was disabled: the tooltip closes if it is that one's, or one's that it holds.</summary>
    public void Disabled(int id)
    {
        if (_popup.IsOpenNow && _popup.ActiveTriggerNow is { IsAlive: true } trigger && _store.Within(trigger.Id, id))
        {
            _popup.Request(false, new ChangeDetails(ChangeReason.Disabled));
        }
    }

    void Asked(bool open, ref ChangeDetails details)
    {
        if (!open || _store.TipOf(details.Trigger) is not { } tip || tip.Say().Length > 0 && !_store.IsDisabled(tip.Node.Id))
        {
            return;
        }

        details.Cancel();
        _popup.Request(false, new ChangeDetails(details.Reason, details.Pointer));
    }

    /// <summary>
    /// Follows what the tooltip says and whether its node shows, and closes it without words or once the node is out of sight.
    /// Focus opens it on a node that is still to be scrolled to, so one not seen yet isn't out of sight.
    /// </summary>
    void CloseOnNothing()
    {
        if (!_popup.Open || _popup.ActiveTip is not { Node.IsAlive: true } tip)
        {
            _seen = default;
            return;
        }

        bool shows = tip.Node.IsShowing();
        if (shows)
        {
            _seen = tip.Node;
        }

        if (tip.Say().Length > 0 && (shows || _seen != tip.Node))
        {
            return;
        }

        using (UntrackScope())
        {
            _popup.Hide();
        }
    }

    Node Build(TipLook look)
    {
        var graph = _store.Graph;
        return graph.RunWithOwner(graph.CreateOwnerSeeing(look.Seen), (Tips: this, look.Style), static a =>
            a.Tips._popup.Positioner(Div(), a.Style.Place).Child(a.Tips._popup.Surface(a.Style.Surface(a.Tips._shown), Role.Unknown)));
    }
}

internal sealed partial class UiStore
{
    /// <summary>The nodes with a tooltip. A table of its own, as few nodes have one, and all an unopened tooltip is.</summary>
    Dictionary<int, TipTrigger>? _tips;

    /// <summary>Whether any node has a tooltip: until then, the pointer and focus look for none.</summary>
    internal bool HasTips => _tips is { Count: > 0 };

    internal void SetTip(Node node, TooltipStyle style, object says)
    {
        int id = Check(node);
        (_tips ??= [])[id] = new TipTrigger(node, style, says, Graph.CurrentOwnerHandle);
        GainHandler(id, UiFlags.Input);
    }

    internal TipTrigger? TipOf(int id) =>
        _tips is { Count: > 0 } table && (Ui[id].Flags & UiFlags.Input) != 0 ? table.GetValueOrDefault(id) : null;

    internal TipTrigger? TipOf(Node node) => node.IsAlive ? TipOf(node.Id) : null;

    internal void TellFocus(SignalWindow window, Node now)
    {
        if (HasTips)
        {
            window.FocusTips(now);
        }

        WindowFocus(window, now);
    }
}

public sealed partial class SignalWindow
{
    WindowTips? _tips;

    /// <summary>The window's tooltip as it is made, for tests that it is made late and once.</summary>
    internal WindowTips? Tips => _tips;

    internal void Forget(WindowTips tips)
    {
        if (_tips == tips)
        {
            _tips = null;
        }
    }

    void PointAtTips(in WindowPointerEvent e)
    {
        var over = e.Phase == PointerPhase.Leave ? null : HoveredTip();
        if (_tips is null && (over is null || e.Pointer == PointerKind.Touch))
        {
            return;
        }

        (_tips ??= WindowTips.Make(this, _store, _owner)).Pointer(over, in e);
    }

    internal void FocusTips(Node now)
    {
        if (_tips is null && _store.TipOf(now) is null)
        {
            return;
        }

        (_tips ??= WindowTips.Make(this, _store, _owner)).Focus(now);
    }

    /// <summary>The innermost node under the pointer that has a tooltip and isn't disabled, or null over the tooltip itself.</summary>
    TipTrigger? HoveredTip()
    {
        for (int i = _hovered.Count - 1; i >= 0; i--)
        {
            var (id, gen) = _hovered[i];
            if (!_store.Tree.IsLive(id, gen))
            {
                continue;
            }

            if (_tips is { } tips && tips.Holds(id))
            {
                return null;
            }

            if (_store.TipOf(id) is { } tip && !_store.IsDisabled(id))
            {
                return tip;
            }
        }

        return null;
    }
}
