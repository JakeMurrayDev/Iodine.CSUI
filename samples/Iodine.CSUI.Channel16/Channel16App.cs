using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Channel16;

/// <summary>
/// A chat between boats. What is said shows at the end of a list that stays there until it is scrolled away from; what was
/// said before loads as it is scrolled up to, and pictures come in their own time, with nothing on screen jumping.
/// </summary>
public sealed class Channel16App
{
    /// <summary>How wide the window must be for the channels to stand beside the messages.</summary>
    public const float ChannelsFrom = 640;

    /// <summary>How many messages are fetched at once.</summary>
    public const int Page = 40;

    /// <summary>The name your own messages go out under.</summary>
    public const string Me = "Kittiwake";

    sealed record Ask(int Before);

    readonly IRadio _radio;
    readonly Dictionary<int, ImageData> _pictures = [];
    Node _window;

    /// <summary>Make the app over a radio, with the latest messages of each of its channels.</summary>
    public Channel16App(SeaRadio radio)
        : this(radio, s => [.. Enumerable.Range(Math.Max(1, s.Said - Page + 1), Math.Min(Page, s.Said)).Select(i => radio.Say(s.Name, i))])
    {
    }

    /// <summary>Make the app over a radio, with what each of its channels starts with.</summary>
    public Channel16App(IRadio radio, Func<Station, IReadOnlyList<Message>> latest)
    {
        _radio = radio;
        Channels = [.. radio.Stations.Select(s => new Channel(s, latest(s)))];
        Picked = new SelectionModel<string>(SelectionMode.Single) { DisallowEmpty = true };
        var details = new ChangeDetails(ChangeReason.None);
        Picked.Replace(Channels[0].Station.Name, ref details);
    }

    /// <summary>The look.</summary>
    public Signal<Theme> Treatment { get; } = Signal(Treatments.Handset);

    /// <summary>The channels there are.</summary>
    public IReadOnlyList<Channel> Channels { get; }

    /// <summary>The name of the channel that is open.</summary>
    public SelectionModel<string> Picked { get; }

    /// <summary>The channel that is open.</summary>
    public Channel Open => Picked.TryGetFirst(out string name) ? Channels.First(c => c.Station.Name == name) : Channels[0];

    /// <summary>The messages of the channel that is open.</summary>
    public VirtualList<Message> Messages { get; private set; } = null!;

    /// <summary>The time, by which messages are dated.</summary>
    public Func<DateTime> Now { get; init; } = static () => DateTime.Now;

    /// <summary>Something is said on a channel.</summary>
    public void Hear(Channel channel, string from, string words, Snapshot? picture = null)
    {
        var all = channel.Messages.Peek();
        channel.Messages.Value = [.. all, new Message(all is [.., var last] ? last.Id + 1 : 1, from, words, Now(), 0, picture)];
        if (_window.IsAlive && Untrack(() => Open) == channel && from != Me)
        {
            _window.Announce(picture is null ? $"{from}: {words}" : $"{from}: {words} Picture: {picture.Shows}");
        }
    }

    /// <summary>Send what is written on the open channel.</summary>
    public void Send()
    {
        var channel = Open;
        string words = channel.Draft.Peek().Trim();
        if (words.Length > 0)
        {
            channel.Draft.Value = "";
            Hear(channel, Me, words);
            Messages.ScrollToEnd();
        }
    }

    /// <summary>Build the window's content.</summary>
    public Node Build() => ProvideTheme(() => Treatment.Value, Desk);

    Node Desk()
    {
        _window = Div().SizeFull().Bg(static t => t.Background)
            .TextAlign(ReadingDirection.Value == TextDirection.RightToLeft ? TextAlign.Right : TextAlign.Left)
            .Set(static t => t.Body, static (n, size) => n.TextSize(size));
        var narrow = Memo(() => _window.BoundsIn().Width < ChannelsFrom);
        return _window
            .Bind(() => (One: narrow.Value, Larger: MathF.Min(Preferences.TextScale, 1.4f)), static (n, t) => _ = t.One ? n.GridCols(GridTrack.Fr()) : n.GridCols(GridTrack.Px(240 * t.Larger), GridTrack.Fr()))
            .GridRows(GridTrack.Fr())
            .Children(
                ChannelsPane().Hidden(() => narrow.Value),
                Div().FlexCol().MinW(0).MinH(0).Role(Role.Region).Label("Messages").Children(
                    Header(narrow),
                    Div().FlexCol().Flex1().MinH(0).For<Channel>(() => [Open], Talk)));
    }

    Node ChannelsPane()
    {
        var list = new ListBox<string>(Names(), Picked);
        return Div().FlexCol().MinH(0).BorderE(1).Bg(static t => t.Surface).BorderColor(static t => t.Border).Role(Role.Navigation).Label("Channels")
            .Set(static t => t.Unit, static (n, unit) => n.P(unit * 2).Gap(unit * 2))
            .Children(
                Text("Channel 16").SemiBold().Heading().Set(static t => (t.Title, t.Unit), static (n, t) => n.TextSize(t.Title).Px(t.Unit * 2).Pt(t.Unit)),
                list.Root(Div().FlexCol().Flex1().MinH(0).OverflowYScroll().Label("Channels")).Children([.. Channels.Select(c => list.Item(ChannelLine(c), c.Station.Name))]),
                LookButton());
    }

    static Node ChannelLine(Channel channel) => Div().LineLook()
        .Label(() => channel.Unseen is > 0 and var n ? $"{channel.Station.Name}, {channel.Station.Use}, {n} new" : $"{channel.Station.Name}, {channel.Station.Use}")
        .Children(
        Div().FlexCol().Flex1().MinW(0).Children(Text(channel.Station.Name).SemiBold(), Text(channel.Station.Use).Soft().LineClamp(1)),
        Recipes.Count(() => channel.Unseen));

    Node LookButton() => Div().ButtonLook().Role(Role.Button).Focusable()
        .Label(() => Treatment.Value == Treatments.Handset ? "Look: Handset" : "Look: Wheelhouse")
        .OnClick(_ => Treatment.Value = Treatment.Peek() == Treatments.Handset ? Treatments.Wheelhouse : Treatments.Handset)
        .Child(Text(() => Treatment.Value == Treatments.Handset ? "Handset" : "Wheelhouse"));

    ListCollection<Channel, string> Names() => new(() => Channels, static c => c.Station.Name, static c => c.Station.Name);

    Node Header(Memo<bool> narrow)
    {
        var pick = new Select<string>(Names(), Picked);
        return Div().FlexRow().FlexWrap().ItemsCenter().FlexNone().BorderB(1).Bg(static t => t.Surface).BorderColor(static t => t.Border)
            .Set(static t => (t.Unit, t.Control), static (n, t) => n.Px(t.Unit * 3).Gap(t.Unit * 2).MinH(t.Control + t.Unit * 4))
            .Children(
                Div().FlexCol().Flex1().MinW(0).Hidden(() => narrow.Value).Children(
                    Text(() => Open.Station.Name).SemiBold().Heading(2).Set(static t => t.Title, static (n, size) => n.TextSize(size)),
                    Text(() => Open.Station.Use).Soft()),
                Div().FlexRow().FlexGrow(1).Hidden(() => !narrow.Value).Children(
                    pick.Trigger(Div().ButtonLook().FlexShrink().MinW(0).Label("Channel").Children(pick.ValueText(Div().MinW(0)), pick.Icon(Text("▾").AccessibilityHidden()))),
                    pick.Popover(
                        () => Div().W(260).PopupLook().Child(pick.List(Div().FlexCol()).Children([.. Channels.Select(c => pick.Item(ChannelLine(c), c.Station.Name))])),
                        new PositionerOptions { Align = Alignment.Start, SideOffset = 4 })),
                LookButton().Hidden(() => !narrow.Value));
    }

    Node Talk(Channel channel)
    {
        var asked = Signal<Ask?>(null);
        var earlier = Resource(() => asked.Value, (ask, cancel) => _radio.Before(channel.Station.Name, ask.Before, Page, cancel));
        Messages = VirtualList(channel.Messages, 72, row => Said(channel, row)).StayAtEnd();
        var view = Messages.Node;
        var atEnd = Memo(() => view.ScrollState() is var s && s.View.Height > 0 && s.Content.Height - s.View.Height - s.Offset.Y < 24);
        Effect(() =>
        {
            _ = channel.Messages.Value;
            if (atEnd.Value)
            {
                channel.SeeAll();
            }
        });
        Effect(() =>
        {
            if (view.ScrollState() is { View.Height: > 0, Offset.Y: < 400 } && channel.Messages.Value is [{ Id: > 1 } first, ..])
            {
                asked.Value = new Ask(first.Id);
            }
        });
        Effect(() =>
        {
            if (earlier.Latest is { } more)
            {
                Untrack(() => channel.PutBefore(more));
            }
        });
        return Div().FlexCol().Flex1().MinH(0).Children(
            Div().FlexCol().Flex1().MinH(0).Relative().Children(
                view.Flex1().MinH(0).Focusable().Role(Role.List).Label("Messages").Set(static t => t.Unit, static (n, unit) => n.Px(unit * 3).Py(unit * 2)),
                Pill().Top(8).Role(Role.Status).Hidden(() => !earlier.Loading).Child(Text("Fetching earlier messages").Soft()),
                Pill().Top(8).Hidden(() => earlier.State != ResourceState.Errored).Child(
                    Div().ButtonLook().Role(Role.Button).Focusable().ShadowLg().OnClick(_ => earlier.Refetch()).Child(Text("Fetch earlier messages").NoWrap())),
                Pill().Bottom(8).Hidden(() => atEnd.Value || channel.Unseen == 0).Child(
                    Div().MainButtonLook().Role(Role.Button).Focusable().ShadowLg()
                        .OnClick(_ => Messages.ScrollToEnd(animate: true))
                        .Child(Text(t => _ = channel.Unseen is 1 ? t.Append("1 new message") : t.Append(channel.Unseen).Append(" new messages")).NoWrap()))),
            Text(t => _ = channel.Writing.Value is { } who ? t.Append(who).Append(" is writing") : t).Soft().FlexNone().Hidden(() => channel.Writing.Value is null)
                .Set(static t => t.Unit, static (n, unit) => n.Px(unit * 4).Pb(unit)),
            Composer(channel));
    }

    /// <summary>Something that floats over the messages, in the middle.</summary>
    static Node Pill() => Div().Absolute().Start(0).End(0).FlexRow().JustifyCenter();

    /// <summary>Enter sends, and starts a new line with Shift.</summary>
    static bool Sends(in KeyDownEvent k) => k.Key == Key.Enter && (k.Modifiers & Modifiers.Shift) == 0;

    Node Composer(Channel channel) => Div().FlexRow().ItemsEnd().FlexNone().BorderT(1).Bg(static t => t.Surface).BorderColor(static t => t.Border)
        .Set(static t => t.Unit, static (n, unit) => n.P(unit * 2).Gap(unit * 2))
        .Children(
            TextArea(channel.Draft, "Say something", rows: 1).Label("Message").Flex1().MinW(0).H(Length.Auto)
                .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong)
                .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Body, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).MaxH(t.Control * 4).TextSize(t.Body).Rounded(t.RadiusMd))
                .PassKeys(static (in KeyDownEvent k, int _, int _, int _) => Sends(k))
                .OnKeyDown(k =>
                {
                    if (Sends(k))
                    {
                        Send();
                    }

                    return Sends(k);
                }),
            Div().MainButtonLook().Role(Role.Button).Focusable().Disabled(() => string.IsNullOrWhiteSpace(channel.Draft.Value)).OnClick(_ => Send()).Child(Text("Send")));

    /// <summary>A message: its day if it is the first of it, and its bubble, at your side or at theirs.</summary>
    Node Said(Channel channel, VirtualRow<Message> row) => Div().FlexCol().Role(Role.ListItem)
        .Set(static t => t.Unit, static (n, unit) => n.Pb(unit))
        .Children(
            Div().FlexRow().JustifyCenter().Hidden(() => !channel.StartsDay(row.Index)).Set(static t => t.Unit, static (n, unit) => n.Py(unit * 3))
                .Child(Text(t => t.Append(row.Item.At, "dddd d MMMM")).Soft().SemiBold()),
            Div().FlexRow().Bind(() => row.Item.From == Me, static (n, ours) => _ = ours ? n.JustifyEnd() : n.JustifyStart())
                .Child(Bubble(channel, row)));

    Node Bubble(Channel channel, VirtualRow<Message> row)
    {
        bool Ours() => row.Item.From == Me;
        Node Quiet(Node text) => text.Set(static t => t.Small, static (n, size) => n.TextSize(size)).TextColor(t => Ours() ? t.Get<RadioTokens>().OnOursSoft : t.TextMuted);
        var understood = channel.Understood.For(row);
        return Div().FlexCol().MinW(0).MaxW(Length.Fraction(0.8f)).Border()
            .Bg(t => Ours() ? t.Get<RadioTokens>().Ours : t.Get<RadioTokens>().Theirs)
            .BorderColor(t => Ours() ? t.Get<RadioTokens>().Ours : t.Border)
            .TextColor(t => Ours() ? t.Get<RadioTokens>().OnOurs : t.Text)
            .Set(static t => (t.Unit, t.Corner), static (n, t) => n.Px(t.Unit * 3).Py(t.Unit * 2).Gap(t.Unit).Rounded(t.Corner))
            .Children(
                Quiet(Text(() => row.Item.From).SemiBold()).Hidden(() => Ours() || !channel.StartsTurn(row.Index)),
                Picture(row),
                Text(() => row.Item.Words),
                Div().FlexRow().ItemsCenter().JustifyBetween().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 3)).Children(
                    Quiet(Text(t => t.Append(row.Item.At, "HH:mm"))),
                    new Toggle(understood).Root(Div().FlexRow().ItemsCenter().Cursor(CursorStyle.Pointer).Border().BorderColor(Rgba.Transparent).Label("Understood")
                        .When(NodeStates.Checked, static s => s.BorderColor(static t => t.BorderStrong))
                        .Set(static t => (t.Small, t.Unit), static (n, t) => n.MinH(t.Small * 2).Px(t.Unit * 2).Gap(t.Unit).Rounded(t.Small)))
                        .Hidden(Ours)
                        .Children(Quiet(Text(() => understood.Value ? "Roger ✓" : "Roger")))),
                Quiet(Text(t => t.Append("Understood by ").Append(row.Item.Rogers + (understood.Value ? 1 : 0)))).Hidden(() => row.Item.Rogers + (understood.Value ? 1 : 0) == 0));
    }

    /// <summary>The message's picture. Until it is here there is a line of words, and nothing of another message's.</summary>
    Node Picture(VirtualRow<Message> row)
    {
        var fetched = Resource(
            () => row.Item.Picture,
            async (picture, cancel) => (picture.Number, Image: _pictures.TryGetValue(picture.Number, out var kept) ? kept : await _radio.Fetch(picture, cancel)));
        var image = Memo(() =>
        {
            if (row.Item.Picture is not { } picture)
            {
                return null;
            }

            if (fetched.Latest is { Image: { } here } got && got.Number == picture.Number)
            {
                _pictures[picture.Number] = here;
            }

            return _pictures.GetValueOrDefault(picture.Number);
        });
        return Div().FlexCol().Hidden(() => row.Item.Picture is null).Children(
            Image(() => image.Value).Role(Role.Image).Label(() => row.Item.Picture?.Shows ?? "")
                .Hidden(() => image.Value is null)
                .W(Length.Full).MaxW(320)
                .Bind(() => image.Value is { } here ? (float)here.Width / here.Height : 1, static (n, ratio) => n.StyleRef.AspectRatio = ratio)
                .Set(static t => t.Corner, static (n, corner) => n.Rounded(corner / 2)),
            Text(() => fetched.State == ResourceState.Errored ? "The picture did not come through" : "Fetching a picture").Italic().Hidden(() => image.Value is not null));
    }
}

/// <summary>Other boats, talking now and then.</summary>
public sealed class Traffic : IDisposable
{
    readonly TimerHandle _timer;

    /// <summary>Start them talking on an app's channels.</summary>
    public Traffic(Channel16App app)
    {
        var radio = new SeaRadio(TimeSpan.Zero);
        int beat = 0;
        _timer = Dispatcher.Current.Every(TimeSpan.FromSeconds(2), () =>
        {
            var channel = app.Channels[beat / 3 % 5 is var turn && turn < 3 ? turn : 0];
            var next = radio.Say(app.Channels[0].Station.Name, 100 + beat);
            string from = next.From == Channel16App.Me ? "Harbour Control" : next.From;
            switch (beat++ % 3)
            {
                case 1:
                    channel.Writing.Value = from;
                    break;
                case 2:
                    string who = channel.Writing.Peek() ?? from;
                    channel.Writing.Value = null;
                    app.Hear(channel, who, next.Words, next.Picture);
                    break;
            }
        });
    }

    /// <summary>They stop.</summary>
    public void Dispose() => _timer.Cancel();
}
