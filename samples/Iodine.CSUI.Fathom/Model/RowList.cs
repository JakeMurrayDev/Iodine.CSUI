using System.Collections;

namespace Iodine.CSUI.Fathom;

/// <summary>Rows of a log or a diff by their numbers, in ascending order: what a table or a list shows of it.</summary>
abstract class RowList : IReadOnlyList<int>
{
    public static readonly RowList Empty = new EveryRow(0);

    public abstract int Count { get; }

    public abstract int this[int index] { get; }

    /// <summary>The place of a row in the list, or -1.</summary>
    public abstract int IndexOf(int row);

    public IEnumerator<int> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>Every row read so far.</summary>
sealed class EveryRow(int count) : RowList
{
    public override int Count => count;

    public override int this[int index] => index;

    public override int IndexOf(int row) => row >= 0 && row < count ? row : -1;
}

/// <summary>The rows a search has found so far, which a background thread may be adding to.</summary>
sealed class FoundRows(Chunks<int> rows, int count) : RowList
{
    public override int Count => count;

    public override int this[int index] => rows[index];

    public override int IndexOf(int row)
    {
        int low = 0, high = count - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2, at = rows[middle];
            if (at == row)
            {
                return middle;
            }

            (low, high) = at < row ? (middle + 1, high) : (low, middle - 1);
        }

        return -1;
    }
}

/// <summary>A list of rows as a table's keys: each is its own.</summary>
sealed class RowKeys(Func<RowList> rows) : IKeyedCollection<int>
{
    public int Count => rows().Count;

    public int KeyAt(int index) => rows()[index];

    public int IndexOf(int key) => rows().IndexOf(key);

    // typing finds nothing here: the search field looks through more than the start of a subject
    public string? TextAt(int index) => null;

    public bool IsDisabled(int index) => false;
}
