namespace Iodine.CSUI.Purser.Model;

enum Flow
{
    Both,
    In,
    Out,
}

/// <summary>What the ledger is narrowed to. Each part is the state of the control that sets it.</summary>
sealed class Filter
{
    static readonly TextFilter s_text = new();

    readonly DateOnly _today;

    public Filter(DateOnly today) => _today = today;

    public Signal<string> Search { get; } = new("");

    public Signal<DateRange> Dates { get; } = new(DateRange.All);

    public Signal<Flow> Flow { get; } = new(Model.Flow.Both);

    public Signal<bool> OnlyUncategorised { get; } = new(false);

    public Signal<double?> AtLeast { get; } = new(null);

    public Signal<double?> AtMost { get; } = new(null);

    /// <summary>The tags picked: a transaction shows when it has any of them.</summary>
    public SelectionModel<string> Tags { get; } = new(SelectionMode.Multiple) { Behavior = SelectionBehavior.Toggle };

    public bool IsEmpty => Search.Value.Length == 0 && Dates.Value.IsAll && Flow.Value == Model.Flow.Both && !OnlyUncategorised.Value
        && AtLeast.Value is null && AtMost.Value is null && Tags.IsEmpty;

    public IReadOnlyList<(string Name, DateRange Range)> Presets => DateRange.Presets(_today);

    public DateOnly Today => _today;

    public void Clear()
    {
        using var _ = Reactive.BatchScope();
        Search.Value = "";
        Dates.Value = DateRange.All;
        Flow.Value = Model.Flow.Both;
        OnlyUncategorised.Value = false;
        AtLeast.Value = AtMost.Value = null;
        var byCode = new ChangeDetails(ChangeReason.ImperativeAction);
        Tags.Clear(ref byCode);
    }

    public IEnumerable<Transaction> Of(IReadOnlyList<Transaction> all)
    {
        string search = Search.Value.Trim();
        var (dates, flow, uncategorised, least, most) = (Dates.Value, Flow.Value, OnlyUncategorised.Value, AtLeast.Value, AtMost.Value);
        var tags = Tags.ToImmutableArray();
        return all.Where(t => dates.Contains(t.Date)
            && (flow == Model.Flow.Both || flow == Model.Flow.In == t.Amount > 0)
            && (!uncategorised || t.Category == Categories.None)
            && (least is not { } l || Math.Abs(t.Amount) >= (decimal)l)
            && (most is not { } m || Math.Abs(t.Amount) <= (decimal)m)
            && (tags.IsEmpty || t.Tags.Any(tags.Contains))
            && (search.Length == 0 || s_text.Contains(t.Payee, search) || s_text.Contains(t.Memo, search) || s_text.Contains(t.Category, search)
                || s_text.Contains(Money.Typed(t.Amount), search)));
    }
}
