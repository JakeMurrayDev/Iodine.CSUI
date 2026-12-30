using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Galley;

/// <summary>
/// The cook's tablet. Nearly everything on it can be dragged: the page, the strip of timers, the rows of the store, the knobs
/// of a stove that hangs in the swell, and the recipe in its drawer. A finger moves one of them at a time.
/// </summary>
public sealed class GalleyApp
{
    /// <summary>How wide the stove is drawn, before it is made to fit.</summary>
    const float Plan = 340;

    /// <summary>The furthest the stove leans, in degrees.</summary>
    public const float MostLean = 9;

    static readonly float s_sin = MathF.Sin(MostLean * MathF.PI / 180);

    static readonly (float Scale, string Name)[] Sizes = [(1, "Usual text"), (1.5f, "Large text"), (2, "Largest text")];

    /// <summary>Make the app over what is in the galley.</summary>
    public GalleyApp(Stores stores)
    {
        Stores = stores;
        Recipe = new Drawer { SnapPoints = [0.5f, 0.94f] };
    }

    /// <summary>What is in the galley.</summary>
    public Stores Stores { get; }

    /// <summary>The look.</summary>
    public Signal<Theme> Treatment { get; } = Signal(Treatments.Enamel);

    /// <summary>How large the cook wants the words, as a multiple of the usual size.</summary>
    public Signal<float> Words { get; } = Signal(1f);

    /// <summary>How far the ship heels, in degrees to starboard.</summary>
    public Signal<float> Heel { get; } = Signal(0f);

    /// <summary>Whether the stove hangs free, and leans as the ship heels.</summary>
    public Signal<bool> Hangs { get; } = Signal(true);

    /// <summary>The drawer with the recipe.</summary>
    public Drawer Recipe { get; }

    /// <summary>What scrolls.</summary>
    public Node Page { get; private set; }

    /// <summary>The strip of timers.</summary>
    public Node Strip { get; private set; }

    /// <summary>The steps in the drawer, once it has been opened.</summary>
    public Node Steps { get; private set; }

    /// <summary>The stove, as it hangs.</summary>
    public Node Stove { get; private set; }

    /// <summary>A second goes by.</summary>
    public void Tick()
    {
        foreach (var boil in Stores.Boils)
        {
            if (boil.Runs.Peek() && (boil.Left.Value = Math.Max(0, boil.Left.Peek() - 1)) == 0)
            {
                boil.Runs.Value = false;
                Page.Announce($"{boil.Name}: time is up", LiveRegion.Assertive);
            }
        }
    }

    /// <summary>Build the window's content.</summary>
    public Node Build()
    {
        Effect(() => Preferences.TextScale = Words.Value);
        Every(TimeSpan.FromSeconds(1), Tick);
        return ProvideTheme(() => Treatment.Value, Galley);
    }

    Node Galley() => Div().SizeFull().SafeArea(SafeAreaEdges.Top).FlexCol().Bg(static t => t.Background).Sized(static t => t.Body)
        .TextAlign(ReadingDirection.Value == TextDirection.RightToLeft ? TextAlign.Right : TextAlign.Left)
        .Children(
            Page = Div().Flex1().MinH(0).SafeArea(SafeAreaEdges.Horizontal).OverflowYScroll().DragScroll().FlexCol().Set(static t => t.Unit, static (n, unit) => n.P(unit * 3).Gap(unit * 3)).Children(
                Header(),
                Div().FlexRow().FlexWrap().ItemsStart().FlexNone().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 3)).Children(
                    Div().FlexCol().FlexBasis(320).FlexGrow(1).MinW(0).Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 3)).Children(StoveCard(), Timers()),
                    Provisions())),
            Bar());

    Node Header()
    {
        var sizes = new RadioGroup<float>(Words) { Orientation = Orientation.Horizontal, Direction = ReadingDirection.Value };
        return Div().FlexRow().FlexWrap().ItemsCenter().JustifyBetween().FlexNone().Set(static t => t.Unit, static (n, unit) => n.Px(unit * 2).Gap(unit * 2)).Children(
            Text("Galley").SemiBold().Heading().Sized(static t => t.Title),
            Div().FlexRow().FlexWrap().ItemsCenter().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                sizes.Root(Div().FlexRow().FlexNone().Label("Size of the words")).Set(static t => t.Unit, static (n, unit) => n.Gap(unit)).Children(
                    [.. Sizes.Select(s => sizes.Radio(s.Scale).Root(Div().ButtonLook().Px(0).Label(s.Name)).Child(Text("A").SemiBold().TextSize(11 + s.Scale * 5).AccessibilityHidden()))]),
                Div().ButtonLook().Role(Role.Button).Focusable()
                    .Label(() => Treatment.Value.IsDark ? "Look: Iron" : "Look: Enamel")
                    .OnClick(_ => Treatment.Value = Treatment.Peek() == Treatments.Enamel ? Treatments.Iron : Treatments.Enamel)
                    .Child(Text(() => Treatment.Value.Name))));
    }

    /// <summary>
    /// The stove is drawn at one size, then scaled to the room there is and leant as it hangs, with its knobs on it. It
    /// takes a while to lean, and is at once as large as its room.
    /// </summary>
    Node StoveCard()
    {
        var plan = Div().FlexRow().FlexWrap().W(Plan).Border(3).BorderColor(static t => t.BorderStrong).Bg(static t => t.Get<GalleyTokens>().Plate)
            .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit * 2).GapY(t.Unit * 2).Rounded(t.RadiusLg))
            .Children([.. Stores.Rings.Select(RingOn)]);
        Stove = plan;
        var room = Div().Relative().OverflowHidden();
        var size = Memo(() => plan.BoundsIn(plan).Size);
        var scale = Memo(() => MathF.Max(0.1f, room.BoundsIn(room).Width / (Plan + size.Value.Height * s_sin)));
        var lean = Memo(() => Hangs.Value ? Math.Clamp(Heel.Value, -MostLean, MostLean) : 0);
        return Div().Card().Children(
            Recipes.Head("Stove", Recipes.OnOff(Hangs, "Hang free")),
            room.H(() => (size.Value.Height + Plan * s_sin) * scale.Value).Child(
                Div().Absolute().Bind(() => (room.BoundsIn(room).Width - Plan, (size.Value.Height + Plan * s_sin) * scale.Value - size.Value.Height), static (n, spare) => n.Left(spare.Item1 / 2).Top(spare.Item2 / 2))
                    .Transform(() => Transform.Scale(scale.Value))
                    .Child(plan.Transform(() => Transform.Rotate(lean.Value)).Transition(StyleProps.Transform, 900, Easing.EaseInOut))));
    }

    static Node RingOn(Ring ring) => Div().FlexCol().ItemsCenter().W(Length.Percent(0.5f)).MinW(0).Children(
        Div().FlexRow().ItemsCenter().JustifyCenter().Size(84).Rounded(42).Border(9)
            .BorderColor(() => Mix(Treatments.Tokens.Cold, Treatments.Tokens.Hot, (float)ring.Heat.Value / 9))
            .Child(Text(t => _ = ring.Heat.Value == 0 ? t.Append("Off") : t.Append(ring.Heat.Value, "0")).SemiBold().TabularNums().FixedTextSize().TextSize(() => MathF.Min(30, Preferences.TextSizeOf(22))).AccessibilityHidden()),
        Div().WFull().Child(Recipes.Heat(ring)),
        Text(ring.Name).FixedTextSize().TextSize(static () => MathF.Min(30, Preferences.TextSizeOf(Treatments.Tokens.Body))).TextCenter().AccessibilityHidden());

    static Rgba Mix(Rgba a, Rgba b, float part) => new(a.R + (b.R - a.R) * part, a.G + (b.G - a.G) * part, a.B + (b.B - a.B) * part, 1);

    Node Timers() => Div().Card().Children(
        Text("On the boil").SemiBold().Heading(2).Sized(static t => t.Title),
        Strip = Div().FlexRow().ItemsStretch().OverflowXScroll().DragScroll().Role(Role.Group).Label("Timers").Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2).Pb(unit)).Children(
            [.. Stores.Boils.Select(static b => Div().FlexCol().ItemsStart().JustifyBetween().FlexNone().MinW(148).Border(2).BorderColor(static t => t.Border)
                .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit * 3).Gap(t.Unit * 2).Rounded(t.RadiusLg))
                .Children(
                    Text(b.Name).NoWrap(),
                    Text(t => _ = b.Left.Value == 0 ? t.Append("Done") : t.Append(b.Left.Value / 60).Append(":").Append(b.Left.Value % 60, "00")).SemiBold().TabularNums().NoWrap().Sized(static t => t.Title)
                        .TextColor(() => b.Left.Value == 0 ? Themes.Current.Danger : Themes.Current.Text),
                    Div().ButtonLook().Role(Role.Button).Focusable().Label(() => Does(b)).OnClick(_ => b.Press())
                        .Child(Text(() => b.Left.Value == 0 ? "Again" : b.Runs.Value ? "Hold" : "Start").NoWrap())))]));

    static string Does(Boil b) => (b.Left.Value == 0 ? "Again, " : b.Runs.Value ? "Hold, " : "Start, ") + b.Name;

    Node Provisions() => Div().Card().FlexBasis(320).FlexGrow(1).Children(
        Recipes.Head("Store", Text(t => t.Append(Stores.Provisions.Count(static p => p.Wanted.Value)).Append(" to buy")).Soft().TabularNums()),
        Div().FlexCol().Role(Role.List).Label("Store").Children([.. Stores.Provisions.Select(static p =>
            Recipes.Swipes(
                Div().FlexRow().FlexWrap().ItemsCenter().JustifyBetween().BorderT(1).BorderColor(static t => t.Border).Set(static t => t.Unit, static (n, unit) => n.Py(unit * 2).GapX(unit * 3).GapY(unit)).Children(
                    Div().FlexCol().Bind(static () => Preferences.TextScale, static (n, larger) => n.FlexBasis(90 * larger)).FlexGrow(1).MinW(0).Children(
                        Text(p.Name).SemiBold(),
                        Text(t => _ = p.Left.Value == 0 ? t.Append("None left") : t.Append(p.Left.Value).Append(p.Unit.Length > 0 ? " " : "").Append(p.Unit)).Soft().TabularNums()),
                    Div().FlexRow().FlexNone().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                        Div().ButtonLook().Role(Role.Button).Focusable().Label("Use one, " + p.Name).Disabled(() => p.Left.Value == 0).OnClick(_ => p.Use()).Child(Text("−").SemiBold().AccessibilityHidden()),
                        new Toggle(p.Wanted).Root(Div().ButtonLook().Label("Buy, " + p.Name)).Child(Text("Buy").AccessibilityHidden()))),
                ("Use one", p.Use),
                ("Buy", () => p.Wanted.Value = !p.Wanted.Peek()))
            .Role(Role.ListItem))]));

    /// <summary>What is being made, always in view at the foot. Pull it up, or press it, for the recipe.</summary>
    Node Bar() => Recipe.SwipeArea(Div().SafeArea(SafeAreaEdges.Bottom | SafeAreaEdges.Horizontal).FlexRow().FlexWrap().ItemsCenter().JustifyBetween().FlexNone().BorderT(2).Bg(static t => t.Surface).BorderColor(static t => t.BorderStrong)
            .Set(static t => t.Unit, static (n, unit) => n.Px(unit * 5).Py(unit * 2).GapX(unit * 4).GapY(unit)))
        .Children(
            Div().FlexCol().Bind(static () => Preferences.TextScale, static (n, larger) => n.FlexBasis(120 * larger)).FlexGrow(1).MinW(0).Children(
                Text(Stores.Dish).SemiBold(),
                Text(t => t.Append(Stores.Steps.Count(static s => s.Done.Value)).Append(" of ").Append(Stores.Steps.Count).Append(" steps done")).Soft().TabularNums()),
            Recipe.Trigger(Div().ButtonLook()).Child(Text("Recipe")),
            Recipe.Portal(Drawer));

    Node Drawer() => Div().Children(
        Recipe.Backdrop(Div().Bg(static t => t.Overlay).Opacity(() => Recipe.Progress)),
        Recipe.Popup(Div().Fixed().Left(0).Right(0).Bottom(0).H(Length.Percent(0.94f)).FlexCol().ShadowLg().Bg(static t => t.SurfaceRaised)
            .Bind(static () => (Treatments.Tokens.Slide, Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.Transition(StyleProps.Transform, t.Slide, Easing.EaseOut).Pt(t.Unit * 2).Gap(t.Unit * 2).Rounded(new Corners(t.RadiusLg, t.RadiusLg, 0, 0)))
            .Children(
                Div().W(48).H(5).Rounded(3).SelfCenter().FlexNone().Bg(static t => t.BorderStrong),
                Div().FlexRow().FlexWrap().ItemsCenter().JustifyBetween().FlexNone().Set(static t => t.Unit, static (n, unit) => n.Px(unit * 5).GapX(unit * 4).GapY(unit)).Children(
                    Recipe.Title(Text(Stores.Dish).SemiBold().Sized(static t => t.Title)),
                    Recipe.Close(Div().ButtonLook()).Child(Text("Close"))),
                Steps = Div().FlexCol().Flex1().MinH(0).OverflowYScroll().DragScroll().Set(static t => t.Unit, static (n, unit) => n.Px(unit * 5).Pb(unit * 6)).Children([.. Stores.Steps.Select(static step =>
                {
                    var box = new Checkbox(step.Done);
                    return Div().FlexRow().ItemsCenter().FlexNone().BorderT(1).BorderColor(static t => t.Border).Set(static t => (t.Unit, t.Control), static (n, t) => n.Py(t.Unit * 2).Gap(t.Unit * 3).MinH(t.Control)).Children(
                        box.Indicator(
                            box.Root(Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().Size(34).Border(2).BorderColor(static t => t.BorderStrong).Cursor(CursorStyle.Pointer)
                                .Bind(static () => Themes.Current.RadiusSm, static (n, r) => n.Rounded(r))
                                .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))),
                            static () => Text("✓").FixedTextSize().SemiBold().TextColor(static t => t.TextOnAccent).AccessibilityHidden()),
                        box.Label(Text(step.Words).Flex1().MinW(0)).TextColor(() => step.Done.Value ? Themes.Current.TextMuted : Themes.Current.Text));
                })]))));
}
