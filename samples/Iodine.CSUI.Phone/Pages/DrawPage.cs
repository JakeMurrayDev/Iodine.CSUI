using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>A sheet to draw on: a pen's strokes follow its pressure and lean, and reach where the system expects its tip.</summary>
static class DrawPage
{
    /// <summary>A stroke: its points with how wide it is at each, and the pointer that draws it, or 0xFF once it is done.</summary>
    sealed class Stroke(byte pointer, int ink)
    {
        public readonly List<(Point At, float Width)> Points = [], Ahead = [];
        public byte Pointer = pointer;
        public int Ink => ink;
    }

    static readonly Rgba[] s_inks = [Rgba.Hex(0x2563EB), Rgba.Hex(0xDC2626), Rgba.Hex(0x16A34A), Rgba.Hex(0x9333EA)];
    static readonly List<Stroke> s_strokes = [];
    static readonly Signal<string> s_says = Signal("Draw with a pen, a finger or the mouse");
    static readonly Signal<string> s_did = Signal("No double tap or squeeze yet");
    static readonly Signal<int> s_ink = Signal(0);
    static readonly Signal<bool> s_erases = Signal(false);
    static (Point At, float Width)? s_tip;

    /// <summary>Gives the window's input an event, for the pen that draws by itself.</summary>
    public static Func<InputEvent, bool>? Send { get; set; }

    /// <summary>Has the made-up pen write on the sheet, once the page is shown.</summary>
    public static Action? ByItself { get; private set; }

    public static Node Build()
    {
        Node sheet = default;
        ByItself = () => Write(sheet);
        sheet = UI.Canvas(Paint).Flex1().MinH(0).Label("Sheet").Cursor(CursorStyle.Crosshair)
            .OnMouseDown(e => Began(sheet, e))
            .OnMouseMove(e => Moved(sheet, e))
            .OnMouseUp(e => Ended(sheet, e))
            .OnHover(on => { if (!on) { s_tip = null; sheet.InvalidatePaint(); } });
        return Div().SizeFull().FlexCol().Gap(8).Children(
            Div().FlexCol().FlexNone().Gap(8).Px(20).Children(
                Text(static () => s_says.Value).Label("Pen"),
                Text(static () => s_did.Value).Label("Gesture"),
                Div().FlexRow().FlexWrap().Gap(8).Children(
                    Button(static () => s_erases.Value ? "Eraser" : "Ink", static () => s_erases.Value = !s_erases.Value),
                    Button(static () => "Color " + (s_ink.Value + 1), NextInk),
                    Button(static () => "Clear", () => { s_strokes.Clear(); sheet.InvalidatePaint(); }),
                    Button(static () => "A pen by itself", () => Write(sheet)))),
            sheet.OnPenGesture(Gestured));
    }

    static Node Button(Func<string> name, Action click) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().H(40).Px(14).Rounded(10).Border(1).BorderColor(static t => t.Border)
            .PointerEffect().OnClick(_ => click()).Child(Text(name));

    static void NextInk() => s_ink.Value = (s_ink.Value + 1) % s_inks.Length;

    /// <summary>How wide the ink is under a pen: wider the harder it presses, and up to three times as wide as it lies down, as a pencil's side.</summary>
    static float WidthOf(in PenSample s) => (1 + 14 * s.Pressure) * (1 + 2 * Math.Clamp((60 - s.Altitude) / 45, 0, 1));

    static void Began(Node sheet, MouseDownEvent e)
    {
        s_tip = null;
        if (e.Button != MouseButton.Left || e.Pointer == PointerKind.Touch && PenSettings.PenOnlyDrawing)
        {
            return;
        }

        var stroke = new Stroke(e.PointerId, s_ink.Peek());
        s_strokes.Add(stroke);
        Add(sheet, stroke, e.LocalPosition, e.Pen);
    }

    static void Moved(Node sheet, MouseMoveEvent e)
    {
        if (e.Pen is { } pen)
        {
            Say(pen);
        }

        if (s_strokes.Find(s => s.Pointer == e.PointerId) is { } stroke)
        {
            Add(sheet, stroke, e.LocalPosition, e.Pen);
        }
        else if (e.Pen is { } hover && PenSettings.ShowsHoverPreview)
        {
            s_tip = (e.LocalPosition, WidthOf(hover.Latest with { Pressure = 0.3f }));
            sheet.InvalidatePaint();
        }
    }

    static void Ended(Node sheet, MouseUpEvent e)
    {
        if (s_strokes.Find(s => s.Pointer == e.PointerId) is not { } stroke)
        {
            return;
        }

        if (e.IsCanceled)
        {
            s_strokes.Remove(stroke);
        }

        stroke.Pointer = 0xFF;
        stroke.Ahead.Clear();
        sheet.InvalidatePaint();
    }

    static void Add(Node sheet, Stroke stroke, Point at, PenInput? pen)
    {
        stroke.Ahead.Clear();
        if (s_erases.Peek())
        {
            s_strokes.RemoveAll(s => s != stroke && s.Points.Exists(p => MathF.Abs(p.At.X - at.X) + MathF.Abs(p.At.Y - at.Y) < 16));
        }
        else if (pen is null)
        {
            stroke.Points.Add((at, 4));
        }
        else
        {
            foreach (var s in pen.Samples)
            {
                stroke.Points.Add((sheet.ToLocal(s.Position), WidthOf(s)));
            }

            foreach (var s in pen.Predicted)
            {
                stroke.Ahead.Add((sheet.ToLocal(s.Position), WidthOf(s)));
            }
        }

        sheet.InvalidatePaint();
    }

    static void Paint(Canvas c)
    {
        foreach (var s in s_strokes)
        {
            var last = Line(c, s.Points, default, s_inks[s.Ink]);
            Line(c, s.Ahead, last, s_inks[s.Ink]);
        }

        if (s_tip is { } tip)
        {
            c.FillRect(new Bounds(tip.At.X - tip.Width / 2, tip.At.Y - tip.Width / 2, tip.Width, tip.Width), Rgba.Transparent, Corners.All(tip.Width / 2), 1, s_inks[s_ink.Peek()]);
        }
    }

    static (Point At, float Width) Line(Canvas c, List<(Point At, float Width)> points, (Point At, float Width) from, Rgba ink)
    {
        foreach (var to in points)
        {
            c.StrokeLine([from.Width > 0 ? from.At : to.At, to.At], from.Width > 0 ? (from.Width + to.Width) / 2 : to.Width, ink);
            from = to;
        }

        return from;
    }

    static void Say(PenInput pen)
    {
        var s = pen.Latest;
        s_says.Value = $"Pressure {s.Pressure:0.00}, {s.Altitude:0}° up, toward {s.Azimuth:0}°, turned {s.Roll:0}°, {s.Distance:0.0} away; {pen.Samples.Length} samples, {pen.Predicted.Length} ahead";
    }

    /// <summary>A double tap or a squeeze does what the person has chosen for it, as far as the sheet has it.</summary>
    static bool Gestured(PenGestureEvent e)
    {
        s_did.Value = $"{e.Gesture} {e.Phase}, for {e.Action}" + (e.Pen is { } pen ? $" at {pen.Latest.Position}" : "");
        if (e.Phase == PenGesturePhase.Ended)
        {
            switch (e.Action)
            {
                case PenAction.SwitchEraser or PenAction.SwitchPrevious:
                    s_erases.Value = !s_erases.Peek();
                    break;
                case PenAction.ShowColors or PenAction.ShowInkAttributes or PenAction.ShowToolsAtPen:
                    NextInk();
                    break;
            }
        }

        return true;
    }

    /// <summary>A made-up pen writes a wave that presses harder and harder and leans over, for a device with no pen.</summary>
    static void Write(Node sheet)
    {
        var from = sheet.WindowPosition;
        PenSample At(int i) => new(new Point(from.X + 30 + i * 1.5f, from.Y + 120 + 60 * MathF.Sin(i / 14f)), Math.Min(1, i / 180f)) { Altitude = 90 - i / 4f, Azimuth = 45 };
        Send?.Invoke(new MouseDownEvent(At(0).Position, MouseButton.Left, Pointer: PointerKind.Pen) { Pen = new([At(0)]) });
        for (int i = 1; i <= 200; i += 4)
        {
            Send?.Invoke(new MouseMoveEvent(At(i + 3).Position, Pointer: PointerKind.Pen) { Pen = new([At(i), At(i + 1), At(i + 2), At(i + 3)], [At(i + 5), At(i + 7)]) });
        }

        Send?.Invoke(new MouseUpEvent(At(204).Position, MouseButton.Left, Pointer: PointerKind.Pen) { Pen = new([At(204)]) });
    }
}
