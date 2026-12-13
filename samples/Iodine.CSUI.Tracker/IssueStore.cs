using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace Iodine.CSUI.Tracker;

/// <summary>
/// The issues, local first: made from a seed, then every saved change replayed from a journal of JSON lines in the
/// data folder. A save appends one line and flushes it; nothing is written for an edit until it is saved.
/// </summary>
/// <remarks>
/// <para>Reads go through <see cref="Version"/>, a signal, so anything built from the store follows its changes.</para>
/// <para>
/// A save and a title lookup take <see cref="Latency"/> before they land, as a store behind a sync service would, and
/// can be cancelled until then: the line is written only once the wait is over. The wait runs on the window's
/// dispatcher, so a test on manual time decides when it ends.
/// </para>
/// </remarks>
public sealed class IssueStore : IDisposable
{
    readonly List<Issue?> _byId = [null];
    readonly Signal<int> _version = new(0);
    readonly FileStream? _journal;
    int _saves;
    int _live;

    IssueStore(string? folder)
    {
        Folder = folder;
        if (folder is not null)
        {
            Directory.CreateDirectory(folder);
            _journal = new FileStream(Path.Combine(folder, JournalName), FileMode.Append, FileAccess.Write, FileShare.Read);
        }
    }

    public const string JournalName = "journal.jsonl";

    /// <summary>Gets the folder the journal is in, or <see langword="null"/> for a store kept in memory.</summary>
    public string? Folder { get; }

    /// <summary>Gets or sets how long a save or a lookup takes to land.</summary>
    public TimeSpan Latency { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Gets a number that changes with every change to the store; reading it tracks the store.</summary>
    public int Version => _version.Value;

    /// <summary>Gets how many changes the store has written since it opened.</summary>
    public int Saves => _saves;

    /// <summary>Gets how many issues there are, tracking the store.</summary>
    public int Live
    {
        get
        {
            _ = _version.Value;
            return _live;
        }
    }

    /// <summary>Gets the highest id given so far.</summary>
    public int LastId => _byId.Count - 1;

    /// <summary>Gets the issues, by id; a deleted id holds <see langword="null"/>. Read <see cref="Version"/> to track them.</summary>
    public IReadOnlyList<Issue?> ById => _byId;

    /// <summary>Gets an issue by id, tracking the store.</summary>
    public Issue? this[int id]
    {
        get
        {
            _ = _version.Value;
            return (uint)id < (uint)_byId.Count ? _byId[id] : null;
        }
    }

    /// <summary>Gets an issue by id without tracking the store.</summary>
    public Issue? Peek(int id) => (uint)id < (uint)_byId.Count ? _byId[id] : null;

    /// <summary>Opens the store in a folder, replaying its journal; a new folder starts from the seed given.</summary>
    /// <param name="folder">The data folder, or <see langword="null"/> for a store in memory only.</param>
    /// <param name="count">How many issues a new store is seeded with.</param>
    /// <param name="seed">The seed a new store is made from.</param>
    public static IssueStore Open(string? folder, int count = 100_000, int seed = 1)
    {
        string? path = folder is null ? null : Path.Combine(folder, JournalName);
        var lines = path is not null && File.Exists(path) ? File.ReadAllLines(path) : [];
        if (lines.Length > 0)
        {
            using var head = JsonDocument.Parse(lines[0]);
            count = head.RootElement.GetProperty("count").GetInt32();
            seed = head.RootElement.GetProperty("seed").GetInt32();
        }

        var store = new IssueStore(folder);
        store._byId.AddRange(Seed.Make(count, seed));
        store._live = count;
        if (lines.Length == 0)
        {
            store.Write(w =>
            {
                w.WriteNumber("count", count);
                w.WriteNumber("seed", seed);
            });
        }

        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0)
            {
                continue;
            }

            using var doc = JsonDocument.Parse(lines[i]);
            var root = doc.RootElement;
            if (root.TryGetProperty("put", out var put))
            {
                store.Set(Read(put));
            }
            else if (root.TryGetProperty("delete", out var delete))
            {
                foreach (var id in delete.EnumerateArray())
                {
                    store.Remove(id.GetInt32());
                }
            }
        }

        return store;
    }

    /// <summary>Saves an issue now: a new one if its id is past <see cref="LastId"/>.</summary>
    public void Put(Issue issue)
    {
        Write(w =>
        {
            w.WritePropertyName("put");
            WriteIssue(w, issue);
        });
        Set(issue);
        _saves++;
        _version.Value = _version.Peek() + 1;
    }

    /// <summary>Saves several issues now, as one change.</summary>
    public void PutAll(IEnumerable<Issue> issues)
    {
        using var batch = Reactive.BatchScope();
        foreach (var issue in issues)
        {
            Put(issue);
        }
    }

    /// <summary>Saves an issue once <see cref="Latency"/> has passed, unless <paramref name="cancel"/> fires first.</summary>
    /// <exception cref="OperationCanceledException">The save was cancelled; nothing was written.</exception>
    public async Task PutAsync(Issue issue, CancellationToken cancel)
    {
        await Wait(Latency, cancel);
        cancel.ThrowIfCancellationRequested();
        Put(issue);
    }

    /// <summary>Deletes issues now.</summary>
    public void Delete(IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        Write(w =>
        {
            w.WriteStartArray("delete");
            foreach (int id in ids)
            {
                w.WriteNumberValue(id);
            }

            w.WriteEndArray();
        });
        foreach (int id in ids)
        {
            Remove(id);
        }

        _saves++;
        _version.Value = _version.Peek() + 1;
    }

    /// <summary>Whether another issue already has this title, ignoring case; answered once half of <see cref="Latency"/> has passed.</summary>
    public async Task<bool> TitleTakenAsync(string title, int except, CancellationToken cancel)
    {
        await Wait(Latency / 2, cancel);
        cancel.ThrowIfCancellationRequested();
        return TitleTaken(title, except);
    }

    /// <summary>Whether another issue already has this title, ignoring case.</summary>
    public bool TitleTaken(string title, int except)
    {
        string t = title.Trim();
        foreach (var issue in _byId)
        {
            if (issue is not null && issue.Id != except && string.Equals(issue.Title, t, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Makes a new issue with the next id, not yet saved.</summary>
    public Issue New(string title, IssueStatus status = IssueStatus.Todo) =>
        new(LastId + 1, title.Trim(), status, Priority.None, [], "", [], DateTime.UtcNow.Ticks, LastId + 1, Cycle: true);

    public void Dispose() => _journal?.Dispose();

    void Set(Issue issue)
    {
        while (_byId.Count <= issue.Id)
        {
            _byId.Add(null);
        }

        if (_byId[issue.Id] is null)
        {
            _live++;
        }

        _byId[issue.Id] = issue;
    }

    void Remove(int id)
    {
        if ((uint)id < (uint)_byId.Count && _byId[id] is not null)
        {
            _byId[id] = null;
            _live--;
        }
    }

    void Write(Action<Utf8JsonWriter> body)
    {
        if (_journal is null)
        {
            return;
        }

        var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            body(w);
            w.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        _journal.Write(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
        _journal.Flush(flushToDisk: true);
    }

    static void WriteIssue(Utf8JsonWriter w, Issue issue)
    {
        w.WriteStartObject();
        w.WriteNumber("id", issue.Id);
        w.WriteString("title", issue.Title);
        w.WriteNumber("status", (int)issue.Status);
        w.WriteNumber("priority", (int)issue.Priority);
        w.WriteStartArray("labels");
        foreach (var label in issue.Labels)
        {
            w.WriteStringValue(label);
        }

        w.WriteEndArray();
        w.WriteString("description", issue.Description);
        w.WriteStartArray("formats");
        foreach (var run in issue.Formats)
        {
            w.WriteStartArray();
            w.WriteNumberValue(run.Start);
            w.WriteNumberValue(run.Length);
            w.WriteNumberValue((int)run.Format.Flags);
            w.WriteEndArray();
        }

        w.WriteEndArray();
        w.WriteNumber("updated", issue.Updated);
        w.WriteNumber("rank", issue.Rank);
        w.WriteBoolean("cycle", issue.Cycle);
        w.WriteEndObject();
    }

    static Issue Read(JsonElement e)
    {
        var labels = ImmutableArray.CreateBuilder<string>();
        foreach (var label in e.GetProperty("labels").EnumerateArray())
        {
            labels.Add(label.GetString()!);
        }

        var formats = ImmutableArray.CreateBuilder<FormatRun>();
        foreach (var run in e.GetProperty("formats").EnumerateArray())
        {
            formats.Add(new FormatRun(run[0].GetInt32(), run[1].GetInt32(), new TextFormat((FormatFlags)run[2].GetInt32())));
        }

        return new Issue(
            e.GetProperty("id").GetInt32(),
            e.GetProperty("title").GetString()!,
            (IssueStatus)e.GetProperty("status").GetInt32(),
            (Priority)e.GetProperty("priority").GetInt32(),
            labels.ToImmutable(),
            e.GetProperty("description").GetString()!,
            formats.ToImmutable(),
            e.GetProperty("updated").GetInt64(),
            e.GetProperty("rank").GetDouble(),
            e.GetProperty("cycle").GetBoolean());
    }

    /// <summary>A task that ends after <paramref name="delay"/> on the dispatcher's clock, or is cancelled.</summary>
    internal static Task Wait(TimeSpan delay, CancellationToken cancel)
    {
        if (cancel.IsCancellationRequested)
        {
            return Task.FromCanceled(cancel);
        }

        if (delay <= TimeSpan.Zero)
        {
            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource();
        var timer = Dispatcher.Current.After(delay, () => done.TrySetResult());
        if (cancel.CanBeCanceled)
        {
            var registration = cancel.Register(() =>
            {
                timer.Cancel();
                done.TrySetCanceled(cancel);
            });
            done.Task.ContinueWith(_ => registration.Dispose(), TaskContinuationOptions.ExecuteSynchronously);
        }

        return done.Task;
    }

    /// <summary>The issues as lines of text, one per issue: what copying them puts on the clipboard as text.</summary>
    public static string AsText(IEnumerable<Issue> issues)
    {
        var text = new StringBuilder();
        foreach (var issue in issues)
        {
            text.Append(issue.Key).Append('\t').Append(issue.Title).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>The issues as an HTML list, for apps that take rich text.</summary>
    public static string AsHtml(IEnumerable<Issue> issues)
    {
        var html = new StringBuilder("<ul>");
        foreach (var issue in issues)
        {
            html.Append("<li><b>").Append(System.Net.WebUtility.HtmlEncode(issue.Key)).Append("</b> ")
                .Append(System.Net.WebUtility.HtmlEncode(issue.Title)).Append("</li>");
        }

        return html.Append("</ul>").ToString();
    }
}
