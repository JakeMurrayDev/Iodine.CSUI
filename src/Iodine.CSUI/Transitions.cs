using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Style properties that can move to a new value over time instead of jumping (see <see cref="NodeExtensions.Transition"/>).</summary>
[Flags]
public enum StyleProps : uint
{
    None = 0,
    Background = 1 << 0,
    BorderColor = 1 << 1,
    TextColor = 1 << 2,
    Opacity = 1 << 3,
    Transform = 1 << 4,
    CornerRadii = 1 << 5,
    Shadow = 1 << 6,
    BorderWidths = 1 << 7,
    Width = 1 << 8,
    Height = 1 << 9,
    Padding = 1 << 10,
    Margin = 1 << 11,
    Gap = 1 << 12,
    /// <summary>Background, border and text colours.</summary>
    Colors = Background | BorderColor | TextColor,
    /// <summary>What moves without laying anything out again: colours, opacity, transform, corners and shadow.</summary>
    Paint = Colors | Opacity | Transform | CornerRadii | Shadow,
    /// <summary>What moves by laying out again each frame: border widths, size, padding, margin and gaps.</summary>
    Layout = BorderWidths | Width | Height | Padding | Margin | Gap,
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
    public long Start, Length;     // dispatcher ticks; Start may be ahead (a delay)
    public Easing Easing;
    public float Shortening;       // CSS's reversing shortening factor: 1 for a fresh transition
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
    public StyleProps Written;   // written since the last look: a write equal to what shows counts
    public bool Known;        // targets seen once: changes from now on move
    public long KnownAt;      // frames drawn when they were seen: a frame drawn since shows the node
    public bool Queued;       // waiting to have its writes looked at
    public int Active = -1;   // its place in the running list, or -1
    public int Gen;

    public (long Duration, long Delay, Easing Easing) SpecFor(StyleProps prop)
    {
        for (int i = SpecCount - 1; i >= 0; i--)
        {
            if ((Specs[i].Props & prop) != 0)
            {
                return (Specs[i].Duration, Specs[i].Delay, Specs[i].Easing);
            }
        }

        return default;
    }

    /// <summary>Ask for <paramref name="props"/> too; returns whether a property was added.</summary>
    public bool Add(StyleProps props, long duration, long delay, Easing easing)
    {
        if (SpecCount == Specs.Length)
        {
            Array.Resize(ref Specs, SpecCount * 2);
        }

        Specs[SpecCount++] = (props, duration, delay, easing);
        var mask = Mask | props;
        if (mask == Mask)
        {
            return false;
        }

        int need = BitOperations.PopCount((uint)mask);
        if (States.Length < need)
        {
            Array.Resize(ref States, need);
        }
        // Slots go in bit order: from the highest down, each kept one moves up to its new slot, and a new one starts empty.
        for (uint bits = (uint)mask; bits != 0;)
        {
            int bit = 31 - BitOperations.LeadingZeroCount(bits);
            var prop = (StyleProps)(1u << bit);
            bits &= ~(1u << bit);
            int to = BitOperations.PopCount((uint)mask & ((uint)prop - 1));
            States[to] = (Mask & prop) != 0 ? States[BitOperations.PopCount((uint)Mask & ((uint)prop - 1))] : default;
        }
        Mask = mask;
        Known = false;   // what a new one shows is learned at the next look
        return true;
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
    readonly List<int> _transitioning = new();   // nodes with a property moving
    readonly Stack<NodeTransitions> _transitionPool = new();
    TransitionDriver? _transitionDriver;
    long _transitionTick = long.MinValue;

    internal int TransitionsRunning => _transitioning.Count;

    /// <summary>Whether a transition on the node moves now, or has a write waiting to start at the next frame.</summary>
    internal bool IsTransitioning(int id) =>
        (Ui[id].Flags & UiFlags.Transitions) != 0 && _transitions[id] is { } t && (t.Active >= 0 || t.Queued);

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
        var p = StyleProps.All & ~(StyleProps.Opacity | StyleProps.Transform);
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
                    Put(ref st, prop, s.To, s.ToAbsent);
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
    /// frame before the transitions move, so a move never writes over a value just given. Returns whether any started.
    /// </summary>
    internal bool StartTransitions(long now)
    {
        if (_transitionQueue.Count == 0)
        {
            return false;
        }

        bool started = false;
        for (int i = 0; i < _transitionQueue.Count; i++)
        {
            int id = _transitionQueue[i];
            if (!_transitions.TryGetValue(id, out var t) || !Tree.IsLive(id, t.Gen))
            {
                continue;
            }

            t.Queued = false;
            var props = t.Known ? t.Written : t.Mask;
            t.Written = 0;
            // On screen: painted, or laid out in a frame drawn since its targets were first seen. A box with
            // nothing to paint (a panel at height 0 that is about to open) counts; a hidden one doesn't.
            bool painted = Ui[id].PaintStamp != 0 || (t.Known && t.KnownAt < SignalWindow.FramesDrawn && !Tree.StyleOf(id).Hidden);
            // A node told to change without its transition (a popup closed with Escape) jumps.
            bool instant = (StatesNow(id) & NodeStates.Instant) != 0;
            for (uint bits = (uint)props; bits != 0; bits &= bits - 1)
            {
                var prop = (StyleProps)(bits & (uint)-(int)bits);
                ref var s = ref t.States[Slot(t.Mask, prop)];
                Read(id, prop, out var v, out bool absent);
                if (!t.Known) { Settle(ref s, v, absent); continue; }
                if (s.Running && Same(prop, v, absent, s.To, s.ToAbsent))
                {
                    Write(id, prop, s.Now, s.NowAbsent);   // the same target again: keep going, from where it shows
                    continue;
                }
                if (Same(prop, v, absent, s.Now, s.NowAbsent)) { Settle(ref s, v, absent); continue; }   // asked to be where it is
                var (duration, delay, easing) = t.SpecFor(prop);
                if (!painted || instant || duration <= 0 || !Movable(prop, s.Now, s.NowAbsent, v, absent))
                {
                    Settle(ref s, v, absent);   // not on screen yet, told to, or nothing to move through: it jumps
                    continue;
                }
                // Back towards where a running one came from: it takes as long as it has run (CSS's reversing shortening).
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
                s.Start = now + (long)(delay * shortening);
                s.Length = (long)(duration * shortening);
                s.Easing = easing;
                s.Shortening = shortening;
                s.Running = true;
                Write(id, prop, s.Now, s.NowAbsent);   // shows where it was until it moves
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
                Tree.ReshareStyle(id);   // still again: rejoin the shared style it came from, if the same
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

    // ---------------------------------------------------------------- values

    /// <summary>What <paramref name="prop"/> holds on the node now.</summary>
    void Read(int id, StyleProps prop, out PropValue v, out bool absent)
    {
        v = default;
        absent = false;
        ref readonly var st = ref Tree.StyleOf(id);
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
                if (st.Shadow is { } sh) { Color(sh.Color, ref v); (v[4], v[5], v[6], v[7]) = (sh.Offset.X, sh.Offset.Y, sh.Blur, sh.Spread); }
                else
                {
                    absent = true;
                }

                break;
            case StyleProps.BorderWidths: Edges(st.BorderWidths, ref v); break;
            case StyleProps.Width: (v[0], v[1]) = (st.Width.Value, (float)st.Width.Kind); break;
            case StyleProps.Height: (v[0], v[1]) = (st.Height.Value, (float)st.Height.Kind); break;
            case StyleProps.Padding: Edges(st.Padding, ref v); break;
            case StyleProps.Margin: Edges(st.Margin, ref v); break;
            case StyleProps.Gap: (v[0], v[1]) = (st.RowGap, st.ColumnGap); break;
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
                    Put(ref Tree.MutableStyle(id), prop, v, absent);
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
                    Put(ref Tree.MutableStyle(id), prop, v, absent);
                }

                TextColorChanged(id);
                break;
            case StyleProps.Opacity: ShowOpacity(id, v[0], keepLayer: true); break;
            case StyleProps.Transform: ShowTransform(id, Recompose(v)); break;
            case StyleProps.BorderColor:
                Put(ref Tree.MutableStyle(id), prop, v, absent);
                InvalidateBox(id);
                break;
            case StyleProps.CornerRadii:
                Put(ref Tree.MutableStyle(id), prop, v, absent);
                // Its own quad restyles in place; a clip to its corners is drawn afresh.
                if (Tree.StyleOf(id).ClipsContent || (ui.Flags & UiFlags.Content) != 0)
                {
                    InvalidatePaint(id);
                }
                else
                {
                    InvalidateBox(id);
                }

                break;
            case StyleProps.Shadow:
                Put(ref Tree.MutableStyle(id), prop, v, absent);
                InvalidatePaint(id);
                break;
            default:   // layout: laid out again
                Put(ref Tree.MutableStyle(id), prop, v, absent);
                Tree.MarkDirty(id);
                break;
        }
    }

    /// <summary>Put <paramref name="v"/> for a property kept in the style into <paramref name="st"/>.</summary>
    static void Put(ref Style st, StyleProps prop, in PropValue v, bool absent)
    {
        switch (prop)
        {
            case StyleProps.Background: st.Background = ToColor(v); break;
            case StyleProps.TextColor: st.TextColor = absent ? null : ToColor(v); break;
            case StyleProps.BorderColor: st.BorderColor = ToColor(v); break;
            case StyleProps.CornerRadii: st.CornerRadii = new Corners(v[0], v[1], v[2], v[3]); break;
            case StyleProps.Shadow: st.Shadow = absent ? null : new BoxShadow(ToColor(v), new Point(v[4], v[5]), v[6], v[7]); break;
            case StyleProps.BorderWidths: st.BorderWidths = ToEdges(v); break;
            case StyleProps.Width: st.Width = new Length((LengthKind)(int)v[1], v[0]); break;
            case StyleProps.Height: st.Height = new Length((LengthKind)(int)v[1], v[0]); break;
            case StyleProps.Padding: st.Padding = ToEdges(v); break;
            case StyleProps.Margin: st.Margin = ToEdges(v); break;
            case StyleProps.Gap: (st.RowGap, st.ColumnGap) = (v[0], v[1]); break;
        }
    }

    /// <summary>Whether a property can move from <paramref name="a"/> to <paramref name="b"/>, rather than jump.</summary>
    static bool Movable(StyleProps prop, in PropValue a, bool aAbsent, in PropValue b, bool bAbsent)
    {
        switch (prop)
        {
            case StyleProps.TextColor: return !aAbsent && !bAbsent;           // inheriting has no colour of its own
            case StyleProps.Shadow: return true;                              // none moves as a clear shadow
            case StyleProps.Width:
            case StyleProps.Height:
                return a[1] == b[1] && a[1] != (float)LengthKind.Auto;        // px to px, or percent to percent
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
        // A transform is compared taken apart, which rounds: within a hundred-thousandth is the same.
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
            StyleProps.Transform or StyleProps.Shadow => 8,
            _ => 4,
        };
        for (int i = 0; i < n; i++)
        {
            into[i] = a[i] + (b[i] - a[i]) * t;
        }

        if (prop is StyleProps.Width or StyleProps.Height)
        {
            into[1] = b[1];
        }
        else if (prop == StyleProps.Transform)
        {
            // A turn goes the short way round, as in CSS: 170° to -170° passes 180°, not 0°.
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

    // Colours move premultiplied, so a fade to transparent keeps its hue.
    static void Color(Rgba c, ref PropValue v) => (v[0], v[1], v[2], v[3]) = (c.R * c.A, c.G * c.A, c.B * c.A, c.A);

    static Rgba ToColor(in PropValue v)
    {
        float a = Math.Clamp(v[3], 0, 1);
        return a <= 0 ? new Rgba(0, 0, 0, 0) : new Rgba(Math.Clamp(v[0] / a, 0, 1), Math.Clamp(v[1] / a, 0, 1), Math.Clamp(v[2] / a, 0, 1), a);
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
        if (a * d - b * c < 0) { sx = -sx; ux = -ux; uy = -uy; }   // a mirror: carried by the x scale
        float angle = MathF.Atan2(uy, ux);
        float along = ux * c + uy * d;                              // the y axis's share along x: skew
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
    /// Whether one of the node's style transitions is moving now, or was given a new value that starts it moving at
    /// the next frame. A closing part waits for this to go false before it leaves the tree, so its ending style is seen.
    /// </summary>
    public static bool IsTransitioning(this Node node) => node.Store.IsTransitioning(node.Store.Check(node));

    /// <summary>
    /// Move <paramref name="props"/> to each new value over <paramref name="duration"/>, by <paramref name="easing"/>
    /// (<see cref="Easing.Ease"/> unless given), after <paramref name="delay"/>, instead of jumping. A new value from
    /// anywhere moves: a state style, a binding, a theme switch or a write. It moves from where the property is, so
    /// a change mid-way turns smoothly, and one back to where it came from takes as long as it had run. Values set
    /// before the node is first drawn do not move. Several calls add up; for a property in more than one, the last wins.
    /// </summary>
    public static Node Transition(this Node node, StyleProps props, TimeSpan duration, Easing? easing = null, TimeSpan delay = default)
    {
        node.Store.AddTransition(node, props, duration, easing ?? Easing.Ease, delay);
        return node;
    }

    /// <summary>Move <paramref name="props"/> over <paramref name="milliseconds"/> ms (see <see cref="Transition(Node, StyleProps, TimeSpan, Easing?, TimeSpan)"/>).</summary>
    public static Node Transition(this Node node, StyleProps props, double milliseconds, Easing? easing = null) =>
        node.Transition(props, TimeSpan.FromMilliseconds(milliseconds), easing);
}
