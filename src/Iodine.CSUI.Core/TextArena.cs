using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// Runs of values kept in one large array rather than an array each: text nodes' characters, their shaped
/// glyphs and their wrapped lines live in three of these.
/// <para>A run's capacity comes from a size class: 4, 6, 8, 12, 16, 24, 32, 48 and so on, two classes
/// per power of two, so a run is at most a third empty. A freed run goes on a free list for its class,
/// so text that changes length a little reuses a run of its own size, and the arrays grow (by half)
/// only when no freed run of the needed class is left. Runs never move, so an offset stays valid until
/// its run is freed. Once every run has been freed, the arena starts again from the front.</para>
/// <para>Freed runs of one class are not merged into larger ones. Text whose lengths drift far over a
/// long session can leave free runs of sizes nothing asks for any more.</para>
/// </summary>
public class SlotArena<T> where T : unmanaged
{
    public const int MinCapacity = 4;

    /// <summary>The values; a run is a slice of it.</summary>
    public T[] Items;

    int _top;                              // first slot never handed out since the arena was last empty
    readonly int[] _free = new int[64];    // per size class: first free run's offset + 1 (0: none); a free run links on through its first bytes
    int _liveRuns;
    long _liveSlots;

    public SlotArena(int initialSlots = 4096)
    {
        if (Unsafe.SizeOf<T>() * MinCapacity < sizeof(int))
        {
            throw new NotSupportedException("Iodine: A run must hold a free-list link.");
        }

        Items = new T[Math.Max(initialSlots, MinCapacity)];
    }

    /// <summary>Runs handed out and not yet freed.</summary>
    public int LiveRuns => _liveRuns;

    /// <summary>Slots held by live runs (their capacities, not their lengths).</summary>
    public long LiveSlots => _liveSlots;

    /// <summary>Slots in the array.</summary>
    public int Capacity => Items.Length;

    /// <summary>Bytes in the array.</summary>
    public long ReservedBytes => Items.Length * (long)Unsafe.SizeOf<T>();

    /// <summary>Slots handed out at least once since the arena was last empty: the part a trim keeps.</summary>
    public int Used => _top;

    /// <summary>The smallest size class whose runs hold <paramref name="length"/> characters.</summary>
    public static int ClassFor(int length)
    {
        if (length <= MinCapacity)
        {
            return 0;
        }

        int p = 31 - BitOperations.LeadingZeroCount((uint)length - 1);   // 2^p < length <= 2^(p+1)
        return length <= 3 << (p - 1) ? 2 * p - 3 : 2 * p - 2;
    }

    /// <summary>Slots in a run of <paramref name="sizeClass"/>: 4, 6, 8, 12, 16, 24, …</summary>
    public static int CapacityOf(int sizeClass) => ((sizeClass & 1) == 0 ? 4 : 6) << (sizeClass >> 1);

    /// <summary>Hand out a run with room for <paramref name="length"/> values.</summary>
    public int Alloc(int length, out int sizeClass)
    {
        sizeClass = ClassFor(length);
        int cap = CapacityOf(sizeClass);
        int offset;
        int head = _free[sizeClass];
        if (head != 0)
        {
            offset = head - 1;
            _free[sizeClass] = Unsafe.ReadUnaligned<int>(ref LinkAt(offset));
        }
        else
        {
            if (_top + cap > Items.Length)
            {
                Resize(Math.Max(_top + cap, Items.Length + Items.Length / 2));
            }

            offset = _top;
            _top += cap;
        }
        _liveRuns++;
        _liveSlots += cap;
        return offset;
    }

    public void Free(int offset, int sizeClass)
    {
        _liveSlots -= CapacityOf(sizeClass);
        if (--_liveRuns == 0)
        {
            // Nothing is live: start again from the front rather than keep a scattered free list.
            _top = 0;
            Array.Clear(_free);
            return;
        }
        Unsafe.WriteUnaligned(ref LinkAt(offset), _free[sizeClass]);
        _free[sizeClass] = offset + 1;
    }

    /// <summary>
    /// Give back the slots above the highest live run, keeping <paramref name="headroom"/> more. Free runs
    /// at the top are dropped from the free lists first; live runs never move, so every offset stays valid.
    /// </summary>
    public void TrimExcess(int headroom = 0)
    {
        DropFreeRunsAtTop();
        int n = Math.Max(MinCapacity, _top + headroom);
        if (n < Items.Length)
        {
            Resize(n);
        }
    }

    /// <summary>Lower the top past free runs that reach it, and rebuild the free lists from what is left.</summary>
    void DropFreeRunsAtTop()
    {
        int count = 0;
        for (int c = 0; c < _free.Length; c++)
        {
            for (int f = _free[c]; f != 0; f = Unsafe.ReadUnaligned<int>(ref LinkAt(f - 1)))
            {
                count++;
            }
        }

        if (count == 0)
        {
            return;
        }

        var runs = new (int Offset, int Class)[count];   // a trim is rare: it may allocate
        int k = 0;
        for (int c = 0; c < _free.Length; c++)
        {
            for (int f = _free[c]; f != 0; f = Unsafe.ReadUnaligned<int>(ref LinkAt(f - 1)))
            {
                runs[k++] = (f - 1, c);
            }
        }

        Array.Sort(runs);
        while (count > 0 && runs[count - 1].Offset + CapacityOf(runs[count - 1].Class) == _top)
        {
            _top = runs[--count].Offset;
        }

        Array.Clear(_free);
        // Highest first, so each list hands out its lowest run first.
        for (int i = count - 1; i >= 0; i--)
        {
            var (offset, c) = runs[i];
            Unsafe.WriteUnaligned(ref LinkAt(offset), _free[c]);
            _free[c] = offset + 1;
        }
    }

    /// <summary>A free run's link to the next free run of its class, in its first bytes.</summary>
    ref byte LinkAt(int offset) => ref Unsafe.As<T, byte>(ref Items[offset]);

    void Resize(int n) => Array.Resize(ref Items, n);
}

/// <summary>Characters of text nodes: a <see cref="SlotArena{T}"/> of chars.</summary>
public sealed class TextArena(int initialSlots = 4096) : SlotArena<char>(initialSlots)
{
    public char[] Chars => Items;
}
