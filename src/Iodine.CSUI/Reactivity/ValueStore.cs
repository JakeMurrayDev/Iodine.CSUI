using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>Values of one type, indexed by slot; freed slots are reused.</summary>
internal sealed class ValueStore<T> : ITrimmable
{
    public T[] Values = new T[64];
    int _count = 1;
    int[] _free = new int[16];
    int _freeCount;

    public long ReservedBytes => (long)Values.Length * Unsafe.SizeOf<T>() + (long)_free.Length * sizeof(int);

    /// <summary>Give back the slots above the highest one in use, and the free list's spare room.</summary>
    public void TrimExcess()
    {
        var free = new bool[_count];
        for (int i = 0; i < _freeCount; i++)
        {
            free[_free[i]] = true;
        }

        int top = _count;
        while (top > 1 && free[top - 1])
        {
            top--;
        }

        int kept = 0;
        for (int i = 0; i < _freeCount; i++)
        {
            if (_free[i] < top)
            {
                _free[kept++] = _free[i];
            }
        }

        _freeCount = kept;
        _count = top;
        if (Math.Max(64, top) < Values.Length)
        {
            Array.Resize(ref Values, Math.Max(64, top));
        }

        if (Math.Max(16, kept) < _free.Length)
        {
            Array.Resize(ref _free, Math.Max(16, kept));
        }
    }

    public int Alloc()
    {
        if (_freeCount > 0)
        {
            return _free[--_freeCount];
        }

        if (_count == Values.Length)
        {
            Array.Resize(ref Values, _count + _count / 2);
        }

        return _count++;
    }

    public void Free(int slot)
    {
        Values[slot] = default!;
        if (_freeCount == _free.Length)
        {
            Array.Resize(ref _free, _freeCount * 2);
        }

        _free[_freeCount++] = slot;
    }
}

internal static class TypeKeys { internal static int Next; }
internal static class TypeKey<T> { internal static readonly int Id = Interlocked.Increment(ref TypeKeys.Next); }
