using Iodine.Headless.CSUI;

namespace Iodine.CSUI.Purser.Model;

/// <summary>The order the ledger is sorted in: by a column, then the latest first. It is changed in place, so sorting again allocates nothing.</summary>
sealed class TransactionOrder : IComparer<Transaction>
{
    string _column = "date";
    bool _down;

    public TransactionOrder By(SortDescriptor? sort)
    {
        (_column, _down) = (sort?.Column ?? "date", sort?.Direction != SortDirection.Ascending);
        return this;
    }

    public int Compare(Transaction? x, Transaction? y)
    {
        var (a, b) = (x!, y!);
        int by = _column switch
        {
            "payee" => string.Compare(a.Payee, b.Payee, StringComparison.OrdinalIgnoreCase),
            "category" => string.Compare(a.Category, b.Category, StringComparison.OrdinalIgnoreCase),
            "memo" => string.Compare(a.Memo, b.Memo, StringComparison.OrdinalIgnoreCase),
            "amount" => a.Amount.CompareTo(b.Amount),
            _ => a.Date.CompareTo(b.Date),
        };
        return by != 0 ? (_down ? -by : by)
            : a.Date != b.Date ? b.Date.CompareTo(a.Date)
            : b.Id.CompareTo(a.Id);
    }
}
