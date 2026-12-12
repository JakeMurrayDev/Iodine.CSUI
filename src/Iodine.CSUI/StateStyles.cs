using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// States a node can be in, each of which can restyle it (see <see cref="NodeExtensions.When"/>). The window sets the
/// interaction states (<see cref="Hover"/> to <see cref="DragOver"/>) as the pointer, keys and focus move, and
/// <see cref="NodeExtensions.Disabled(Node, bool, Action{StyleScope}?)"/> sets <see cref="Disabled"/>. The component
/// states, from <see cref="Highlighted"/> to <see cref="Invalid"/>, say what a control holds or shows; a component
/// sets them with <see cref="NodeExtensions.State(Node, NodeStates, Func{bool})"/>, or through the accessibility
/// setters that mean the same (<c>Checked</c>, <c>Expanded</c>, <c>Selected</c>).
/// <para>Variants apply in the order of these values, so a later state's style wins where two set the same
/// property: a component state over an interaction state, a transition's starting or ending style over the state it
/// moves from, and disabled over everything.</para>
/// </summary>
[Flags]
public enum NodeStates : uint
{
    None = 0,
    /// <summary>The pointer is over the node, and nothing drawn above it.</summary>
    Hover = 1,
    /// <summary>The node or something inside it has focus.</summary>
    FocusWithin = 2,
    /// <summary>The node has focus.</summary>
    Focused = 4,
    /// <summary>The node has focus from the keyboard (or is a text field): where a focus ring belongs.</summary>
    FocusVisible = 8,
    /// <summary>The node is pressed: the primary button went down on it and is still held, or Space while it has focus.</summary>
    Active = 16,
    /// <summary>Something that can be dropped on the node is dragged over it.</summary>
    DragOver = 32,

    /// <summary>The item a list, menu or group is on, from the arrow keys or the pointer, whether or not it has focus.</summary>
    Highlighted = 1 << 6,
    /// <summary>What the node opens is open (a trigger), or the node itself is open (a popup, a panel, a disclosure).</summary>
    Open = 1 << 7,
    /// <summary>Switched on: a check box, switch, radio button, toggle or checkable menu item.</summary>
    Checked = 1 << 8,
    /// <summary>Neither on nor off: a check box standing for a group that is partly checked, or a progress bar with no value.</summary>
    Indeterminate = 1 << 9,
    /// <summary>The chosen one in its list or group: a tab, an option, a toggle group's pressed item.</summary>
    Selected = 1 << 10,
    /// <summary>Just mounted or opened: for one frame, so a style transition can move from what this sets.</summary>
    Starting = 1 << 11,
    /// <summary>Closing: until the node's transitions end and it leaves the tree, so a transition can move to what this sets.</summary>
    Ending = 1 << 12,
    /// <summary>Its value can be read and focused but not changed.</summary>
    ReadOnly = 1 << 13,
    /// <summary>A value must be given before its form is sent.</summary>
    Required = 1 << 14,
    /// <summary>Its value is not empty.</summary>
    Filled = 1 << 15,
    /// <summary>Its value was changed since it was shown.</summary>
    Dirty = 1 << 16,
    /// <summary>It had focus and lost it.</summary>
    Touched = 1 << 17,
    /// <summary>Its value was checked and passed.</summary>
    Valid = 1 << 18,
    /// <summary>Its value was checked and failed.</summary>
    Invalid = 1 << 19,
    /// <summary>What it tracks has finished: a progress bar at its maximum.</summary>
    Complete = 1 << 20,
    /// <summary>Being dragged: a slider's thumb, a number field's scrub area while it scrubs.</summary>
    Dragging = 1 << 21,
    /// <summary>Its scroll view is moving because its user scrolled it, and for a moment after: a scroll area's parts, a scrollbar for its own axis.</summary>
    Scrolling = 1 << 22,
    /// <summary>
    /// It opens, closes or changes without its transition, as the app or its user would expect it to (a tooltip opening
    /// at once beside one just shown, a popup dismissed with Escape): a transition set on a node that holds this jumps to
    /// its end instead of moving there.
    /// </summary>
    Instant = 1 << 23,
    /// <summary>It is inside another of its kind: a dialog opened from a dialog, a drawer from a drawer.</summary>
    Nested = 1 << 24,
    /// <summary>Another of its kind opened from it is open: a dialog under a dialog opened from it.</summary>
    NestedOpen = 1 << 25,

    /// <summary>The node is disabled: it and what it holds take no pointer, key or focus events.</summary>
    Disabled = 1u << 31,
}

/// <summary>
/// The style a state's variant writes to: the fluent style methods work on it as on a node, and what they set
/// wins over the node's own style while the state lasts. One per thread, reused.
/// </summary>
public sealed class StyleScope : IStyled
{
    internal Style Value;
    Memo<Theme>? _provided;
    Theme? _theme;

    public ref Style StyleRef => ref Value;

    /// <summary>
    /// The theme of the node being styled: the one provided above where it was built, else the app's. Reading
    /// <see cref="Themes.Current"/> in a state style gives the same.
    /// </summary>
    public Theme Theme => _theme ??= _provided is { } m && !m.IsDisposed ? m.Peek() : Themes.AppNow;

    internal void Begin(in Style style, Memo<Theme>? provided)
    {
        Value = style;
        _provided = provided;
        _theme = null;   // looked up when a variant asks
    }
}

/// <summary>
/// A node whose style changes with its state. Writes to its style go to <see cref="Base"/>; the style the tree
/// lays out and paints is the base with each variant whose states are all on applied over it, in the order of
/// <see cref="NodeStates"/> (so pressed wins over hovered, and disabled over everything), then as declared.
/// </summary>
internal sealed class StateStyles
{
    public Style Base;
    public NodeStates On;
    public bool Queued;
    public bool Probed;   // its focus variants looked at for an outline of its own (see Resolve)
    /// <summary>The theme provided where the node was built, or null for the app's.</summary>
    public Memo<Theme>? Theme;
    public readonly List<(NodeStates When, Action<StyleScope> Apply)> Variants = new(2);

    public void Add(NodeStates when, Action<StyleScope> apply)
    {
        int at = Variants.Count;
        while (at > 0 && Rank(Variants[at - 1].When) > Rank(when))
        {
            at--;
        }

        Variants.Insert(at, (when, apply));
        Probed = false;
    }

    static int Rank(NodeStates s) => s == 0 ? 0 : 32 - BitOperations.LeadingZeroCount((uint)s);
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, StateStyles> _states = new();
    readonly List<(int Id, int Gen)> _stateQueue = new();
    readonly StyleScope _scope = new();
    int _disabled;   // nodes disabled now: while none are, events skip looking for one

    internal bool StatesQueued => _stateQueue.Count > 0;
    internal bool AnyDisabled => _disabled > 0;

    /// <summary>Make <paramref name="n"/> follow its states, and add a variant.</summary>
    internal void AddVariant(Node n, NodeStates when, Action<StyleScope> apply)
    {
        int id = Check(n);
        var ss = StatesOf(id);
        ss.Add(when, apply);
        QueueState(id, ss);
    }

    StateStyles StatesOf(int id)
    {
        ref var ui = ref Ui[id];
        if ((ui.Flags & UiFlags.StateStyled) != 0)
        {
            return _states[id];
        }

        var ss = new StateStyles { Base = Tree.StyleOf(id), Theme = Themes.Provided.Value };
        // A bound background becomes part of the base, so a variant's background can win over it.
        bool moved = (ui.Flags & (UiFlags.OwnBackground | UiFlags.OwnTextColor)) != 0;
        if ((ui.Flags & UiFlags.OwnBackground) != 0)
        {
            ss.Base.Background = _backgrounds[ui.Background];
            FreeBackground(ui.Background);
            ui.Flags &= ~UiFlags.OwnBackground;
        }
        if ((ui.Flags & UiFlags.OwnTextColor) != 0)
        {
            ss.Base.TextColor = _backgrounds[ui.TextColor];
            FreeBackground(ui.TextColor);
            ui.Flags &= ~UiFlags.OwnTextColor;
        }
        if ((ui.Flags & UiFlags.Hovered) != 0)
        {
            ss.On |= NodeStates.Hover;
        }

        if ((ui.Flags & UiFlags.Focused) != 0)
        {
            ss.On |= NodeStates.Focused;
        }

        _states[id] = ss;
        ui.Flags |= UiFlags.StateStyled;
        // The node no longer holds those colours itself: work its style out again, or it draws without them until
        // a state changes (a component state set to what it already is, as a slider's track starts, changes none).
        if (moved)
        {
            QueueState(id, ss);
        }

        return ss;
    }

    /// <summary>The style a state-styled node's own writes go to. Its tree style follows at the next frame.</summary>
    internal ref Style BaseStyle(int id)
    {
        var ss = _states[id];
        QueueState(id, ss);
        return ref ss.Base;
    }

    void QueueState(int id, StateStyles ss)
    {
        if (ss.Queued)
        {
            return;
        }

        ss.Queued = true;
        _stateQueue.Add((id, Tree.Generation(id)));
    }

    /// <summary>Turn states on or off for a node. Only state-styled and disabled nodes keep states.</summary>
    internal void SetState(int id, NodeStates state, bool on)
    {
        if ((Ui[id].Flags & UiFlags.StateStyled) == 0)
        {
            return;
        }

        var ss = _states[id];
        var next = on ? ss.On | state : ss.On & ~state;
        if (next == ss.On)
        {
            return;
        }

        ss.On = next;
        QueueState(id, ss);
    }

    /// <summary>The component states: what a control holds or shows, set by the control rather than the window.</summary>
    internal const NodeStates ComponentStates = (NodeStates)0x03FF_FFC0;

    /// <summary>The component states an assistive technology reports, read from here into the accessibility tree.</summary>
    internal const NodeStates AccessibleStates = NodeStates.ReadOnly | NodeStates.Required | NodeStates.Invalid;

    /// <summary>
    /// Set the component states in <paramref name="mask"/> to those of <paramref name="on"/>. The node keeps its
    /// states from now on, so a variant added later sees them.
    /// </summary>
    internal void SetComponentStates(Node n, NodeStates mask, NodeStates on)
    {
        int id = Check(n);
        var ss = StatesOf(id);
        var next = ss.On & ~mask | on & mask;
        if (next == ss.On)
        {
            return;
        }

        bool accessible = ((next ^ ss.On) & AccessibleStates) != 0;
        ss.On = next;
        QueueState(id, ss);
        if (accessible)
        {
            AccessVersion++;
            Tree.MarkChanged(id, ChangeMarks.States);
        }
    }

    internal NodeStates StatesNow(int id) =>
        (Ui[id].Flags & UiFlags.StateStyled) != 0 ? _states[id].On : NodeStates.None;

    /// <summary>Disable or enable a node: it and what it holds stop taking events, and its Disabled variants apply.</summary>
    internal void SetDisabled(Node n, bool disabled)
    {
        int id = Check(n);
        ref var ui = ref Ui[id];
        if (((ui.Flags & UiFlags.Disabled) != 0) == disabled)
        {
            return;
        }

        if (disabled) { ui.Flags |= UiFlags.Disabled; _disabled++; }
        else { ui.Flags &= ~UiFlags.Disabled; _disabled--; }
        Tree.MarkChanged(id, ChangeMarks.StatesWithin);   // it and what it holds read as disabled, which may not look any different
        SetState(id, NodeStates.Disabled, disabled);
        if (disabled && FindWindow(id) is { } window)
        {
            window.Disabled(id);
        }
    }

    /// <summary>Whether <paramref name="id"/> or a node holding it is disabled.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsDisabled(int id) => _disabled > 0 && DisabledSlow(id);

    bool DisabledSlow(int id)
    {
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if ((Ui[n].Flags & UiFlags.Disabled) != 0)
            {
                return true;
            }
        }

        return false;
    }

    SignalWindow? FindWindow(int id) => _windows.TryGetValue(RootOf(id), out var w) ? w : null;

    /// <summary>Work out the style of every node whose states or base changed, before layout.</summary>
    internal void ResolveStates()
    {
        if (_stateQueue.Count == 0)
        {
            return;
        }
        // A variant reading Themes.Current gets its node's theme, as one reading the scope's does.
        Themes.Styling = _scope;
        try
        {
            for (int i = 0; i < _stateQueue.Count; i++)
            {
                var (id, gen) = _stateQueue[i];
                if (!Tree.IsLive(id, gen) || (Ui[id].Flags & UiFlags.StateStyled) == 0)
                {
                    continue;
                }

                var ss = _states[id];
                ss.Queued = false;
                Resolve(id, ss);
            }
        }
        finally { Themes.Styling = null; }
        _stateQueue.Clear();
    }

    void Resolve(int id, StateStyles ss)
    {
        var scope = _scope;
        if (!ss.Probed)
        {
            // A focus style that draws an outline is the node's own focus ring: it holds no default one ready.
            ss.Probed = true;
            foreach (var (when, apply) in ss.Variants)
            {
                if ((when & (NodeStates.Focused | NodeStates.FocusVisible | NodeStates.FocusWithin)) == 0)
                {
                    continue;
                }

                scope.Begin(ss.Base, ss.Theme);
                apply(scope);
                if (scope.Value.Outline != ss.Base.Outline) { Ui[id].Flags |= UiFlags.NoFocusRing; break; }
            }
        }
        scope.Begin(ss.Base, ss.Theme);
        foreach (var (when, apply) in ss.Variants)
        {
            if ((ss.On & when) == when)
            {
                apply(scope);
            }
        }

        ref readonly var current = ref Tree.StyleOf(id);
        // A transitioned property may have a new target, even one equal to what it shows now: it moves there.
        TransitionStyleWritten(id);
        int change = Change(in current, in scope.Value);
        if (change == 0)
        {
            return;
        }

        bool reshape = change == 3 && current.ShapeKey != scope.Value.ShapeKey;
        Tree.MutableStyle(id) = scope.Value;
        Tree.ShareStyle(id);
        if (change == 1)
        {
            InvalidateBox(id);
        }
        else if (change == 2)
        {
            InvalidatePaint(id);
        }
        else
        {
            Tree.MarkDirty(id);
        }

        if (reshape)
        {
            ReshapeBelow(id);
        }
    }

    /// <summary>0: the same; 1: only the box's colours (restyled in place); 2: only what paint reads; 3: layout too.</summary>
    static int Change(in Style a, in Style b)
    {
        // Compared by their bytes, as the style table does: field by field, three comparisons cost more than the restyle.
        if (Style.SameBytes(in a, in b))
        {
            return 0;
        }

        var t = a;
        t.Background = b.Background;
        t.BackgroundGradient = b.BackgroundGradient;
        t.HoverBackground = b.HoverBackground;
        t.BorderColor = b.BorderColor;
        t.Outline = t.Outline with { Color = b.Outline.Color };
        if (Style.SameBytes(in t, in b))
        {
            return 1;
        }

        t.Outline = b.Outline;
        t.CornerRadii = b.CornerRadii;
        t.Shadow = b.Shadow;
        t.Cursor = b.Cursor;
        t.TextColor = b.TextColor;
        return Style.SameBytes(in t, in b) ? 2 : 3;
    }

    /// <summary>Work out every state-styled node again (its variants may read the theme, which changed).</summary>
    internal void RequeueStates()
    {
        foreach (var (id, ss) in _states)
        {
            QueueState(id, ss);
        }

        RestyleRings();   // a ring that shows takes the new theme's focus colour
    }

    void FreeStates(int id, UiFlags f)
    {
        if ((f & UiFlags.StateStyled) != 0)
        {
            _states.Remove(id);
        }

        if ((f & UiFlags.Disabled) != 0)
        {
            _disabled--;
        }
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Restyle the node while all of <paramref name="states"/> are on: <c>.When(NodeStates.Hover | NodeStates.Focused, s => s.Bg(c))</c>.
    /// What <paramref name="style"/> sets wins over the node's own style, bound values included, until a state goes off.
    /// Variants apply in the order of <see cref="NodeStates"/>, so a pressed style wins over a hovered one.
    /// </summary>
    public static Node When(this Node node, NodeStates states, Action<StyleScope> style)
    {
        node.Store.AddVariant(node, states, style);
        return node;
    }

    /// <summary>Restyle while the pointer is over the node: <c>.Hover(s => s.Bg(accent).TextColor(white))</c>.</summary>
    public static Node Hover(this Node node, Action<StyleScope> style) => node.When(NodeStates.Hover, style);

    /// <summary>Restyle while the node is pressed.</summary>
    public static Node Active(this Node node, Action<StyleScope> style) => node.When(NodeStates.Active, style);

    /// <summary>Restyle while the node has focus.</summary>
    public static Node Focused(this Node node, Action<StyleScope> style) => node.When(NodeStates.Focused, style);

    /// <summary>Restyle while the node has focus from the keyboard: a focus ring that a click does not show.</summary>
    public static Node FocusVisible(this Node node, Action<StyleScope> style) => node.When(NodeStates.FocusVisible, style);

    /// <summary>Restyle while the node or something inside it has focus.</summary>
    public static Node FocusWithin(this Node node, Action<StyleScope> style) => node.When(NodeStates.FocusWithin, style);

    /// <summary>Restyle while something that can be dropped on the node is dragged over it.</summary>
    public static Node DragOver(this Node node, Action<StyleScope> style) => node.When(NodeStates.DragOver, style);

    /// <summary>
    /// Disable the node while <paramref name="disabled"/> is true: it and what it holds take no clicks, presses,
    /// pointer moves, keys, focus, actions or drags, and focus leaves it. <paramref name="style"/> restyles it meanwhile.
    /// </summary>
    public static Node Disabled(this Node node, Func<bool> disabled, Action<StyleScope>? style = null)
    {
        if (style != null)
        {
            node.When(NodeStates.Disabled, style);
        }

        return node.Bind(disabled, static (n, d) => n.Store.SetDisabled(n, d));
    }

    /// <summary>Disable the node (see <see cref="Disabled(Node, Func{bool}, Action{StyleScope}?)"/>).</summary>
    public static Node Disabled(this Node node, bool disabled = true, Action<StyleScope>? style = null)
    {
        if (style != null)
        {
            node.When(NodeStates.Disabled, style);
        }

        node.Store.SetDisabled(node, disabled);
        return node;
    }

    /// <summary>
    /// Turn component states on or off: <c>.State(NodeStates.Open, true)</c>. A control sets these for what it holds
    /// (checked, selected, open, invalid…) so its styles can follow with <see cref="When"/>; ReadOnly, Required and
    /// Invalid are also reported to assistive technology. The interaction states and Disabled belong to the window and
    /// <see cref="Disabled(Node, bool, Action{StyleScope}?)"/>, and are refused here.
    /// </summary>
    public static Node State(this Node node, NodeStates states, bool on = true)
    {
        CheckComponent(states);
        node.Store.SetComponentStates(node, states, on ? states : NodeStates.None);
        return node;
    }

    /// <summary>Component states that follow signals: on while <paramref name="on"/> returns true.</summary>
    public static Node State(this Node node, NodeStates states, Func<bool> on)
    {
        CheckComponent(states);
        return node.Bind(on, (n, v) => n.Store.SetComponentStates(n, states, v ? states : NodeStates.None));
    }

    /// <summary>
    /// Several component states from one binding: those of <paramref name="mask"/> that <paramref name="states"/>
    /// returns are on, the rest of <paramref name="mask"/> off. A part that mirrors its control's states (an
    /// indicator, a thumb) binds them all at once.
    /// </summary>
    public static Node State(this Node node, NodeStates mask, Func<NodeStates> states)
    {
        CheckComponent(mask);
        return node.Bind(states, (n, v) => n.Store.SetComponentStates(n, mask, v & mask));
    }

    static void CheckComponent(NodeStates states)
    {
        if (states == NodeStates.None || (states & ~UiStore.ComponentStates) != 0)
        {
            throw new ArgumentException(
                $"Iodine: Only component states ({NodeStates.Highlighted} to {NodeStates.NestedOpen}) can be set on a node; the window sets the others.",
                nameof(states));
        }
    }

    /// <summary>The node's states now, for nodes with state styles or a disabled state.</summary>
    public static NodeStates States(this Node node)
    {
        var store = node.Store;
        int id = store.Check(node);
        var s = store.StatesNow(id);
        if ((store.Ui[id].Flags & UiFlags.Disabled) != 0)
        {
            s |= NodeStates.Disabled;
        }

        return s;
    }
}
