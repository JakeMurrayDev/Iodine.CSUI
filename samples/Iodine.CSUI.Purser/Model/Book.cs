using System.Collections.Immutable;

namespace Iodine.CSUI.Purser.Model;

/// <summary>The accounts' transactions, what is held, the rules, and what can be undone.</summary>
sealed class Book
{
    readonly Signal<IReadOnlyList<Transaction>> _all;
    readonly Signal<IReadOnlyList<Rule>> _rules;
    int _lastId, _lastRule;

    public Book(IReadOnlyList<Transaction> transactions, IReadOnlyList<Holding> holdings, IReadOnlyList<Rule> rules)
    {
        _all = new(transactions);
        Holdings = holdings;
        _rules = new(rules);
        _lastId = transactions.Count == 0 ? 0 : transactions.Max(static t => t.Id);
        _lastRule = rules.Count == 0 ? 0 : rules.Max(static r => r.Id);
        ById = new ListCollection<Transaction, int>(() => All, static t => t.Id);
        History = new ChangeHistory { OnUndo = name => Undone?.Invoke(name), OnRedo = name => Redone?.Invoke(name) };
    }

    public IReadOnlyList<Transaction> All => _all.Value;

    /// <summary>The transactions by their ids.</summary>
    public ListCollection<Transaction, int> ById { get; }

    public IReadOnlyList<Holding> Holdings { get; }

    public IReadOnlyList<Rule> Rules => _rules.Value;

    /// <summary>The changes made to the transactions, each named as a message says it: <c>3 transactions deleted</c>.</summary>
    public ChangeHistory History { get; }

    /// <summary>Told the name of a change that was taken back.</summary>
    public event Action<string>? Undone;

    /// <summary>Told the name of a change that was made again.</summary>
    public event Action<string>? Redone;

    public int NextId => ++_lastId;

    /// <summary>Puts a transaction in the place of the one with its id.</summary>
    /// <returns>Whether that changed anything.</returns>
    public bool Edit(string what, Transaction now) => Edit(what, [now]);

    public bool Edit(string what, IEnumerable<Transaction> now)
    {
        var touched = ImmutableArray.CreateBuilder<(Transaction?, Transaction?)>();
        foreach (var after in now)
        {
            if (ById.TryGet(after.Id, out var before) && before != after)
            {
                touched.Add((before, after));
            }
        }

        return Do(what, touched.ToImmutable());
    }

    public bool Add(Transaction added) => Do($"{added.Payee} added", [(null, added)]);

    public bool Delete(string what, IEnumerable<Transaction> gone) => Do(what, [.. gone.Select(static t => ((Transaction?)t, (Transaction?)null))]);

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

    /// <param name="what">What is done.</param>
    /// <param name="touched">Each transaction before and after. One with no before is added, and one with no after deleted.</param>
    bool Do(string what, ImmutableArray<(Transaction? Before, Transaction? After)> touched)
    {
        if (touched.IsEmpty)
        {
            return false;
        }

        History.Do(what, () => Apply(touched, forward: true), () => Apply(touched, forward: false));
        return true;
    }

    void Apply(ImmutableArray<(Transaction? Before, Transaction? After)> touched, bool forward)
    {
        var gone = new HashSet<int>();
        var put = new Dictionary<int, Transaction>();
        foreach (var (before, after) in touched)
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
