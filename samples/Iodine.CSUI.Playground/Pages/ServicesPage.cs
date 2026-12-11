using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

sealed record ShowToast(string Title);

static class ServicesPage
{
    public sealed record Card(int Id, string Title);
    enum Provided { App, Opposite, Light, Dark }

    static readonly Context<Func<float>> Density = new(static () => 1f);
    static bool s_registered;

    public static Node Build(PlaygroundApp app) => Kit.Page("Services",
        "What apps lean on: theme tokens, styles that follow state, context passed down the tree, key bindings from " +
        "code or a file, drag and drop within the app and from other apps, and error boundaries.",
        Themes_(app), States(), Contexts(), Keymaps(app), Board(), Boundaries());

    static Node Themes_(PlaygroundApp app)
    {
        var provided = Signal(Provided.Opposite);
        (string Name, Func<Theme, Rgba> Token)[] tokens =
        [
            ("Background", static t => t.Background), ("Surface", static t => t.Surface), ("SurfaceRaised", static t => t.SurfaceRaised),
            ("Overlay", static t => t.Overlay), ("Text", static t => t.Text), ("TextMuted", static t => t.TextMuted),
            ("TextOnAccent", static t => t.TextOnAccent), ("Border", static t => t.Border), ("BorderStrong", static t => t.BorderStrong),
            ("Accent", static t => t.Accent), ("AccentHover", static t => t.AccentHover), ("AccentPressed", static t => t.AccentPressed),
            ("Focus", static t => t.Focus), ("Selection", static t => t.Selection), ("Danger", static t => t.Danger),
            ("Warning", static t => t.Warning), ("Success", static t => t.Success),
        ];
        Node Swatches()
        {
            var grid = Div().GridColsFill(150).Gap(8);
            foreach (var (name, token) in tokens)
                grid.Child(Div().Flex().ItemsCenter().Gap(8).Children(
                    Div().Size(26).Rounded(6).Border(1).BorderColor(static t => t.BorderStrong).Bg(token),
                    Text(name).TextXs().FontMono()));
            return grid;
        }
        Node Sample() => Div().FlexCol().Gap(10).P(14).Rounded(10).Bg(static t => t.Surface).Border(1).BorderColor(static t => t.Border)
            .TextColor(static t => t.Text).Children(
                Text("A provided theme").SemiBold(),
                Kit.Note("Token bindings, state styles and fields inside read the provided theme."),
                Kit.Row(Kit.Primary("Primary", () => { }), Kit.Button("Plain", () => { })),
                Kit.Field(TextField(placeholder: "A field")).W(200));

        return Kit.Section("Themes",
            "Colours come from named tokens, bound with .Bg(t => t.Surface). A switch of theme re-runs those bindings " +
            "alone, and boxes and glyphs take the new colour in place, with nothing laid out. The accent here tints " +
            "the whole app.",
            Kit.Split(
                Div().FlexCol().Gap(14).Children(
                    Swatches(),
                    Kit.Rebuild(() => provided.Value, p => p == Provided.App ? Sample()
                        : ProvideTheme(() => p switch
                        {
                            Provided.Dark => Themes.DarkTheme,
                            Provided.Light => Themes.LightTheme,
                            _ => Themes.IsDark ? Themes.LightTheme : Themes.DarkTheme,   // follows the app's switches
                        }, Sample))),
                Kit.Column(
                    Kit.Labelled("Accent", Kit.Swatches(app.Accent)),
                    Kit.Labelled("The panel's theme", Kit.Segmented(provided, (Provided.App, "The app's"), (Provided.Opposite, "Opposite"), (Provided.Light, "Light"), (Provided.Dark, "Dark"))),
                    Text(() => $"The app is {(Themes.IsDark ? "dark" : "light")} now.").TextSm())));
    }

    static Node States()
    {
        var disabled = Signal(false);
        var selected = Signal(false);
        return Kit.Section("State styles",
            "A node restyles itself while hovered, pressed, focused from the keyboard, focused within, dragged over, " +
            "disabled, or in a state a control sets. Tab onto the box to see the focus ring; click into the field to " +
            "light its group.",
            Kit.Row(
                Div().Px(16).Py(12).Rounded(8).Border(1).Focusable().Cursor(CursorStyle.Pointer).TextSm()
                    .Bg(static t => t.Surface).BorderColor(static t => t.Border)
                    .Hover(static s => s.Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong))
                    .Active(static s => s.Bg(static t => t.Border))
                    .State(NodeStates.Selected, () => selected.Value)
                    .When(NodeStates.Selected, static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection))
                    .Disabled(() => disabled.Value, static s => s.TextColor(static t => t.TextMuted).Bg(static t => t.Background))
                    .Transition(StyleProps.Colors, 120)
                    .OnClick(_ => selected.Value = !selected.Peek())
                    .Child(Text("Hover, press, Tab to me, click to select")),
                Div().P(10).Rounded(8).Border(2).BorderColor(static t => t.Border).FlexCol().Gap(6)
                    .FocusWithin(static s => s.BorderColor(static t => t.Accent))
                    .Transition(StyleProps.BorderColor, 150)
                    .Children(Text("Focus within").TextXs().TextColor(static t => t.TextMuted), Kit.Field(TextField(placeholder: "Click me")).W(180)),
                Kit.Switch("Disable the box", disabled)));
    }

    static Node Contexts()
    {
        var density = Signal(1.0);
        Node Row(string label) =>
            Div().Px(10).Flex().ItemsCenter().Rounded(6).Bg(static t => t.Background).TextSm()
                .Bind(() => Density.Value(), static (n, d) => n.StyleRef.Height = 28 * d)
                .Child(Text(label));
        return Kit.Section("Context",
            "A value one part of the tree provides and anything built inside reads, without passing it through every " +
            "function between. Here a density function is provided to the rows; each row reads it in a binding.",
            Kit.Split(
                Provide(Density, () => (float)density.Value, () => Div().FlexCol().Gap(4).Children(
                    Row("Inbox"), Row("Drafts"), Row("Sent"), Row("Archive"))),
                Kit.Column(Kit.Slider("Density", density, 0.8, 2, 0.05, "0.00"))));
    }

    static Node Keymaps(PlaygroundApp app)
    {
        if (!s_registered)
        {
            s_registered = true;
            Keymap.Register("playground::NextPage", static () => new NextPage());
            Keymap.Register("playground::PreviousPage", static () => new PreviousPage());
            Keymap.Register("playground::GoToPage", static (double n) => new GoToPage((int)n));
            Keymap.Register("playground::OpenPalette", static () => new OpenPalette());
            Keymap.Register("playground::CycleTheme", static () => new CycleTheme());
            Keymap.Register("playground::OpenDevTools", static () => new OpenDevTools());
            Keymap.Register("playground::Toast", static (string title) => new ShowToast(title));
        }
        var json = Signal("""
            [
              { "bindings": { "secondary-shift-t": ["playground::Toast", "Bound from JSON"] } },
              {
                // Comments and trailing commas are fine.
                "bindings": {
                  "secondary-g secondary-w": ["playground::GoToPage", 1],   // a sequence: ⌘G then ⌘W
                  "secondary-[": null,                                       // ⌘[ unbound here
                },
              },
            ]
            """);
        var errors = Signal("");
        var bindings = Signal("");

        void Show()
        {
            var lines = new List<string>();
            void Add<T>(string name) where T : class
            {
                foreach (var b in app.Window.Keymap.BindingsFor<T>()) lines.Add($"{name,-14} {b}");
            }
            Add<NextPage>("NextPage"); Add<PreviousPage>("PreviousPage"); Add<GoToPage>("GoToPage");
            Add<OpenPalette>("OpenPalette"); Add<CycleTheme>("CycleTheme"); Add<OpenDevTools>("OpenDevTools"); Add<ShowToast>("Toast");
            bindings.Value = string.Join('\n', lines);
        }

        void Load(string text)
        {
            var result = app.Window.Keymap.Load(text);
            errors.Value = result.Count == 0 ? "Loaded: no problems." : string.Join('\n', result.Select(e => e.ToString()));
            Show();
        }
        Show();

        return Kit.Section("Keymaps",
            "Shortcuts name actions, and the nearest node on the focus path that handles an action carries it out. A " +
            "JSON keymap layers over the bindings made in code: edit it and press Load. Each mistake comes back with its " +
            "line and column, and only the binding at fault is left out.",
            Kit.Split(
                    Kit.Field(TextArea(json, rows: 12)).H(250).Py(8).FontMono().TextSize(12).WFull(),
                    Kit.Column(
                        Kit.Row(Kit.Primary("Load", () => Load(json.Peek())), Kit.Button("Unload", () => Load("[]"))),
                        Text(errors).TextXs().FontMono().TextColor(static t => t.TextMuted),
                        Kit.Heading("BOUND NOW"),
                        Text(bindings).TextXs().FontMono().Selectable())));
    }

    static Node Board()
    {
        string[] names = ["To do", "Doing", "Done"];
        var columns = new Signal<IReadOnlyList<Card>>[3];
        int next = 0;
        string[] starts = ["Sketch the settings page", "Write release notes", "Profile startup", "Review the grid PR", "Fix the focus ring"];
        for (int c = 0; c < 3; c++) columns[c] = Signal<IReadOnlyList<Card>>([]);
        foreach (var (title, i) in starts.Select((t, i) => (t, i))) columns[i % 3].Value = [.. columns[i % 3].Peek(), new Card(next++, title)];

        void Move(Card card, int to)
        {
            using var _ = BatchScope();
            for (int c = 0; c < 3; c++) columns[c].Value = columns[c].Peek().Where(x => x.Id != card.Id).ToArray();
            columns[to].Value = [.. columns[to].Peek(), card];
        }

        void Add(int to, string title)
        {
            title = title.Trim().Split('\n')[0];
            if (title.Length > 60) title = title[..60] + "…";
            if (title.Length > 0) columns[to].Value = [.. columns[to].Peek(), new Card(next++, title)];
        }

        Node CardView(Card card) =>
            Div().Px(10).Py(8).Rounded(8).Border(1).Cursor(CursorStyle.Grab).TextSm()
                .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border)
                .Hover(static s => s.BorderColor(static t => t.BorderStrong))
                .Draggable(() => card, c => Div().W(220).Px(10).Py(8).Rounded(8).ShadowLg()
                    .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Child(Text(c.Title).TextSm()))
                .DragOut((Card c) => DragData.Text(c.Title))
                .Role(Role.ListItem)
                .Child(Text(card.Title));

        Node Column(int n) =>
            Div().Flex1().FlexCol().Gap(8).P(10).MinH(220).Rounded(10).Border(2).Role(Role.List).Label(names[n])
                .Bg(static t => t.Background).BorderColor(static t => t.Border)
                .OnDrop<Card>((card, at) => Move(card, n), accept: card => !columns[n].Peek().Contains(card))
                .OnDrop<DroppedText>((text, at) => Add(n, text.Text))
                .OnDrop<DroppedFile>((file, at) => Add(n, Path.GetFileName(file.Path)))
                .DragOver(static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection))
                .Child(Text(t => t.Append($"{names[n]} · {columns[n].Value.Count}")).TextXs().SemiBold().TextColor(static t => t.TextMuted))
                .For(columns[n], CardView);

        return Kit.Section("Drag and drop",
            "Drag cards between columns; the column a card would land in lights up, and Esc cancels. Drag text or " +
            "files from another app onto a column to make cards; drag a card out of the window to drop its title into " +
            "any app that takes text, such as TextEdit.",
            Div().Flex().Gap(12).Children(Column(0), Column(1), Column(2)));
    }

    static Node Boundaries()
    {
        var broken = Signal(false);
        return Kit.Section("Error boundaries",
            "A binding that throws goes to the nearest boundary, which shows its fallback in place of the content and " +
            "frees what the content made. Retry builds it again.",
            Div().ErrorBoundary(
                () => Div().FlexCol().Gap(8).P(14).Rounded(8).Bg(static t => t.Background).Children(
                    Text(() => broken.Value ? throw new InvalidOperationException("The chart's data went missing.") : "Throughput: 42 cards a week")
                        .SemiBold(),
                    Kit.Row(Kit.Button("Break it", () => broken.Value = true))),
                (error, retry) => Div().FlexCol().Gap(8).P(14).Rounded(8).Bg(static t => t.Danger.WithAlpha(0.12f)).Children(
                    Text("The panel failed").SemiBold().TextColor(static t => t.Danger),
                    Kit.Note(error.Message),
                    Kit.Row(Kit.Button("Retry", () => { broken.Value = false; retry(); })))));
    }
}
