using System.Collections.Immutable;

using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

/// <summary>A letter of the example app, all of it invented.</summary>
sealed class Letter(int id, string from, string subject, string text, string when, bool unread = false, bool flagged = false)
{
    public int Id => id;
    public string From => from;
    public string Subject => subject;
    public string Text => text;
    public string When => when;
    public readonly Signal<bool> Unread = Signal(unread), Flagged = Signal(flagged);

    /// <summary>The first letters of the sender's names.</summary>
    public string Initials => string.Concat(from.Split(' ').Take(2).Select(static n => n[0]));

    public bool Has(string words) => (from + " " + subject + " " + text).Contains(words, StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>What the example app knows: letters, boxes to keep them in, and settings.</summary>
sealed class Post
{
    static readonly string[] s_senders = ["Mira Solberg", "Tomas Reyes", "Ines Okafor", "Harbor Library", "Jonas Weil", "Lantern Theatre", "Priya Raman", "Oat & Rye Bakery"];
    static readonly string[] s_subjects = ["Notes from Tuesday", "Your order is ready", "The ferry in winter", "Two seats left", "A question about the map", "Minutes, as promised", "Photos from the ridge", "Reminder: returns are due"];

    static readonly (string From, string Subject, string Text)[] s_waiting =
    [
        ("Lantern Theatre", "The doors open at seven", "Tonight's performance starts at half past seven. The bar is open before it and in the interval."),
        ("Ines Okafor", "Found your scarf", "It was behind the piano the whole time. I'll bring it along on Saturday."),
        ("Jonas Weil", "Third draft", "Shorter again. I took out the storm, which leaves more room for the lighthouse."),
    ];

    readonly Random _random = new(4);
    int _next = 100, _came;

    public readonly Signal<IReadOnlyList<Letter>> Letters = Signal<IReadOnlyList<Letter>>(
    [
        new(1, "Mira Solberg", "The cabin in February", "I called them this morning and they still have the small one by the lake, from the 12th to the 16th. There is a stove, and enough beds if Tomas takes the sofa.\n\nShall I book it? They hold it until Friday.\n\nMira", "9:41", unread: true),
        new(2, "Harbor Library", "Two books are ready for you", "“The Salt Road” and “A Field Guide to Clouds” wait for you at the desk until the 9th of January. Bring your card, or show it on your phone.", "9:12", unread: true),
        new(3, "Tomas Reyes", "Re: Soup on Sunday", "Leek and potato, then. I'll bring the bread, and Ines says she has too many apples again.", "8:30", flagged: true),
        new(4, "Oat & Rye Bakery", "Your order for Friday", "Two loaves of seeded rye and one braid, ready from eight o'clock. The braid is new, so tell us how it was.", "Yesterday"),
        new(5, "Priya Raman", "Slides for the workshop", "Here is the last version. I moved the exercise before the break, because everyone was asleep after it the last time.\n\nCould you check the numbers on the sixth slide?", "Yesterday", unread: true),
        new(6, "Jonas Weil", "Second draft", "It is shorter now. You were right about the first chapter: nobody needs to know where the boat was built.", "Yesterday"),
        new(7, "Lantern Theatre", "Seats for “The Weather House”", "Row F, seats 11 and 12, on Saturday the 17th. The tickets are attached to this letter.", "Monday", flagged: true),
        new(8, "Ines Okafor", "Apples", "There are eleven kilos left. Please come with a bag. Or two.", "Monday"),
        new(9, "Mira Solberg", "Map of the ridge", "The path on the north side is closed after the storm, so we go round by the mill. It takes twenty minutes longer.", "Sunday"),
        new(10, "Tomas Reyes", "Bicycle", "The wheel is straight again. I left it in your hallway, and the lamp works now too.", "Sunday"),
    ]);

    /// <summary>What was put away over the years: enough letters to scroll for a while.</summary>
    public readonly Letter[] Archive = [.. Enumerable.Range(0, 5000).Select(static i =>
        new Letter(1000 + i, s_senders[i * 5 % 8], s_subjects[(i * 3 + i / 8) % 8], "Kept from another year.", new DateTime(2026, 11, 28).AddDays(-i / 3f).ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture)))];

    public readonly Signal<IReadOnlyList<string>> Boxes = Signal<IReadOnlyList<string>>(["Cabin", "Theatre", "Recipes", "Receipts"]);
    public readonly Signal<bool> OnlyUnread = Signal(false), OnlyFlagged = Signal(false);
    public readonly Signal<bool> Previews = Signal(true), Sounds = Signal(true), Threads = Signal(false);
    public readonly Signal<double> Volume = Signal(60.0), Undo = Signal(10.0);
    public readonly Signal<string> Swipe = Signal("Flag"), Words = Signal(""), Updated = Signal("Updated just now");

    public string Unread => Letters.Value.Count(static l => l.Unread.Value) is > 0 and var n ? n.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";

    public bool Filters => OnlyUnread.Value || OnlyFlagged.Value;

    public IReadOnlyList<Letter> Shown => Filters ? [.. Letters.Value.Where(l => (!OnlyUnread.Value || l.Unread.Value) && (!OnlyFlagged.Value || l.Flagged.Value))] : Letters.Value;

    public IReadOnlyList<Letter> Found => Words.Value is { Length: > 0 } words ? [.. Letters.Value.Where(l => l.Has(words))] : [];

    readonly Signal<IReadOnlyDictionary<Letter, string>> _kept = Signal<IReadOnlyDictionary<Letter, string>>(ImmutableDictionary<Letter, string>.Empty);

    /// <summary>The letters in a box, the last one put there first.</summary>
    public IReadOnlyList<Letter> In(string box) => [.. _kept.Value.Where(k => k.Value == box).Select(static k => k.Key).OrderByDescending(static l => l.Id)];

    public void Delete(Letter letter)
    {
        Letters.Value = [.. Letters.Peek().Where(l => l != letter)];
        _kept.Value = _kept.Peek().Where(k => k.Key != letter).ToImmutableDictionary();
    }

    /// <summary>Puts a letter in a box, which is made if there is none of that name.</summary>
    public void Move(Letter letter, string box)
    {
        using var batch = BatchScope();
        Delete(letter);
        _kept.Value = _kept.Peek().Append(new(letter, box)).ToImmutableDictionary();
        if (!Boxes.Peek().Contains(box))
        {
            Boxes.Value = [.. Boxes.Peek(), box];
        }
    }

    public void Send(string to, string subject, string text) => Updated.Value = $"Sent “{(subject.Length > 0 ? subject : text.Length > 0 ? text : "No subject")}” to {(to.Length > 0 ? to : "nobody")}";

    /// <summary>Asks for new letters, which takes a moment, and mostly brings one.</summary>
    public async Task Fetch()
    {
        await Task.Delay(1200 + _random.Next(600));
        var (from, subject, text) = s_waiting[_came++ % s_waiting.Length];
        Letters.Value = [new Letter(_next++, from, subject, text, "Now", unread: true), .. Letters.Peek()];
        Updated.Value = "Updated just now";
    }
}
