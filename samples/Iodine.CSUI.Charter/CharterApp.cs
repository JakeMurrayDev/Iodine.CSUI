using System.Collections.Immutable;
using System.Globalization;

using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Charter;

/// <summary>
/// A booking for a boat: one long form in five sections that open and close, with fields that hang on others, a crew
/// that grows and shrinks, a list of what is left to put right, and a draft kept as it is filled in.
/// </summary>
public sealed class CharterApp
{
    /// <summary>How wide the window must be for the sections' list to stand beside the form.</summary>
    public const float SideFrom = 840;

    /// <summary>How long after the last change a draft is kept.</summary>
    public static readonly TimeSpan KeepAfter = TimeSpan.FromMilliseconds(400);

    static readonly CultureInfo Euro = CultureInfo.InvariantCulture;

    readonly IShelf? _shelf;
    readonly Func<DateOnly> _today;
    readonly Func<Draft, CancellationToken, ValueTask<Reply>> _office;
    readonly List<Chapter> _sections = [];
    readonly Accordion<string> _accordion;
    readonly Signal<string> _kept = Signal("");
    string? _written;
    TimerHandle _keep;
    Node _page;

    sealed record Chapter(string Name, FormGroup Group, Node Node, Node Header);

    /// <summary>Make the app.</summary>
    /// <param name="shelf">Where the draft is kept, or <see langword="null"/> to keep none.</param>
    /// <param name="today">Says what day it is, or <see langword="null"/> to ask the clock.</param>
    /// <param name="office">Answers a booking that is sent, or <see langword="null"/> for one that takes a moment, and refuses the Kittiwake in August.</param>
    public CharterApp(IShelf? shelf = null, Func<DateOnly>? today = null, Func<Draft, CancellationToken, ValueTask<Reply>>? office = null)
    {
        _shelf = shelf;
        _today = today ?? (static () => DateOnly.FromDateTime(DateTime.Today));
        _office = office ?? Ask;
        Open = Signal(ImmutableArray.Create("Voyage"));
        _accordion = new Accordion<string>(Open) { Multiple = true, KeepMounted = true };
        if (Draft.Read(shelf?.Take()) is { } draft)
        {
            Answers.Read(draft);
            _written = draft.Write();
            _kept.Value = "We kept what you filled in last time.";
        }
    }

    /// <summary>The look.</summary>
    public Signal<Theme> Treatment { get; } = Signal(Treatments.Chart);

    /// <summary>What has been filled in.</summary>
    public Answers Answers { get; } = new();

    /// <summary>The sections that are open, by name.</summary>
    public Signal<ImmutableArray<string>> Open { get; }

    /// <summary>The number of the booking that was sent, or an empty string before one is.</summary>
    public Signal<string> Booked { get; } = Signal("");

    /// <summary>The form.</summary>
    public Form Form { get; private set; } = null!;

    /// <summary>What scrolls.</summary>
    public Node Page => _page;

    static async ValueTask<Reply> Ask(Draft draft, CancellationToken cancellation)
    {
        await Task.Delay(600, cancellation);
        return draft is { Boat: "Kittiwake", Month: "8" or "08" }
            ? new Reply("", "boat", "The Kittiwake is taken all August")
            : new Reply($"CH-{1000 + (draft.Name.Length * 137 + draft.Boat.Length * 31) % 9000}");
    }

    /// <summary>Keeps the draft now, if it changed since it was kept last.</summary>
    public void Keep()
    {
        _keep.Cancel();
        string now = Untrack(Answers.Write).Write();
        if (_shelf is null || Booked.Peek().Length > 0 || now == (_written ?? new Draft().Write()))
        {
            return;
        }

        _shelf.Put(_written = now);
        _kept.Value = "Kept";
    }

    void Show(string section)
    {
        if (!Open.Peek().Contains(section))
        {
            Open.Value = Open.Peek().Add(section);
        }
    }

    void Forget()
    {
        _keep.Cancel();
        _written = null;
        _shelf?.Put(null);
        _kept.Value = "";
        Answers.Read(new Draft());
        Open.Value = ["Voyage"];
        Booked.Value = "";
    }

    async ValueTask Send(CancellationToken cancellation)
    {
        var reply = await _office(Untrack(Answers.Write), cancellation);
        if (reply.Wrong.Length > 0)
        {
            var said = new FormValidationResult();
            if (reply.Field.Length > 0)
            {
                said.Add(reply.Field, reply.Wrong);
            }
            else
            {
                said.AddFormMessage(reply.Wrong);
            }

            Form.Report(said);
            return;
        }

        _keep.Cancel();
        _shelf?.Put(null);
        _written = null;
        Booked.Value = reply.Number;
    }

    /// <summary>Build the window's content.</summary>
    public Node Build() => ProvideTheme(() => Treatment.Value, Window);

    Node Window() => Div().SizeFull().FlexCol().Bg(static t => t.Background)
        .TextAlign(ReadingDirection.Value == TextDirection.RightToLeft ? TextAlign.Right : TextAlign.Left)
        .Set(static t => t.Body, static (n, size) => n.TextSize(size))
        .Show(() => Booked.Value.Length == 0, Booking, Thanks);

    Node Thanks()
    {
        var title = Text(() => "Booked: " + Booked.Value).SemiBold().Heading(1).Focusable().Set(static t => t.Title, static (n, size) => n.TextSize(size));
        title.Focus();
        return Div().FlexCol().ItemsStart().Set(static t => t.Unit, static (n, unit) => n.P(unit * 10).Gap(unit * 4)).Children(
            title,
            Text(() => $"The {Answers.Picked(Answers.Boat)} is yours. A copy went to {Answers.Email.Value}."),
            new Button().Root(Div().ButtonLook().Child(Text("Book another"))).OnClick(_ => Form.Reset()));
    }

    Node Booking()
    {
        _sections.Clear();
        Form = new Form { OnSubmit = Send, OnReset = Forget };
        var latest = Memo(() => Answers.Write().Write());
        Effect(() =>
        {
            _ = latest.Value;
            _keep.Cancel();
            _keep = After(KeepAfter, Keep);
        });
        OnCleanup(Keep);

        return Form.Root(Div().SizeFull().Label("Charter a boat"), () =>
        {
            var frame = Div().SizeFull();
            var beside = Memo(() => frame.BoundsIn().Width >= SideFrom * MathF.Min(Preferences.TextScale, 1.4f));
            var page = Sheet();
            return frame
                .Bind(() => (Beside: beside.Value, Larger: MathF.Min(Preferences.TextScale, 1.4f)), static (n, t) => _ = t.Beside
                    ? n.GridCols(GridTrack.Px(290 * t.Larger), GridTrack.Fr()).GridRows(GridTrack.Fr())
                    : n.GridCols(GridTrack.Fr()).GridRows(GridTrack.Auto, GridTrack.Fr()))
                .Children(Side(beside), page);
        });
    }

    /// <summary>What stays in view while the form scrolls: the sections, and what is left to put right.</summary>
    Node Side(Memo<bool> beside) => Div().FlexCol().MinW(0).MinH(0).OverflowYScroll().Bg(static t => t.Surface).BorderColor(static t => t.Border)
        .Bind(() => (beside.Value, Treatments.Tokens.Unit), static (n, t) => n.P(t.Unit * (t.Item1 ? 5 : 3)).Gap(t.Unit * (t.Item1 ? 4 : 2)).BorderE(t.Item1 ? 1 : 0).BorderB(t.Item1 ? 0 : 1))
        .Children(
            Div().FlexRow().ItemsCenter().FlexNone().Gap(8).Children(
                Text("Charter a boat").SemiBold().Heading(1).Flex1().Set(static t => t.Title, static (n, size) => n.TextSize(size)),
                new Button().Root(Div().ButtonLook().Label(() => Treatment.Value.IsDark ? "Use the day look" : "Use the night look").Child(Text(() => Treatment.Value.IsDark ? "☾" : "☀")))
                    .OnClick(_ => Treatment.Value = Treatment.Peek() == Treatments.Chart ? Treatments.Watch : Treatments.Chart)),
            Div().FlexCol().FlexNone().Role(Role.Navigation).Label("Sections").Hidden(() => !beside.Value)
                .Children([.. _sections.Select(Entry)]),
            Form.ErrorSummary(Div().FlexCol().MinH(0).Border(2).BorderColor(static t => t.Danger).Bg(static t => t.Background)
                .Set(static t => t.Unit, static (n, unit) => n.P(unit * 2.5f).Gap(unit * 1.5f))
                .Bind(() => (Beside: beside.Value, Larger: Preferences.TextScale), static (n, t) => _ = t.Beside ? n.FlexShrink(0).MaxH(Length.Auto) : n.FlexShrink().MaxH(120 * t.Larger))).Children(
                Form.ErrorSummaryTitle(Text(() => Left(Form.Errors.Length)).SemiBold().FlexNone()),
                Div().FlexCol().ItemsStart().MinH(0).OverflowYScroll().Set(static t => t.Unit, static (n, unit) => n.Gap(unit))
                    .For(() => Form.Errors, error => error.Field is null ? Recipes.Problem(error.Text) : Form.ErrorLink(Recipes.Problem(error.Text).Underline().Cursor(CursorStyle.Pointer), error))),
            Div().Flex1().Hidden(() => !beside.Value),
            Text(() => _kept.Value).Soft().Role(Role.Status).Live().FlexNone().Hidden(() => _kept.Value.Length == 0));

    static string Left(int errors) => errors == 1 ? "1 thing to put right" : $"{errors} things to put right";

    Node Entry(Chapter section) => new Button().Root(Div().FlexRow().FlexWrap().ItemsCenter().Cursor(CursorStyle.Pointer)
        .Hover(static s => s.Bg(static t => t.Selection))
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusSm), static (n, t) => n.MinH(t.Control - 6).Px(t.Unit * 2).GapX(t.Unit * 2).Rounded(t.RadiusSm))
        .Children(
            Text(section.Name).FlexGrow(1),
            Text(() => section.Group.Errors.Length is var n and > 0 ? Left(n) : "").Soft().TextColor(static t => t.Danger).Hidden(() => !section.Group.IsInvalid)))
        .OnClick(_ =>
        {
            Show(section.Name);
            section.Header.Focus();
            section.Node.ScrollIntoView(ScrollAlign.Start);
        });

    Node Sheet()
    {
        var content = Recipes.Stack(3,
            Section("Voyage", VoyageSays, VoyageFields),
            Section("Skipper", () => Answers.Skippers.Value ? Answers.Picked(Answers.Certificate) : "One of ours", SkipperFields),
            Section("Crew", () => Answers.Crew.Value.Count switch { 0 => "Nobody else", 1 => "1 more", var n => n + " more" }, CrewFields),
            Section("Extras", () => string.Join(", ", Answers.Extras.Value), ExtrasFields),
            Section("You", () => Answers.Name.Value, YouFields),
            End());
        return _page = Div().FlexCol().MinW(0).MinH(0).OverflowYScroll()
            .Set(static t => t.Unit, static (n, unit) => n.P(unit * 5))
            .Child(content.WFull().MaxW(680));
    }

    string VoyageSays()
    {
        if (Answers.Chosen is not { } boat)
        {
            return "";
        }

        string days = $"{boat.Name}, {Answers.Days.Value ?? 0:0} days";
        return Answers.Leaves is { } day ? days + " from " + day.ToString("d MMMM yyyy", Euro) : days;
    }

    Node Section(string name, Func<string> says, Func<Node> fields)
    {
        var item = _accordion.Item(name);
        var group = new FormGroup { Reveal = () => Show(name) };
        var header = item.Trigger(Div().FlexRow().FlexWrap().ItemsCenter().Cursor(CursorStyle.Pointer)
            .Hover(static s => s.Bg(static t => t.Selection))
            .Bind(static () => (Treatments.Tokens.Unit, Treatments.Tokens.Control, Themes.Current.RadiusLg),
                static (n, t) => n.Px(t.Unit * 4).MinH(t.Control + 12).GapX(t.Unit * 3).Rounded(t.RadiusLg - 1))
            .Children(
                group.Legend(Text(name).SemiBold().FlexNone().Set(static t => t.Section, static (n, size) => n.TextSize(size))),
                Text(says).Soft().LineClamp(1).Flex1().MinW(0).Hidden(() => item.Open),
                Div().Flex1().Hidden(() => !item.Open),
                Text(() => Left(group.Errors.Length)).Soft().SemiBold().TextColor(static t => t.Danger).Hidden(() => !group.IsInvalid),
                Text(() => item.Open ? "−" : "+").AccessibilityHidden().FlexNone().Set(static t => t.Section, static (n, size) => n.TextSize(size))));
        var node = group.Root(
            Div().FlexCol().FlexNone().MinW(0).Border().Bg(static t => t.Surface).BorderColor(static t => t.Border)
                .Bind(static () => Themes.Current.RadiusLg, static (n, radius) => n.Rounded(radius)),
            () => Div().FlexCol().MinW(0).Children(
                item.Header(Div().FlexCol().Child(header), 2),
                item.Panel(Div().FlexCol().MinW(0), () => Div().FlexCol().FlexNone().MinW(0).OverflowHidden()
                    .When(NodeStates.Starting, static s => s.H(0)).When(NodeStates.Ending, static s => s.H(0))
                    .Set(static t => t.Slide, static (n, slide) => n.Transition(StyleProps.Height, slide))
                    .Child(Div().FlexCol().FlexNone().MinW(0)
                        .Set(static t => t.Unit, static (n, unit) => n.Ps(unit * 1.5f).Pe(unit * 4).Pt(unit).Pb(unit * 5).Gap(unit * 5))
                        .Child(fields())))));
        _sections.Add(new Chapter(name, group, node, header));
        return node;
    }

    Node VoyageFields()
    {
        var kinds = new RadioGroup<Voyage>(Answers.Voyage);
        var boat = new Select<string>(Names(static () => [.. Catalogue.Boats.Select(static b => b.Name)]), Answers.Boat);
        var boatField = new FormField("boat")
        {
            Required = true,
            Validate = () => Answers.Chosen is not { } chosen ? "Choose a boat"
                : Aboard() > chosen.Berths ? $"The {chosen.Name} sleeps {chosen.Berths}, and you are {Aboard()}" : null,
        };
        var start = new FormField("start") { Required = true, Validate = StartIsWrong };
        var days = new NumberField(Answers.Days) { Min = 1, Max = 60 };
        var daysField = new FormField("days")
        {
            Required = true,
            Validate = () => Answers.Days.Value switch
            {
                null => "Enter how many days you are away",
                < 5 when Answers.Voyage.Value == Voyage.Expedition => "An expedition is 5 days or more",
                _ => null,
            },
        };
        var kindField = new FormField("voyage");
        return Recipes.Stack(5,
            Recipes.Line(kindField, "What kind of voyage?", kindField.Control(kinds.Root(Div().FlexRow().FlexWrap().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2))).Children(
                Recipes.Choice(kinds, Voyage.Harbour, "Harbour", "Out by day, back by night"),
                Recipes.Choice(kinds, Voyage.Passage, "Passage", "From one harbour to another"),
                Recipes.Choice(kinds, Voyage.Expedition, "Expedition", "Out of sight of land")), () => Answers.Voyage.Value)),
            Recipes.Line(boatField, "Boat", boatField.Control(boat.Pick("Choose a boat"), () => Answers.Picked(Answers.Boat))),
            boat.Lines([.. Catalogue.Boats.Select(static b => b.Name)], static name => Catalogue.Boats.First(b => b.Name == name).Says),
            Recipes.Line(start, "First day", start.Control(Div().FlexRow().FlexWrap().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                Part("Day", Answers.Day, 2, 64), Part("Month", Answers.Month, 2, 64), Part("Year", Answers.Year, 4, 88)),
                () => (Answers.Day.Value, Answers.Month.Value, Answers.Year.Value)), $"For example, {_today().AddDays(30).ToString("d M yyyy", Euro)}"),
            Recipes.Line(daysField, "Days away", days.Root(Div().FlexRow().FlexWrap().ItemsCenter().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 1.5f))).Children(
                days.Decrement(Div().ButtonLook().Label("One day less").Child(Text("−"))),
                daysField.Control(days.Input(TextField().FieldLook().W(static () => 76 * Preferences.TextScale)), () => Answers.Days.Value),
                days.Increment(Div().ButtonLook().Label("One day more").Child(Text("+"))))),
            Harbour("from", "Leaves from", Answers.From, static () => null))
            .Show(() => Answers.Voyage.Value != Voyage.Harbour, () => Harbour("to", "Ends in", Answers.To,
                () => Answers.Picked(Answers.To) == Answers.Picked(Answers.From) ? "A passage ends in another harbour than it leaves from" : null));

        static Node Part(string name, Signal<string> value, int letters, float width) => Div().FlexCol().FlexNone()
            .Set(static t => t.Unit, static (n, unit) => n.Gap(unit / 2)).Children(
                Text(name).Soft().AccessibilityHidden(),
                TextField(value).MaxLength(letters).FieldLook().W(() => width * Preferences.TextScale).Label(name));
    }

    int Aboard() => 1 + Answers.Crew.Value.Count + (Answers.Skippers.Value ? 0 : 1);

    string? StartIsWrong()
    {
        string day = Answers.Day.Value, month = Answers.Month.Value, year = Answers.Year.Value;
        if (day.Length + month.Length + year.Length == 0)
        {
            return "Enter your first day";
        }

        if (day.Length == 0 || month.Length == 0 || year.Length == 0)
        {
            return $"Your first day needs a {(day.Length == 0 ? "day" : month.Length == 0 ? "month" : "year")}";
        }

        return Answers.Leaves is not { } leaves ? "Your first day must be a real date"
            : leaves < _today().AddDays(7) ? "Your first day must be a week from now, or later"
            : null;
    }

    static ListCollection<string, string> Names(Func<IReadOnlyList<string>> lines) => new(lines, static s => s, static s => s);

    Node Harbour(string name, string label, SelectionModel<string> chosen, Func<string?> wrong)
    {
        var field = new FormField(name) { Required = true, Validate = () => Answers.Picked(chosen).Length == 0 ? $"Choose the harbour it {label.ToLowerInvariant()}" : wrong() };
        var box = new Combobox<string>(Names(static () => Catalogue.Harbours), chosen) { AutoHighlight = true };
        return Div().FlexCol().FlexNone().Children(
            Recipes.Line(field, label, field.Control(box.Input(TextField(placeholder: "Type to search").FieldLook()).MaxW(320), () => Answers.Picked(chosen))),
            box.Popover(() => Div().W(280).PopupLook().Children(
                box.Empty(Text("No harbour has that name").Soft().P(8)),
                box.List(Div().FlexCol().OverflowYScroll()).MaxH(() => Recipes.Room(box.Placement)).Children(
                    [.. Catalogue.Harbours.Select(h => box.Item(Div().LineLook().Child(Text(h)), h))])),
                new PositionerOptions { Align = Alignment.Start, SideOffset = 4 }));
    }

    Node SkipperFields()
    {
        var who = new RadioGroup<bool>(Answers.Skippers);
        var whoField = new FormField("skipper");
        return Recipes.Stack(5,
            Recipes.Line(whoField, "Who skippers?", whoField.Control(who.Root(Div().FlexRow().FlexWrap().Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2))).Children(
                Recipes.Choice(who, true, "I do", "You hold a certificate"),
                Recipes.Choice(who, false, "One of yours", "€180 a day, and a berth")), () => Answers.Skippers.Value)))
            .Show(() => Answers.Skippers.Value, () =>
            {
                var field = new FormField("certificate")
                {
                    Required = true,
                    Validate = () => Answers.Picked(Answers.Certificate) is var held && held.Length == 0 ? "Choose your certificate"
                        : Answers.Voyage.Value == Voyage.Expedition && !held.StartsWith("Yachtmaster", StringComparison.Ordinal) ? "An expedition needs a Yachtmaster" : null,
                };
                var number = new FormField("number")
                {
                    Required = true,
                    Validate = () => Answers.Number.Value.Trim() is { Length: 0 } ? "Enter your certificate's number"
                        : Answers.Number.Value.Trim() is { Length: 8 } n && n.All(char.IsAsciiLetterOrDigit) ? null : "A certificate's number is 8 letters and digits",
                };
                var list = new Select<string>(Names(static () => Catalogue.Certificates), Answers.Certificate);
                return Recipes.Stack(5,
                    Recipes.Line(field, "Certificate", field.Control(list.Pick("Choose a certificate"), () => Answers.Picked(Answers.Certificate))),
                    list.Lines(Catalogue.Certificates),
                    Recipes.Line(number, "Certificate number", number.Control(TextField(Answers.Number).FieldLook().MaxW(220), () => Answers.Number.Value), "8 letters and digits, on the front of the card"));
            });
    }

    Node CrewFields()
    {
        Node add = default;
        bool fresh = false;
        var rows = Div().FlexCol().FlexNone().MinW(0).Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 4)).For(() => Answers.Crew.Value, sailor =>
        {
            var person = new FormGroup();
            var field = new FormField($"crew.{sailor.Id}") { Required = true, Validate = () => sailor.Name.Value.Trim().Length == 0 ? $"Enter the name of crew member {Place()}" : null };
            var name = field.Control(TextField(sailor.Name).FieldLook().Flex1(), () => sailor.Name.Value);
            if (fresh)
            {
                name.Focus();
                fresh = false;
            }

            return person.Root(Div().FlexCol().FlexNone().MinW(0), () => Div().FlexCol().MinW(0).Children(
                person.Legend(Text(() => $"Crew member {Place()}").Soft()),
                Recipes.Line(field, "Name", Div().FlexRow().MinW(0).Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2)).Children(
                    name,
                    new Button().Root(Div().ButtonLook().Label(() => $"Remove crew member {Place()}").Child(Text("Remove"))).OnClick(_ => Remove(sailor)))),
                Div().Set(static t => t.Unit, static (n, unit) => n.Ps(unit * 3.25f)).Child(Recipes.Check(new Checkbox(sailor.Swims), "Can swim"))));

            int Place() => Math.Max(0, Array.IndexOf([.. Answers.Crew.Value], sailor)) + 1;
        });
        add = new Button().Root(Div().ButtonLook().SelfStart().Child(Text("Add someone"))).OnClick(_ =>
        {
            fresh = true;
            Answers.Add();
        });
        return Recipes.Stack(4,
            Text("Everyone who sleeps aboard, besides you.").Soft().Set(static t => t.Unit, static (n, unit) => n.Ps(unit * 3.25f)),
            rows,
            Div().FlexRow().Set(static t => t.Unit, static (n, unit) => n.Ps(unit * 3.25f)).Child(add));

        void Remove(Sailor sailor)
        {
            var crew = Answers.Crew.Peek();
            int at = Array.IndexOf([.. crew], sailor);
            Answers.Crew.Value = [.. crew.Where(s => s != sailor)];
            if (crew.Count == 1 || Form.FieldNamed($"crew.{crew[at == crew.Count - 1 ? at - 1 : at + 1].Id}")?.Focus() != true)
            {
                add.Focus();
            }
        }
    }

    Node ExtrasFields()
    {
        var boxes = new CheckboxGroup<string>(Answers.Extras);
        var field = new FormField("extras")
        {
            Validate = () => Answers.Voyage.Value == Voyage.Expedition && Catalogue.Extras.FirstOrDefault(e => e.Offshore && !Answers.Extras.Value.Contains(e.Name)) is { } missing
                ? $"An expedition takes a {missing.Name.ToLowerInvariant()}" : null,
        };
        return Recipes.Line(field, "What will you take along?", field.Control(boxes.Root(Div().FlexCol()).Children(
            [.. Catalogue.Extras.Select(e => Recipes.Check(boxes.Checkbox(e.Name), $"{e.Name}, €{e.Price}"))]), () => string.Join("|", Answers.Extras.Value)));
    }

    Node YouFields()
    {
        var name = new FormField("name") { Required = true, Validate = () => Answers.Name.Value.Trim().Length == 0 ? "Enter your name" : null };
        var email = new FormField("email")
        {
            Required = true,
            Validate = () => Answers.Email.Value.Trim() is { Length: 0 } ? "Enter your email address"
                : Answers.Email.Value.Trim().Split('@') is [{ Length: > 0 }, var host] && host.Contains('.') && !host.StartsWith('.') && !host.EndsWith('.') ? null : "An email address looks like name@example.org",
        };
        var notes = new FormField("notes");
        var agrees = new FormField("agrees") { Required = true, Validate = () => Answers.Agrees.Value ? null : "Agree to the terms to book" };
        return Recipes.Stack(5,
            Recipes.Line(name, "Your name", name.Control(TextField(Answers.Name).FieldLook().MaxW(360), () => Answers.Name.Value)),
            Recipes.Line(email, "Email address", email.Control(TextField(Answers.Email).FieldLook().MaxW(360), () => Answers.Email.Value), "We only use it for this booking"),
            Recipes.Line(notes, "Anything else?", notes.Control(TextArea(Answers.Notes, rows: 3).FieldLook(), () => Answers.Notes.Value), "Allergies, birthdays, a favourite bay"),
            Recipes.Line(agrees, new Checkbox(Answers.Agrees), "I pay for what I break, and come back with a full tank", () => Answers.Agrees.Value));
    }

    Node End() => Div().FlexRow().FlexWrap().ItemsCenter().FlexNone().MinW(0).Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 3).Py(unit * 2)).Children(
        Text(() => Answers.Price is { } price ? "€" + price.ToString("N0", Euro) : "Choose a boat to see the price").SemiBold().Flex1().MinW(120).Role(Role.Status)
            .Set(static t => t.Section, static (n, size) => n.TextSize(size)),
        new Button().Root(Div().ButtonLook().Child(Text("Start over"))).OnClick(_ => Form.Reset()),
        Form.SubmitButton(Div().MainButtonLook().Child(Text(() => Form.IsSubmitting ? "Sending" : "Book"))));
}
