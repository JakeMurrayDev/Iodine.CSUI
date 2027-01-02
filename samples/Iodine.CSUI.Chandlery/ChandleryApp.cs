using System.Collections.Immutable;

using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Chandlery;

/// <summary>What the wares are in order of.</summary>
public enum Order
{
    /// <summary>As the catalogue has them.</summary>
    Catalogue,

    /// <summary>The cheapest first.</summary>
    Cheapest,

    /// <summary>The dearest first.</summary>
    Dearest,

    /// <summary>By name.</summary>
    Name,
}

/// <summary>
/// A shop with five thousand photos. Only the cards that show are made, and each is used again for another ware, so a card
/// must never say one thing and show another. A card opens its photo over the whole window, where the arrows go on to the next.
/// </summary>
public sealed class ChandleryApp
{
    /// <summary>How wide the window must be for the filters to stand beside the cards.</summary>
    public const float FiltersFrom = 720;

    /// <summary>How wide the photos on the cards are.</summary>
    public const int Small = 480;

    /// <summary>How wide the photos are that fill the window.</summary>
    public const int Large = 1920;

    static readonly Kind[] Kinds = Enum.GetValues<Kind>();

    static readonly TextFilter Finds = new();

    readonly IStore _store;
    readonly Dictionary<Kind, int> _counts;
    readonly Signal<double> _least = Signal(0.0), _most = Signal((double)QuayStore.Dearest);
    readonly SelectionModel<Order> _order = new(SelectionMode.Single) { DisallowEmpty = true };
    readonly Dialog _photo;
    readonly Signal<IReadOnlyList<Ware>> _walk = Signal<IReadOnlyList<Ware>>([]);
    readonly Signal<int> _at = Signal(0);
    SelectableList<int> _list = null!;
    Memo<IReadOnlyList<Ware>> _visible;

    /// <summary>Make the app over a store.</summary>
    public ChandleryApp(IStore store)
    {
        _store = store;
        _counts = Kinds.ToDictionary(static k => k, k => store.Wares.Count(w => w.Kind == k));
        (Cards, Photos) = (new Photos(store, Small, keeps: 240), new Photos(store, Large, keeps: 6));
        Put(_order, Order.Catalogue);
        _photo = new Dialog { FinalFocus = _ => Return() };
    }

    /// <summary>The look.</summary>
    public Signal<Theme> Treatment { get; } = Signal(Treatments.Daylight);

    /// <summary>What the names must hold.</summary>
    public Signal<string> Words { get; } = Signal("");

    /// <summary>The kinds shown, or none for all of them.</summary>
    public CheckboxGroup<Kind> Shown { get; } = new();

    /// <summary>Whether only what there is any of shows.</summary>
    public Signal<bool> InStock { get; } = Signal(false);

    /// <summary>Whether only what is in the basket shows.</summary>
    public Signal<bool> InBasket { get; } = Signal(false);

    /// <summary>What has been put in the basket.</summary>
    public SelectionModel<int> Basket { get; } = new(SelectionMode.Multiple);

    /// <summary>The ware whose photo fills the window, or did last.</summary>
    public Ware? Open => _walk.Value is { Count: > 0 } walk ? walk[_at.Value] : null;

    /// <summary>The photos on the cards.</summary>
    public Photos Cards { get; }

    /// <summary>The photos that fill the window.</summary>
    public Photos Photos { get; }

    /// <summary>The grid.</summary>
    public VirtualList<Ware> Grid { get; private set; } = null!;

    /// <summary>The wares that show, in order.</summary>
    public IReadOnlyList<Ware> Visible => _visible.Value;

    /// <summary>The least and the most a ware may cost.</summary>
    public (double Least, double Most) Price
    {
        get => (_least.Value, _most.Value);
        set => Batch(() => (_least.Value, _most.Value) = value);
    }

    /// <summary>What the wares are in order of.</summary>
    public Order Order
    {
        get => _order.TryGetFirst(out var order) ? order : Order.Catalogue;
        set => Put(_order, value);
    }

    /// <summary>How many of the filters leave something out.</summary>
    public int Filters => (Words.Value.Trim().Length > 0 ? 1 : 0) + (Shown.Value.Value.IsEmpty ? 0 : 1) + (Price is (0, QuayStore.Dearest) ? 0 : 1) + (InStock.Value ? 1 : 0) + (InBasket.Value ? 1 : 0);

    /// <summary>Show everything again.</summary>
    public void Clear() => Batch(() =>
    {
        (Words.Value, Price, InStock.Value, InBasket.Value) = ("", (0, QuayStore.Dearest), false, false);
        Shown.Value.Value = [];
    });

    static void Put<T>(SelectionModel<T> model, T value) where T : notnull
    {
        var details = new ChangeDetails(ChangeReason.None);
        model.Replace(value, ref details);
    }

    IReadOnlyList<Ware> Pick()
    {
        string words = Words.Value.Trim();
        var kinds = Shown.Value.Value;
        var (least, most) = Price;
        bool stock = InStock.Value, basket = InBasket.Value;
        var wares = new List<Ware>(_store.Wares.Count);
        foreach (var ware in _store.Wares)
        {
            if ((kinds.IsEmpty || kinds.Contains(ware.Kind)) && (double)ware.Price >= least && (double)ware.Price <= most && (!stock || ware.Left > 0)
                && (!basket || Basket.Keys.Contains(ware.Id)) && Finds.Contains(ware.Name, words))
            {
                wares.Add(ware);
            }
        }

        Comparison<Ware>? by = Order switch
        {
            Order.Cheapest => static (a, b) => a.Price != b.Price ? a.Price.CompareTo(b.Price) : a.Id - b.Id,
            Order.Dearest => static (a, b) => a.Price != b.Price ? b.Price.CompareTo(a.Price) : a.Id - b.Id,
            Order.Name => static (a, b) => string.CompareOrdinal(a.Name, b.Name) is not 0 and var c ? c : a.Id - b.Id,
            _ => null,
        };
        if (by is not null)
        {
            wares.Sort(by);
        }

        return wares;
    }

    /// <summary>Build the window's content.</summary>
    public Node Build() => ProvideTheme(() => Treatment.Value, Shop);

    Node Shop()
    {
        _visible = Memo(Pick);
        var window = Div().SizeFull().FlexCol().Bg(static t => t.Background)
            .TextAlign(ReadingDirection.Value == TextDirection.RightToLeft ? TextAlign.Right : TextAlign.Left)
            .Set(static t => t.Body, static (n, size) => n.TextSize(size));
        var narrow = Memo(() => window.BoundsIn().Width < FiltersFrom);
        return window.Children(
            Header(narrow),
            Div().FlexRow().Flex1().MinH(0).Children(
                Div().FlexNone().FlexCol().MinH(0).Show(() => !narrow.Value, () => FilterFields().H(Length.Full).W(static () => 232 * MathF.Min(Preferences.TextScale, 1.4f)).OverflowYScroll()),
                Wares()),
            _photo.Portal(() => _photo.Viewport(Div()).Child(PhotoView())));
    }

    Node Header(Memo<bool> narrow)
    {
        var order = new Select<Order>(new ListCollection<Order, Order>(static () => Enum.GetValues<Order>(), static o => o, Says), _order);
        return Div().FlexRow().FlexWrap().ItemsCenter().FlexNone().BorderB(1).Bg(static t => t.Surface).BorderColor(static t => t.Border)
            .Set(static t => t.Unit, static (n, unit) => n.Px(unit * 4).Py(unit * 3).GapX(unit * 2).GapY(unit * 2))
            .Children(
                Div().FlexRow().FlexWrap().ItemsBaseline().FlexGrow(1).Set(static t => t.Unit, static (n, unit) => n.GapX(unit * 3)).Children(
                    Text("Chandlery").SemiBold().Heading().NoWrap().Set(static t => t.Title, static (n, size) => n.TextSize(size)),
                    Text(t => t.Append(Visible.Count, "N0").Append(" of ").Append(_store.Wares.Count, "N0").Append(" wares")).Soft().TabularNums().NoWrap().Role(Role.Status).Live()),
                Div().Show(() => narrow.Value, FiltersButton),
                order.Trigger(Div().ButtonLook().Label("Order").Children(order.ValueText(Div()), order.Icon(Text("▾")))),
                order.Popover(
                    () => Div().W(200).PopupLook().Child(order.List(Div().FlexCol()).Children([.. Enum.GetValues<Order>().Select(o => order.Item(Div().LineLook().Child(order.ItemText(Text(Says(o)))), o))])),
                    new PositionerOptions { Align = Alignment.End, SideOffset = 4 }),
                new Toggle(InBasket).Root(Div().ButtonLook()).Child(Text(t => t.Append("Basket, ").Append(Basket.Count)).TabularNums().NoWrap()),
                Div().ButtonLook().Role(Role.Button).Focusable()
                    .Label(() => Treatment.Value.IsDark ? "Look: Lamplight" : "Look: Daylight")
                    .OnClick(_ => Treatment.Value = Treatment.Peek() == Treatments.Daylight ? Treatments.Lamplight : Treatments.Daylight)
                    .Child(Text(() => Treatment.Value.Name)));
    }

    static string Says(Order order) => order switch
    {
        Order.Cheapest => "Cheapest first",
        Order.Dearest => "Dearest first",
        Order.Name => "By name",
        _ => "As in the catalogue",
    };

    static string Says(Kind kind) => kind switch
    {
        Kind.Rope => "Rope",
        Kind.Float => "Buoys and fenders",
        Kind.Shackle => "Shackles",
        Kind.Paint => "Paint",
        Kind.Lamp => "Lamps",
        _ => "Bells",
    };

    /// <summary>The filters, in a popup where there is no room for them beside the cards.</summary>
    Node FiltersButton()
    {
        var popup = new Popover();
        return Div().Children(
            popup.Trigger(Div().ButtonLook()).Child(Text(t => _ = Filters is > 0 and var n ? t.Append("Filters, ").Append(n) : t.Append("Filters")).NoWrap()),
            popup.Portal(() => popup.Positioner(Div(), new PositionerOptions { Align = Alignment.Start, SideOffset = 4 }).Child(
                popup.Popup(Div().PopupLook().Label("Filters").W(static () => 264 * MathF.Min(Preferences.TextScale, 1.3f)).MaxH(520).OverflowYScroll()).Child(FilterFields()))));
    }

    Node FilterFields()
    {
        var price = new Slider(_least, _most) { Max = QuayStore.Dearest, Step = 5, LargeStep = 20 };
        return Div().FlexCol().FlexNone().Role(Role.Region).Label("Filters").Set(static t => t.Unit, static (n, unit) => n.P(unit * 4).Gap(unit * 3)).Children(
            TextField(Words, "Find by name").FieldLook().Label("Find by name"),
            Shown.Root(Div().FlexCol().Label("Kinds")).Children([.. Kinds.Select(k => Recipes.Check(Shown.Checkbox(k), Says(k), Text($"{_counts[k]:N0}")))]),
            Div().FlexCol().Children(
                Text(t => t.Append("€").Append(_least.Value, "0").Append(" to €").Append(_most.Value, "0")).TabularNums(),
                Recipes.Range(price, "Least price", "Most price")),
            Recipes.Check(new Checkbox(InStock), "In stock", Text("")),
            Div().ButtonLook().JustifyCenter().Role(Role.Button).Focusable().Disabled(() => Filters == 0).OnClick(_ => Clear()).Child(Text("Show everything")));
    }

    Node Wares()
    {
        _list = new SelectableList<int>(new ListCollection<Ware, int>(() => _visible.Value, static w => w.Id, static w => w.Name), new SelectionModel<int>(SelectionMode.None))
        {
            Direction = ReadingDirection.Value,
            HighlightOnHover = false,
            OnChoose = (id, _) => Look(id),
        };
        Grid = VirtualList(() => _visible.Value, 220, Card, overscan: 8);
        _list.Layout = Grid;
        var asked = Memo(() => (Words.Value, Shown.Value.Value, Price, InStock.Value, InBasket.Value, Order));
        var before = asked.Peek();
        Effect(() =>
        {
            if (asked.Value is var now && now != before)
            {
                before = now;
                Grid.ScrollToIndex(0);
            }
        });
        return Div().FlexCol().Flex1().MinW(0).MinH(0).Relative().Children(
            _list.Root(Grid.Node.Flex1().MinH(0).Label("Wares")).Set(static t => (t.Unit, Card: t.Card * MathF.Min(Preferences.TextScale, 1.3f)), static (n, t) => n.GridColsFill(t.Card).GapX(t.Unit * 4).GapY(t.Unit * 5).P(t.Unit * 4)),
            Div().Absolute().Start(0).End(0).Top(80).FlexCol().ItemsCenter().Hidden(() => Visible.Count > 0).Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 3)).Children(
                Text("No ware is like that"),
                Div().MainButtonLook().Role(Role.Button).Focusable().OnClick(_ => Clear()).Child(Text("Show everything"))));
    }

    /// <summary>One ware: its photo as it comes, and what it is.</summary>
    Node Card(VirtualRow<Ware> row)
    {
        var photo = Cards.Of(() => row.Item);
        return _list.Row(
            Div().FlexCol().MinW(0).Cursor(CursorStyle.Pointer).Set(static t => (t.Unit, t.Corner), static (n, t) => n.Gap(t.Unit).Rounded(t.Corner)).Children(
                Div().Relative().WFull().Aspect(4f / 3).OverflowHidden().Bg(static t => t.Get<ShopTokens>().Waiting).Set(static t => t.Corner, static (n, corner) => n.Rounded(corner)).Children(
                    Image(() => photo.Image, ImageFit.Cover).SizeFull().AccessibilityHidden(),
                    Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexRow().ItemsCenter().JustifyCenter().Hidden(() => !photo.Failed).Child(Text("No photo").Soft()),
                    Text("In your basket").SemiBold().Absolute().Top(6).End(6).MaxW(Length.Fraction(0.92f)).Px(6).Py(2).Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
                        .Bind(static () => (Treatments.Tokens.Small, Themes.Current.RadiusMd), static (n, t) => n.TextSize(t.Small).Rounded(t.RadiusMd))
                        .Hidden(() => !Basket.IsSelected(row.Item.Id))),
                Text(() => row.Item.Name).SemiBold().LineClamp(2),
                Div().FlexRow().ItemsBaseline().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                    Text(t => t.Append("€").Append(row.Item.Price, "N2")).TabularNums().NoWrap().FlexNone(),
                    Text(t => _ = row.Item.Left == 0 ? t.Append("Sold out") : t.Append(row.Item.Maker)).Soft().LineClamp(1).MinW(0))),
            row,
            static w => w.Id);
    }

    /// <summary>
    /// Show a ware's photo over the whole window. From there one goes through the wares that showed then, whatever is
    /// taken out of the basket on the way.
    /// </summary>
    public void Look(int id)
    {
        Batch(() => (_walk.Value, _at.Value) = (Visible, _list.Collection.IndexOf(id)));
        _photo.Show();
    }

    /// <summary>Go on to the photo of a ware before or after the one that shows.</summary>
    public void Step(int by)
    {
        if (Beside(by) is not null)
        {
            _at.Value += by;
        }
    }

    Ware? Beside(int by) => _at.Value + by is >= 0 and var at && at < _walk.Value.Count ? _walk.Value[at] : null;

    /// <summary>Put focus on the card of the photo that showed last, which may be far from the one that was pressed, or where it was.</summary>
    Node Return()
    {
        var all = _list.Collection;
        if (Open is not { } ware || all.Count == 0)
        {
            return Grid.Node;
        }

        int key = all.IndexOf(ware.Id) >= 0 ? ware.Id : all.KeyAt(Math.Min(_at.Peek(), all.Count - 1));
        _list.SetCurrent(key);
        return _list.RowOf(key) is { IsAlive: true } card ? card : Grid.Node;
    }

    Node PhotoView()
    {
        bool mirrored = ReadingDirection.Value == TextDirection.RightToLeft;
        var shown = Memo(() => Open!);
        var (small, large, before, after) = (Cards.Of(() => shown.Value), Photos.Of(() => shown.Value), Photos.Of(() => Beside(-1)), Photos.Of(() => Beside(1)));
        Effect(() => _ = (before.Image, after.Image));
        Node Turn(int by, string name, string sign) => Div().Absolute().Top(0).Bottom(0).FlexCol().JustifyCenter()
            .Set(static t => t.Unit, (n, unit) => _ = by < 0 ? n.Start(unit * 3) : n.End(unit * 3))
            .Child(Div().SignLook().Role(Role.Button).Focusable().Label(name).Disabled(() => Beside(by) is null).OnClick(_ => Step(by))
                .Child(Text(sign).FixedTextSize().SemiBold().Set(static t => t.Title, static (n, size) => n.TextSize(size))));
        return _photo.Popup(Div().SizeFull().FlexCol().Bg(static t => t.Get<ShopTokens>().Stage)
                .When(NodeStates.Starting | NodeStates.Ending, static s => s.Opacity(0))
                .Set(static t => t.Fade, static (n, fade) => n.Transition(StyleProps.Opacity, fade)))
            .OnKeyDown(k =>
            {
                int by = k.Key switch { Key.Left => -1, Key.Right => 1, _ => 0 };
                Step(mirrored ? -by : by);
                return by != 0;
            })
            .Children(
                Div().FlexRow().ItemsCenter().FlexNone().Set(static t => t.Unit, static (n, unit) => n.Px(unit * 4).Py(unit * 3).Gap(unit * 3)).Children(
                    Div().FlexCol().Flex1().MinW(0).Children(
                        _photo.Title(Text(() => shown.Value.Name).SemiBold().LineClamp(1).Set(static t => t.Title, static (n, size) => n.TextSize(size))),
                        Text(t => t.Append(shown.Value.Maker).Append(", ").Append(_at.Value + 1, "N0").Append(" of ").Append(_walk.Value.Count, "N0")).Soft().TabularNums().LineClamp(1)),
                    _photo.Close(Div().ButtonLook()).Child(Text("Close"))),
                Div().Flex1().MinH(0).Relative().Children(
                    Image(() => large.Image ?? small.Image).SizeFull().Role(Role.Image).Label(() => shown.Value.Name),
                    Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexCol().ItemsCenter().JustifyCenter().Hidden(() => large.Image is not null || small.Image is not null).Children(
                        Text("Fetching the photo").Soft().Hidden(() => large.Failed),
                        Div().ButtonLook().Role(Role.Button).Focusable().Hidden(() => !large.Failed).OnClick(_ => large.Retry()).Child(Text("Fetch the photo again"))),
                    Turn(-1, "The ware before", mirrored ? "›" : "‹"),
                    Turn(1, "The next ware", mirrored ? "‹" : "›")),
                Div().FlexRow().FlexWrap().ItemsCenter().JustifyBetween().FlexNone().Set(static t => t.Unit, static (n, unit) => n.Px(unit * 4).Py(unit * 3).GapX(unit * 4).GapY(unit * 2)).Children(
                    Div().FlexRow().ItemsBaseline().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                        Text(t => t.Append("€").Append(shown.Value.Price, "N2")).SemiBold().TabularNums().NoWrap().Set(static t => t.Title, static (n, size) => n.TextSize(size)),
                        Text(t => _ = shown.Value.Left == 0 ? t.Append("Sold out") : t.Append(shown.Value.Left).Append(" left")).Soft().TabularNums().NoWrap()),
                    Div().MainButtonLook().Role(Role.Button).Focusable()
                        .OnClick(e =>
                        {
                            var details = ChangeDetails.From(e, ChangeReason.ItemPress);
                            Basket.Toggle(shown.Value.Id, ref details);
                        })
                        .Child(Text(() => Basket.IsSelected(shown.Value.Id) ? "Take out of the basket" : "Put in the basket").NoWrap())));
    }
}
