using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// The side of its anchor a popup sits on. <see cref="InlineStart"/> and <see cref="InlineEnd"/> follow the reading
/// direction: in a right-to-left context the start is the right.
/// </summary>
public enum Side : byte { Bottom, Top, Left, Right, InlineStart, InlineEnd }

/// <summary>How a popup lines up with its anchor along the side it sits on: centred, or with its start or end edge on the anchor's.</summary>
public enum Alignment : byte { Center, Start, End }

/// <summary>What a popup does when its side has no room: moves to the side that has (the default), slides along the window's edge to stay in view, or stays.</summary>
public enum SideCollision : byte { Flip, Shift, None }

/// <summary>What a popup does when its alignment would take it out of view: takes the other alignment (the default), slides to stay in view, or stays.</summary>
public enum AlignCollision : byte { Flip, Shift, None }

/// <summary>
/// Which side across a popup tries when neither its side nor the opposite one has room: the end (right, or below for
/// a popup to the left or right; the default), the start, or none, keeping it on the side's axis.
/// </summary>
public enum FallbackAxisSide : byte { End, Start, None }

/// <summary>How a popup keeps in view when its anchor is near an edge of the window. The default flips both side and alignment.</summary>
public readonly record struct CollisionAvoidance(SideCollision Side = SideCollision.Flip, AlignCollision Align = AlignCollision.Flip,
    FallbackAxisSide FallbackAxisSide = FallbackAxisSide.End)
{
    /// <summary>For a list under its trigger (a select's): flips, but never to a side across.</summary>
    public static CollisionAvoidance Dropdown => new(FallbackAxisSide: FallbackAxisSide.None);
}

/// <summary>What an <see cref="OffsetFunction"/> is told: the side and alignment being tried, and the sizes of the anchor and popup.</summary>
public readonly record struct OffsetInfo(Side Side, Alignment Align, Size Anchor, Size Positioner);

/// <summary>An offset worked out for each placement tried, as a popup flips: one gap for its side, another when it is beside.</summary>
public delegate float OffsetFunction(OffsetInfo info);

/// <summary>
/// What to place, against what (<see cref="Anchoring.Place"/>). All rectangles are in window coordinates. The defaults are
/// a popup's: below its anchor and centred on it, 5 px from the window's edges, flipping when it has no room.
/// </summary>
public record struct AnchorRequest(Bounds Anchor, Size Popup, Bounds Boundary)
{
    /// <summary>The part of the window the anchor can show in (scroll views and clipping boxes around it): <see cref="AnchorPlacement.AnchorHidden"/> is set once none of it shows.</summary>
    public Bounds AnchorClip = Bounds.Infinite;
    /// <summary>The side the popup prefers.</summary>
    public Side Side;
    /// <summary>How the popup lines up with its anchor along that side.</summary>
    public Alignment Align;
    /// <summary>The gap between anchor and popup.</summary>
    public float SideOffset;
    /// <summary>A shift along the anchor's edge: toward the end for start and centre alignment, toward the start for end alignment.</summary>
    public float AlignOffset;
    /// <summary>Replaces <see cref="SideOffset"/>, worked out for each placement tried.</summary>
    public OffsetFunction? SideOffsetBy;
    /// <summary>Replaces <see cref="AlignOffset"/>, worked out for each placement tried.</summary>
    public OffsetFunction? AlignOffsetBy;
    /// <summary>The room kept between the popup and the edges of <see cref="AnchorRequest.Boundary"/>.</summary>
    public Edges CollisionPadding = Edges.All(5);
    /// <summary>How the popup keeps in view.</summary>
    public CollisionAvoidance Collision;
    /// <summary>Keep the popup in view even once its anchor has left it, rather than staying beside the anchor.</summary>
    public bool Sticky;
    /// <summary>Whether the reading direction is right to left: start and end swap across, as the inline sides do.</summary>
    public bool Rtl;
    /// <summary>The size of the popup's arrow, when it has one: the popup keeps it pointing at the anchor.</summary>
    public Size? Arrow;
    /// <summary>The room kept between the arrow and the popup's corners.</summary>
    public float ArrowPadding = 5;
}

/// <summary>
/// Where <see cref="Anchoring.Place"/> put a popup: its <see cref="Position"/> (top-left, in the window), the side and
/// alignment it took (which collisions may have changed), the room it has, where its arrow goes, the point it should grow
/// from, and whether its anchor is out of sight.
/// </summary>
public readonly record struct AnchorPlacement(Point Position, Side Side, Side PhysicalSide, Alignment Align, Size Available,
    float ArrowOffset, bool ArrowUncentered, Point TransformOrigin, bool AnchorHidden)
{
    /// <summary>Before anything is placed: at the window's origin, below, with the whole window available.</summary>
    public static AnchorPlacement Initial(Size window, Side side = Side.Bottom, Alignment align = Alignment.Center) =>
        new(default, side, side is Side.InlineStart ? Side.Left : side is Side.InlineEnd ? Side.Right : side, align, window, 0, false, default, false);

    /// <summary>The <see cref="TransformOrigin"/> as fractions of a popup of <paramref name="size"/>, as a <c>Transform</c> takes it.</summary>
    public (float X, float Y) OriginFraction(Size size) =>
        (size.Width > 0 ? TransformOrigin.X / size.Width : 0.5f, size.Height > 0 ? TransformOrigin.Y / size.Height : 0.5f);
}

/// <summary>
/// Places a popup beside its anchor and keeps it in view: the arithmetic of the Floating UI library (1.8), which the web's
/// popups use, so a popup here lands on the pixel where one there would. The steps run in its order (offset, then flip and
/// shift, size, arrow, transform origin, hide), and a step that changes the placement starts them again. Allocates nothing.
/// </summary>
public static class Anchoring
{
    // Physical sides, as Floating UI numbers its overflow: top, right, bottom, left. Alignment: none, start, end.
    const byte T = 0, R = 1, B = 2, L = 3;
    const byte NoAlign = 0, AStart = 1, AEnd = 2;

    // A placement in one byte: its side in the low two bits, its alignment above.
    static byte Pl(byte side, byte align) => (byte)(side | align << 2);
    static byte SideOf(byte p) => (byte)(p & 3);
    static byte AlignOf(byte p) => (byte)(p >> 2);
    static bool IsY(byte side) => side is T or B;   // the side's axis is y: above or below
    static byte Opp(byte side) => (byte)((side + 2) & 3);
    static byte OppAlign(byte p) => AlignOf(p) switch { AStart => Pl(SideOf(p), AEnd), AEnd => Pl(SideOf(p), AStart), _ => p };
    static byte OppPlacement(byte p) => Pl(Opp(SideOf(p)), AlignOf(p));

    const byte MwOffset = 0, MwFlip = 1, MwShift = 2, MwSize = 3, MwArrow = 4, MwOrigin = 5, MwHide = 6;

    struct Overflow
    {
        public float Top, Right, Bottom, Left;
        public readonly float this[byte side] => side switch { T => Top, R => Right, B => Bottom, _ => Left };
    }

    struct FlipRecord
    {
        public byte P, Count;
        public float O0, O1, O2;
        public readonly float this[int i] => i == 0 ? O0 : i == 1 ? O1 : O2;
    }

    [InlineArray(8)]
    struct FlipRecords { FlipRecord _e; }

    // What a pass knows: the coordinates so far and each step's data, which outlives the resets as Floating UI's does.
    struct State
    {
        public float X, Y;
        public byte P, Initial;
        public bool OffsetHas;
        public float OffsetX, OffsetY;
        public byte OffsetP;
        public bool FlipHas;
        public int FlipIndex, FlipCount;
        public FlipRecords Flips;
        public bool ShiftHas, ShiftEnX, ShiftEnY;
        public float ShiftX, ShiftY;
        public float AvailW, AvailH;
        public bool ArrowHas;
        public float ArrowX, ArrowY, ArrowCenterOffset, ArrowAlignmentOffset;
        public Point Origin;
        public bool Hidden;
    }

    /// <summary>Place the popup: see <see cref="AnchorRequest"/> for what it is placed against and how.</summary>
    public static AnchorPlacement Place(in AnchorRequest q)
    {
        bool rtl = q.Rtl;
        bool logical = q.Side is Side.InlineStart or Side.InlineEnd;
        byte side = q.Side switch
        {
            Side.Top => T,
            Side.Left => L,
            Side.Right => R,
            Side.InlineStart => rtl ? R : L,
            Side.InlineEnd => rtl ? L : R,
            _ => B,
        };
        byte align = q.Align switch { Alignment.Start => AStart, Alignment.End => AEnd, _ => NoAlign };
        var cs = q.Collision.Side;
        var ca = q.Collision.Align;
        bool shiftOn = !(ca == AlignCollision.None && cs != SideCollision.Shift);
        bool crossShift = shiftOn && (q.Sticky || cs == SideCollision.Shift);

        Span<byte> mw = stackalloc byte[7];
        int n = 0;
        mw[n++] = MwOffset;
        bool shiftFirst = cs == SideCollision.Shift || ca == AlignCollision.Shift || align == NoAlign;
        if (shiftFirst)
        {
            if (shiftOn)
            {
                mw[n++] = MwShift;
            }

            if (cs != SideCollision.None)
            {
                mw[n++] = MwFlip;
            }
        }
        else
        {
            if (cs != SideCollision.None)
            {
                mw[n++] = MwFlip;
            }

            if (shiftOn)
            {
                mw[n++] = MwShift;
            }
        }
        mw[n++] = MwSize;
        mw[n++] = MwArrow;
        mw[n++] = MwOrigin;
        mw[n++] = MwHide;

        var s = new State { P = Pl(side, align), Initial = Pl(side, align), ArrowX = float.NaN, ArrowY = float.NaN };
        (s.X, s.Y) = Coords(q.Anchor, q.Popup, s.P, rtl);
        int resets = 0;
        for (int i = 0; i < n;)
        {
            int reset = Run(mw[i], ref s, in q, rtl, logical, crossShift, out byte next);
            if (reset != 0 && resets < 50)
            {
                resets++;
                if (reset == ResetPlacement)
                {
                    if (next != NoPlacement)
                    {
                        s.P = next;
                    }

                    (s.X, s.Y) = Coords(q.Anchor, q.Popup, s.P, rtl);
                }
                i = 0;
                continue;
            }
            i++;
        }

        byte rs = SideOf(s.P);
        var physical = rs switch { T => Side.Top, R => Side.Right, B => Side.Bottom, _ => Side.Left };
        bool vertical = IsY(rs);
        float arrow = vertical ? s.ArrowX : s.ArrowY;
        return new AnchorPlacement(new Point(s.X, s.Y), LogicalSide(rs, logical, rtl), physical, PublicAlign(AlignOf(s.P)),
            new Size(s.AvailW, s.AvailH), float.IsNaN(arrow) ? 0 : arrow, q.Arrow.HasValue && s.ArrowCenterOffset != 0, s.Origin, s.Hidden);
    }

    const int ResetNone = 0, ResetInPlace = 1, ResetPlacement = 2;
    const byte NoPlacement = 255;

    static Side LogicalSide(byte side, bool logical, bool rtl) => side switch
    {
        T => Side.Top,
        B => Side.Bottom,
        R => logical ? (rtl ? Side.InlineStart : Side.InlineEnd) : Side.Right,
        _ => logical ? (rtl ? Side.InlineEnd : Side.InlineStart) : Side.Left,
    };

    static Alignment PublicAlign(byte a) => a switch { AStart => Alignment.Start, AEnd => Alignment.End, _ => Alignment.Center };

    static (float X, float Y) Coords(in Bounds r, Size f, byte p, bool rtl)
    {
        byte side = SideOf(p), align = AlignOf(p);
        float commonX = r.X + r.Width / 2 - f.Width / 2;
        float commonY = r.Y + r.Height / 2 - f.Height / 2;
        bool y = IsY(side);
        float commonAlign = y ? r.Width / 2 - f.Width / 2 : r.Height / 2 - f.Height / 2;
        float cx, cy;
        switch (side)
        {
            case T: cx = commonX; cy = r.Y - f.Height; break;
            case B: cx = commonX; cy = r.Y + r.Height; break;
            case R: cx = r.X + r.Width; cy = commonY; break;
            default: cx = r.X - f.Width; cy = commonY; break;
        }
        if (align != NoAlign)
        {
            float d = commonAlign * (align == AEnd ? 1 : -1) * (rtl && y ? -1 : 1);
            if (y)
            {
                cx += d;
            }
            else
            {
                cy += d;
            }
        }
        return (cx, cy);
    }

    static Overflow Detect(float x, float y, Size f, in Bounds clip, in Edges pad) => new()
    {
        Top = clip.Y - y + pad.Top,
        Bottom = y + f.Height - clip.Bottom + pad.Bottom,
        Left = clip.X - x + pad.Left,
        Right = x + f.Width - clip.Right + pad.Right,
    };

    static float Clamp(float lo, float v, float hi) => MathF.Max(lo, MathF.Min(v, hi));

    // NaN counts as 0, as JavaScript's `|| 0` makes it.
    static float Num(float v) => float.IsNaN(v) ? 0 : v;

    static OffsetInfo Info(in AnchorRequest q, byte p, bool logical, bool rtl) =>
        new(LogicalSide(SideOf(p), logical, rtl), PublicAlign(AlignOf(p)), new Size(q.Anchor.Width, q.Anchor.Height), q.Popup);

    static float SideOffsetAt(in AnchorRequest q, byte p, bool logical, bool rtl) =>
        q.SideOffsetBy is { } f ? f(Info(q, p, logical, rtl)) : q.SideOffset;

    static int Run(byte step, ref State s, in AnchorRequest q, bool rtl, bool logical, bool crossShift, out byte next)
    {
        next = NoPlacement;
        switch (step)
        {
            case MwOffset: Offset(ref s, in q, rtl, logical); return ResetNone;
            case MwFlip: return Flip(ref s, in q, rtl, out next);
            case MwShift: Shift(ref s, in q, crossShift); return ResetNone;
            case MwSize: SizeStep(ref s, in q, rtl); return ResetNone;
            case MwArrow: return ArrowStep(ref s, in q);
            case MwOrigin: OriginStep(ref s, in q, rtl, logical, crossShift); return ResetNone;
            default: HideStep(ref s, in q); return ResetNone;
        }
    }

    static void Offset(ref State s, in AnchorRequest q, bool rtl, bool logical)
    {
        // The same placement, already nudged by the arrow: the coordinates have the offset in them.
        if (s.OffsetHas && s.P == s.OffsetP && s.ArrowAlignmentOffset != 0)
        {
            return;
        }

        byte side = SideOf(s.P), align = AlignOf(s.P);
        bool vertical = IsY(side);
        float mainMulti = side is L or T ? -1 : 1;
        float crossMulti = rtl && vertical ? -1 : 1;
        float main = Num(SideOffsetAt(in q, s.P, logical, rtl));
        float alignAxis = Num(q.AlignOffsetBy is { } f ? f(Info(q, s.P, logical, rtl)) : q.AlignOffset);
        float cross = alignAxis;
        if (align != NoAlign)
        {
            cross = align == AEnd ? -alignAxis : alignAxis;
        }

        float dx = vertical ? cross * crossMulti : main * mainMulti;
        float dy = vertical ? main * mainMulti : cross * crossMulti;
        s.X += dx;
        s.Y += dy;
        s.OffsetHas = true;
        s.OffsetX = dx;
        s.OffsetY = dy;
        s.OffsetP = s.P;
    }

    static (byte, byte) AlignmentSides(byte p, in Bounds r, Size f, bool rtl)
    {
        byte align = AlignOf(p);
        bool alignX = IsY(SideOf(p));   // the alignment axis is across the side's
        byte main = alignX ? (align == (rtl ? AEnd : AStart) ? R : L) : (align == AStart ? B : T);
        if ((alignX ? r.Width : r.Height) > (alignX ? f.Width : f.Height))
        {
            main = Opp(main);
        }

        return (main, Opp(main));
    }

    static int Flip(ref State s, in AnchorRequest q, bool rtl, out byte next)
    {
        next = NoPlacement;
        if (s.ArrowAlignmentOffset != 0)
        {
            return ResetNone;
        }

        var cs = q.Collision.Side;
        var ca = q.Collision.Align;
        var fb = q.Collision.FallbackAxisSide;
        bool mainAxis = cs == SideCollision.Flip;
        bool crossAlignment = ca == AlignCollision.Flip;
        byte initial = s.Initial, initialSide = SideOf(initial);
        bool initialY = IsY(initialSide);

        // The placements to try: the one asked for, then the others as Floating UI orders them.
        Span<byte> placements = stackalloc byte[8];
        int count = 0;
        placements[count++] = initial;
        if (AlignOf(initial) == NoAlign)
        {
            placements[count++] = OppPlacement(initial);
        }
        else
        {
            placements[count++] = OppAlign(initial);
            placements[count++] = OppPlacement(initial);
            placements[count++] = OppAlign(OppPlacement(initial));
        }
        if (fb != FallbackAxisSide.None)
        {
            bool start = fb == FallbackAxisSide.Start;
            byte a, b;
            if (initialY)
            {
                (a, b) = rtl ? (start ? (R, L) : (L, R)) : (start ? (L, R) : (R, L));
            }
            else
            {
                (a, b) = start ? (T, B) : (B, T);
            }

            byte al = AlignOf(initial);
            placements[count++] = Pl(a, al);
            placements[count++] = Pl(b, al);
            if (al != NoAlign)
            {
                placements[count++] = OppAlign(Pl(a, al));
                placements[count++] = OppAlign(Pl(b, al));
            }
        }

        var pad = q.CollisionPadding;
        // One more pixel on every side, and another on the side across from the one asked for, so it wins a tie (an
        // inline side, which only becomes physical here, gets no tie-break, as in Base UI).
        var biased = new Edges(pad.Top + 1 + (q.Side == Side.Bottom ? 1 : 0), pad.Right + 1 + (q.Side == Side.Left ? 1 : 0),
            pad.Bottom + 1 + (q.Side == Side.Top ? 1 : 0), pad.Left + 1 + (q.Side == Side.Right ? 1 : 0));
        var clip = q.Boundary;
        var o = Detect(s.X, s.Y, q.Popup, in clip, in biased);
        var rec = new FlipRecord { P = s.P };
        if (mainAxis)
        {
            Add(ref rec, o[SideOf(s.P)]);
        }

        if (crossAlignment)
        {
            var (s0, s1) = AlignmentSides(s.P, q.Anchor, q.Popup, rtl);
            Add(ref rec, o[s0]);
            Add(ref rec, o[s1]);
        }

        var records = s.FlipHas ? s.Flips : default;
        int recCount = s.FlipHas ? s.FlipCount : 0;
        if (recCount < 8)
        {
            records[recCount++] = rec;
        }

        bool fits = true;
        for (int i = 0; i < rec.Count; i++)
        {
            if (!(rec[i] <= 0)) { fits = false; break; }
        }

        if (fits)
        {
            return ResetNone;
        }

        int nextIndex = (s.FlipHas ? s.FlipIndex : 0) + 1;
        if (nextIndex < count)
        {
            byte candidate = placements[nextIndex];
            bool ignoreCross = crossAlignment && initialY != IsY(SideOf(candidate));
            bool leave = true;
            if (ignoreCross)
            {
                // Leave the side's axis only once every placement on it overflowed on its side.
                for (int i = 0; i < recCount; i++)
                {
                    if (IsY(SideOf(records[i].P)) == initialY && !(records[i].Count > 0 && records[i][0] > 0)) { leave = false; break; }
                }
            }
            if (leave)
            {
                s.FlipHas = true;
                s.FlipIndex = nextIndex;
                s.Flips = records;
                s.FlipCount = recCount;
                next = candidate;
                return ResetPlacement;
            }
        }

        // None fits: the placement tried that fits on its side and overflows least on its alignment, else the best fit.
        int best = -1;
        float bestValue = 0;
        for (int i = 0; i < recCount; i++)
        {
            ref readonly var d = ref records[i];
            if (!(d.Count > 0 && d[0] <= 0))
            {
                continue;
            }

            float v = d.Count > 1 ? d[1] : float.NaN;
            if (best < 0 || v < bestValue) { best = i; bestValue = v; }
        }
        if (best < 0)
        {
            for (int i = 0; i < recCount; i++)
            {
                ref readonly var d = ref records[i];
                if (fb != FallbackAxisSide.None && !(IsY(SideOf(d.P)) == initialY || IsY(SideOf(d.P))))
                {
                    continue;
                }

                float sum = 0;
                for (int k = 0; k < d.Count; k++)
                {
                    if (d[k] > 0)
                    {
                        sum += d[k];
                    }
                }

                if (best < 0 || sum < bestValue) { best = i; bestValue = sum; }
            }
        }
        byte reset = best < 0 ? NoPlacement : records[best].P;
        if (s.P != reset)
        {
            next = reset;
            return ResetPlacement;
        }
        return ResetNone;

        static void Add(ref FlipRecord r, float v)
        {
            switch (r.Count)
            {
                case 0: r.O0 = v; break;
                case 1: r.O1 = v; break;
                default: r.O2 = v; break;
            }
            r.Count++;
        }
    }

    static void Shift(ref State s, in AnchorRequest q, bool crossShift)
    {
        bool mainAxis = q.Collision.Align != AlignCollision.None;
        var clip = q.Boundary;
        var pad = q.CollisionPadding;
        var o = Detect(s.X, s.Y, q.Popup, in clip, in pad);
        bool crossY = IsY(SideOf(s.P));   // the side's axis; the main (alignment) axis is the other
        float mainCoord = crossY ? s.X : s.Y;
        float crossCoord = crossY ? s.Y : s.X;
        if (mainAxis)
        {
            mainCoord = crossY ? Clamp(mainCoord + o.Left, mainCoord, mainCoord - o.Right) : Clamp(mainCoord + o.Top, mainCoord, mainCoord - o.Bottom);
        }

        if (crossShift)
        {
            crossCoord = crossY ? Clamp(crossCoord + o.Top, crossCoord, crossCoord - o.Bottom) : Clamp(crossCoord + o.Left, crossCoord, crossCoord - o.Right);
        }
        // Kept against its anchor, unless it shifts across too (sticky, or a side that shifts rather than flips: a
        // context menu, whose anchor is a point).
        if (!crossShift)
        {
            LimitShift(ref mainCoord, ref crossCoord, ref s, in q, crossY);
        }

        float nx = crossY ? mainCoord : crossCoord;
        float ny = crossY ? crossCoord : mainCoord;
        s.ShiftHas = true;
        s.ShiftX = nx - s.X;
        s.ShiftY = ny - s.Y;
        s.ShiftEnX = crossY ? mainAxis : crossShift;
        s.ShiftEnY = crossY ? crossShift : mainAxis;
        s.X = nx;
        s.Y = ny;
    }

    // The popup slides along its anchor only until its edge is past the anchor's far edge by half the arrow and padding.
    static void LimitShift(ref float mainCoord, ref float crossCoord, ref State s, in AnchorRequest q, bool crossY)
    {
        var r = q.Anchor;
        var f = q.Popup;
        float offset = 0;
        if (q.Arrow is { } arrow)
        {
            var pad = q.CollisionPadding;
            offset = crossY ? arrow.Width / 2 + (pad.Left + pad.Right) / 2 : arrow.Height / 2 + (pad.Top + pad.Bottom) / 2;
        }
        // Main (alignment) axis.
        if (crossY)
        {
            mainCoord = Bound(mainCoord, r.X - f.Width + offset, r.X + r.Width - offset);
        }
        else
        {
            mainCoord = Bound(mainCoord, r.Y - f.Height + offset, r.Y + r.Height - offset);
        }
        // Cross (side) axis: the offset step's gap kept.
        bool origin = SideOf(s.P) is L or T;
        float off = s.OffsetHas ? (crossY ? s.OffsetY : s.OffsetX) : 0;
        if (crossY)
        {
            crossCoord = Bound(crossCoord, r.Y - f.Height + (origin ? off : 0), r.Y + r.Height + (origin ? 0 : off));
        }
        else
        {
            crossCoord = Bound(crossCoord, r.X - f.Width + (origin ? off : 0), r.X + r.Width + (origin ? 0 : off));
        }

        static float Bound(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }

    static void SizeStep(ref State s, in AnchorRequest q, bool rtl)
    {
        var clip = q.Boundary;
        var pad = q.CollisionPadding;
        var o = Detect(s.X, s.Y, q.Popup, in clip, in pad);
        byte side = SideOf(s.P), align = AlignOf(s.P);
        float w = q.Popup.Width, h = q.Popup.Height;
        byte heightSide, widthSide;
        if (side is T or B)
        {
            heightSide = side;
            widthSide = align == (rtl ? AStart : AEnd) ? L : R;
        }
        else
        {
            widthSide = side;
            heightSide = align == AEnd ? T : B;
        }
        float maxClipH = h - o.Top - o.Bottom;
        float maxClipW = w - o.Left - o.Right;
        float availH = MathF.Min(h - o[heightSide], maxClipH);
        float availW = MathF.Min(w - o[widthSide], maxClipW);
        if (s.ShiftHas && s.ShiftEnX)
        {
            availW = maxClipW;
        }

        if (s.ShiftHas && s.ShiftEnY)
        {
            availH = maxClipH;
        }

        if (!s.ShiftHas && align == NoAlign)
        {
            float xMin = MathF.Max(o.Left, 0), xMax = MathF.Max(o.Right, 0);
            float yMin = MathF.Max(o.Top, 0), yMax = MathF.Max(o.Bottom, 0);
            if (IsY(side))
            {
                availW = w - 2 * (xMin != 0 || xMax != 0 ? xMin + xMax : MathF.Max(o.Left, o.Right));
            }
            else
            {
                availH = h - 2 * (yMin != 0 || yMax != 0 ? yMin + yMax : MathF.Max(o.Top, o.Bottom));
            }
        }
        s.AvailW = availW;
        s.AvailH = availH;
    }

    static int ArrowStep(ref State s, in AnchorRequest q)
    {
        // Without an arrow part a 0×0 stand-in still runs, so the transform origin can point at the anchor.
        var dim = q.Arrow ?? default;
        float pad = q.Arrow.HasValue ? q.ArrowPadding : 0;
        var r = q.Anchor;
        var f = q.Popup;
        bool axisY = !IsY(SideOf(s.P));   // the alignment axis
        float refLen = axisY ? r.Height : r.Width, refAt = axisY ? r.Y : r.X;
        float fltLen = axisY ? f.Height : f.Width;
        float arrowLen = axisY ? dim.Height : dim.Width;
        float coord = axisY ? s.Y : s.X;
        float endDiff = refLen + refAt - coord - fltLen;
        float startDiff = coord - refAt;
        float clientSize = fltLen;
        float centerToReference = endDiff / 2 - startDiff / 2;
        float largest = clientSize / 2 - arrowLen / 2 - 1;
        float minPad = MathF.Min(pad, largest), maxPad = MathF.Min(pad, largest);
        float min = minPad, max = clientSize - arrowLen - maxPad;
        float center = clientSize / 2 - arrowLen / 2 + centerToReference;
        float offset = Clamp(min, center, max);
        bool add = !s.ArrowHas && AlignOf(s.P) != NoAlign && center != offset
            && refLen / 2 - (center < min ? minPad : maxPad) - arrowLen / 2 < 0;
        float alignmentOffset = add ? (center < min ? center - min : center - max) : 0;
        if (axisY) { s.Y = coord + alignmentOffset; s.ArrowY = offset; }
        else { s.X = coord + alignmentOffset; s.ArrowX = offset; }
        s.ArrowCenterOffset = center - offset - alignmentOffset;
        if (add)
        {
            s.ArrowAlignmentOffset = alignmentOffset;
        }

        s.ArrowHas = true;
        return add ? ResetInPlace : ResetNone;
    }

    static void OriginStep(ref State s, in AnchorRequest q, bool rtl, bool logical, bool crossShift)
    {
        byte side = SideOf(s.P), align = AlignOf(s.P);
        bool vertical = IsY(side);
        var f = q.Popup;
        float sideOffset = SideOffsetAt(in q, s.P, logical, rtl);
        float shiftAmount = s.ShiftHas ? (vertical ? s.ShiftX : s.ShiftY) : 0;
        float cross;
        if (!q.Arrow.HasValue && align != NoAlign && MathF.Abs(shiftAmount) <= 1)
        {
            cross = (align == AStart) == (vertical && rtl) ? (vertical ? f.Width : f.Height) : 0;
        }
        else
        {
            float arrowAt = vertical ? s.ArrowX : s.ArrowY;
            float arrowSize = q.Arrow is { } a ? (vertical ? a.Width : a.Height) : 0;
            cross = (float.IsNaN(arrowAt) ? 0 : arrowAt) + arrowSize / 2;
        }
        float along = side is T or L ? (vertical ? f.Height : f.Width) + sideOffset : -sideOffset;
        if (crossShift && vertical && MathF.Abs(s.ShiftHas ? s.ShiftY : 0) > sideOffset)
        {
            along = q.Anchor.Y + q.Anchor.Height / 2 - s.Y;   // pushed over its anchor: grow from the anchor's middle
        }

        s.Origin = vertical ? new Point(cross, along) : new Point(along, cross);
    }

    static void HideStep(ref State s, in AnchorRequest q)
    {
        var r = q.Anchor;
        bool unplaced = r.Width == 0 && r.Height == 0 && r.X == 0 && r.Y == 0;
        // Against what clips the anchor (within the window), not the collision boundary.
        var clip = q.AnchorClip;
        var o = Detect(r.X, r.Y, new Size(r.Width, r.Height), in clip, default);
        bool clipped = o.Top - r.Height >= 0 || o.Right - r.Width >= 0 || o.Bottom - r.Height >= 0 || o.Left - r.Width >= 0;
        s.Hidden = unplaced || clipped;
    }
}
