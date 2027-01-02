using System.Globalization;

using Iodine.Headless.CSUI;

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

    public Signal<DayRange?> Dates { get; } = new(null);

    public Signal<Flow> Flow { get; } = new(Model.Flow.Both);

    public Signal<bool> OnlyUncategorised { get; } = new(false);

    public Signal<decimal?> AtLeast { get; } = new(null);

    public Signal<decimal?> AtMost { get; } = new(null);

    /// <summary>The tags picked: a transaction shows when it has any of them.</summary>
    public SelectionModel<string> Tags { get; } = new(SelectionMode.Multiple) { Behavior = SelectionBehavior.Toggle };

    public bool IsEmpty => Search.Value.Length == 0 && Dates.Value is null && Flow.Value == Model.Flow.Both && !OnlyUncategorised.Value
        && AtLeast.Value is null && AtMost.Value is null && Tags.IsEmpty;

    public IReadOnlyList<(string Name, DayRange? Range)> Presets => DateRange.Presets(_today);

    public DateOnly Today => _today;

    public void Clear()
    {
        using var _ = Reactive.BatchScope();
        Search.Value = "";
        Dates.Value = null;
        Flow.Value = Model.Flow.Both;
        OnlyUncategorised.Value = false;
        AtLeast.Value = AtMost.Value = null;
        var byCode = new ChangeDetails(ChangeReason.ImperativeAction);
        Tags.Clear(ref byCode);
    }

    /// <summary>Puts the transactions it lets through into a list, and allocates nothing of its own.</summary>
    public void Of(IReadOnlyList<Transaction> all, List<Transaction> into)
    {
        var (search, dates, flow, uncategorised) = (Search.Value, Dates.Value, Flow.Value, OnlyUncategorised.Value);
        var (least, most, tagged) = (AtLeast.Value, AtMost.Value, !Tags.IsEmpty);
        for (int i = 0; i < all.Count; i++)
        {
            var t = all[i];
            if ((dates is not { } days || days.Contains(t.Date))
                && (flow == Model.Flow.Both || flow == Model.Flow.In == t.Amount > 0)
                && (!uncategorised || t.IsUncategorised)
                && (least is not { } l || Math.Abs(t.Amount) >= l)
                && (most is not { } m || Math.Abs(t.Amount) <= m)
                && (!tagged || HasTag(t))
                && Found(t, search.AsSpan().Trim()))
            {
                into.Add(t);
            }
        }
    }

    bool HasTag(Transaction t)
    {
        for (int i = 0; i < t.Tags.Count; i++)
        {
            if (Tags.IsSelected(t.Tags[i]))
            {
                return true;
            }
        }

        return false;
    }

    static bool Found(Transaction t, ReadOnlySpan<char> search)
    {
        if (search.IsEmpty || s_text.Contains(t.Payee, search) || s_text.Contains(t.Memo, search) || !t.IsSplit && s_text.Contains(t.Category, search))
        {
            return true;
        }

        for (int i = 0; i < t.Splits.Count; i++)
        {
            if (s_text.Contains(t.Splits[i].Category, search) || s_text.Contains(t.Splits[i].Memo, search))
            {
                return true;
            }
        }

        Span<char> amount = stackalloc char[32];
        return t.Amount.TryFormat(amount, out int digits, "0.00", CultureInfo.InvariantCulture) && amount[..digits].Contains(search, StringComparison.Ordinal);
    }
}
