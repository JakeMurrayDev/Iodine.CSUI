using Iodine.CSUI;

using C = Iodine.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class ListsPage
{
    sealed record Message(int Id, string From, string Subject, string Body);

    static readonly string[] People = ["Ada", "Grace", "Alan", "Edsger", "Barbara", "Donald", "Margaret", "Ken", "Frances", "Dennis"];
    static readonly string[] Subjects =
        ["Lunch?", "The build is green again", "Notes from the review", "Re: grid layout", "Release plan", "A small favour",
         "Benchmarks are in", "Weekend", "Question about signals", "Fonts on Linux"];
    static readonly string[] Bodies =
    [
        "Short one.",
        "Could you take a look when you have a minute? Nothing urgent.",
        "I ran the table benchmark three times and the numbers agree within a few percent. The idle window " +
            "allocates nothing; the 10,000-row create is about nine milliseconds.",
        "Here is a longer message, so that rows differ in height. A virtual list assumes every row is the estimated " +
            "height until it has laid one out, then keeps its real height in a Fenwick tree, and moves the view by the " +
            "difference so that the row at the top stays where it was. Scroll up from the end to see it hold still.",
    ];

    static Message[]? s_inbox;
    static Message[] Inbox => s_inbox ??= Enumerable.Range(0, 100_000).Select(i => new Message(i,
        People[i * 7 % People.Length], Subjects[i * 3 % Subjects.Length], Bodies[i * 13 % 7 % Bodies.Length])).ToArray();

    public static Node Build(PlaygroundApp app) => Kit.Page("Lists",
        "A virtual list makes rows only for what is in view, and gives a row leaving one end the item coming in at the " +
        "other: scrolling makes no nodes and allocates nothing.",
        Messages(), Strip());

    static Node Messages()
    {
        var expanded = RowState(false, (Message m) => m.Id);
        var starred = RowState(false, (Message m) => m.Id);
        var animate = Signal(true);
        var target = Signal("50000");
        var rows = Signal(0);
        var inbox = Inbox;

        var list = C.VirtualList<Message>.Root(() => inbox, 64, () =>
        {
            var row = C.VirtualList<Message>.Required;
            var open = C.VirtualList<Message>.State(expanded);
            var star = C.VirtualList<Message>.State(starred);
            return Div().Px(14).Py(10).FlexCol().Gap(3).BorderB(1).BorderColor(static t => t.Border).Cursor(CursorStyle.Pointer)
                .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                .OnClick(_ => open.Value = !open.Peek())
                .Children(
                    Div().Flex().FlexWrap().ItemsCenter().GapX(8).Children(
                        Text(t => t.Append($"#{row.Index + 1:N0}")).TextXs().FontMono().TextColor(static t => t.TextMuted).TextW(64),
                        Text(() => row.Item.From).TextSm().SemiBold().W(static () => 80 * Preferences.TextScale),
                        Text(() => row.Item.Subject).TextSm().Flex1().MinW(static () => 120 * Preferences.TextScale),
                        Div().Px(6).Rounded(4).Cursor(CursorStyle.Pointer).Label("Star")
                            .Hover(static s => s.Bg(static t => t.Border))
                            .OnClick(_ => star.Value = !star.Peek())
                            .Child(Text(() => star.Value ? "★" : "☆").TextColor(static t => t.Warning))),
                    Text(() => row.Item.Body).TextSm().TextColor(static t => t.TextMuted)
                        .Bind(() => open.Value, static (n, o) =>
                        {
                            ref var s = ref n.StyleRef;
                            s.MaxLines = o ? null : 1;
                            s.TextOverflow = o ? null : TextOverflow.Ellipsis;
                        }));
        });
        Every(TimeSpan.FromMilliseconds(300), () => rows.Value = list.RowCount);

        void Jump(int index, ScrollAlign align) => list.ScrollToIndex(index, align, animate.Peek());

        var goTo = Kit.Field(TextField(target)).TextW(110).FontMono()
            .FilterEdits(static (text, start, end, insert, source) => insert.IndexOfAnyExcept("0123456789") < 0);

        return Kit.Section("100,000 messages",
            "Rows differ in height: click one to expand it, or star it. Expanded and starred are RowState: kept with " +
            "the message, not the row, so they survive the row being reused for another message.",
            Kit.Split(
                Div().H(460).Rounded(8).Border(1).BorderColor(static t => t.Border).OverflowHidden().Child(list.SizeFull()),
                Kit.Column(
                    Kit.Row(
                        Kit.Button("Top", () => Jump(0, ScrollAlign.Start)),
                        Kit.Button("Middle", () => Jump(inbox.Length / 2, ScrollAlign.Center)),
                        Kit.Button("End", () => Jump(inbox.Length - 1, ScrollAlign.End))),
                    Kit.Labelled("Go to message", Div().Flex().Gap(6).Children(
                        goTo,
                        Kit.Primary("Go", () =>
                        {
                            if (int.TryParse(target.Peek(), out int n))
                            {
                                Jump(Math.Clamp(n - 1, 0, inbox.Length - 1), ScrollAlign.Start);
                            }
                        })), goTo),
                    Kit.Switch("Glide", animate),
                    Kit.Button("Collapse and unstar all", () => { expanded.Clear(); starred.Clear(); }),
                    Kit.Stat("rows made for 100,000 items", t => t.Append(rows.Value)))));
    }

    static Node Strip()
    {
        var count = 10_000;
        var items = Enumerable.Range(0, count).ToArray();
        var list = C.VirtualList<int>.Root(() => items, 132, static () =>
            Div().TextW(120).M(6).FlexCol().Rounded(10).OverflowHidden().Bg(static t => t.Background).Children(
                Div().H(80).Bind(static () => C.VirtualList<int>.Required.Item, static (n, i) =>
                    n.StyleRef.BackgroundGradient = Gradient.Linear(135, Rgba.Hsl(i * 0.031f % 1, 0.6f, 0.55f), Rgba.Hsl((i * 0.031f + 0.15f) % 1, 0.6f, 0.4f))),
                Div().P(8).Child(Text(static t => t.Append($"{C.VirtualList<int>.Required.Item + 1:N0}")).TextSm().SemiBold())),
            orientation: Orientation.Horizontal);
        return Kit.Section("Sideways",
            "The same list, running left to right: 10,000 cards. Scroll with a trackpad, or Shift and the wheel.",
            Div().H(140).Rounded(8).Border(1).BorderColor(static t => t.Border).OverflowHidden().Child(list.SizeFull()),
            Kit.Row(
                Kit.Button("First", () => list.ScrollToIndex(0, ScrollAlign.Start, true)),
                Kit.Button("Card 5,000", () => list.ScrollToIndex(4999, ScrollAlign.Center, true)),
                Kit.Button("Last", () => list.ScrollToIndex(count - 1, ScrollAlign.End, true))));
    }
}
