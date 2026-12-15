using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor;

public readonly record struct Wind(float Bearing, float Force);

/// <summary>An invented control: a round pad that picks a bearing and a force together, with three preset chips.</summary>
public sealed class WindPad
{
    static readonly (string Name, Wind Value)[] Presets = [("Calm", new(0, 0.1f)), ("Trade", new(70, 0.5f)), ("Gale", new(250, 0.95f))];

    public Signal<Wind> Value { get; } = Signal(new Wind(45, 0.4f));
    public Node Pad { get; private set; }
    public Node Knob { get; private set; }
    public int Commits { get; private set; }

    public Node Build()
    {
        var chips = new Composite { Orientation = Orientation.Horizontal };
        Pad = Div().Relative().Size(160).Focusable().Role(Role.Slider).Label("Wind").Cursor(CursorStyle.Crosshair)
            .Range(() => Value.Value.Bearing, 0, 360)
            .AccessValue(() => Describe(Value.Value))
            .OnAccessAction(AccessAction.Increment, _ => Turn(5))
            .OnAccessAction(AccessAction.Decrement, _ => Turn(-5))
            .OnMouseDown(e => Aim(e.Position))
            .OnMouseMove(e =>
            {
                if (Pad.States().HasFlag(NodeStates.Active))
                {
                    Aim(e.Position);
                }
            })
            .OnMouseUp(_ => Commits++)
            .OnKeyDown(Key)
            .Active(static s => s.Cursor(CursorStyle.Grabbing))
            .Children(
                Canvas(() => (Value.Value, Themes.Current), static (c, v) => Draw(c, v.Item1, v.Item2)).Absolute().SizeFull(),
                Knob = Div().Absolute().Size(16).RoundedFull().Bg(static t => t.Accent).PointerPassThrough()
                    .Bind(() => At(Value.Value), static (n, p) => n.Left(p.X - 8).Top(p.Y - 8)));
        return Div().PanelBox().ItemsCenter().Children(
            Text("Wind").Heading(), Pad, Text(() => Describe(Value.Value)).Soft(),
            chips.Root(Div().Flex().Set(static t => t.Unit, static (n, u) => n.Gap(u)).Role(Role.Toolbar).Label("Presets"))
                .Children([.. Presets.Select(p => chips.Item(Recipes.Button(p.Name, () => { Value.Value = p.Value; Commits++; }, scale: Scale.Small)))]));
    }

    static string Describe(Wind w) => $"{w.Bearing:0}° at {w.Force * 100:0}%";

    static Point At(Wind w)
    {
        float a = w.Bearing * MathF.PI / 180;
        return new Point(80 + MathF.Sin(a) * 72 * w.Force, 80 - MathF.Cos(a) * 72 * w.Force);
    }

    void Turn(float by) => Value.Value = Value.Peek() with { Bearing = (Value.Peek().Bearing + by + 360) % 360 };

    void Aim(Point window)
    {
        var at = Pad.WindowPosition;
        float x = window.X - at.X - 80, y = window.Y - at.Y - 80;
        float bearing = (MathF.Atan2(x, -y) * 180 / MathF.PI + 360) % 360;
        Value.Value = new Wind(bearing, Math.Clamp(MathF.Sqrt(x * x + y * y) / 72, 0, 1));
    }

    bool Key(KeyDownEvent k)
    {
        switch (k.Key)
        {
            case Iodine.CSUI.Key.Left: Turn(-5); break;
            case Iodine.CSUI.Key.Right: Turn(5); break;
            case Iodine.CSUI.Key.Up: Value.Value = Value.Peek() with { Force = MathF.Min(1, Value.Peek().Force + 0.05f) }; break;
            case Iodine.CSUI.Key.Down: Value.Value = Value.Peek() with { Force = MathF.Max(0, Value.Peek().Force - 0.05f) }; break;
            default: return false;
        }

        Commits++;
        return true;
    }

    static void Draw(Canvas c, Wind w, Theme t)
    {
        c.FillRect(new Bounds(0, 0, 160, 160), t.Selection, Corners.All(80), 1, t.Border);
        c.FillRect(new Bounds(40, 40, 80, 80), Rgba.Transparent, Corners.All(40), 1, t.Border);
        var to = At(w);
        c.Stroke(new PathBuilder().MoveTo(80, 80).LineTo(to.X, to.Y).ToPath(), new StrokeStyle(2), t.Accent);
    }
}
