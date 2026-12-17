using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class SignalsPage
{
    sealed record LogEntry(int Id, string Text);

    sealed class Fruit(int id, string name)
    {
        public int Id { get; } = id;
        public Signal<string> Name { get; } = new(name);
        public Signal<bool> Done { get; } = new(false);
    }

    sealed record User(string Id, string Name, string Role, int Projects);

    static readonly string[] FruitNames =
        ["Apple", "Banana", "Cherry", "Damson", "Elderberry", "Fig", "Grape", "Huckleberry", "Kiwi", "Lemon", "Mango", "Nectarine"];

    static readonly Dictionary<string, User> Users = new()
    {
        ["ada"] = new("ada", "Ada Lovelace", "Analyst", 3),
        ["grace"] = new("grace", "Grace Hopper", "Compiler writer", 7),
        ["alan"] = new("alan", "Alan Turing", "Codebreaker", 5),
    };

    public static Node Build(PlaygroundApp app) => Kit.Page("Signals",
        "A signal holds a value; what reads it inside a binding, memo or effect re-runs when it changes, and nothing " +
        "else does. The UI is built once and patched in place.",
        Counter(), KeyedList(), Selection(), Loading());

    static Node Counter()
    {
        var count = Signal(0).Named("count");
        var step = Signal(1.0).Named("step");
        var doubled = Memo(() => count.Value * 2).Named("doubled");
        var parity = Memo(() => count.Value % 2 == 0 ? "even" : "odd").Named("parity");
        int runs = 0, next = 0;
        var log = Signal<IReadOnlyList<LogEntry>>([]);
        Effect(() =>
        {
            string line = $"effect run {++runs}: count = {count.Value}, parity = {parity.Value}";
            var old = log.Peek();
            log.Value = [new LogEntry(next++, line), .. old.Take(5)];
        }).Named("logger");

        return Kit.Section("Signals, memos and effects",
            "count is a signal. doubled and parity are memos: cached, and parity stops the chain when it comes out the " +
            "same. The effect reads count and parity, and logs each run. A click is a batch: +2 changes count twice and " +
            "the effect runs once.",
            Kit.Split(
                Div().FlexCol().Gap(12).Children(
                    Kit.Row(
                        Kit.Stat("count", t => t.Append(count.Value)),
                        Kit.Stat("doubled (memo)", t => t.Append(doubled.Value)),
                        Kit.Stat("parity (memo)", t => t.Append(parity.Value))),
                    Div().FlexCol().Gap(2).For(log, e => Text(e.Text).FontMono().TextXs().TextColor(static t => t.TextMuted))),
                Kit.Column(
                    Kit.Row(
                        Kit.Button("−", () => count.Value -= (int)step.Peek()),
                        Kit.Primary("+", () => count.Value += (int)step.Peek()),
                        Kit.Button("+2 in one click", () => { count.Value++; count.Value++; }),
                        Kit.Button("Reset", () => count.Value = 0)),
                    Kit.Slider("Step", step, 1, 10))));
    }

    static Node KeyedList()
    {
        int nextId = 0;
        var fruits = Signal<IReadOnlyList<Fruit>>(FruitNames.Take(6).Select(n => new Fruit(nextId++, n)).ToArray());
        int built = 0;
        var rng = new Random(7);

        Node Row(Fruit f)
        {
            int buildNumber = ++built;
            return Div().Flex().ItemsCenter().Gap(10).MinH(34).Px(10).Rounded(6).Cursor(CursorStyle.Pointer)
                .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                .OnClick(_ => f.Done.Value = !f.Done.Peek())
                .Children(
                    Div().Size(14).Rounded(4).Border(1).BorderColor(static t => t.BorderStrong)
                        .Bg(() => f.Done.Value ? Themes.Current.Accent : Rgba.Transparent),
                    Text(f.Name).Flex1().TextSm(),
                    Kit.Tag($"built #{buildNumber}"));
        }

        void Set(IEnumerable<Fruit> items) => fruits.Value = items.ToArray();

        return Kit.Section("Keyed lists",
            "For matches rows by item: a shuffle or sort moves the rows it has, and a row's build number stays with it. " +
            "Only an added item builds a row, and a removed one frees its row and everything the row made. Click a row " +
            "to tick it: that writes the item's own signal, and the list doesn't run at all.",
            Kit.Split(
                Div().FlexCol().Gap(2).For(fruits, Row),
                Kit.Column(
                    Kit.Row(
                        Kit.Button("Add", () => Set([.. fruits.Peek(), new Fruit(nextId++, FruitNames[nextId % FruitNames.Length])])),
                        Kit.Button("Remove first", () => Set(fruits.Peek().Skip(1))),
                        Kit.Button("Shuffle", () => Set(fruits.Peek().OrderBy(_ => rng.Next()))),
                        Kit.Button("Sort", () => Set(fruits.Peek().OrderBy(f => f.Name.Peek()))),
                        Kit.Button("Reverse", () => Set(fruits.Peek().Reverse())),
                        Kit.Button("Rename first", () =>
                        {
                            var first = fruits.Peek().FirstOrDefault();
                            if (first != null)
                            {
                                first.Name.Value = first.Name.Peek().EndsWith('!') ? first.Name.Peek().TrimEnd('!') : first.Name.Peek() + "!";
                            }
                        }),
                        Kit.Button("Clear done", () => Set(fruits.Peek().Where(f => !f.Done.Peek())))),
                    Text(t => t.Append($"{fruits.Value.Count} items, {fruits.Value.Count(f => f.Done.Value)} done")).TextSm())));
    }

    static Node Selection()
    {
        var useSelector = Signal(true);
        var selected = Signal(-1);
        var runs = Signal(0);
        int counted = 0;

        Node List(bool keyed)
        {
            var selector = keyed ? new Selector<int>(selected) : null;
            var list = Div().H(240).OverflowYScroll().FlexCol().Rounded(6).Border(1).BorderColor(static t => t.Border);
            for (int i = 0; i < 1000; i++)
            {
                int id = i;
                list.Child(Div().MinH(26).Px(10).Flex().ItemsCenter().FlexNone().TextSm().Cursor(CursorStyle.Pointer)
                    .Bg(() =>
                    {
                        counted++;
                        bool on = selector != null ? selector.IsSelected(id) : selected.Value == id;
                        return on ? Themes.Current.Selection : Rgba.Transparent;
                    })
                    .OnClick(_ =>
                    {
                        counted = 0;
                        selected.Value = id;
                        Dispatcher.Current.Post(() => runs.Value = counted);
                    })
                    .Child(Text(t => t.Append($"Row {id + 1}"))));
            }
            return list;
        }

        return Kit.Section("Selecting one of 1,000",
            "Each row's background is a binding. Compared with the selected id, every row re-runs when the selection " +
            "moves. Through a Selector, each row subscribes to its own key, and only the old and new rows re-run.",
            Kit.Split(
                Div().For<bool>(() => [useSelector.Value], List),
                Kit.Column(
                    Kit.Switch("Use a Selector", useSelector),
                    Kit.Stat("bindings re-run by the last click", t => t.Append(runs.Value)),
                    Kit.Note("Click rows with it on and off."))));
    }

    static Node Loading()
    {
        var userId = Signal<string?>("ada");
        var latency = Signal(700.0);
        var fail = Signal(false);
        var user = Resource(() => userId.Value, async (id, ct) =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(latency.Peek()), ct);
            if (fail.Peek())
            {
                throw new InvalidOperationException($"The server would not give us '{id}'.");
            }

            return Users[id];
        });

        Node Spinner()
        {
            var angle = Signal(0f);
            EveryFrame(dt => angle.Value = (angle.Peek() + (float)dt.TotalSeconds * 360) % 360);
            return Div().Flex().ItemsCenter().Gap(10).Children(
                Div().Size(18).Transform(() => Transform.Rotate(angle.Value)).Child(
                    Div().Size(6).Rounded(3).Bg(static t => t.Accent)),
                Kit.Note("Loading…"));
        }

        Node Profile() => Div().FlexCol().Gap(4).Children(
            Text(() => user.Value?.Name ?? "No one selected").TextLg().SemiBold(),
            Text(() => user.Value?.Role ?? "Pick someone above").TextSm().TextColor(static t => t.TextMuted),
            Text(() => user.Value is { } u ? $"{u.Projects} projects" : "").TextSm(),
            Text(() => user.State == ResourceState.Refreshing ? "Refreshing… (the content stays)" : "").TextXs()
                .TextColor(static t => t.Accent));

        Node Pick(string? id, string label) => Kit.Button(label, () => userId.Value = id);

        return Kit.Section("Loading data",
            "A Resource loads when its source changes; a newer load cancels the one before it. Suspense shows its " +
            "fallback until the first load lands, then keeps the content while it refreshes. A failed load throws " +
            "where its value is read, and the error boundary around it shows the error.",
            Kit.Split(
                Kit.Stage(150).ErrorBoundary(
                    () => Div().Suspense(Profile, Spinner),
                    (error, retry) => Div().FlexCol().Gap(8).Children(
                        Text("Could not load").SemiBold().TextColor(static t => t.Danger),
                        Kit.Note(error.Message),
                        Kit.Row(Kit.Button("Retry", () => { fail.Value = false; user.Refetch(); retry(); })))),
                Kit.Column(
                    Kit.Row(Pick("ada", "Ada"), Pick("grace", "Grace"), Pick("alan", "Alan"), Pick(null, "No one")),
                    Kit.Row(
                        Kit.Button("Refetch", () => user.Refetch()),
                        Kit.Button("Rename now", () =>
                        {
                            if (user.Latest is { } u)
                            {
                                user.Mutate(u with { Name = u.Name + " ✎" });
                            }
                        })),
                    Kit.Switch("Fail the next load", fail),
                    Kit.Slider("Latency (ms)", latency, 0, 3000, 50),
                    Text(t => t.Append($"State: {user.State}")).TextSm().FontMono())));
    }
}
