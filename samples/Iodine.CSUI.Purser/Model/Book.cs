using System.Collections.Immutable;

namespace Iodine.CSUI.Purser.Model;

/// <summary>A change that can be taken back: what it was, and each transaction it touched, before and after.</summary>
/// <param name="What">What was done, as a message says it: <c>3 transactions deleted</c>.</param>
/// <param name="Touched">A transaction with no before was added, and one with no after was deleted.</param>
sealed record BookChange(string What, ImmutableArray<(Transaction? Before, Transaction? After)> Touched);

/// <summary>The accounts' transactions, what is held, the rules, and what can be undone.</summary>
/// <remarks>The framework's undo is a text field's own, so the book keeps the app's.</remarks>
sealed class Book
{
    readonly Signal<IReadOnlyList<Transaction>> _all;
    readonly Signal<IReadOnlyList<Rule>> _rules;
    readonly Signal<ImmutableStack<BookChange>> _undo = new([]);
    readonly Signal<ImmutableStack<BookChange>> _redo = new([]);
    int _lastId, _lastRule;

    public Book(IReadOnlyList<Transaction> transactions, IReadOnlyList<Holding> holdings, IReadOnlyList<Rule> rules)
    {
        _all = new(transactions);
        Holdings = holdings;
        _rules = new(rules);
        _lastId = transactions.Count == 0 ? 0 : transactions.Max(static t => t.Id);
        _lastRule = rules.Count == 0 ? 0 : rules.Max(static r => r.Id);
        ById = new ListCollection<Transaction, int>(() => All, static t => t.Id);
    }

    public IReadOnlyList<Transaction> All => _all.Value;

    /// <summary>The transactions by their ids.</summary>
    public ListCollection<Transaction, int> ById { get; }

    public IReadOnlyList<Holding> Holdings { get; }

    public IReadOnlyList<Rule> Rules => _rules.Value;

    /// <summary>The change <see cref="Undo"/> would take back, or null.</summary>
    public BookChange? LastChange => _undo.Value.IsEmpty ? null : _undo.Value.Peek();

    public int NextId => ++_lastId;

    /// <summary>Puts a transaction in the place of the one with its id.</summary>
    public void Edit(string what, Transaction now) => Edit(what, [now]);

    public void Edit(string what, IEnumerable<Transaction> now)
    {
        var touched = ImmutableArray.CreateBuilder<(Transaction?, Transaction?)>();
        foreach (var after in now)
        {
            if (ById.TryGet(after.Id, out var before) && before != after)
            {
                touched.Add((before, after));
            }
        }

        Do(new BookChange(what, touched.ToImmutable()));
    }

    public void Add(Transaction added) => Do(new BookChange($"{added.Payee} added", [(null, added)]));

    public void Delete(string what, IEnumerable<Transaction> gone) => Do(new BookChange(what, [.. gone.Select(static t => ((Transaction?)t, (Transaction?)null))]));

    /// <summary>Takes the last change back.</summary>
    /// <returns>The change, or null when there was none.</returns>
    public BookChange? Undo() => Step(_undo, _redo, forward: false);

    /// <summary>Makes the change that was last taken back again.</summary>
    public BookChange? Redo() => Step(_redo, _undo, forward: true);

    public void AddRule(string words, string category) => _rules.Value = [.. _rules.Peek(), new Rule(++_lastRule, words, category)];

    public void RemoveRule(Rule rule) => _rules.Value = [.. _rules.Peek().Where(r => r != rule)];

    public void RestoreRule(Rule rule, int at)
    {
        var rules = _rules.Peek().ToList();
        rules.Insert(Math.Min(at, rules.Count), rule);
        _rules.Value = rules;
    }

    /// <summary>The first rule in use whose words a payee holds.</summary>
    public Rule? RuleFor(string payee) =>
        payee.Length == 0 ? null : Rules.FirstOrDefault(r => r.Enabled.Value && payee.Contains(r.Words, StringComparison.OrdinalIgnoreCase));

    /// <summary>The transactions without a category that a rule has one for, as they would be with it.</summary>
    public IReadOnlyList<Transaction> MatchedByRules() =>
        [.. All.Where(static t => t.Category == Categories.None && !t.IsSplit).Select(t => RuleFor(t.Payee) is { } rule ? t with { Category = rule.Category } : null).OfType<Transaction>()];

    void Do(BookChange change)
    {
        if (change.Touched.IsEmpty)
        {
            return;
        }

        using var _ = Reactive.BatchScope();
        Apply(change, forward: true);
        _undo.Value = _undo.Peek().Push(change);
        _redo.Value = [];
    }

    BookChange? Step(Signal<ImmutableStack<BookChange>> from, Signal<ImmutableStack<BookChange>> to, bool forward)
    {
        if (from.Peek().IsEmpty)
        {
            return null;
        }

        using var _ = Reactive.BatchScope();
        from.Value = from.Peek().Pop(out var change);
        Apply(change, forward);
        to.Value = to.Peek().Push(change);
        return change;
    }

    void Apply(BookChange change, bool forward)
    {
        var gone = new HashSet<int>();
        var put = new Dictionary<int, Transaction>();
        foreach (var (before, after) in change.Touched)
        {
            var (from, to) = forward ? (before, after) : (after, before);
            if (to is not null)
            {
                put[to.Id] = to;
            }
            else
            {
                gone.Add(from!.Id);
            }
        }

        var now = new List<Transaction>(_all.Peek().Count + put.Count);
        foreach (var t in _all.Peek())
        {
            if (put.Remove(t.Id, out var other))
            {
                now.Add(other);
            }
            else if (!gone.Contains(t.Id))
            {
                now.Add(t);
            }
        }

        now.AddRange(put.Values);
        _all.Value = now;
    }
}
