using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Specifies the style properties that can move to a new value over time instead of jumping (see
/// <see cref="NodeExtensions.Transition(Node, StyleProps, TimeSpan, Easing?, TimeSpan)"/>).
/// </summary>
/// <remarks>
/// Colours, opacity and transforms move without laying anything out again; corners and shadows repaint; border widths,
/// sizes, padding, margins and gaps lay out again each frame.
/// </remarks>
[Flags]
public enum StyleProps : uint
{
    /// <summary>Specifies no property.</summary>
    None = 0,
    /// <summary>Specifies the background colour.</summary>
    /// <remarks>Colours move with premultiplied alpha, so a fade to transparent keeps its hue.</remarks>
    Background = 1 << 0,
    /// <summary>Specifies the border colour, with that of each side that has its own.</summary>
    BorderColor = 1 << 1,
    /// <summary>Specifies the text colour.</summary>
    /// <remarks>A text colour inherited at either end jumps: it has no colour of its own to move from or to.</remarks>
    TextColor = 1 << 2,
    /// <summary>Specifies the opacity, moved in the node's layer without a repaint.</summary>
    Opacity = 1 << 3,
    /// <summary>Specifies the transform, moved in the node's layer without a repaint.</summary>
    /// <remarks>
    /// A transform moves taken apart into translation, scale, turn and skew, so a turning card keeps its size half way,
    /// and a turn goes the short way round.
    /// </remarks>
    Transform = 1 << 4,
    /// <summary>Specifies the corner radii.</summary>
    CornerRadii = 1 << 5,
    /// <summary>Specifies the shadows.</summary>
    /// <remarks>
    /// Each moves to the one in its place in the new list. No shadow moves as a clear one, and one under the box jumps
    /// to one inside it.
    /// </remarks>
    Shadow = 1 << 6,
    /// <summary>Specifies the border widths, laid out again each frame.</summary>
    BorderWidths = 1 << 7,
    /// <summary>Specifies the width, laid out again each frame.</summary>
    /// <remarks>
    /// A size moves between two lengths of one kind, pixels or percent; auto, or a change of kind, jumps.
    /// </remarks>
    Width = 1 << 8,
    /// <summary>Specifies the height, laid out again each frame.</summary>
    /// <remarks>
    /// A size moves between two lengths of one kind, pixels or percent; auto, or a change of kind, jumps.
    /// </remarks>
    Height = 1 << 9,
    /// <summary>Specifies the padding, laid out again each frame.</summary>
    Padding = 1 << 10,
    /// <summary>Specifies the margins, laid out again each frame; auto margins jump.</summary>
    Margin = 1 << 11,
    /// <summary>Specifies the gaps between children, laid out again each frame.</summary>
    Gap = 1 << 12,
    /// <summary>Specifies the background, border and text colours.</summary>
    Colors = Background | BorderColor | TextColor,
    /// <summary>
    /// Specifies what moves without laying anything out again: colours, opacity, transform, corners and shadow.
    /// </summary>
    Paint = Colors | Opacity | Transform | CornerRadii | Shadow,
    /// <summary>
    /// Specifies what moves by laying out again each frame: border widths, size, padding, margin and gaps.
    /// </summary>
    Layout = BorderWidths | Width | Height | Padding | Margin | Gap,
    /// <summary>Specifies every property that can move.</summary>
    All = Paint | Layout,
}

/// <summary>A property's value as up to eight floats: colours premultiplied, a transform taken apart.</summary>
[InlineArray(8)]
internal struct PropValue
{
    float _e;
}

/// <summary>One transitioned property of a node: what it shows, and where it is going.</summary>
internal struct PropState
{
    public PropValue From, To, Now;
    public long Start, Length;
    public Easing Easing;
    public float Shortening;
    public bool Running, FromAbsent, ToAbsent, NowAbsent;
}

/// <summary>
/// A node's transitions: what it asked for, and each transitioned property's state, in bit order. Kept for reuse
/// when the node is freed, so nodes built again (rows of a list, say) allocate nothing for them.
/// </summary>
internal sealed class NodeTransitions
{
    public StyleProps Mask;
    public (StyleProps Props, long Duration, long Delay, Easing Easing)[] Specs = new (StyleProps, long, long, Easing)[1];
    public int SpecCount;
    public PropState[] States = [];
    public StyleProps Written;
    public bool Known;
    public long KnownAt;
    public bool Queued;
    public int Active = -1;
    public int Gen;

    public (long Duration, long Delay, Easing Easing) SpecFor(StyleProps prop)
    {
        prop = (prop & UiStore.BorderSides) != 0 ? StyleProps.BorderColor : (prop & UiStore.MoreShadows) != 0 ? StyleProps.Shadow : prop;
        for (int i = SpecCount - 1; i >= 0; i--)
        {
            if ((Specs[i].Props & prop) != 0)
            {
                return (Specs[i].Duration, Specs[i].Delay, Specs[i].Easing);
            }
        }

        return default;
    }

    /// <summary>
    /// Ask for <paramref name="props"/> too; returns whether a property was added. What was asked of them before is let
    /// go, so a binding that asks again each time the theme changes keeps one.
    /// </summary>
    public bool Add(StyleProps props, long duration, long delay, Easing easing)
    {
        int kept = 0;
        for (int i = 0; i < SpecCount; i++)
        {
            if ((Specs[i].Props & ~props) is not 0 and var left)
            {
                Specs[kept++] = Specs[i] with { Props = left };
            }
        }

        SpecCount = kept;
        if (SpecCount == Specs.Length)
        {
            Array.Resize(ref Specs, SpecCount * 2);
        }

        Specs[SpecCount++] = (props, duration, delay, easing);
        if ((Mask | props) == Mask)
        {
            return false;
        }

        MakeRoom(Mask | props);
        Known = false;
        return true;
    }

    /// <summary>Start following <paramref name="props"/>, parts of a property followed already, from what that shows.</summary>
    public void Widen(StyleProps props, in PropState from)
    {
        var start = from;
        MakeRoom(Mask | props);
        for (uint bits = (uint)props; bits != 0; bits &= bits - 1)
        {
            States[BitOperations.PopCount((uint)Mask & ((bits & (uint)-(int)bits) - 1))] = start;
        }
    }

    void MakeRoom(StyleProps mask)
    {
        int need = BitOperations.PopCount((uint)mask);
        if (States.Length < need)
        {
            Array.Resize(ref States, need);
        }
        for (uint bits = (uint)mask; bits != 0;)
        {
            int bit = 31 - BitOperations.LeadingZeroCount(bits);
            var prop = (StyleProps)(1u << bit);
            bits &= ~(1u << bit);
            int to = BitOperations.PopCount((uint)mask & ((uint)prop - 1));
            States[to] = (Mask & prop) != 0 ? States[BitOperations.PopCount((uint)Mask & ((uint)prop - 1))] : default;
        }
        Mask = mask;
    }

    public void Reset()
    {
        Mask = Written = 0;
        SpecCount = 0;
        Known = Queued = false;
        Active = -1;
    }
}

internal sealed partial class UiStore
{
    readonly Dictionary<int, NodeTransitions> _transitions = new();
    readonly List<int> _transitionQueue = new();
    readonly List<int> _transitioning = new();
    readonly Stack<NodeTransitions> _transitionPool = new();
    TransitionDriver? _transitionDriver;
    long _transitionTick = long.MinValue;

    internal int TransitionsRunning => _transitioning.Count;

    /// <summary>
    /// The colours of the border's top, right, bottom and left sides, parts of <see cref="StyleProps.BorderColor"/>, and the
    /// shadows after the first, parts of <see cref="StyleProps.Shadow"/>. A node follows them from when its style first has one.
    /// </summary>
    internal const StyleProps BorderSides = TopColor | RightColor | BottomColor | LeftColor, MoreShadows = Shadow2 | Shadow3 | Shadow4;

    const StyleProps TopColor = (StyleProps)(1u << 16), RightColor = (StyleProps)(1u << 17), BottomColor = (StyleProps)(1u << 18), LeftColor = (StyleProps)(1u << 19),
        Shadow2 = (StyleProps)(1u << 20), Shadow3 = (StyleProps)(1u << 21), Shadow4 = (StyleProps)(1u << 22);

    /// <summary>Whether a transition on the node moves now, or has a write waiting to start at the next frame.</summary>
    internal bool IsTransitioning(int id) =>
        (Ui[id].Flags & UiFlags.Transitions) != 0 && _transitions[id] is { } t && (t.Active >= 0 || t.Queued);

    internal bool HasTransitions(int id) => (Ui[id].Flags & UiFlags.Transitions) != 0;

    /// <summary>Where a transition that runs on the node's transform takes it, or null if none does. One about to start has the node hold where it goes.</summary>
    internal Transform? TransformGoal(int id)
    {
        if ((Ui[id].Flags & UiFlags.Transitions) == 0 || _transitions[id] is not { } t || (t.Mask & ~t.Written & StyleProps.Transform) == 0)
        {
            return null;
        }

        ref var s = ref t.States[Slot(t.Mask, StyleProps.Transform)];
        return s.Running ? Recompose(s.To) : null;
    }

    /// <summary>Whether the node's transform moves by a transition, and none runs or is about to.</summary>
    bool TransitionIsOver(int id) =>
        (Ui[id].Flags & UiFlags.Transitions) != 0 && _transitions[id] is { } t && (t.Mask & ~t.Written & StyleProps.Transform) != 0
        && !t.States[Slot(t.Mask, StyleProps.Transform)].Running;

    /// <summary>Move <paramref name="props"/> to new values over <paramref name="duration"/> (after <paramref name="delay"/>).</summary>
    internal void AddTransition(Node n, StyleProps props, TimeSpan duration, Easing easing, TimeSpan delay)
    {
        int id = Check(n);
        ref var ui = ref Ui[id];
        if ((ui.Flags & UiFlags.Transitions) == 0)
        {
            var fresh = _transitionPool.Count > 0 ? _transitionPool.Pop() : new NodeTransitions();
            fresh.Gen = Tree.Generation(id);
            _transitions[id] = fresh;
            ui.Flags |= UiFlags.Transitions;
        }
        var t = _transitions[id];
        long f = Stopwatch.Frequency;
        t.Add(props, (long)(duration.TotalSeconds * f), (long)(delay.TotalSeconds * f), easing);
        QueueTransition(id);
    }

    static int Slot(StyleProps mask, StyleProps prop) => BitOperations.PopCount((uint)mask & ((uint)prop - 1));

    /// <summary>
    /// <paramref name="props"/> of a transitioned node were written, perhaps with what they hold already: look at
    /// them before layout. Called before a setter's own "unchanged" check, since a value equal to what a moving
    /// property shows is still a new target.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void TransitionWritten(int id, StyleProps props)
    {
        if ((Ui[id].Flags & UiFlags.Transitions) != 0)
        {
            MarkWritten(id, props);
        }
    }

    /// <summary>A transitioned node's style was given anew (by its state styles): every property kept in it may have a new target.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void TransitionStyleWritten(int id)
    {
        if ((Ui[id].Flags & UiFlags.Transitions) != 0)
        {
            MarkWritten(id, InStyle(id));
        }
    }

    void MarkWritten(int id, StyleProps props)
    {
        var t = _transitions[id];
        t.Written |= props & t.Mask;
        QueueTransition(id);
    }

    /// <summary>The properties a node keeps in its style: the rest are in the colour table or the effects table.</summary>
    StyleProps InStyle(int id)
    {
        var f = Ui[id].Flags;
        var p = (StyleProps.All | BorderSides | MoreShadows) & ~(StyleProps.Opacity | StyleProps.Transform);
        if ((f & UiFlags.OwnBackground) != 0)
        {
            p &= ~StyleProps.Background;
        }

        if ((f & UiFlags.OwnTextColor) != 0)
        {
            p &= ~StyleProps.TextColor;
        }

        return p;
    }

    /// <summary>
    /// The app is about to write a transitioned node's style. Its moving properties hold their targets again, so the
    /// style it writes into reads as what it asked for: one it leaves alone keeps going, and one it writes is a new
    /// target, even if equal to what shows. They show where they are again before anything is drawn.
    /// </summary>
    void BeforeStyleWrite(int id)
    {
        var t = _transitions[id];
        var inStyle = InStyle(id);
        if (t.Active >= 0)
        {
            ref var st = ref Tree.MutableStyle(id);
            for (uint bits = (uint)(t.Mask & inStyle); bits != 0; bits &= bits - 1)
            {
                var prop = (StyleProps)(bits & (uint)-(int)bits);
                ref var s = ref t.States[Slot(t.Mask, prop)];
                if (s.Running)
                {
                    Put(id, ref st, prop, s.To, s.ToAbsent);
                }
            }
        }
        MarkWritten(id, inStyle);
    }

    void QueueTransition(int id)
    {
        var t = _transitions[id];
        if (t.Queued)
        {
            return;
        }

        t.Queued = true;
        _transitionQueue.Add(id);
    }

    internal bool TransitionsQueued => _transitionQueue.Count > 0;

    /// <summary>
    /// For each property written since the last look (what it holds now is what was asked for): a value other than
    /// its target is a new target. It moves there from where it shows, and shows there until it moves. Runs each
    /// frame before the transitions move, so a move never writes over a value just given. What was asked for is read
    /// from a copy, since a side of a border with no colour of its own asks for the border's, which may move first.
    /// Returns whether any started.
    /// </summary>
    internal bool StartTransitions(long now)
    {
        if (_transitionQueue.Count == 0)
        {
            return false;
        }

        bool started = false;
        var jumping = Preferences.Still ? Preferences.Moving : StyleProps.None;
        for (int i = 0; i < _transitionQueue.Count; i++)
        {
            int id = _transitionQueue[i];
            if (!_transitions.TryGetValue(id, out var t) || !Tree.IsLive(id, t.Gen))
            {
                continue;
            }

            t.Queued = false;
            Widen(id, t);
            var props = t.Known ? t.Written : t.Mask;
            t.Written = 0;
            bool painted = Ui[id].PaintStamp != 0 || (t.Known && t.KnownAt < SignalWindow.FramesDrawn && !Tree.StyleOf(id).Hidden);
            bool instant = (StatesNow(id) & NodeStates.Instant) != 0;
            var asked = Tree.StyleOf(id);
            for (uint bits = (uint)props; bits != 0; bits &= bits - 1)
            {
                var prop = (StyleProps)(bits & (uint)-(int)bits);
                ref var s = ref t.States[Slot(t.Mask, prop)];
                Read(id, in asked, prop, out var v, out bool absent);
                if (!t.Known) { Settle(ref s, v, absent); continue; }
                if (s.Running && Same(prop, v, absent, s.To, s.ToAbsent))
                {
                    Write(id, prop, s.Now, s.NowAbsent);
                    continue;
                }
                if (Same(prop, v, absent, s.Now, s.NowAbsent)) { Settle(ref s, v, absent); continue; }
                var (duration, delay, easing) = t.SpecFor(prop);
                if (!painted || instant || (prop & jumping) != 0 || duration <= 0 || !Movable(prop, s.Now, s.NowAbsent, v, absent))
                {
                    Settle(ref s, v, absent);
                    continue;
                }
                float shortening = 1;
                if (s.Running && Same(prop, v, absent, s.From, s.FromAbsent))
                {
                    float progress = s.Length > 0 ? Math.Clamp((now - s.Start) / (float)s.Length, 0, 1) : 1;
                    shortening = Math.Clamp(s.Easing.Evaluate(progress) * s.Shortening + (1 - s.Shortening), 0, 1);
                }
                s.From = s.Now;
                s.FromAbsent = s.NowAbsent;
                s.To = v;
                s.ToAbsent = absent;
                if (IsShadow(prop))
                {
                    MatchInset(ref s);
                }

                s.Start = now + (long)(delay * shortening);
                s.Length = (long)(duration * shortening);
                s.Easing = easing;
                s.Shortening = shortening;
                s.Running = true;
                Write(id, prop, s.Now, s.NowAbsent);
                if (prop == StyleProps.Transform && Tree.TracksMoves)
                {
                    ref var e = ref EffectsRef(id);
                    TransformMoved(id, ref e);
                    e.Sets = true;
                }

                if (t.Active < 0)
                {
                    t.Active = _transitioning.Count;
                    _transitioning.Add(id);
                }
                started = true;
            }
            if (!t.Known)
            {
                t.KnownAt = SignalWindow.FramesDrawn;
            }

            t.Known = true;
        }
        _transitionQueue.Clear();
        if (started)
        {
            Animator.Current.Start(_transitionDriver ??= new TransitionDriver(this));
        }

        return started;
    }

    /// <summary>The node's style may have its first side colour, or second shadow: follow those too, from what they showed until now.</summary>
    void Widen(int id, NodeTransitions t)
    {
        ref readonly var st = ref Tree.StyleOf(id);
        if ((t.Mask & (StyleProps.BorderColor | BorderSides)) == StyleProps.BorderColor && st.HasSideColors())
        {
            var shown = t.States[Slot(t.Mask, StyleProps.BorderColor)];
            Settle(ref shown, shown.Now, absent: true);
            t.Widen(BorderSides, in shown);
            t.Written |= BorderSides;
        }

        if ((t.Mask & (StyleProps.Shadow | MoreShadows)) == StyleProps.Shadow && st.Shadows.Count > 1)
        {
            var none = default(PropState);
            Settle(ref none, default, absent: true);
            t.Widen(MoreShadows, in none);
            t.Written |= MoreShadows;
        }
    }

    static bool IsShadow(StyleProps prop) => (prop & (StyleProps.Shadow | MoreShadows)) != 0;

    /// <summary>Which shadow of the list a property is.</summary>
    static int ShadowOf(StyleProps prop) => prop == StyleProps.Shadow ? 0 : prop == Shadow2 ? 1 : prop == Shadow3 ? 2 : 3;

    /// <summary>A shadow that comes or goes moves from or to a clear one on its own side of the box's edge.</summary>
    static void MatchInset(ref PropState s)
    {
        if (s.FromAbsent && s.To[6] < 0)
        {
            s.From[6] = -1;
        }
        else if (s.ToAbsent && s.From[6] < 0)
        {
            s.To[6] = -1;
        }
    }

    static void Settle(ref PropState s, in PropValue v, bool absent)
    {
        s.From = s.To = s.Now = v;
        s.FromAbsent = s.ToAbsent = s.NowAbsent = absent;
        s.Running = false;
    }

    /// <summary>Move every running transition to <paramref name="now"/>, once per time. Returns whether any still runs.</summary>
    internal bool TickTransitions(long now)
    {
        if (now == _transitionTick)
        {
            return _transitioning.Count > 0;
        }

        _transitionTick = now;
        for (int i = _transitioning.Count - 1; i >= 0; i--)
        {
            int id = _transitioning[i];
            if (!_transitions.TryGetValue(id, out var t) || !Tree.IsLive(id, t.Gen)) { RemoveRunning(i); continue; }
            bool running = false;
            for (uint bits = (uint)t.Mask; bits != 0; bits &= bits - 1)
            {
                var prop = (StyleProps)(bits & (uint)-(int)bits);
                ref var s = ref t.States[Slot(t.Mask, prop)];
                if (!s.Running || now < s.Start) { running |= s.Running; continue; }
                float progress = s.Length > 0 ? (now - s.Start) / (float)s.Length : 1;
                if (progress >= 1)
                {
                    s.Now = s.To;
                    s.NowAbsent = s.ToAbsent;
                    s.Running = false;
                }
                else
                {
                    Lerp(prop, s.From, s.To, s.Easing.Evaluate(progress), ref s.Now);
                    s.NowAbsent = false;
                    running = true;
                }
                Write(id, prop, s.Now, s.NowAbsent);
            }
            if (!running)
            {
                t.Active = -1;
                RemoveRunning(i);
                Tree.ReshareStyle(id);
            }
        }
        if (_transitioning.Count == 0 && _transitionDriver is { Slot: >= 0 } driver)
        {
            Animator.Current.Stop(driver);
        }

        return _transitioning.Count > 0;
    }

    void RemoveRunning(int i)
    {
        int last = _transitioning[^1];
        _transitioning[i] = last;
        _transitioning.RemoveAt(_transitioning.Count - 1);
        if (i < _transitioning.Count && _transitions.TryGetValue(last, out var moved))
        {
            moved.Active = i;
        }
    }

    /// <summary>Let go of the kept entries, and the lists' spare room (part of <see cref="TrimExcess"/>).</summary>
    void TrimTransitions()
    {
        _transitionPool.Clear();
        _transitionPool.TrimExcess();
        _transitions.TrimExcess();
        _transitionQueue.TrimExcess();
        _transitioning.TrimExcess();
    }

    void FreeTransitions(int id)
    {
        if (!_transitions.Remove(id, out var t))
        {
            return;
        }

        if (t.Active >= 0)
        {
            RemoveRunning(t.Active);
        }

        t.Reset();
        _transitionPool.Push(t);
    }

    /// <summary>What <paramref name="prop"/> holds on the node, whose style is <paramref name="st"/>.</summary>
    void Read(int id, in Style st, StyleProps prop, out PropValue v, out bool absent)
    {
        v = default;
        absent = false;
        switch (prop)
        {
            case StyleProps.Background: Color(BackgroundOf(id), ref v); break;
            case StyleProps.BorderColor: Color(st.BorderColor, ref v); break;
            case StyleProps.TextColor:
                if (TextColorOf(id) is { } tc)
                {
                    Color(tc, ref v);
                }
                else
                {
                    absent = true;
                }

                break;
            case StyleProps.Opacity:
                v[0] = (Ui[id].Flags & UiFlags.Effects) != 0 ? EffectsOf(id).Opacity : 1;
                break;
            case StyleProps.Transform:
                var t = (Ui[id].Flags & UiFlags.Effects) != 0 ? EffectsOf(id).Transform : null;
                Decompose(t ?? Transform.Identity, ref v);
                break;
            case StyleProps.CornerRadii:
                var c = st.CornerRadii;
                (v[0], v[1], v[2], v[3]) = (c.TopLeft, c.TopRight, c.BottomRight, c.BottomLeft);
                break;
            case StyleProps.Shadow:
            case Shadow2:
            case Shadow3:
            case Shadow4:
                int at = ShadowOf(prop);
                if (at < st.Shadows.Count)
                {
                    var sh = st.Shadows[at];
                    Color(sh.Color, ref v);
                    (v[4], v[5], v[6], v[7]) = (sh.Offset.X, sh.Offset.Y, sh.Inset ? -1 - sh.Blur : sh.Blur, sh.Spread);
                }
                else
                {
                    absent = true;
                }

                break;
            case TopColor: Side(st.BorderTopColor, st.BorderColor, ref v, ref absent); break;
            case RightColor: Side(st.BorderRightColor, st.BorderColor, ref v, ref absent); break;
            case BottomColor: Side(st.BorderBottomColor, st.BorderColor, ref v, ref absent); break;
            case LeftColor: Side(st.BorderLeftColor, st.BorderColor, ref v, ref absent); break;
            case StyleProps.BorderWidths: Edges(st.BorderWidths, ref v); break;
            case StyleProps.Width: (v[0], v[1]) = (st.Width.Value, (float)st.Width.Kind); break;
            case StyleProps.Height: (v[0], v[1]) = (st.Height.Value, (float)st.Height.Kind); break;
            case StyleProps.Padding: Edges(OwnPadding(id, st.Padding), ref v); break;
            case StyleProps.Margin: Edges(st.Margin, ref v); break;
            case StyleProps.Gap: (v[0], v[1]) = (st.RowGap, st.ColumnGap); break;
        }

        static void Side(Rgba? own, Rgba all, ref PropValue v, ref bool absent)
        {
            Color(own ?? all, ref v);
            absent = own is null;
        }
    }

    /// <summary>Show <paramref name="v"/> for <paramref name="prop"/>, through the cheapest path that draws it.</summary>
    void Write(int id, StyleProps prop, in PropValue v, bool absent)
    {
        ref var ui = ref Ui[id];
        switch (prop)
        {
            case StyleProps.Background:
                if ((ui.Flags & UiFlags.OwnBackground) != 0)
                {
                    _backgrounds[ui.Background] = ToColor(v);
                }
                else
                {
                    Put(id, ref Tree.MutableStyle(id), prop, v, absent);
                }

                InvalidateBox(id);
                break;
            case StyleProps.TextColor:
                if ((ui.Flags & UiFlags.OwnTextColor) != 0 && !absent)
                {
                    _backgrounds[ui.TextColor] = ToColor(v);
                }
                else
                {
                    Put(id, ref Tree.MutableStyle(id), prop, v, absent);
                }

                TextColorChanged(id);
                break;
            case StyleProps.Opacity: ShowOpacity(id, v[0], keepLayer: true); break;
            case StyleProps.Transform: ShowTransform(id, Recompose(v)); break;
            case StyleProps.BorderColor:
            case TopColor:
            case RightColor:
            case BottomColor:
            case LeftColor:
                Put(id, ref Tree.MutableStyle(id), prop, v, absent);
                InvalidateBox(id);
                break;
            case StyleProps.CornerRadii:
                Put(id, ref Tree.MutableStyle(id), prop, v, absent);
                if (Tree.StyleOf(id).ClipsContent || !Tree.StyleOf(id).Shadows.IsNone || (ui.Flags & UiFlags.Content) != 0
                    || (ui.Flags & UiFlags.Effects) != 0 && (BackdropOf(id) > 0 || GlassOf(id) is { Paint: not null }))
                {
                    InvalidatePaint(id);
                }
                else
                {
                    InvalidateBox(id);
                }

                break;
            case StyleProps.Shadow:
            case Shadow2:
            case Shadow3:
            case Shadow4:
                Put(id, ref Tree.MutableStyle(id), prop, v, absent);
                InvalidatePaint(id);
                break;
            default:
                Put(id, ref Tree.MutableStyle(id), prop, v, absent);
                Tree.MarkDirty(id);
                break;
        }
    }

    /// <summary>
    /// Put <paramref name="v"/> for a property kept in the style into <paramref name="st"/>, the style of node <paramref name="id"/>.
    /// Padding moves without what keeps the node clear of its window's edges, which shows at once.
    /// </summary>
    void Put(int id, ref Style st, StyleProps prop, in PropValue v, bool absent)
    {
        switch (prop)
        {
            case StyleProps.Background: st.Background = ToColor(v); break;
            case StyleProps.TextColor: st.TextColor = absent ? null : ToColor(v); break;
            case StyleProps.BorderColor: st.BorderColor = ToColor(v); break;
            case StyleProps.CornerRadii: st.CornerRadii = new Corners(v[0], v[1], v[2], v[3]); break;
            case StyleProps.Shadow:
            case Shadow2:
            case Shadow3:
            case Shadow4:
                st.Shadows = absent ? st.Shadows.First(ShadowOf(prop))
                    : st.Shadows.With(ShadowOf(prop), new BoxShadow(ToColor(v), new Point(v[4], v[5]), v[6] < 0 ? MathF.Max(0, -1 - v[6]) : v[6], v[7], v[6] < 0));
                break;
            case TopColor: st.BorderTopColor = absent ? null : ToColor(v); break;
            case RightColor: st.BorderRightColor = absent ? null : ToColor(v); break;
            case BottomColor: st.BorderBottomColor = absent ? null : ToColor(v); break;
            case LeftColor: st.BorderLeftColor = absent ? null : ToColor(v); break;
            case StyleProps.BorderWidths: st.BorderWidths = ToEdges(v); break;
            case StyleProps.Width: st.Width = new Length((LengthKind)(int)v[1], v[0]); break;
            case StyleProps.Height: st.Height = new Length((LengthKind)(int)v[1], v[0]); break;
            case StyleProps.Padding: st.Padding = Plus(ToEdges(v), SafePaddingOf(id)); break;
            case StyleProps.Margin: st.Margin = ToEdges(v); break;
            case StyleProps.Gap: (st.RowGap, st.ColumnGap) = (v[0], v[1]); break;
        }
    }

    /// <summary>Whether a property can move from <paramref name="a"/> to <paramref name="b"/>, rather than jump.</summary>
    static bool Movable(StyleProps prop, in PropValue a, bool aAbsent, in PropValue b, bool bAbsent)
    {
        switch (prop)
        {
            case StyleProps.TextColor: return !aAbsent && !bAbsent;
            case StyleProps.Shadow:
            case Shadow2:
            case Shadow3:
            case Shadow4:
                return aAbsent || bAbsent || a[6] < 0 == b[6] < 0;
            case StyleProps.Width:
            case StyleProps.Height:
                return a[1] == b[1] && a[1] != (float)LengthKind.Auto;
            case StyleProps.Margin:
                for (int i = 0; i < 4; i++)
                {
                    if (!float.IsFinite(a[i]) || !float.IsFinite(b[i]))
                    {
                        return false;
                    }
                }

                return true;
            default: return true;
        }
    }

    static bool Same(StyleProps prop, in PropValue a, bool aAbsent, in PropValue b, bool bAbsent)
    {
        if (aAbsent != bAbsent)
        {
            return false;
        }

        if (aAbsent && IsShadow(prop))
        {
            return true;
        }

        float tolerance = prop == StyleProps.Transform ? 1e-5f : 0;
        for (int i = 0; i < 8; i++)
        {
            float x = a[i], y = b[i];
            if (x == y || (float.IsNaN(x) && float.IsNaN(y)))
            {
                continue;
            }

            if (MathF.Abs(x - y) > tolerance * (1 + MathF.Abs(x)))
            {
                return false;
            }
        }
        return true;
    }

    static void Lerp(StyleProps prop, in PropValue a, in PropValue b, float t, ref PropValue into)
    {
        int n = prop switch
        {
            StyleProps.Opacity => 1,
            StyleProps.Width or StyleProps.Height => 1,
            StyleProps.Gap => 2,
            StyleProps.Transform => 8,
            _ => IsShadow(prop) ? 8 : 4,
        };
        for (int i = 0; i < n; i++)
        {
            into[i] = a[i] + (b[i] - a[i]) * t;
        }

        if (prop is StyleProps.Width or StyleProps.Height)
        {
            into[1] = b[1];
        }
        else if ((prop & Colors) != 0)
        {
            KeepInSrgb(in a, in b, ref into);
        }
        else if (prop == StyleProps.Transform)
        {
            float turn = b[4] - a[4];
            if (turn > MathF.PI)
            {
                turn -= 2 * MathF.PI;
            }
            else if (turn < -MathF.PI)
            {
                turn += 2 * MathF.PI;
            }

            into[4] = a[4] + turn * t;
        }
    }

    static void Color(Rgba c, ref PropValue v) => (v[0], v[1], v[2], v[3]) = (c.R * c.A, c.G * c.A, c.B * c.A, c.A);

    static Rgba ToColor(in PropValue v)
    {
        float a = Math.Clamp(v[3], 0, 1);
        if (a <= 0)
        {
            return new Rgba(0, 0, 0, 0);
        }

        var c = new Rgba(v[0] / a, v[1] / a, v[2] / a, a);
        return c.IsWide ? c : new Rgba(Math.Clamp(c.R, 0, 1), Math.Clamp(c.G, 0, 1), Math.Clamp(c.B, 0, 1), a);
    }

    /// <summary>The properties that hold a color in their first four numbers.</summary>
    const StyleProps Colors = StyleProps.Background | StyleProps.TextColor | StyleProps.BorderColor | BorderSides | StyleProps.Shadow | MoreShadows;

    /// <summary>
    /// A curve that goes past its end takes a color past it too. Between two colors sRGB has, it stops at sRGB's edge:
    /// it isn't to become one brighter than white on the way.
    /// </summary>
    static void KeepInSrgb(in PropValue a, in PropValue b, ref PropValue into)
    {
        if (ToColor(a).IsWide || ToColor(b).IsWide)
        {
            return;
        }

        float most = Math.Clamp(into[3], 0, 1);
        for (int i = 0; i < 3; i++)
        {
            into[i] = Math.Clamp(into[i], 0, most);
        }
    }

    static void Edges(Edges e, ref PropValue v) => (v[0], v[1], v[2], v[3]) = (e.Top, e.Right, e.Bottom, e.Left);
    static Edges ToEdges(in PropValue v) => new(v[0], v[1], v[2], v[3]);

    /// <summary>
    /// A transform taken apart so it moves as it reads: translation, scale, turn and skew, and its origin. Moving
    /// the matrix's numbers instead would shrink a box half way through a quarter turn.
    /// </summary>
    static void Decompose(in Transform t, ref PropValue v)
    {
        var m = t.Matrix;
        float a = m.M11, b = m.M12, c = m.M21, d = m.M22;
        float sx = MathF.Sqrt(a * a + b * b);
        float ux = sx > 0 ? a / sx : 1, uy = sx > 0 ? b / sx : 0;
        if (a * d - b * c < 0) { sx = -sx; ux = -ux; uy = -uy; }
        float angle = MathF.Atan2(uy, ux);
        float along = ux * c + uy * d;
        float rx = c - ux * along, ry = d - uy * along;
        float sy = MathF.Sqrt(rx * rx + ry * ry);
        if (-uy * rx + ux * ry < 0)
        {
            sy = -sy;
        }

        (v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7]) = (m.M31, m.M32, sx, sy, angle, sy != 0 ? along / sy : 0, t.OriginX, t.OriginY);
    }

    static Transform Recompose(in PropValue v)
    {
        float sx = v[2], sy = v[3], cos = MathF.Cos(v[4]), sin = MathF.Sin(v[4]), k = v[5];
        var m = new Matrix3x2(
            sx * cos, sx * sin,
            sy * (-sin + k * cos), sy * (cos + k * sin),
            v[0], v[1]);
        return new Transform(m, v[6], v[7]);
    }

    /// <summary>
    /// Keeps frames coming while transitions run on this thread's store. They move in the frame itself (see
    /// <see cref="TickTransitions"/>), after new targets are taken up.
    /// </summary>
    sealed class TransitionDriver(UiStore store) : IAnimation
    {
        public int Slot { get; set; } = -1;
        public bool Tick(long now) => store.TransitionsRunning > 0;
    }
}

public static partial class NodeExtensions
{
    /// <summary>
    /// Returns whether one of the node's style transitions is moving now, or was given a new value that starts it
    /// moving at the next frame.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <returns><see langword="true"/> if a transition is moving or about to; otherwise,
    /// <see langword="false"/>.</returns>
    /// <remarks>
    /// A closing part waits for this to go <see langword="false"/> before it leaves the tree, so that its ending style
    /// is seen.
    /// </remarks>
    public static bool IsTransitioning(this Node node) => node.Store.IsTransitioning(node.Store.Check(node));

    /// <summary>
    /// Makes <paramref name="props"/> move to each new value over <paramref name="duration"/> instead of jumping.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="props">The properties that move.</param>
    /// <param name="duration">How long a move takes.</param>
    /// <param name="easing">The curve the move follows, or <see langword="null"/> for
    /// <see cref="Easing.Ease"/>.</param>
    /// <param name="delay">How long after the change the move starts.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>A new value from anywhere moves: a state style, a binding, a theme switch or a write. It moves from where
    /// the property is, so a change mid-way turns smoothly, and one back to where it came from takes as long as it had
    /// run, as in CSS. A value that goes back during the delay never starts moving.</para>
    /// <para>Values set before the node is first drawn do not move, and a node holding <see cref="NodeStates.Instant"/>
    /// jumps. Several calls add up; for a property in more than one, the last wins. The style holds where a property is
    /// going, not where it is.</para>
    /// </remarks>
    public static Node Transition(this Node node, StyleProps props, TimeSpan duration, Easing? easing = null, TimeSpan delay = default)
    {
        node.Store.AddTransition(node, props, duration, easing ?? Easing.Ease, delay);
        return node;
    }

    /// <summary>
    /// Makes <paramref name="props"/> move to each new value over <paramref name="milliseconds"/> instead of jumping,
    /// as <see cref="Transition(Node, StyleProps, TimeSpan, Easing?, TimeSpan)"/> does.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="props">The properties that move.</param>
    /// <param name="milliseconds">How long a move takes, in milliseconds.</param>
    /// <param name="easing">The curve the move follows, or <see langword="null"/> for
    /// <see cref="Easing.Ease"/>.</param>
    /// <returns>The node.</returns>
    public static Node Transition(this Node node, StyleProps props, double milliseconds, Easing? easing = null) =>
        node.Transition(props, TimeSpan.FromMilliseconds(milliseconds), easing);
}
