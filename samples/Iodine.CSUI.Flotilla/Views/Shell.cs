using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

sealed record ShowEngine;
sealed record ShowPeople;
sealed record NextChannel(int By);

/// <summary>The window's content.</summary>
sealed class Shell(Fleet fleet)
{
    const float PeopleFrom = 940, GraphFrom = 1000;

    public Signal<bool> EngineShown { get; } = Signal(true);

    public Signal<bool> PeopleShown { get; } = Signal(true);

    /// <summary>How many things happen on the server in a second.</summary>
    public Signal<int> Storm { get; } = Signal(0);

    public SideView Side { get; } = new(fleet);

    public TalkView Talk { get; } = new(fleet);

    public PeopleView People { get; } = new(fleet);

    public static Keymap Keys() => new Keymap()
        .Bind("secondary-shift-e", new ShowEngine())
        .Bind("secondary-shift-p", new ShowPeople())
        .Bind("alt-down", new NextChannel(1))
        .Bind("alt-up", new NextChannel(-1))
        .Bind("secondary-c", new Edit.Copy());

    public Node Build()
    {
        Node window = Div().SizeFull().FlexCol().Bg(static t => t.Background).TextColor(static t => t.Text).TextSize(14)
            .OnAction<ShowEngine>(_ => EngineShown.Value = !EngineShown.Peek())
            .OnAction<ShowPeople>(_ => PeopleShown.Value = !PeopleShown.Peek())
            .OnAction<NextChannel>(to => Step(to.By));
        var wide = Memo(() => window.BoundsIn().Width >= PeopleFrom);
        var said = Text(() => fleet.Trouble.Value is null ? "" : "The server is gone. What was read is still here; start the app again to go on.").TextSize(13).SemiBold().TextColor(Rgba.White);
        return window.Children(
            Div().MinH(32).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Bg(Look.Red).Role(Role.Alert).Hidden(() => fleet.Trouble.Value is null).Child(said),
            Div().Flex1().MinH(0).FlexRow().Children(
                Side.Rail(),
                Side.Channels(),
                Div().Flex1().MinW(0).MinH(0).FlexCol().Children(
                    Header(),
                    Div().Flex1().MinH(0).FlexRow().Children(
                        Div().Flex1().MinW(0).MinH(0).FlexCol().Children(
                            new CallView(fleet).Build(),
                            Talk.Build()),
                        People.Build().Hidden(() => !PeopleShown.Value || !wide.Value)))),
            new EngineView(fleet, EngineShown, Storm).Build(Memo(() => window.BoundsIn().Width >= GraphFrom)));
    }

    Node Header() => Div().MinH(48).Ps(20).Pe(12).Gap(12).FlexNone().FlexRow().FlexWrap().ItemsCenter().BorderB(1).BorderColor(static t => t.Border).WindowDrag().Children(
        Text(t => t.Append(fleet.Open is null ? "" : "# ").Append(fleet.Open?.Shape.Name)).SemiBold().TextSize(15).NoWrap().Heading(2),
        Look.Line(() => fleet.Open?.Shape.Topic ?? "").Flex1().TextSize(13).TextColor(static t => t.TextMuted),
        Look.Quiet("Show people", () => PeopleShown.Value = !PeopleShown.Peek(), Text("People").TextSize(13).Medium()).Expanded(() => PeopleShown.Value),
        Look.Quiet("Show engine", () => EngineShown.Value = !EngineShown.Peek(), Text("Engine").TextSize(13).Medium()).Expanded(() => EngineShown.Value));

    /// <summary>Goes to the channel before or after the open one.</summary>
    public void Step(int by)
    {
        if (Untrack(() => fleet.Open) is { } open)
        {
            ChannelState[] written = [.. open.Community.Channels.Where(static c => !c.Shape.Voice)];
            int at = Array.IndexOf(written, open);
            fleet.LookAt(written[(at + by + written.Length) % written.Length]);
        }
    }
}
