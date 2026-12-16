using System.Collections.Immutable;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Charter;

/// <summary>One of the crew, as the form holds them.</summary>
/// <param name="id">A number no other has, so their row stays theirs as others come and go.</param>
/// <param name="name">Their name.</param>
/// <param name="swims">Whether they can swim.</param>
public sealed class Sailor(int id, string name = "", bool swims = true)
{
    /// <summary>The number.</summary>
    public int Id { get; } = id;

    /// <summary>Their name.</summary>
    public Signal<string> Name { get; } = Signal(name);

    /// <summary>Whether they can swim.</summary>
    public Signal<bool> Swims { get; } = Signal(swims);
}

/// <summary>What has been filled in so far, each answer a signal of its own.</summary>
public sealed class Answers
{
    int _sailors;

    /// <summary>The kind of voyage.</summary>
    public Signal<Voyage> Voyage { get; } = Signal(Charter.Voyage.Harbour);

    /// <summary>The boat.</summary>
    public SelectionModel<string> Boat { get; } = new(SelectionMode.Single);

    /// <summary>The day, as typed.</summary>
    public Signal<string> Day { get; } = Signal("");

    /// <summary>The month, as typed.</summary>
    public Signal<string> Month { get; } = Signal("");

    /// <summary>The year, as typed.</summary>
    public Signal<string> Year { get; } = Signal("");

    /// <summary>How many days.</summary>
    public Signal<double?> Days { get; } = Signal<double?>(7);

    /// <summary>The harbour it leaves from.</summary>
    public SelectionModel<string> From { get; } = new(SelectionMode.Single);

    /// <summary>The harbour it ends in.</summary>
    public SelectionModel<string> To { get; } = new(SelectionMode.Single);

    /// <summary>Whether the person booking skippers.</summary>
    public Signal<bool> Skippers { get; } = Signal(true);

    /// <summary>The skipper's certificate.</summary>
    public SelectionModel<string> Certificate { get; } = new(SelectionMode.Single);

    /// <summary>The certificate's number.</summary>
    public Signal<string> Number { get; } = Signal("");

    /// <summary>Who else comes.</summary>
    public Signal<IReadOnlyList<Sailor>> Crew { get; } = Signal<IReadOnlyList<Sailor>>([]);

    /// <summary>What they take along.</summary>
    public Signal<ImmutableArray<string>> Extras { get; } = Signal(ImmutableArray<string>.Empty);

    /// <summary>The name of the person booking.</summary>
    public Signal<string> Name { get; } = Signal("");

    /// <summary>Their email address.</summary>
    public Signal<string> Email { get; } = Signal("");

    /// <summary>What else they have to say.</summary>
    public Signal<string> Notes { get; } = Signal("");

    /// <summary>Whether they agree to the terms.</summary>
    public Signal<bool> Agrees { get; } = Signal(false);

    /// <summary>The boat picked, or <see langword="null"/>.</summary>
    public Boat? Chosen => Picked(Boat) is { Length: > 0 } name ? Catalogue.Boats.FirstOrDefault(b => b.Name == name) : null;

    /// <summary>The day it leaves, once the three parts make one.</summary>
    public DateOnly? Leaves => int.TryParse(Day.Value, out int d) && int.TryParse(Month.Value, out int m) && int.TryParse(Year.Value, out int y)
        && y is > 0 and < 10_000 && m is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, m) ? new DateOnly(y, m, d) : null;

    /// <summary>What it all costs, in euros, or <see langword="null"/> before a boat is picked.</summary>
    public int? Price
    {
        get
        {
            if (Chosen is not { } boat)
            {
                return null;
            }

            int days = (int)(Days.Value ?? 0);
            var extras = Extras.Value;
            return boat.Day * days + (Skippers.Value ? 0 : 180 * days) + Catalogue.Extras.Where(e => extras.Contains(e.Name)).Sum(static e => e.Price);
        }
    }

    /// <summary>The key a model holds, or an empty string.</summary>
    public static string Picked(SelectionModel<string> model) => model.TryGetFirst(out string key) ? key : "";

    /// <summary>Adds someone to the crew.</summary>
    public Sailor Add(string name = "", bool swims = true)
    {
        var sailor = new Sailor(++_sailors, name, swims);
        Crew.Value = [.. Crew.Peek(), sailor];
        return sailor;
    }

    /// <summary>What is filled in, to keep.</summary>
    public Draft Write() => new()
    {
        Voyage = Voyage.Value,
        Boat = Picked(Boat),
        Day = Day.Value,
        Month = Month.Value,
        Year = Year.Value,
        Days = Days.Value,
        From = Picked(From),
        To = Picked(To),
        Skippers = Skippers.Value,
        Certificate = Picked(Certificate),
        Number = Number.Value,
        Crew = [.. Crew.Value.Select(static s => new Hand(s.Name.Value, s.Swims.Value))],
        Extras = Extras.Value,
        Name = Name.Value,
        Email = Email.Value,
        Notes = Notes.Value,
        Agrees = Agrees.Value,
    };

    /// <summary>Fills in what a draft holds.</summary>
    public void Read(Draft draft) => Batch(() =>
    {
        Voyage.Value = draft.Voyage;
        Pick(Boat, draft.Boat);
        Day.Value = draft.Day;
        Month.Value = draft.Month;
        Year.Value = draft.Year;
        Days.Value = draft.Days;
        Pick(From, draft.From);
        Pick(To, draft.To);
        Skippers.Value = draft.Skippers;
        Pick(Certificate, draft.Certificate);
        Number.Value = draft.Number;
        Crew.Value = [];
        foreach (var hand in draft.Crew)
        {
            Add(hand.Name, hand.Swims);
        }

        Extras.Value = draft.Extras;
        Name.Value = draft.Name;
        Email.Value = draft.Email;
        Notes.Value = draft.Notes;
        Agrees.Value = draft.Agrees;
    });

    static void Pick(SelectionModel<string> model, string key)
    {
        var details = new ChangeDetails(ChangeReason.None);
        if (key.Length == 0)
        {
            model.Clear(ref details);
        }
        else
        {
            model.Replace(key, ref details);
        }
    }
}
