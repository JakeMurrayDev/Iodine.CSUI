using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>The call the person is in: everybody's picture, with a line around whoever speaks.</summary>
sealed class CallView(Fleet fleet)
{
    const int Across = 3;

    public Node Build()
    {
        var call = fleet.Call;
        return Div().Flex1().MinH(0).FlexCol().Hidden(() => call.In is null).Children(
            Div().Flex1().MinH(0).FlexCol().For(() => call.In is { } channel ? [channel] : Array.Empty<ChannelState>(), Tiles),
            Div().MinH(52).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Child(
                new Iodine.Headless.CSUI.Button().Root(Div()).MinH(34).Px(16).Rounded(8).FlexRow().ItemsCenter().Cursor(CursorStyle.Pointer).Bg(Look.Red).Hover(static s => s.Bg(Rgba.Hex(0xB2222D)))
                    .OnClick(_ => call.Leave()).Child(Text("Leave call").SemiBold().TextSize(13).TextColor(Rgba.White))));
    }

    Node Tiles(ChannelState channel)
    {
        var tiles = Div().Flex1().MinH(0).P(12).Gap(8).Grid().GridCols(Across).GridRows(Across);
        foreach (var (who, camera) in channel.People.Zip(fleet.Call.Cameras))
        {
            tiles.Child(Div().Relative().MinW(0).MinH(0).Rounded(8).OverflowHidden().Bg(static t => t.Get<Colors>().Bunting)
                .Role(Role.Group).Label(() => who.Speaks.Value ? who.Name + ", speaking" : who.Name).Children(
                    Image(camera).Fit(ImageFit.Cover).SizeFull(),
                    Div().Absolute().Start(0).End(0).Top(0).Bottom(0).Rounded(8).Border(3).BorderColor(_ => who.Speaks.Value ? Look.Yellow : Rgba.Transparent),
                    Div().Absolute().Start(8).Bottom(8).MinH(22).Px(8).Rounded(5).Bg(Look.Black.WithAlpha(0.72f)).FlexRow().ItemsCenter()
                        .Child(Text(who.Name).TextSize(12).Medium().TextColor(Rgba.White).NoWrap())));
        }

        return tiles;
    }
}
