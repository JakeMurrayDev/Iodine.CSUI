using System.Numerics;
using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// Keeps runs of values in one large array rather than an array each.
/// </summary>
/// <remarks>
/// <para>Text nodes' characters, their shaped glyphs and their wrapped lines live in three of these.</para>
/// <para>A run's capacity comes from a size class: 4, 6, 8, 12, 16, 24, 32, 48 and so on, two classes
/// per power of two, so a run is at most a third empty. A freed run goes on a free list for its class,
/// so text that changes length a little reuses a run of its own size, and the arrays grow (by half)
/// only when no freed run of the needed class is left. Runs never move, so an offset stays valid until
/// its run is freed. Once every run has been freed, the arena starts again from the front.</para>
/// <para>Freed runs of one class are not merged into larger ones. Text that only gets longer, as a label appended to
/// on every change, leaves each run it outgrows unused, so the arrays grow to a few times what the text needs; what
/// that allocates follows how far the text grew (a test holds a label grown to 2,005 characters under 512 bytes a
/// character). Text whose lengths drift far over a long session can leave free runs of sizes nothing asks for any
/// more.</para>
/// </remarks>
/// <typeparam name="T">The type of the values the runs hold.</typeparam>
internal class SlotArena<T> where T : unmanaged
{
    /// <summary>Represents the capacity of the smallest size class, in slots.</summary>
    public const int MinCapacity = 4;

    /// <summary>Represents the array of values that every run is a slice of.</summary>
    /// <remarks>
    /// Growing or trimming the arena replaces the array, so read this field again after <see cref="Alloc"/> or
    /// <see cref="TrimExcess"/>. Offsets stay valid across the change.
    /// </remarks>
    public T[] Items;

    int _top;
    readonly int[] _free = new int[64];
    int _liveRuns;
    long _liveSlots;

    /// <summary>Initializes a new instance of the <see cref="SlotArena{T}"/> class.</summary>
    /// <param name="initialSlots">The array's first length; at least <see cref="MinCapacity"/>.</param>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is so small that a run of <see cref="MinCapacity"/> values can't hold an <see cref="int"/>.</exception>
    public SlotArena(int initialSlots = 4096)
    {
        if (Unsafe.SizeOf<T>() * MinCapacity < sizeof(int))
        {
            throw new NotSupportedException("Iodine: A run must hold a free-list link.");
        }

        Items = new T[Math.Max(initialSlots, MinCapacity)];
    }

    /// <summary>Gets the number of runs handed out and not yet freed.</summary>
    /// <value>The count of live runs.</value>
    public int LiveRuns => _liveRuns;

    /// <summary>Gets the number of slots held by live runs.</summary>
    /// <value>The sum of the live runs' capacities, not their lengths.</value>
    public long LiveSlots => _liveSlots;

    /// <summary>Gets the number of slots in the array.</summary>
    /// <value>The length of <see cref="Items"/>.</value>
    public int Capacity => Items.Length;

    /// <summary>Gets the number of bytes in the array.</summary>
    /// <value>The size of <see cref="Items"/> in bytes.</value>
    public long ReservedBytes => Items.Length * (long)Unsafe.SizeOf<T>();

    /// <summary>Gets the number of slots handed out at least once since the arena was last empty.</summary>
    /// <value>The slots up to the top of the highest run handed out: the part of the array a trim keeps.</value>
    public int Used => _top;

    /// <summary>Returns the smallest size class whose runs hold a given number of values.</summary>
    /// <param name="length">The number of values a run must hold.</param>
    /// <returns>The size class: 0 for up to 4 values, 1 for up to 6, 2 for up to 8, and so on.</returns>
    public static int ClassFor(int length)
    {
        if (length <= MinCapacity)
        {
            return 0;
        }

        int p = 31 - BitOperations.LeadingZeroCount((uint)length - 1);
        return length <= 3 << (p - 1) ? 2 * p - 3 : 2 * p - 2;
    }

    /// <summary>Returns the number of slots in a run of a size class.</summary>
    /// <param name="sizeClass">The size class.</param>
    /// <returns>The run's capacity: 4, 6, 8, 12, 16, 24 and so on.</returns>
    public static int CapacityOf(int sizeClass) => ((sizeClass & 1) == 0 ? 4 : 6) << (sizeClass >> 1);

    /// <summary>Hands out a run with room for a given number of values.</summary>
    /// <remarks>
    /// A freed run of the size class needed is reused if there is one. Otherwise the run is taken from the top of
    /// the array, which grows by half when it is full. Runs never move, so the offset stays valid until the run is freed.
    /// </remarks>
    /// <param name="length">The number of values the run must hold.</param>
    /// <param name="sizeClass">When this method returns, the run's size class, which <see cref="Free"/> takes back.</param>
    /// <returns>The run's offset in <see cref="Items"/>.</returns>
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

    /// <summary>Gives a run back to the arena.</summary>
    /// <remarks>
    /// The run goes on the free list of its size class. Freeing the last live run empties the arena, which then
    /// hands out runs from the front again rather than keep a scattered free list.
    /// </remarks>
    /// <param name="offset">The run's offset, as <see cref="Alloc"/> returned it.</param>
    /// <param name="sizeClass">The run's size class, as <see cref="Alloc"/> gave it.</param>
    public void Free(int offset, int sizeClass)
    {
        _liveSlots -= CapacityOf(sizeClass);
        if (--_liveRuns == 0)
        {
            _top = 0;
            Array.Clear(_free);
            return;
        }
        Unsafe.WriteUnaligned(ref LinkAt(offset), _free[sizeClass]);
        _free[sizeClass] = offset + 1;
    }

    /// <summary>Gives back the slots above the highest live run.</summary>
    /// <remarks>
    /// Free runs at the top are dropped from the free lists first. Live runs never move, so every offset stays
    /// valid, but <see cref="Items"/> becomes a new array. A trim is rare, so it may allocate.
    /// </remarks>
    /// <param name="headroom">How many slots to keep above the highest live run.</param>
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

        var runs = new (int Offset, int Class)[count];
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

/// <summary>Holds the characters of text nodes: a <see cref="SlotArena{T}"/> of characters.</summary>
/// <param name="initialSlots">The array's first length; at least <see cref="SlotArena{T}.MinCapacity"/>.</param>
internal sealed class TextArena(int initialSlots = 4096) : SlotArena<char>(initialSlots)
{
    /// <summary>Gets the array of characters that every run is a slice of.</summary>
    /// <value>The same array as <see cref="SlotArena{T}.Items"/>.</value>
    public char[] Chars => Items;
}
