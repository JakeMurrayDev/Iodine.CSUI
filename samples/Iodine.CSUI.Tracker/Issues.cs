using System.Collections.Immutable;

namespace Iodine.CSUI.Tracker;

/// <summary>Where an issue stands: the board's columns, left to right.</summary>
public enum IssueStatus : byte { Backlog, Todo, InProgress, Done }

/// <summary>How soon an issue matters.</summary>
public enum Priority : byte { None, Low, Medium, High, Urgent }

/// <summary>What the inbox sorts by.</summary>
public enum SortBy : byte { Updated, Priority, Title, Key }

/// <summary>
/// An issue as the store holds it: immutable, so a list built from the store keeps the issues it was built from, and a
/// change is a new record under the same id.
/// </summary>
/// <param name="Rank">Its place on the board, among the issues of its status: lower comes first.</param>
/// <param name="Cycle">Whether it belongs to the current cycle, which the board shows.</param>
public sealed record Issue(
    int Id,
    string Title,
    IssueStatus Status,
    Priority Priority,
    ImmutableArray<string> Labels,
    string Description,
    ImmutableArray<FormatRun> Formats,
    long Updated,
    double Rank,
    bool Cycle)
{
    /// <summary>The key people quote: TRK-42.</summary>
    public string Key => "TRK-" + Id;

    public bool Equals(Issue? other) =>
        other is not null && Id == other.Id && Title == other.Title && Status == other.Status && Priority == other.Priority
        && Labels.SequenceEqual(other.Labels) && Description == other.Description && Formats.SequenceEqual(other.Formats)
        && Updated == other.Updated && Rank == other.Rank && Cycle == other.Cycle;

    public override int GetHashCode() => HashCode.Combine(Id, Title, Status, Priority, Updated, Rank);
}

/// <summary>Names for the enums, as the app shows them.</summary>
public static class Names
{
    public static readonly IssueStatus[] Statuses = [IssueStatus.Backlog, IssueStatus.Todo, IssueStatus.InProgress, IssueStatus.Done];
    public static readonly Priority[] Priorities = [Priority.None, Priority.Low, Priority.Medium, Priority.High, Priority.Urgent];

    public static string Of(IssueStatus s) => s switch
    {
        IssueStatus.Backlog => "Backlog",
        IssueStatus.Todo => "To do",
        IssueStatus.InProgress => "In progress",
        _ => "Done",
    };

    public static string Of(Priority p) => p switch
    {
        Priority.None => "No priority",
        Priority.Low => "Low",
        Priority.Medium => "Medium",
        Priority.High => "High",
        _ => "Urgent",
    };

    public static string Of(SortBy s) => s switch
    {
        SortBy.Updated => "Updated",
        SortBy.Priority => "Priority",
        SortBy.Title => "Title",
        _ => "Key",
    };

    public static readonly string[] Labels =
    [
        "bug", "feature", "design", "docs", "performance", "accessibility", "text", "layout", "windows", "linux", "macos", "regression",
    ];
}

/// <summary>
/// The issues a new store starts with: made from a seed, so every run with the same seed and count starts the same, and
/// only what changes after that is written down.
/// </summary>
public static class Seed
{
    static readonly string[] Verbs =
    [
        "Fix", "Speed up", "Document", "Redesign", "Test", "Cache", "Clip", "Wrap", "Scroll", "Focus", "Shape", "Measure",
        "Hide", "Draw", "Load", "Batch", "Retry", "Trim", "Align", "Persist",
    ];

    static readonly string[] Things =
    [
        "the caret", "text selection", "the board", "virtual rows", "the inbox", "label chips", "the combo box", "drag previews",
        "the title bar", "menus", "tooltips", "the clipboard", "dark mode", "font fallback", "emoji", "IME input", "undo history",
        "the save dialog", "focus rings", "the tray icon", "screen reader names", "row heights", "sticky headers", "the splitter",
    ];

    static readonly string[] Wheres =
    [
        "on Windows", "on Linux", "on macOS", "at 200% scale", "in RTL text", "with 100k rows", "after a resize", "in the second window",
        "while dragging", "after undo", "under VoiceOver", "on a slow disk", "when offline", "in high contrast", "at startup", "on wake",
    ];

    static readonly string[] Paragraphs =
    [
        "Steps: open the inbox, sort by priority, scroll to the end and back. Expected: the row keeps its place. Actual: it jumps.",
        "Seen by two people this week. It doesn't happen with the trackpad, only with a mouse wheel.",
        "A first pass is in the branch. It needs a test that fails without it, and a note in the guide.",
        "The numbers from the last run are in the bench results. The 99th percentile doubled after the change.",
        "This blocks the release notes. Whoever picks it up, please say so here so nobody else starts.",
        "Reported from the beta. Logs attached in the original report; the crash is in the text layout.",
        "",
    ];

    static readonly ImmutableArray<string>[] LabelSets = MakeLabelSets();

    static ImmutableArray<string>[] MakeLabelSets()
    {
        var sets = new List<ImmutableArray<string>> { ImmutableArray<string>.Empty };
        var rng = new Random(7);
        for (int i = 0; i < 40; i++)
        {
            int n = 1 + rng.Next(3);
            sets.Add([.. Names.Labels.OrderBy(_ => rng.Next()).Take(n).Order(StringComparer.Ordinal)]);
        }

        return [.. sets];
    }

    /// <summary>The moment the seeded issues were last updated, counted back from: a fixed day, so runs agree.</summary>
    public static readonly long Epoch = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;

    public static Issue[] Make(int count, int seed)
    {
        var rng = new Random(seed);
        var issues = new Issue[count];
        for (int i = 0; i < count; i++)
        {
            int id = i + 1;
            string title = $"{Verbs[rng.Next(Verbs.Length)]} {Things[rng.Next(Things.Length)]} {Wheres[rng.Next(Wheres.Length)]}";
            var status = (IssueStatus)(rng.Next(10) switch { < 4 => 0, < 6 => 1, < 7 => 2, _ => 3 });
            var priority = (Priority)rng.Next(5);
            var labels = LabelSets[rng.Next(LabelSets.Length)];
            string description = Paragraphs[rng.Next(Paragraphs.Length)];
            long updated = Epoch - (long)rng.Next(0, 365 * 24 * 60) * TimeSpan.TicksPerMinute;
            bool cycle = id % Math.Max(1, count / 60) == 0;
            issues[i] = new Issue(id, title, status, priority, labels, description, [], updated, id, cycle);
        }

        return issues;
    }
}
