using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Harbor;

public sealed class Booking
{
    static readonly string[] Units = ["m", "ft", "fathom"];

    public Signal<string> Vessel { get; } = Signal("");
    public Signal<string> Draught { get; } = Signal("");
    public Signal<string> Unit { get; } = Signal("m");
    public Signal<bool> Within { get; } = Signal(false);
    public Signal<bool> Open { get; } = Signal(false);
    public Node VesselField { get; private set; }
    public Node DraughtField { get; private set; }
    public Node Composite { get; private set; }
    public Node DraughtLabel { get; private set; }
    public Node Trigger { get; private set; }
    public Node Positioner { get; private set; }
    public Form Form { get; private set; } = null!;
    public int Sent { get; private set; }
    public Transform? Around { get; init; }

    public Node Build()
    {
        Form = new Form { OnSubmit = _ => { Sent++; return ValueTask.CompletedTask; } };
        var card = Form.Root(Div().W(340).PanelBox().Label("Book a berth"), Fields);
        if (Around is { } t)
        {
            card.Transform(t);
        }

        return Div().SizeFull().Bg(static t => t.Background).TextColor(static t => t.Text).Set(static t => t.Unit, static (n, u) => n.P(u * 4)).Child(card);
    }

    Node Fields()
    {
        var vessel = new FormField("vessel") { Required = true, Validate = () => Vessel.Value.Trim().Length == 0 ? "Name the vessel" : null };
        var draught = new FormField("draught") { Validate = () => float.TryParse(Draught.Value, out float v) && v > 0 ? null : "Give a draught above zero" };
        VesselField = vessel.Control(TextField(Vessel).FieldLook().WFull(), () => Vessel.Value);
        DraughtField = draught.Control(TextField(Draught).FieldLook().Flex1().MinW(0).Border(0), () => Draught.Value);
        DraughtLabel = draught.Label(Text("Draught").Soft())
            .TextColor(() => draught.IsInvalid ? Themes.Current.Danger : Within.Value ? Themes.Current.Accent : Themes.Current.TextMuted);
        Composite = Div().Flex().ItemsCenter().Border().BorderColor(static t => t.Border).Set(static t => t.Radius, static (n, r) => n.Rounded(r))
            .State(NodeStates.Invalid, () => draught.IsInvalid)
            .FocusWithin(static s => s.BorderColor(static t => t.Accent))
            .When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger))
            .Children(DraughtField, UnitPicker());
        Composite.OnWindowFocus(n => Within.Value = n != default && Composite.Contains(n));
        return Div().FlexCol().Set(static t => t.Unit, static (n, u) => n.Gap(u * 2)).Children(
            vessel.Label(Text("Vessel").Soft()), VesselField, vessel.ErrorText(Div().Soft().TextColor(static t => t.Danger)),
            DraughtLabel, Composite, draught.ErrorText(Div().Soft().TextColor(static t => t.Danger)),
            Form.SubmitButton(Recipes.Button("Request berth", static () => { }, Tone.Brand)));
    }

    Node UnitPicker()
    {
        var popover = new Popover(Open);
        Trigger = popover.Trigger(Div().ButtonLook(scale: Scale.Small).Label("Unit").Child(Text(() => Unit.Value)));
        return Div().Flex().Children(Trigger, popover.Portal(() => Positioner = popover.Positioner(Div(), new PositionerOptions { SideOffset = 4, CollisionPadding = Edges.All(8) }).Child(
            popover.Popup(Div().PanelBox().W(160)).Children(
            [
                popover.Title(Text("Unit").Heading()),
                .. Units.Select(u => Recipes.Button(u, () => { Unit.Value = u; popover.Hide(); }, scale: Scale.Small)),
            ]))));
    }
}
