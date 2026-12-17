using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.TideBoard;

/// <summary>
/// A harbour at a glance: the tide, the wind and the rest, as they change. Every number and line moves in place, limits
/// that are crossed are said once, and the same board is laid out for a desk, a wall and a phone.
/// </summary>
public sealed class TideBoardApp
{
    /// <summary>How wide the window must be for the plots to stand side by side, in the desk's units.</summary>
    public const float WideFrom = 940;

    /// <summary>How wide it must be for two tiles to.</summary>
    public const float PairsFrom = 560;

    /// <summary>How many hours back the board can go.</summary>
    public static readonly int[] Ranges = [1, 6, 24];

    Node _window;
    Memo<Turn> _next;

    /// <summary>Make the board of a harbour.</summary>
    public TideBoardApp(Harbour harbour) => Harbour = harbour;

    /// <summary>The harbour.</summary>
    public Harbour Harbour { get; }

    /// <summary>The look.</summary>
    public Signal<Theme> Treatment { get; } = Signal(Treatments.Office);

    /// <summary>How many hours back everything on the board goes.</summary>
    public Signal<int> Hours { get; } = Signal(6);

    /// <summary>Whether the readings are written out where the plots are.</summary>
    public Signal<bool> Figures { get; } = Signal(false);

    /// <summary>Whether time stands still on the board.</summary>
    public Signal<bool> Paused { get; } = Signal(false);

    /// <summary>The plot of the tide.</summary>
    public Plot TidePlot { get; private set; } = null!;

    /// <summary>The plot of the wind and its gusts.</summary>
    public Plot WindPlot { get; private set; } = null!;

    /// <summary>Build the window's content.</summary>
    public Node Build() => ProvideTheme(() => Treatment.Value, Board);

    Node Board()
    {
        _window = Div().SizeFull().FlexCol().Bg(static t => t.Background)
            .TextAlign(ReadingDirection.Value == TextDirection.RightToLeft ? TextAlign.Right : TextAlign.Left)
            .Set(static t => t.Body, static (n, size) => n.TextSize(size));
        var columns = Memo(() => _window.BoundsIn().Width / (Treatments.Tokens.Unit / Treatments.Office.Get<BoardTokens>().Unit) is var width && width >= WideFrom ? 4 : width >= PairsFrom ? 2 : 1);
        _next = Memo(() => Harbour.NextTurn);
        foreach (var gauge in Harbour.Gauges)
        {
            Say(gauge);
        }

        return _window.Children(
            Header(),
            Div().FlexCol().Flex1().MinH(0).OverflowYScroll().Focusable().Role(Role.Region).Label("Readings")
                .Set(static t => t.Unit, static (n, unit) => n.Px(unit * 5).Pb(unit * 5).Gap(unit * 4))
                .Children(
                    Crossed(),
                    Div().FlexCol().FlexNone().Show(() => Figures.Value, Table, () => Cards(() => columns.Value == 4 ? 2 : 1).Children(Tide(), Wind())),
                    Cards(() => columns.Value).Children(Tile(Harbour.Pressure), Tile(Harbour.Visibility), Tile(Harbour.Water), Basins())));
    }

    /// <summary>Boxes side by side, as many as there is room for.</summary>
    static Node Cards(Func<int> columns) => Div().FlexNone().Grid().Bind(columns, static (n, count) => n.GridCols(count)).Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 4));

    /// <summary>
    /// Say a limit's name when it is crossed: at once if something has to be done, and when there is a pause otherwise.
    /// What gets better is on the board and isn't worth an interruption. What it says is written once, as limits are
    /// crossed for as long as the board hangs there.
    /// </summary>
    void Say(Gauge gauge)
    {
        var said = gauge.Limits.ToDictionary(static limit => limit, limit => $"{gauge.Name}: {limit.Name}");
        var was = Untrack(() => gauge.Standing);
        Effect(() =>
        {
            var now = gauge.Standing;
            if (now > was)
            {
                _window.Announce(said[gauge.Over!], now == Standing.Act ? LiveRegion.Assertive : LiveRegion.Polite);
            }

            was = now;
        });
    }

    Node Header()
    {
        var hours = new RadioGroup<int>(Hours) { Orientation = Orientation.Horizontal, Direction = ReadingDirection.Value };
        return Div().FlexRow().FlexWrap().ItemsCenter().FlexNone()
            .Set(static t => t.Unit, static (n, unit) => n.Px(unit * 5).Py(unit * 4).GapX(unit * 4).GapY(unit * 2))
            .Children(
                Div().FlexRow().FlexWrap().ItemsBaseline().FlexGrow(1).Set(static t => t.Unit, static (n, unit) => n.GapX(unit * 3)).Children(
                    Text("Tide board").SemiBold().Heading().NoWrap().Set(static t => t.Title, static (n, size) => n.TextSize(size)),
                    Text(t => t.Append(Harbour.At(Harbour.Minute), "ddd d MMMM, HH:mm")).TabularNums().TextColor(static t => t.TextMuted)),
                hours.Root(Div().FlexRow().FlexWrap().Label("How far back")).Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children([.. Ranges.Select(h => Recipes.Choice(hours, h, h == 1 ? "1 hour" : $"{h} hours"))]),
                Div().FlexRow().FlexWrap().Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children(
                    new Toggle(Figures).Root(Div().ButtonLook()).Child(Text("Figures")),
                    new Toggle(Paused).Root(Div().ButtonLook()).Child(Text("Pause")),
                    Div().ButtonLook().Role(Role.Button).Focusable()
                        .Label(() => Treatment.Value == Treatments.Office ? "Look: Office" : "Look: Wall")
                        .OnClick(_ => Treatment.Value = Treatment.Peek() == Treatments.Office ? Treatments.Wall : Treatments.Office)
                        .Child(Text(() => Treatment.Value.Name))));
    }

    /// <summary>The limits that are crossed, or that none is. It is always there, so nothing below it moves.</summary>
    Node Crossed() => Div().FlexRow().FlexWrap().ItemsCenter().FlexNone().Role(Role.Group).Label("Limits crossed")
        .Set(static t => (t.Unit, t.Control), static (n, t) => n.GapX(t.Unit * 5).GapY(t.Unit).MinH(t.Control))
        .Children(
        [
            Text("Every reading is within its limits").Hidden(() => !Harbour.Calm),
            .. Harbour.Gauges.Where(static g => g.Limits.Count > 0).Select(gauge => Div().FlexRow().ItemsCenter().Hidden(() => gauge.Standing == Standing.Calm)
                .Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2))
                .Children(Text(gauge.Name).SemiBold(), Recipes.Stands(gauge))),
        ]);

    static Node Name(string name) => Text(name).SemiBold().Heading(2);

    Node Tide()
    {
        TidePlot = new Plot(Harbour, () => Hours.Value, new Scale(0, 5, 1), Harbour.Tide);
        return Div().Card().Role(Role.Group).Label("Tide").Children(
            Div().FlexRow().ItemsEnd().JustifyBetween().FlexWrap().Set(static t => t.Unit, static (n, unit) => n.GapX(unit * 4)).Children(
                Div().FlexCol().Children(Name("Tide"), Recipes.Reading(Harbour.Tide, static t => t.Hero).FixedTextSize()),
                Div().FlexCol().ItemsEnd().MinW(0).Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children(
                    Text(() => _next.Value.High ? "Rising" : "Falling").SemiBold(),
                    Text(t => t.Append(_next.Value.High ? "High water " : "Low water ").Append(Harbour.At(_next.Value.Minute), "HH:mm").Append(", ").Append(_next.Value.Height, "0.0").Append(" m")).Soft().TabularNums().TextEnd(),
                    Recipes.Stands(Harbour.Tide))),
            TidePlot.Root());
    }

    Node Wind()
    {
        WindPlot = new Plot(Harbour, () => Hours.Value, new Scale(0, 50, 10), Harbour.Wind, Harbour.Gust);
        return Div().Card().Role(Role.Group).Label("Wind").Children(
            Div().FlexRow().FlexWrap().Flex1().Set(static t => t.Unit, static (n, unit) => n.GapX(unit * 6).GapY(unit * 2)).Children(Line(Harbour.Wind, 0), Line(Harbour.Gust, 1)),
            WindPlot.Root());

        static Node Line(Gauge gauge, int i) => Div().FlexCol().Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children(
            Div().FlexRow().ItemsCenter().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(Plot.Swatch(i), Name(gauge.Name)),
            Recipes.Reading(gauge, static t => t.Figure),
            Recipes.Stands(gauge));
    }

    Node Tile(Gauge gauge) => Div().Card().Role(Role.Group).Label(gauge.Name).Children(
        Name(gauge.Name),
        Recipes.Reading(gauge, static t => t.Figure),
        new Trace(Harbour, () => Hours.Value, gauge).Root(),
        Text(t => t.Append(gauge.Now - gauge.HourAgo, gauge.ChangeFormat).Append(' ').Append(gauge.Unit).Append(" in an hour")).Soft().TabularNums().LineClamp(1),
        Recipes.Stands(gauge).Hidden(gauge.Limits.Count == 0));

    Node Basins() => Div().Card().Role(Role.Group).Label("Berths").Children(
        [
            Name("Berths taken"),
            .. Harbour.Basins.Select(static basin =>
            {
                string[] said = [.. Enumerable.Range(0, basin.Berths + 1).Select(taken => $"{taken} of {basin.Berths}")];
                var meter = new Meter(() => basin.Taken.Value) { Max = basin.Berths, Format = v => said[(int)v], ValueText = static (text, _) => text };
                return meter.Root(Div().FlexCol()).Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children(
                    Div().FlexRow().JustifyBetween().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                        meter.Label(Text(basin.Name).Soft().LineClamp(1).MinW(0)), meter.Value().Soft().TabularNums().NoWrap().FlexNone()),
                    meter.Track(Div().OverflowHidden().Set(static t => (t.Unit, t.Track), static (n, t) => n.H(t.Unit * 2).Rounded(t.Unit).Bg(t.Track)))
                        .Child(meter.Indicator(Div().HFull().Set(static t => (t.Unit, t.First), static (n, t) => n.Rounded(t.Unit).Bg(t.First)))));
            }),
        ]);

    /// <summary>The minutes between two lines of the table.</summary>
    int Step => Hours.Value switch { 1 => 5, 6 => 30, _ => 120 };

    /// <summary>The readings written out: those of now, and then at whole times, the latest first.</summary>
    Node Table()
    {
        int opened = Harbour.Opened.Hour * 60 + Harbour.Opened.Minute;
        var last = Memo(() => ((int)Harbour.Minute + opened) / Step * Step - opened);
        var now = Memo(() => (int)Harbour.Minute);
        var times = Memo<IReadOnlyList<int>>(() => [.. Enumerable.Range(0, Hours.Value * 60 / Step).Select(i => last.Value - i * Step).Prepend(now.Value).Distinct()]);
        var table = new Table<int>(new ListCollection<int, int>(() => times.Value, static m => m, static m => $"{Harbour.At(m):HH:mm}"), new SelectionModel<int>(SelectionMode.None));
        return Div().Card().Role(Role.Group).Label("Figures").Children(
            Name("Readings"),
            Div().FlexCol().OverflowXScroll().Child(table.Root(Div().FlexCol().Label("Readings").Set(static t => t.Small, static (n, size) => n.MinW(Preferences.TextSizeOf(size) * 46)))
                .Children(
                    table.Header(Line()).BorderColor(static t => t.BorderStrong).Children(
                    [
                        table.Column(Cell(), "time").Child(Text("Time").Soft().SemiBold()),
                        .. Harbour.Gauges.Select(g => table.Column(Cell(), g.Name).Child(Text($"{g.Name}, {g.Unit}").Soft().SemiBold().TextEnd().LineClamp(1))),
                    ]),
                    Div().FlexCol().For(() => times.Value, minute => table.Row(Line(), minute).BorderColor(static t => t.Border).Children(
                    [
                        table.RowHeader(Cell()).Child(Text($"{Harbour.At(minute):HH:mm}").TabularNums()),
                        .. Harbour.Gauges.Select(g => table.Cell(Cell()).Child(Text(g.Past[minute].ToString(g.Format)).TabularNums().TextEnd())),
                    ])))));

        static Node Line() => Div().FlexRow().BorderB(1).Set(static t => t.Unit, static (n, unit) => n.Py(unit * 1.5f));

        static Node Cell() => Div().Flex1().MinW(0).Set(static t => t.Unit, static (n, unit) => n.Px(unit));
    }
}

/// <summary>The time, passing on a board: a minute a second, ten steps of it.</summary>
public sealed class Passing(TideBoardApp app) : IDisposable
{
    readonly TimerHandle _timer = Dispatcher.Current.Every(TimeSpan.FromMilliseconds(100), () =>
    {
        if (!app.Paused.Peek())
        {
            app.Harbour.Pass(0.1);
        }
    });

    /// <summary>It stops.</summary>
    public void Dispose() => _timer.Cancel();
}
