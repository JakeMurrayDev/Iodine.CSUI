using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Specifies the states a node can be in, each of which can restyle it (see <see cref="NodeExtensions.When"/>).
/// </summary>
/// <remarks>
/// <para>The window sets the interaction states (<see cref="Hover"/> to <see cref="DragOver"/>) as the pointer, keys
/// and focus move, and <see cref="NodeExtensions.Disabled(Node, bool, Action{StyleScope}?)"/> sets
/// <see cref="Disabled"/>. The component states, from <see cref="Highlighted"/> to <see cref="NestedOpen"/>, say what a
/// control holds or shows; a component sets them with <see cref="NodeExtensions.State(Node, NodeStates, Func{bool})"/>,
/// or through the accessibility setters that mean the same (<c>Checked</c>, <c>Expanded</c>, <c>Selected</c>).</para>
/// <para>Variants apply in the order of these values, so a later state's style wins where two set the same property: a
/// component state over an interaction state, a transition's starting or ending style over the state it moves from, and
/// disabled over everything.</para>
/// </remarks>
[Flags]
public enum NodeStates : uint
{
    /// <summary>Specifies no state.</summary>
    None = 0,
    /// <summary>Specifies that the pointer is over the node, and nothing drawn above it.</summary>
    Hover = 1,
    /// <summary>Specifies that the node or something inside it has focus.</summary>
    FocusWithin = 2,
    /// <summary>Specifies that the node has focus.</summary>
    Focused = 4,
    /// <summary>
    /// Specifies that the node has focus from the keyboard, or is a text field with focus: where a focus ring belongs.
    /// </summary>
    FocusVisible = 8,
    /// <summary>
    /// Specifies that the node is pressed: the primary button went down on it and is still held, or Space while it has
    /// focus.
    /// </summary>
    Active = 16,
    /// <summary>Specifies that something that can be dropped on the node is dragged over it.</summary>
    DragOver = 32,

    /// <summary>
    /// Specifies the item a list, menu or group is on, from the arrow keys or the pointer, whether or not it has focus.
    /// </summary>
    Highlighted = 1 << 6,
    /// <summary>
    /// Specifies that what the node opens is open (a trigger), or that the node itself is open (a popup, a panel, a
    /// disclosure).
    /// </summary>
    Open = 1 << 7,
    /// <summary>
    /// Specifies a node switched on: a check box, switch, radio button, toggle or checkable menu item.
    /// </summary>
    Checked = 1 << 8,
    /// <summary>
    /// Specifies a node neither on nor off: a check box standing for a group that is partly checked, or a progress bar
    /// with no value.
    /// </summary>
    Indeterminate = 1 << 9,
    /// <summary>
    /// Specifies the chosen one in its list or group: a tab, an option, a toggle group's pressed item.
    /// </summary>
    Selected = 1 << 10,
    /// <summary>
    /// Specifies a node just mounted or opened, for one frame, so that a style transition can move from what this state
    /// sets.
    /// </summary>
    Starting = 1 << 11,
    /// <summary>
    /// Specifies a node closing, until its transitions end and it leaves the tree, so that a transition can move to
    /// what this state sets.
    /// </summary>
    Ending = 1 << 12,
    /// <summary>Specifies a node whose value can be read and focused but not changed.</summary>
    ReadOnly = 1 << 13,
    /// <summary>Specifies a node whose value must be given before its form is sent.</summary>
    Required = 1 << 14,
    /// <summary>Specifies a node whose value is not empty.</summary>
    Filled = 1 << 15,
    /// <summary>Specifies a node whose value was changed since it was shown.</summary>
    Dirty = 1 << 16,
    /// <summary>Specifies a node that had focus and lost it.</summary>
    Touched = 1 << 17,
    /// <summary>Specifies a node whose value was checked and passed.</summary>
    Valid = 1 << 18,
    /// <summary>Specifies a node whose value was checked and failed.</summary>
    Invalid = 1 << 19,
    /// <summary>Specifies a node whose task has finished: a progress bar at its maximum.</summary>
    Complete = 1 << 20,
    /// <summary>
    /// Specifies a node being dragged: a slider's thumb, a number field's scrub area while it scrubs.
    /// </summary>
    Dragging = 1 << 21,
    /// <summary>
    /// Specifies a node whose scroll view is moving because its user scrolled it, and for a moment after: a scroll
    /// area's parts, a scrollbar for its own axis.
    /// </summary>
    Scrolling = 1 << 22,
    /// <summary>
    /// Specifies a node that opens, closes or changes without its transition, as the app or its user would expect.
    /// </summary>
    /// <remarks>
    /// A tooltip opening at once beside one just shown, or a popup dismissed with Escape, holds it. A transition set on
    /// a node that holds this state jumps to its end instead of moving there.
    /// </remarks>
    Instant = 1 << 23,
    /// <summary>
    /// Specifies a node inside another of its kind: a dialog opened from a dialog, a drawer from a drawer.
    /// </summary>
    Nested = 1 << 24,
    /// <summary>
    /// Specifies a node from which another of its kind is open: a dialog under a dialog opened from it.
    /// </summary>
    NestedOpen = 1 << 25,
    /// <summary>
    /// Specifies a selected item whose list holds focus in the active window, so its selection shows as the one the keys
    /// act on: AppKit draws such rows in the accent color, and gray once focus leaves the list.
    /// </summary>
    Emphasized = 1 << 26,

    /// <summary>Specifies a disabled node: it and what it holds take no pointer, key or focus events.</summary>
    Disabled = 1u << 31,
}

/// <summary>
/// Represents the style a state's variant writes to: the fluent style methods work on it as on a node, and what they
/// set wins over the node's own style while the state lasts.
/// </summary>
/// <remarks>There is one per thread, reused for every variant.</remarks>
public sealed class StyleScope : IStyled
{
    internal Style Value;
    internal float? OpacityValue;
    internal Transform? TransformValue;
    Memo<Theme>? _provided;
    Theme? _theme;

    /// <summary>Initializes a new instance of the <see cref="StyleScope"/> class.</summary>
    /// <remarks>The window makes the scopes state styles write to; a scope made here styles no node.</remarks>
    public StyleScope()
    {
    }

    /// <inheritdoc />
    public ref Style StyleRef => ref Value;

    ref Style IStyled.Declare(Declared properties) => ref Value;

    /// <summary>Whether the node being styled reads from right to left.</summary>
    internal bool RightToLeft;

    bool IStyled.IsRightToLeft => RightToLeft;

    /// <summary>The styles of the store whose state styles these are, which its lists of grid tracks belong to.</summary>
    internal StyleTable? Lists;

    void IStyled.SetTracks(bool columns, ReadOnlySpan<GridTrack> tracks, bool fill) => GridTracks.Set(ref Value, Lists, columns, tracks, fill);

    /// <summary>
    /// Gets the theme of the node being styled: the one provided above where it was built, else the app's.
    /// </summary>
    /// <value>The node's theme. Reading <see cref="Themes.Current"/> in a state style gives the same.</value>
    public Theme Theme => _theme ??= _provided is { } m && !m.IsDisposed ? m.Peek() : Themes.AppNow;

    /// <summary>Draws the node and what it holds at an opacity while the state lasts, through its layer.</summary>
    /// <param name="opacity">The opacity, from 0 (invisible) to 1.</param>
    /// <returns>The scope.</returns>
    /// <remarks>
    /// The node's own opacity, set or bound with <see cref="NodeDrawing.Opacity(Node, float)"/>, shows again once the state
    /// ends. A <see cref="StyleProps.Opacity"/> transition on the node moves between the two in place, rewriting its layer.
    /// </remarks>
    public StyleScope Opacity(float opacity)
    {
        OpacityValue = opacity;
        return this;
    }

    /// <summary>Draws the node and what it holds through a transform while the state lasts: where it is drawn and hit, not its layout.</summary>
    /// <param name="transform">The transform.</param>
    /// <returns>The scope.</returns>
    /// <remarks>
    /// The node's own transform, set or bound with <see cref="NodeDrawing.Transform(Node, Iodine.CSUI.Transform)"/>, shows
    /// again once the state ends. A <see cref="StyleProps.Transform"/> transition on the node moves between the two in
    /// place, moving its live layer.
    /// </remarks>
    public StyleScope Transform(Transform transform)
    {
        TransformValue = transform;
        return this;
    }

    /// <summary>Draws the node and what it holds scaled about its centre while the state lasts, as a pressed button shrinks.</summary>
    /// <param name="scale">The scale: 1 is the node's own size.</param>
    /// <returns>The scope.</returns>
    public StyleScope Scale(float scale) => Transform(Iodine.CSUI.Transform.Scale(scale));

    internal void Begin(in Style style, Memo<Theme>? provided)
    {
        Value = style;
        OpacityValue = null;
        TransformValue = null;
        _provided = provided;
        _theme = null;
    }
}

/// <summary>The opacity and transform a state-styled node shows when no state sets them, kept once a variant does.</summary>
internal struct StateEffects
{
    public float BaseOpacity;
    public Transform? BaseTransform;
    public bool OpacityHeld, TransformHeld;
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
    public bool Probed;
    public bool Effects;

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
    Dictionary<int, StateEffects>? _stateEffects;
    readonly List<(int Id, int Gen)> _stateQueue = new();
    StyleScope Scope => field ??= new StyleScope { Lists = Tree.Styles };
    int _disabled;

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
        int declarations = FirstDeclaration(id);
        bool moved = (ui.Flags & (UiFlags.OwnBackground | UiFlags.OwnTextColor)) != 0;
        if ((ui.Flags & UiFlags.OwnBackground) != 0)
        {
            ss.Base.Background = _backgrounds[ui.Background];
            FreeBackground(ui.Background);
            ui.Flags &= ~UiFlags.OwnBackground;
        }
        ui.Background = declarations;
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
        Tree.MarkChanged(id, ChangeMarks.StatesWithin);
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
        Themes.Styling = Scope;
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
        var scope = Scope;
        scope.RightToLeft = Tree.IsRightToLeft(id);
        if (!ss.Probed)
        {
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

        if (ss.Effects || scope.OpacityValue != null || scope.TransformValue != null)
        {
            ResolveEffects(id, ss, scope);
        }

        ref readonly var current = ref Tree.StyleOf(id);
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
        else if (change == 4)
        {
            InvalidateBox(id);
            TextColorChanged(id);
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

    /// <summary>
    /// Show the opacity and transform the node's states set, or its own where none does. Its own are kept the first time
    /// a variant sets either, from what it shows then.
    /// </summary>
    void ResolveEffects(int id, StateStyles ss, StyleScope scope)
    {
        _stateEffects ??= new();
        ref var se = ref CollectionsMarshal.GetValueRefOrAddDefault(_stateEffects, id, out bool kept);
        if (!kept)
        {
            ref var now = ref EffectsOf(id);
            bool has = !Unsafe.IsNullRef(ref now);
            se.BaseOpacity = has ? now.Opacity : 1;
            se.BaseTransform = has ? now.Transform : null;
            ss.Effects = true;
        }

        float opacity = scope.OpacityValue ?? se.BaseOpacity;
        var transform = scope.TransformValue ?? se.BaseTransform;
        se.OpacityHeld = scope.OpacityValue != null;
        se.TransformHeld = scope.TransformValue != null;
        ref var e = ref EffectsOf(id);
        bool none = Unsafe.IsNullRef(ref e);
        if ((none ? 1 : e.Opacity) != opacity || (!none && !e.KeepLayer))
        {
            ShowOpacity(id, opacity, keepLayer: true);
            TransitionWritten(id, StyleProps.Opacity);
        }

        e = ref EffectsOf(id);
        var shown = Unsafe.IsNullRef(ref e) ? null : e.Transform;
        if (shown != (transform is { IsIdentity: true } ? null : transform))
        {
            ShowTransform(id, transform);
            TransitionWritten(id, StyleProps.Transform);
        }
    }

    /// <summary>
    /// A write to the opacity or transform of a node whose states set them: kept as its own, and shown unless a state
    /// holds its value now. Returns whether to show it.
    /// </summary>
    internal bool OwnEffectWritten(int id, float? opacity, Transform? transform, bool isTransform)
    {
        if ((Ui[id].Flags & UiFlags.StateStyled) == 0 || _stateEffects == null)
        {
            return true;
        }

        ref var se = ref CollectionsMarshal.GetValueRefOrNullRef(_stateEffects, id);
        if (Unsafe.IsNullRef(ref se))
        {
            return true;
        }

        if (isTransform)
        {
            se.BaseTransform = transform;
            return !se.TransformHeld;
        }

        se.BaseOpacity = opacity ?? 1;
        return !se.OpacityHeld;
    }

    /// <summary>
    /// 0: the same; 1: only the box's colours (restyled in place); 4: the box's colours and the text colour (the box
    /// and the text under it restyled in place); 2: only what paint reads; 3: layout too.
    /// </summary>
    static int Change(in Style a, in Style b)
    {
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

        t.TextColor = b.TextColor;
        if (Style.SameBytes(in t, in b))
        {
            return 4;
        }

        t.Outline = b.Outline;
        t.CornerRadii = b.CornerRadii;
        t.Shadow = b.Shadow;
        t.Cursor = b.Cursor;
        return Style.SameBytes(in t, in b) ? 2 : 3;
    }

    /// <summary>Work out every state-styled node again (its variants may read the theme, which changed).</summary>
    internal void RequeueStates()
    {
        foreach (var (id, ss) in _states)
        {
            QueueState(id, ss);
        }

        RestyleRings();
    }

    void FreeStates(int id, UiFlags f)
    {
        if ((f & UiFlags.StateStyled) != 0 && _states.Remove(id, out var ss) && ss.Effects)
        {
            _stateEffects!.Remove(id);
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
    /// Restyles the node while all of <paramref name="states"/> are on:
    /// <c>.When(NodeStates.Hover | NodeStates.Focused, s => s.Bg(c))</c>.
    /// </summary>
    /// <param name="node">The node to restyle.</param>
    /// <param name="states">The states that must all be on.</param>
    /// <param name="style">Writes the variant's style. What it sets wins over the node's own style, bound values
    /// included, until a state goes off.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// Variants apply in the order of <see cref="NodeStates"/>, so a pressed style wins over a hovered one; variants
    /// for the same states apply in the order written. The function is not a binding: it runs each time the node's
    /// style is worked out, and a signal it reads does not by itself restyle the node.
    /// </remarks>
    public static Node When(this Node node, NodeStates states, Action<StyleScope> style)
    {
        node.Store.AddVariant(node, states, style);
        return node;
    }

    /// <summary>
    /// Restyles the node while the pointer is over it: <c>.Hover(s => s.Bg(accent).TextColor(white))</c>.
    /// </summary>
    /// <param name="node">The node to restyle.</param>
    /// <param name="style">Writes the variant's style.</param>
    /// <returns>The node.</returns>
    public static Node Hover(this Node node, Action<StyleScope> style) => node.When(NodeStates.Hover, style);

    /// <summary>Restyles the node while it is pressed.</summary>
    /// <param name="node">The node to restyle.</param>
    /// <param name="style">Writes the variant's style.</param>
    /// <returns>The node.</returns>
    public static Node Active(this Node node, Action<StyleScope> style) => node.When(NodeStates.Active, style);

    /// <summary>Restyles the node while it has focus.</summary>
    /// <param name="node">The node to restyle.</param>
    /// <param name="style">Writes the variant's style.</param>
    /// <returns>The node.</returns>
    public static Node Focused(this Node node, Action<StyleScope> style) => node.When(NodeStates.Focused, style);

    /// <summary>
    /// Restyles the node while it has focus from the keyboard: a focus ring that a click does not show.
    /// </summary>
    /// <param name="node">The node to restyle.</param>
    /// <param name="style">Writes the variant's style.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A focus style that sets an outline is the node's own focus ring, drawn in place of the default one.
    /// </remarks>
    public static Node FocusVisible(this Node node, Action<StyleScope> style) => node.When(NodeStates.FocusVisible, style);

    /// <summary>Restyles the node while it or something inside it has focus.</summary>
    /// <param name="node">The node to restyle.</param>
    /// <param name="style">Writes the variant's style.</param>
    /// <returns>The node.</returns>
    public static Node FocusWithin(this Node node, Action<StyleScope> style) => node.When(NodeStates.FocusWithin, style);

    /// <summary>Restyles the node while something that can be dropped on it is dragged over it.</summary>
    /// <param name="node">The node to restyle.</param>
    /// <param name="style">Writes the variant's style.</param>
    /// <returns>The node.</returns>
    public static Node DragOver(this Node node, Action<StyleScope> style) => node.When(NodeStates.DragOver, style);

    /// <summary>
    /// Disables the node while <paramref name="disabled"/> is <see langword="true"/>: it and what it holds take no
    /// clicks, presses, pointer moves, keys, focus, actions or drags, and focus leaves it.
    /// </summary>
    /// <param name="node">The node to disable.</param>
    /// <param name="disabled">Computes whether the node is disabled.</param>
    /// <param name="style">Restyles the node while it is disabled, or <see langword="null"/> for no change.</param>
    /// <returns>The node.</returns>
    public static Node Disabled(this Node node, Func<bool> disabled, Action<StyleScope>? style = null)
    {
        if (style != null)
        {
            node.When(NodeStates.Disabled, style);
        }

        return node.Declare(Declared.Disabled, disabled, static (n, d) => n.Store.SetDisabled(n, d));
    }

    /// <summary>
    /// Disables the node, as <see cref="Disabled(Node, Func{bool}, Action{StyleScope}?)"/> does, from a fixed value.
    /// </summary>
    /// <param name="node">The node to disable.</param>
    /// <param name="disabled"><see langword="true"/> to disable the node; <see langword="false"/> to enable it.</param>
    /// <param name="style">Restyles the node while it is disabled, or <see langword="null"/> for no change.</param>
    /// <returns>The node.</returns>
    public static Node Disabled(this Node node, bool disabled = true, Action<StyleScope>? style = null)
    {
        if (style != null)
        {
            node.When(NodeStates.Disabled, style);
        }

        node.Store.Declare(node, Declared.Disabled);
        node.Store.SetDisabled(node, disabled);
        return node;
    }

    /// <summary>Turns component states on or off: <c>.State(NodeStates.Open, true)</c>.</summary>
    /// <param name="node">The node.</param>
    /// <param name="states">The component states to set.</param>
    /// <param name="on"><see langword="true"/> to turn them on; <see langword="false"/> to turn them off.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A control sets these for what it holds (checked, selected, open, invalid…) so that its styles can follow with
    /// <see cref="When"/>. <see cref="NodeStates.ReadOnly"/>, <see cref="NodeStates.Required"/> and
    /// <see cref="NodeStates.Invalid"/> are also reported to assistive technology.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="states"/> is empty or holds an interaction state or
    /// <see cref="NodeStates.Disabled"/>, which belong to the window and to
    /// <see cref="Disabled(Node, bool, Action{StyleScope}?)"/>.</exception>
    public static Node State(this Node node, NodeStates states, bool on = true)
    {
        CheckComponent(states);
        node.Store.SetComponentStates(node, states, on ? states : NodeStates.None);
        return node;
    }

    /// <summary>
    /// Binds component states: they are on while <paramref name="on"/> returns <see langword="true"/>.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="states">The component states to set.</param>
    /// <param name="on">Computes whether the states are on.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentException"><paramref name="states"/> is empty or holds a state that is not a component
    /// state.</exception>
    public static Node State(this Node node, NodeStates states, Func<bool> on)
    {
        CheckComponent(states);
        return node.Bind(on, (n, v) => n.Store.SetComponentStates(n, states, v ? states : NodeStates.None));
    }

    /// <summary>
    /// Binds several component states with one computation: those of <paramref name="mask"/> that
    /// <paramref name="states"/> returns are on, the rest of <paramref name="mask"/> off.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="mask">The component states the binding sets.</param>
    /// <param name="states">Computes which of them are on.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A part that mirrors its control's states, such as an indicator or a thumb, binds them all at once.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="mask"/> is empty or holds a state that is not a component
    /// state.</exception>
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

    /// <summary>Returns the node's states now, for nodes with state styles or a disabled state.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The states the node is in, <see cref="NodeStates.Disabled"/> included when the node itself is
    /// disabled.</returns>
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
