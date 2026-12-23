using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>The communities' flags on their line, and the open one's channels beside them.</summary>
sealed class SideView(Fleet fleet)
{
    public const float FlagRow = 50;

    static IReadOnlyList<T> None<T>() => [];

    /// <summary>The communities as flags on a line.</summary>
    public Node Rail()
    {
        var items = new ListCollection<CommunityState, int>(() => fleet.Communities, static c => c.Shape.Id, static c => c.Shape.Name);
        var chosen = new SelectionModel<int> { DisallowEmpty = true, OnChange = (ReadOnlySpan<int> keys, ref ChangeDetails _) => Go(keys, id => fleet.LookAt(fleet.Communities[id].Open)) };
        var list = new ListBox<int>(items, chosen);
        Follow(chosen, () => fleet.Open?.Community.Shape.Id);
        var rows = VirtualList(() => fleet.Communities, FlagRow, row =>
        {
            bool Open() => fleet.Open?.Community == row.Item;
            return list.Item(Div().H(FlagRow).FlexRow().ItemsCenter().Relative().Cursor(CursorStyle.Pointer), row, static c => c.Shape.Id)
                .Label(() => row.Item is { } c ? c.Shape.Name + (c.Mentions.Value > 0 ? ", speaks to you" : c.Unread.Value > 0 ? ", something new" : "") : "")
                .Children(
                    // the toggle that ties a flag to the line, which is larger where there is something new
                    Div().Absolute().Start(14).Top(0).Bottom(0).W(8).FlexRow().ItemsCenter().JustifyCenter().Child(
                        Div().Size(() => row.Item?.Unread.Value > 0 ? 8 : 4).RoundedFull().Bg(t => row.Item?.Unread.Value > 0 ? t.Text : t.BorderStrong)),
                    Div().Ms(() => Open() ? 28 : 24).Rounded(2).FlexNone().Opacity(() => Open() || row.Item?.Unread.Value > 0 ? 1 : 0.72f)
                        .Outline(2, 2, Rgba.Transparent).Child(Look.Flag(() => row.Item?.Shape.Id ?? 0, 42, 30)),
                    Div().Absolute().End(4).Bottom(5).Child(Look.Count(() => row.Item?.Mentions.Value ?? 0)));
        });
        list.Layout = rows;
        return Div().W(80).FlexNone().MinH(0).FlexCol().Bg(static t => t.Get<Colors>().Rail).Children(
            // the window's buttons are over it
            Div().H(48).FlexNone().WindowDrag(),
            Div().Flex1().MinH(0).Relative().FlexCol().Children(
                Div().Absolute().Start(17.5f).Top(0).Bottom(0).W(1).Bg(static t => t.BorderStrong),
                list.Root(((Node)rows).Flex1().MinH(0)).Label("Communities")));
    }

    /// <summary>The open community's channels, those to write in and then those to talk in.</summary>
    public Node Channels()
    {
        var written = Memo(() => (IReadOnlyList<ChannelState>)(fleet.Open?.Community is { } c ? [.. c.Channels.Where(static c => !c.Shape.Voice)] : None<ChannelState>()));
        var spoken = Memo(() => (IReadOnlyList<ChannelState>)(fleet.Open?.Community is { } c ? [.. c.Channels.Where(static c => c.Shape.Voice)] : None<ChannelState>()));
        var chosen = new SelectionModel<int> { DisallowEmpty = true, OnChange = (ReadOnlySpan<int> keys, ref ChangeDetails _) => Go(keys, id => fleet.LookAt(fleet.ChannelOf(id))) };
        var list = new ListBox<int>(new ListCollection<ChannelState, int>(() => written.Value, static c => c.Shape.Id, static c => c.Shape.Name), chosen);
        Follow(chosen, () => fleet.Open?.Shape.Id);
        return Div().W(228).FlexNone().MinH(0).FlexCol().BorderE(1).BorderColor(static t => t.Border).Bg(static t => t.Surface).Children(
            Div().MinH(48).Px(16).FlexNone().FlexRow().ItemsCenter().WindowDrag().Child(
                Look.Line(() => fleet.Open?.Community.Shape.Name ?? "").SemiBold().TextSize(15).Heading()),
            Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Pb(12).Children(
                list.Root(Div().Px(8).FlexCol()).Label("Channels").For(() => written.Value, channel => list.Item(Written(channel), channel.Shape.Id)),
                Text("Calls").TextSize(12).SemiBold().TextColor(static t => t.TextMuted).Px(16).Pt(16).Pb(4),
                Div().Px(8).FlexCol().For(() => spoken.Value, Spoken)));
    }

    static void Go(ReadOnlySpan<int> keys, Action<int> to)
    {
        if (keys.Length > 0)
        {
            to(keys[0]);
        }
    }

    /// <summary>Keeps what is chosen in a list the same as what is open, which more than the list can change.</summary>
    static void Follow(SelectionModel<int> chosen, Func<int?> open) => Effect(() =>
    {
        if (open() is { } key)
        {
            Untrack(() =>
            {
                var details = new ChangeDetails(ChangeReason.None);
                chosen.Replace(key, ref details);
            });
        }
    });

    static Node Written(ChannelState channel) => Div().MinH(32).Px(8).Gap(7).FlexRow().ItemsCenter().Rounded(6).Cursor(CursorStyle.Pointer)
        .TextColor(t => channel.Unread.Value > 0 ? t.Text : t.TextMuted)
        .Hover(static s => s.Bg(static t => t.SurfaceRaised))
        .When(NodeStates.Selected, static s => s.Bg(static t => t.Selection).TextColor(static t => t.Text))
        .Label(() => channel.Unread.Value > 0 ? channel.Shape.Name + ", " + channel.Unread.Value + " new" : channel.Shape.Name)
        .Children(
            Text("#").TextSize(15).MinW(12).FlexNone().TextCenter(),
            Text(channel.Shape.Name).TextSize(14).NoWrap().Truncate().Flex1().MinW(0).Bind(() => channel.Unread.Value > 0, static (n, news) => n.Weight(news ? FontWeight.SemiBold : FontWeight.Normal)),
            // somebody is writing there
            Text("…").TextSize(14).Bold().TextColor(static t => t.TextMuted).Hidden(() => channel.Typing.Count.Value == 0),
            Look.Count(() => channel.Mentions.Value));

    Node Spoken(ChannelState channel) => Div().FlexCol().Pb(4).Children(
        new Iodine.Headless.CSUI.Button().Root(Div()).MinH(32).Px(8).Gap(7).FlexRow().ItemsCenter().Rounded(6).Cursor(CursorStyle.Pointer).TextColor(static t => t.TextMuted)
            .Hover(static s => s.Bg(static t => t.SurfaceRaised).TextColor(static t => t.Text))
            .Label(() => (fleet.Call.In == channel ? "Leave the call in " : "Join the call in ") + channel.Shape.Name)
            .OnClick(_ => Toggle(channel)).Children(
                Svg("<svg viewBox=\"0 0 16 16\"><path d=\"M2 6h2.6L8.4 2.8v10.4L4.6 10H2zM10.6 5.4a3.6 3.6 0 0 1 0 5.2M12.4 3.6a6.2 6.2 0 0 1 0 8.8\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"1.4\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/></svg>").Size(14).FlexNone(),
                Text(channel.Shape.Name).TextSize(14).Flex1(),
                Text(() => fleet.Call.In == channel ? "joined" : "").TextSize(11.5f)),
        Div().Ps(24).FlexCol().Children([.. channel.People.Select(person => Div().MinH(28).Gap(8).FlexRow().ItemsCenter().Children(
            Div().Rounded(7).Border(2).FlexNone().BorderColor(t => person.Speaks.Value ? Look.Of(t, Attendance.Online) : Rgba.Transparent).Child(Look.Face(fleet, () => person.Person, 20)),
            Text(person.Name).TextSize(13).NoWrap().Truncate().MinW(0).TextColor(t => person.Speaks.Value ? t.Text : t.TextMuted)))]));

    public void Toggle(ChannelState channel)
    {
        if (Untrack(() => fleet.Call.In) == channel)
        {
            fleet.Call.Leave();
        }
        else if (channel.People.Length > 0)
        {
            fleet.Call.Join(channel);
        }
    }
}
