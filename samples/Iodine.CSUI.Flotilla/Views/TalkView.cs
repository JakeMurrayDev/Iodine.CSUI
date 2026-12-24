using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>The messages of the open channel, and where to write one.</summary>
sealed class TalkView(Fleet fleet)
{
    /// <summary>How many stretches of a message can look different from each other. In a message of more, the last is all the words that are left.</summary>
    const int Slots = 12;

    /// <summary>How many different emoji show under a message.</summary>
    const int MostReactions = 5;

    static readonly TimeSpan s_turn = TimeSpan.FromMinutes(7);

    readonly Signal<string> _draft = Signal("");
    VirtualList<Spot>? _list;
    Node _field;

    public VirtualList<Spot> List => _list!;

    /// <summary>Where a message is written.</summary>
    public Node Field => _field;

    public Signal<string> Draft => _draft;

    public Node Build()
    {
        var list = _list = VirtualList(() => fleet.Open?.Log?.All ?? [], 46, Row).StayAtEnd();
        Node view = list;
        var atEnd = Memo(() => view.ScrollState() is var s && (s.View.Height <= 0 || s.Content.Height - s.View.Height - s.Offset.Y < 60));
        Effect(() =>
        {
            _ = fleet.Open;
            Untrack(() => list.ScrollToEnd());
        });
        return Div().Flex1().MinH(0).MinW(0).FlexCol().Children(
            Div().Flex1().MinH(0).FlexCol().Relative().Children(
                view.Flex1().MinH(0).Pb(10).Focusable().Role(Role.List).Label("Messages"),
                Div().Absolute().Start(0).End(0).Bottom(10).FlexRow().JustifyCenter().Hidden(() => atEnd.Value).Child(
                    new Iodine.Headless.CSUI.Button().Root(Div()).MinH(30).Px(14).RoundedFull().FlexRow().ItemsCenter().ShadowMd().Cursor(CursorStyle.Pointer)
                        .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Hover(static s => s.Bg(static t => t.AccentHover))
                        .OnClick(_ => list.ScrollToEnd()).Child(Text("Jump to latest").SemiBold().TextSize(12.5f)))),
            Typing(),
            Composer());
    }

    /// <summary>Who is writing. Its line is always there, so that nothing moves as people start and stop.</summary>
    Node Typing() => Div().MinH(22).Px(20).FlexNone().FlexRow().ItemsCenter().Child(
        Text(t =>
        {
            if (fleet.Open?.Typing is not { } typing)
            {
                return;
            }

            _ = typing.Version.Value;
            int count = typing.Count.Value;
            for (int i = 0; i < Math.Min(count, count == TypingList.Named ? TypingList.Named : TypingList.Named - 1); i++)
            {
                t.Append(i == 0 ? "" : i == count - 1 ? " and " : ", ").Append(typing[i].Name);
            }

            if (count > TypingList.Named)
            {
                t.Append(" and ").Append(count - TypingList.Named + 1).Append(" others");
            }

            if (count > 0)
            {
                t.Append(count == 1 ? " is writing" : " are writing");
            }
        }).TextSize(12).TextColor(static t => t.TextMuted).NoWrap().Truncate().MinW(0));

    static bool Sends(in KeyDownEvent k) => k.Key == Key.Enter && (k.Modifiers & Modifiers.Shift) == 0;

    Node Composer() => Div().Px(16).Pb(16).FlexNone().FlexCol().Child(
        _field = TextArea(_draft, "Write a message", rows: 1).Label(() => "Message to " + (fleet.Open?.Shape.Name ?? "")).W(Length.Full).H(Length.Auto).MinH(44).MaxH(180)
            .Px(14).Py(12).Rounded(8).TextSize(14.5f).Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong)
            .PassKeys(static (in KeyDownEvent k, int _, int _, int _) => Sends(k))
            .OnKeyDown(k =>
            {
                if (!Sends(k))
                {
                    return false;
                }

                fleet.Say(_draft.Peek());
                _draft.Value = "";
                _list!.ScrollToEnd();
                return true;
            }));

    /// <summary>
    /// A message. A row is given one message after another as the list scrolls, so it is made once with everything any
    /// message needs, and what this one doesn't have is hidden.
    /// </summary>
    Node Row(VirtualRow<Spot> row)
    {
        var message = Memo(() => row.Item.Log?.At(row.Item.Index));
        var before = Memo(() => row.Item.Index > 0 ? row.Item.Log?.At(row.Item.Index - 1) : null);
        // a turn starts with someone else, a while later, or on another day
        var day = Memo(() => message.Value is { } m && (before.Value is not { } b ? m.Id == 0 : b.At.ToLocalTime().Date != m.At.ToLocalTime().Date));
        var turn = Memo(() => message.Value is not { } m || before.Value is not { } b || day.Value || b.By != m.By || m.At - b.At > s_turn);
        var pointed = Signal(false);
        return Div().FlexCol().Role(Role.ListItem).OnHover(over => pointed.Value = over).Children(
            Div().MinH(34).Px(20).Gap(12).FlexRow().ItemsCenter().Hidden(() => !day.Value).Children(
                Div().H(1).Flex1().Bg(static t => t.Border),
                Text(t =>
                {
                    if (message.Value is { } m)
                    {
                        t.Append(m.At.ToLocalTime(), "dddd d MMMM");
                    }
                }).TextSize(12).SemiBold().TextColor(static t => t.TextMuted),
                Div().H(1).Flex1().Bg(static t => t.Border)),
            Div().Relative().FlexRow().Gap(14).Ps(20).Pe(20).Py(2).Pt(() => turn.Value ? 12 : 2).Bg(t => pointed.Value ? t.Surface : Rgba.Transparent).Children(
                Div().W(38).FlexNone().Child(Look.Face(fleet, () => turn.Value && message.Value is { } m ? m.By : -1, 38).Hidden(() => !turn.Value)),
                Div().Flex1().MinW(0).FlexCol().Gap(3).Children(
                    Div().FlexRow().ItemsBaseline().Gap(8).Hidden(() => !turn.Value || message.Value is null).Children(
                        Text(() => message.Value?.Name ?? "").SemiBold().TextSize(14.5f),
                        Text(t =>
                        {
                            if (message.Value is { } m)
                            {
                                t.Append(m.At.ToLocalTime(), "HH:mm");
                            }
                        }).TextSize(11.5f).TabularNums().TextColor(static t => t.TextMuted)),
                    Div().H(28).FlexCol().Gap(6).JustifyCenter().Hidden(() => message.Value is not null).AccessibilityHidden().Children(
                        Div().H(9).W(() => 180 + (row.Item.Index * 37 % 220)).Rounded(4).Bg(static t => t.Get<Colors>().Bunting),
                        Div().H(9).W(() => 90 + (row.Item.Index * 53 % 160)).Rounded(4).Bg(static t => t.Get<Colors>().Bunting)),
                    Words(message),
                    Picture(message),
                    Reactions(row, message)),
                Quick(row, message, pointed)));
    }

    /// <summary>A message's words, as many stretches as it has ways to look, with emoji among them.</summary>
    Node Words(Memo<Message?> message)
    {
        var parts = new TextPart[Slots * 2];
        for (int i = 0; i < Slots; i++)
        {
            int slot = i;
            Piece At() => message.Value is not { } m || slot >= m.Pieces.Length ? default
                : slot == Slots - 1 && m.Pieces.Length > Slots ? new Piece(PieceKind.Words, m.Pieces[slot].Start, m.Words.Length - m.Pieces[slot].Start)
                : m.Pieces[slot];
            var piece = Memo(At);
            parts[i * 2] = Text(t =>
            {
                if (piece.Value is { Length: > 0, Kind: not PieceKind.Emoji } p && message.Value is { } m && p.Start + p.Length <= m.Words.Length)
                {
                    t.Append(m.Words.AsSpan(p.Start, p.Length));
                }
            })
                .Hidden(() => piece.Value.Length == 0 || piece.Value.Kind == PieceKind.Emoji)
                .Bind(() => piece.Value.Kind, static (n, kind) => n.Weight(kind == PieceKind.Bold || kind == PieceKind.Mention ? FontWeight.SemiBold : FontWeight.Normal).Font(kind == PieceKind.Code ? FontFamily.Monospace : FontFamily.SystemUI))
                .Bg(t => piece.Value.Kind switch { PieceKind.Mention => t.Get<Colors>().Named, PieceKind.Code => t.Get<Colors>().Bunting, _ => Rgba.Transparent })
                .TextColor(t => piece.Value.Kind == PieceKind.Channel ? t.Accent : t.Text);
            parts[(i * 2) + 1] = Image(() => piece.Value is { Kind: PieceKind.Emoji } p ? fleet.Pictures.Of(new Media(MediaKind.Emoji, p.Id)) : null)
                .Hidden(() => piece.Value.Kind != PieceKind.Emoji)
                .Size(() => message.Value is { OnlyEmoji: true } ? 44 : 21)
                .Label(() => piece.Value is { Kind: PieceKind.Emoji } p ? fleet.EmojiName(p.Id) : "");
        }

        return Text(parts).TextSize(14.5f).Leading(1.45f).Selectable().Hidden(() => message.Value is null || message.Value.Words.Length == 0);
    }

    Node Picture(Memo<Message?> message) => Div().FlexNone().Rounded(8).OverflowHidden().Bg(t => message.Value?.Picture is { Media.Kind: MediaKind.Sticker } ? Rgba.Transparent : t.Get<Colors>().Bunting)
        .Hidden(() => message.Value?.Picture is null)
        .W(() => message.Value?.Picture?.Width ?? 0).H(() => message.Value?.Picture?.Height ?? 0).My(3)
        .Child(Image(() => message.Value?.Picture is { } p ? fleet.Pictures.Of(p.Media) : null, ImageFit.Cover).SizeFull().Label(() => message.Value?.Picture?.Shows ?? ""));

    /// <summary>What people put on the message. Pressing one puts yours on it too, or takes it back.</summary>
    Node Reactions(VirtualRow<Spot> row, Memo<Message?> message)
    {
        var all = Div().FlexRow().FlexWrap().Gap(4).Py(2).Hidden(() => message.Value is not { Reactions.Length: > 0 });
        for (int i = 0; i < MostReactions; i++)
        {
            int at = i;
            var reaction = Memo(() => message.Value is { } m && at < m.Reactions.Length ? m.Reactions[at] : default);
            all.Child(new Iodine.Headless.CSUI.Button().Root(Div()).MinH(25).Px(7).Gap(5).FlexNone().FlexRow().ItemsCenter().Rounded(6).Border(1).Cursor(CursorStyle.Pointer)
                .Hidden(() => reaction.Value.Count == 0)
                .Bg(t => reaction.Value.Mine ? t.Selection : t.Surface).BorderColor(t => reaction.Value.Mine ? t.Accent : t.Border)
                .Label(() => reaction.Value.Count == 0 ? "" : fleet.EmojiName(reaction.Value.Emoji)).AccessValue(t => t.Append(reaction.Value.Count))
                .OnClick(_ => fleet.React(row.Item, reaction.Peek().Emoji))
                .Children(
                    Image(() => reaction.Value.Count > 0 ? fleet.Pictures.Of(new Media(MediaKind.Emoji, reaction.Value.Emoji)) : null).Size(16).AccessibilityHidden(),
                    Text(t => t.Append(reaction.Value.Count)).TextSize(12).SemiBold().TabularNums().TextColor(t => reaction.Value.Mine ? t.Text : t.TextMuted)));
        }

        return all;
    }

    /// <summary>Three emoji to put on the message the pointer is over.</summary>
    Node Quick(VirtualRow<Spot> row, Memo<Message?> message, Signal<bool> pointed)
    {
        var bar = Div().Absolute().End(24).Top(-8).H(32).Px(4).Gap(2).FlexRow().ItemsCenter().Rounded(8).Border(1).BorderColor(static t => t.Border).Bg(static t => t.SurfaceRaised).ShadowSm()
            .Hidden(() => !pointed.Value || message.Value is null);
        for (int i = 0; i < 3; i++)
        {
            int at = i;
            int Emoji() => ((row.Item.Log?.Channel.Community.Shape.Id ?? 0) * World.EmojiPerCommunity) + (at * 5);
            bar.Child(new Iodine.Headless.CSUI.Button().Root(Div()).Size(26).FlexRow().ItemsCenter().JustifyCenter().Rounded(6).Cursor(CursorStyle.Pointer).Hover(static s => s.Bg(static t => t.Border))
                .Label(() => pointed.Value ? fleet.EmojiName(Emoji()) : "").Description("Puts it on the message")
                .OnClick(_ => fleet.React(row.Item, Untrack(Emoji)))
                .Child(Image(() => pointed.Value ? fleet.Pictures.Of(new Media(MediaKind.Emoji, Emoji())) : null).Size(18).AccessibilityHidden()));
        }

        return bar;
    }
}
