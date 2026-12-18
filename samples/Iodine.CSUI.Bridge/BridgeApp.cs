using System.Collections.Immutable;

using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bridge;

/// <summary>Opens the commands.</summary>
public sealed record OpenCommands;

/// <summary>Moves focus to the filter.</summary>
public sealed record FindShip;

/// <summary>
/// A harbour master's desk: ten thousand ships to filter, sort and pick from, the one picked beside them, and every
/// command by name. Its three panes are dragged to size, and stack where the window is narrow.
/// </summary>
public sealed class BridgeApp
{
    /// <summary>How wide the window must be for its panes to stand side by side.</summary>
    public const float PanesFrom = 760;

    /// <summary>The most height the filters take where the panes stack, so that the table keeps some; they scroll past it.</summary>
    const float MostFilters = 320;

    /// <summary>How wide the table must be to show the owner and the tonnage.</summary>
    public const float AllColumnsFrom = 460;

    /// <summary>How wide the details must be to stand in two columns.</summary>
    public const float TwoColumnsFrom = 420;

    const float HandleWidth = 8;

    /// <summary>The table's columns. Those for numbers are as wide as the numbers, so they grow with the text.</summary>
    static GridTracks Columns(bool all, float textScale) => all
        ? GridTracks.Of(GridTrack.Fr(2), GridTrack.Fr(1), GridTrack.Fr(1.4f), GridTrack.Px(64 * textScale), GridTrack.Px(84 * textScale))
        : GridTracks.Of(GridTrack.Fr(2), GridTrack.Fr(1), GridTrack.Px(64 * textScale));

    static readonly TextFilter Names = new();

    readonly Ship[] _ships;
    readonly Signal<int> _edits = Signal(0);
    readonly Dictionary<int, Signal<string>> _notes = [];
    readonly IReadOnlyList<Command> _commands;
    readonly IReadOnlyList<string> _berths = [.. Enumerable.Range(1, 48).Select(static i => i.ToString(System.Globalization.CultureInfo.InvariantCulture))];
    Memo<IReadOnlyList<Ship>> _visible;
    Node _window, _filter, _commandsButton;

    sealed record Command(string Name, Action Run);

    /// <summary>Make the app over a number of ships.</summary>
    public BridgeApp(int ships = 10_000)
    {
        _ships = Ships.Make(ships);
        _commands =
        [
            .. Treatments.All.Select(t => new Command($"Look: {t.Name}", () => Treatment.Value = t)),
            new("Sort by name", () => Sort.Value = new SortDescriptor("name", SortDirection.Ascending)),
            new("Sort by tonnage", () => Sort.Value = new SortDescriptor("tons", SortDirection.Descending)),
            new("Show every ship", ShowAll),
            new("Reset the panes", () => (Side.Value, Details.Value) = (200, 320)),
        ];
        Commands = new Menu<string>(new ListCollection<Command, string>(() => _commands, static c => c.Name, static c => c.Name))
        {
            Filter = new MenuFilter { AutoHighlight = true },
            OnAction = (name, _) => _commands.First(c => c.Name == name).Run(),
        };
        Selection = new SelectionModel<int>(SelectionMode.Single);
    }

    /// <summary>The look.</summary>
    public Signal<Theme> Treatment { get; } = Signal(Treatments.Desk);

    /// <summary>The width of the filters' pane, while the panes stand side by side.</summary>
    public Signal<float> Side { get; } = Signal(200f);

    /// <summary>The width of the details' pane, while the panes stand side by side.</summary>
    public Signal<float> Details { get; } = Signal(320f);

    /// <summary>What the ships' names must hold.</summary>
    public Signal<string> Filter { get; } = Signal("");

    /// <summary>The states shown.</summary>
    public CheckboxGroup<ShipState> Shown { get; } = new(Ships.States);

    /// <summary>What the table is sorted by.</summary>
    public Signal<SortDescriptor?> Sort { get; } = Signal<SortDescriptor?>(null);

    /// <summary>The ship picked.</summary>
    public SelectionModel<int> Selection { get; }

    /// <summary>The table.</summary>
    public Table<int> Table { get; private set; } = null!;

    /// <summary>The table's rows.</summary>
    public VirtualList<Ship> Rows { get; private set; } = null!;

    /// <summary>Every command, by name.</summary>
    public Menu<string> Commands { get; }

    /// <summary>The ships that show, in order.</summary>
    public IReadOnlyList<Ship> Visible => _visible.Value;

    /// <summary>The keys the window is given.</summary>
    public static Keymap Keys => new Keymap().Bind("secondary-k", new OpenCommands()).Bind("secondary-f", new FindShip());

    /// <summary>The note kept on a ship.</summary>
    public Signal<string> NoteOf(int id)
    {
        if (!_notes.TryGetValue(id, out var note))
        {
            _notes.Add(id, note = new Signal<string>(""));
        }

        return note;
    }

    /// <summary>A ship as it is now.</summary>
    public Ship this[int id]
    {
        get
        {
            _ = _edits.Value;
            return _ships[id - 1];
        }
    }

    void Change(Ship ship)
    {
        _ships[ship.Id - 1] = ship;
        _edits.Value++;
    }

    void ShowAll()
    {
        Filter.Value = "";
        Shown.Value.Value = [.. Ships.States];
    }

    IReadOnlyList<Ship> Pick()
    {
        _ = _edits.Value;
        string words = Filter.Value.Trim();
        var states = Shown.Value.Value;
        var ships = new List<Ship>(_ships.Length);
        foreach (var ship in _ships)
        {
            if (states.Contains(ship.State) && Names.Contains(ship.Name, words))
            {
                ships.Add(ship);
            }
        }

        if (Sort.Value is { } sort)
        {
            int sign = sort.Direction == SortDirection.Ascending ? 1 : -1;
            ships.Sort(sort.Column switch
            {
                "name" => (a, b) => sign * string.CompareOrdinal(a.Name, b.Name),
                "state" => (a, b) => a.State != b.State ? sign * a.State.CompareTo(b.State) : a.Id - b.Id,
                "berth" => (a, b) => a.Berth != b.Berth ? sign * (a.Berth - b.Berth) : a.Id - b.Id,
                _ => (a, b) => a.Tons != b.Tons ? sign * (a.Tons - b.Tons) : a.Id - b.Id,
            });
        }

        return ships;
    }

    /// <summary>Build the window's content.</summary>
    public Node Build() => ProvideTheme(() => Treatment.Value, Desk);

    Node Desk()
    {
        _visible = Memo(Pick);
        _window = Div().SizeFull().Bg(static t => t.Background)
            .TextAlign(ReadingDirection.Value == TextDirection.RightToLeft ? TextAlign.Right : TextAlign.Left)
            .Set(static t => (t.Unit, t.Body), static (n, t) => n.P(t.Unit * 2).TextSize(t.Body))
            .OnAction<OpenCommands>(_ => Commands.Show(_commandsButton))
            .OnAction<FindShip>(_ => _filter.Focus());
        var stacked = Memo(() => _window.BoundsIn().Width < PanesFrom);
        return _window
            .Bind(() => (Stacked: stacked.Value, Side: Side.Value, Details: Details.Value, Gap: Treatments.Tokens.Unit * 2, Larger: 80 * (Preferences.TextScale - 1)), static (n, t) => _ = t.Stacked
                ? n.GridCols(GridTrack.Fr()).GridRows(GridTrack.Auto, GridTrack.Fr(), GridTrack.Px(260)).Gap(t.Gap)
                : n.GridCols(GridTrack.Px(t.Side + t.Larger), GridTrack.Px(HandleWidth), GridTrack.Fr(), GridTrack.Px(HandleWidth), GridTrack.Px(t.Details)).GridRows(GridTrack.Fr()).Gap(0))
            .Children(
                FiltersPane(stacked),
                Handle("Filters' width", Side, 140, 320, 1).Hidden(() => stacked.Value),
                TablePane(),
                Handle("Details' width", Details, 240, 640, -1).Hidden(() => stacked.Value),
                DetailsPane());
    }

    /// <summary>A strip between two panes that sizes one of them, by a drag or by the arrow keys.</summary>
    static Node Handle(string name, Signal<float> width, float least, float most, int onward)
    {
        float start = 0;
        int sign = ReadingDirection.Value == TextDirection.RightToLeft ? -onward : onward;
        void To(float w) => width.Value = Math.Clamp(w, least, most);
        return Div().Rounded(HandleWidth / 2).Cursor(CursorStyle.ResizeEW).Focusable().Role(Role.Slider).Label(name)
            .Range(() => width.Value, least, most)
            .Hover(static s => s.Bg(static t => t.Accent))
            .OnPan(
                e =>
                {
                    start = e.Phase == PanPhase.Began ? width.Peek() : start;
                    To(start + sign * e.Moved.X);
                    return true;
                },
                Orientation.Horizontal)
            .OnKeyDown(k =>
            {
                int step = k.Key switch { Key.Right => 16, Key.Left => -16, _ => 0 };
                To(width.Peek() + sign * step);
                return step != 0;
            });
    }

    Node FiltersPane(Memo<bool> stacked)
    {
        _commandsButton = Commands.Trigger(Div().ControlLook().Children(Text("Commands").NoWrap().Flex1(), Text("▾").AccessibilityHidden()));
        _filter = TextField(Filter, "Name").FieldLook();
        return Div().PanelBox().Role(Role.Region).Label("Filters").OverflowYScroll()
            .Bind(() => stacked.Value, static (n, limited) => n.MaxH(limited ? MostFilters : Length.Auto)).Children(
            Recipes.Title("Bridge"),
            _commandsButton,
            Commands.Popover(CommandList, new PositionerOptions { Align = Alignment.Start, SideOffset = 4 }),
            Recipes.Labelled("Find a ship", _filter),
            Shown.Root(Div().FlexCol().Label("States")
                .Bind(() => stacked.Value, static (n, row) => _ = row ? n.FlexRow().FlexWrap().GapX(16) : n.FlexCol().FlexNoWrap().GapX(0))
                .Children([.. Ships.States.Select(s => Recipes.Check(Shown.Checkbox(s), Recipes.Words(s)))])));
    }

    Node CommandList() => Div().W(260).PopupLook().Children(
        Commands.Input(TextField(placeholder: "Type a command").FieldLook().Label("Command")),
        Commands.Empty(Text("No such command").Soft().P(8)),
        Commands.List(Div().FlexCol().MaxH(320).OverflowYScroll()).Children(
            [.. _commands.Select(c => Commands.Item(Div().LineLook().Child(Text(c.Name)), c.Name))]));

    Node TablePane()
    {
        var pane = Div().PanelBox().Role(Role.Region).Label("Ships");
        var all = Memo(() => pane.BoundsIn().Width >= AllColumnsFrom * Preferences.TextScale);
        var columns = Memo(() => Columns(all.Value, Preferences.TextScale));
        Table = new Table<int>(new ListCollection<Ship, int>(() => _visible.Value, static s => s.Id, static s => s.Name), Selection, Sort);
        Rows = VirtualList(() => _visible.Value, 28, row => Line(row, all, columns), overscan: 4);
        Table.Layout = Rows;
        return pane.Children(
            Recipes.Title("Ships"),
            Text(t => t.Append(_visible.Value.Count, "N0").Append(" of ").Append(_ships.Length, "N0")).Soft().Role(Role.Status),
            Table.Root(Div().Flex1().MinH(0).FlexCol().Label("Ships")).Children(
                Table.Header(Line(columns)).BorderB(1).BorderColor(static t => t.Border).Children(
                    Head("Name", "name"), Head("State", "state"), Head("Owner", null).Hidden(() => !all.Value), Head("Berth", "berth"), Head("Tons", "tons").Hidden(() => !all.Value)),
                Rows.Node.Flex1().MinH(0)));
    }

    /// <summary>The columns every row stands in, by how wide the table is.</summary>
    static Node Line(Memo<GridTracks> columns) => Div().ItemsCenter().FlexNone()
        .Bind(() => columns.Value, static (n, tracks) => n.GridCols(tracks))
        .Set(static t => (t.RowHeight, t.Unit), static (n, t) => n.MinH(t.RowHeight).Px(t.Unit * 2).GapX(t.Unit * 2));

    Node Head(string title, string? column)
    {
        var head = Div().FlexRow().ItemsCenter().SelfStretch().Children(Text(title).Soft().SemiBold().LineClamp(1).MinW(0));
        return Table.Column(
            column is null ? head : head.Cursor(CursorStyle.Pointer).Child(Text(() => Table.DirectionOf(column) switch
            {
                SortDirection.Ascending => " ▲",
                SortDirection.Descending => " ▼",
                _ => "",
            }).Soft().AccessibilityHidden()),
            column ?? title,
            sortable: column is not null);
    }

    Node Line(VirtualRow<Ship> row, Memo<bool> all, Memo<GridTracks> columns) => Table.Row(
        Line(columns)
            .Hover(static s => s.Bg(static t => t.Background))
            .When(NodeStates.Selected, static s => s.Bg(static t => t.Selection))
            .Set(static t => t.Quick, static (n, quick) => n.Transition(StyleProps.Background, quick))
            .Children(
                Table.RowHeader(Text(() => row.Item.Name).LineClamp(1)),
                Table.Cell(Text(() => Recipes.Words(row.Item.State)).LineClamp(1).TextColor(t => Recipes.Ink(t, row.Item.State))),
                Table.Cell(Text(() => row.Item.Owner).LineClamp(1)).Hidden(() => !all.Value),
                Table.Cell(Text(t => t.Append(row.Item.Berth)).NoWrap()),
                Table.Cell(Text(t => t.Append(row.Item.Tons, "N0")).NoWrap()).Hidden(() => !all.Value)),
        row,
        static s => s.Id);

    Node DetailsPane()
    {
        var pane = Div().PanelBox().Role(Role.Region).Label("Details").OverflowYScroll();
        var two = Memo(() => pane.BoundsIn().Width >= TwoColumnsFrom);
        return pane.For<int>(() => [Selection.TryGetFirst(out int id) ? id : 0], id => id == 0
            ? Text("Pick a ship to see it here.").Soft()
            : ShipDetails(id, two));
    }

    Node ShipDetails(int id, Memo<bool> two)
    {
        var berth = new Select<string>(new ListCollection<string, string>(() => _berths, static b => b, static b => b), Berthed(id));
        var cleared = new Checkbox(this[id].Cleared) { OnChange = (bool on, ref ChangeDetails _) => Change(this[id] with { Cleared = on }) };
        return Div().FlexCol().FlexNone().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
            Text(() => this[id].Name).SemiBold().Heading(2).Set(static t => t.Title, static (n, size) => n.TextSize(size)),
            Text(() => $"{Recipes.Words(this[id].State)}, {this[id].Owner}").Soft(),
            Div().ItemsStart().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2))
                .Bind(() => two.Value, static (n, both) => n.GridCols(both ? 2 : 1))
                .Children(
                    Recipes.Labelled("Note", TextArea(NoteOf(id), rows: 3).FieldLook()),
                    Div().FlexCol().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                        Recipes.Labelled("Berth", berth.Trigger(Div().ControlLook().Children(berth.ValueText(Div().Flex1()), berth.Icon(Text("▾"))))),
                        berth.Popover(() => Div().W(160).PopupLook().Child(BerthList(berth))),
                        Recipes.Check(cleared, "Cleared to leave"))));
    }

    SelectionModel<string> Berthed(int id)
    {
        var model = new SelectionModel<string>(SelectionMode.Single);
        var details = new ChangeDetails(ChangeReason.None);
        model.Replace(_berths[this[id].Berth - 1], ref details);
        Effect(() =>
        {
            if (model.TryGetFirst(out string berth) && int.Parse(berth, System.Globalization.CultureInfo.InvariantCulture) is var number && Untrack(() => this[id]) is var ship && ship.Berth != number)
            {
                Change(ship with { Berth = number });
            }
        });
        return model;
    }

    Node BerthList(Select<string> berth)
    {
        var rows = VirtualList(() => _berths, 28, row => berth.Item(Div().LineLook().Child(berth.ItemText(Text(() => row.Item))), row, static b => b));
        berth.Layout = rows;
        return berth.List(rows.Node).H(240);
    }
}
