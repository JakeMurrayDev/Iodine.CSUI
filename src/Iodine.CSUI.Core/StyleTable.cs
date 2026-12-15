using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Represents styles stored once and shared between nodes, which refer to a style by id.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Interned</b> styles are deduplicated by content: every node with an identical style shares one entry.</item>
/// <item><b>Private</b> styles belong to one node and can be changed in place.</item>
/// <item>Changing a shared style copies it first (copy-on-write). The copy remembers the interned style it
/// came from, so a change that is undone (a row selected, then deselected) can rejoin it.</item>
/// </list>
/// <para>Styles hold no references, so the whole table is a few arrays the GC never has to trace.</para>
/// <para>
/// Content equality is byte equality: identical bytes always mean identical styles, and the rare pair that is equal
/// but not identical, such as -0 and +0, stays unshared.
/// </para>
/// </remarks>
internal sealed class StyleTable
{
    /// <summary>Represents the id of the default style, which is interned and never freed.</summary>
    public const int DefaultId = 1;

    struct Meta
    {
        public int Refs;
        public int Hash;
        public int Next;
        public int Origin;
        public bool Interned;
    }

    Style[] _styles = new Style[64];
    Meta[] _meta = new Meta[64];
    int[] _buckets = new int[64];
    int _top = DefaultId + 1, _free, _live, _interned;

    /// <summary>The fewest lists of grid tracks worth looking through for ones no style uses.</summary>
    internal const int FirstTrackListSweep = 64;

    static int s_numbers;

    /// <summary>A number no other table has, which its lists of grid tracks are marked with.</summary>
    internal readonly int Number = Interlocked.Increment(ref s_numbers);

    /// <summary>How many lists of grid tracks belong to this table's styles, as of the last sweep and those added since.</summary>
    internal int TrackLists;

    /// <summary>The number of lists at which to sweep next.</summary>
    internal int SweepTrackListsAt = FirstTrackListSweep;

    /// <summary>Names the lists of grid tracks the styles here use.</summary>
    internal void UseTrackLists(ref GridTrackLists.Sweep sweep)
    {
        for (int id = DefaultId; id < _top; id++)
        {
            if (_meta[id].Refs > 0)
            {
                sweep.Use(in _styles[id]);
            }
        }
    }

    /// <summary>Initializes a new instance of the <see cref="StyleTable"/> class.</summary>
    /// <remarks>It holds the default style, at <see cref="DefaultId"/>.</remarks>
    public StyleTable()
    {
        _styles[DefaultId] = Style.Default;
        _meta[DefaultId].Refs = 1;
        _live = 1;
        Link(DefaultId, Hash(in _styles[DefaultId]));
    }

    /// <summary>Gets the number of entries in use.</summary>
    /// <value>The number of live entries, the default style included.</value>
    public int LiveCount => _live;

    /// <summary>Gets the number of entries shared by content.</summary>
    /// <value>The number of interned entries.</value>
    public int InternedCount => _interned;

    /// <summary>Gets a style by its id.</summary>
    /// <param name="id">The style's id.</param>
    /// <returns>A reference to the style, valid until the table next adds an entry.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly Style Get(int id) => ref _styles[id];

    /// <summary>Determines whether an entry is shared by content.</summary>
    /// <param name="id">The entry's id.</param>
    /// <returns><see langword="true"/> if the entry is interned; otherwise, <see langword="false"/>.</returns>
    public bool IsInterned(int id) => _meta[id].Interned;

    /// <summary>Gets the number of nodes using an entry.</summary>
    /// <param name="id">The entry's id.</param>
    /// <returns>The number of references to the entry; 0 for a free entry.</returns>
    public int RefCount(int id) => _meta[id].Refs;

    /// <summary>Stores a style as a new private entry, owned by one node.</summary>
    /// <remarks>The style may be one this table holds.</remarks>
    /// <param name="style">The style to store.</param>
    /// <returns>The new entry's id, with one reference.</returns>
    public int AddPrivate(in Style style)
    {
        var copy = style;
        int id = AllocEntry();
        _styles[id] = copy;
        return id;
    }

    /// <summary>Adds a reference to an entry.</summary>
    /// <remarks>The default style is never counted.</remarks>
    /// <param name="id">The entry's id.</param>
    public void AddRef(int id)
    {
        if (id != DefaultId)
        {
            _meta[id].Refs++;
        }
    }

    /// <summary>Takes a reference from an entry, freeing it once none are left.</summary>
    /// <remarks>The default style is never freed.</remarks>
    /// <param name="id">The entry's id.</param>
    public void Release(int id)
    {
        if (id == DefaultId)
        {
            return;
        }

        ref var m = ref _meta[id];
        if (--m.Refs > 0)
        {
            return;
        }

        if (m.Interned)
        {
            Unlink(id);
        }

        m = default;
        m.Next = _free;
        _free = id;
        _live--;
    }

    /// <summary>Gets an entry the caller may change in place.</summary>
    /// <remarks>
    /// An entry with one reference is the caller's own, and comes back itself. Otherwise the caller's reference moves to
    /// a private copy, which remembers the interned style it came from, for <see cref="Reshare"/>.
    /// </remarks>
    /// <param name="id">The id of the entry the caller holds a reference to.</param>
    /// <returns>The id of an entry private to the caller: <paramref name="id"/> itself, or a copy.</returns>
    public int MakeMutable(int id)
    {
        ref var m = ref _meta[id];
        if (id != DefaultId && m.Refs == 1)
        {
            if (m.Interned) { Unlink(id); m.Interned = false; m.Origin = 0; }
            return id;
        }
        int origin = m.Interned ? id : m.Origin;
        int copy = AddPrivate(in _styles[id]);
        _meta[copy].Origin = origin;
        Release(id);
        return copy;
    }

    /// <summary>Shares a private entry with every identical style.</summary>
    /// <param name="id">The id of the entry the caller holds a reference to.</param>
    /// <returns>The id the caller should use from now on; its reference has moved there.</returns>
    public int Intern(int id)
    {
        ref var m = ref _meta[id];
        if (m.Interned)
        {
            return id;
        }

        int hash = Hash(in _styles[id]);
        for (int e = _buckets[hash & (_buckets.Length - 1)]; e != 0; e = _meta[e].Next)
        {
            if (_meta[e].Hash != hash || !Same(e, id))
            {
                continue;
            }

            _meta[e].Refs++;
            Release(id);
            return e;
        }
        m.Origin = 0;
        Link(id, hash);
        return id;
    }

    /// <summary>Rejoins the interned style a private copy came from, if the copy is identical to it again.</summary>
    /// <remarks>It makes one comparison and hashes nothing, so it is cheap enough to call after every bound change.</remarks>
    /// <param name="id">The id of the entry the caller holds a reference to.</param>
    /// <returns>The id the caller should use from now on: the interned style's, or <paramref name="id"/> unchanged.</returns>
    public int Reshare(int id)
    {
        int origin = _meta[id].Origin;
        if (origin == 0 || _meta[id].Interned)
        {
            return id;
        }

        ref var o = ref _meta[origin];
        if (o.Refs == 0 || !o.Interned || !Same(origin, id))
        {
            return id;
        }

        o.Refs++;
        Release(id);
        return origin;
    }

    int AllocEntry()
    {
        int id;
        if (_free != 0)
        {
            id = _free;
            _free = _meta[id].Next;
        }
        else
        {
            if (_top == _styles.Length)
            {
                Array.Resize(ref _styles, _styles.Length * 2);
                Array.Resize(ref _meta, _meta.Length * 2);
            }
            id = _top++;
        }
        _meta[id] = new Meta { Refs = 1 };
        _live++;
        return id;
    }

    void Link(int id, int hash)
    {
        if (_interned + 1 > _buckets.Length * 3 / 4)
        {
            Rehash();
        }

        ref var m = ref _meta[id];
        m.Hash = hash;
        m.Interned = true;
        ref int head = ref _buckets[hash & (_buckets.Length - 1)];
        m.Next = head;
        head = id;
        _interned++;
    }

    void Unlink(int id)
    {
        ref var m = ref _meta[id];
        ref int at = ref _buckets[m.Hash & (_buckets.Length - 1)];
        while (at != id)
        {
            at = ref _meta[at].Next;
        }

        at = m.Next;
        m.Next = 0;
        m.Interned = false;
        _interned--;
    }

    void Rehash()
    {
        var buckets = new int[_buckets.Length * 2];
        for (int id = 1; id < _top; id++)
        {
            ref var m = ref _meta[id];
            if (m.Refs == 0 || !m.Interned)
            {
                continue;
            }

            ref int head = ref buckets[m.Hash & (buckets.Length - 1)];
            m.Next = head;
            head = id;
        }
        _buckets = buckets;
    }

    bool Same(int a, int b) => Bytes(in _styles[a]).SequenceEqual(Bytes(in _styles[b]));

    static ReadOnlySpan<byte> Bytes(in Style s) =>
        MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in s), 1));

    /// <summary>A fast 64-bit multiply-xor hash over the style's bytes, four independent lanes.</summary>
    static int Hash(in Style s)
    {
        var bytes = Bytes(in s);
        var words = MemoryMarshal.Cast<byte, ulong>(bytes);
        const ulong P = 0x9E3779B97F4A7C15;
        ulong h0 = 0x243F6A8885A308D3, h1 = 0x13198A2E03707344, h2 = 0xA4093822299F31D0, h3 = 0x082EFA98EC4E6C89;
        int i = 0;
        for (; i + 4 <= words.Length; i += 4)
        {
            h0 = (h0 ^ words[i]) * P;
            h1 = (h1 ^ words[i + 1]) * P;
            h2 = (h2 ^ words[i + 2]) * P;
            h3 = (h3 ^ words[i + 3]) * P;
        }
        for (; i < words.Length; i++)
        {
            h0 = (h0 ^ words[i]) * P;
        }

        for (int b = words.Length * 8; b < bytes.Length; b++)
        {
            h1 = (h1 ^ bytes[b]) * P;
        }

        ulong h = h0 ^ BitOperations.RotateLeft(h1, 17) ^ BitOperations.RotateLeft(h2, 31) ^ BitOperations.RotateLeft(h3, 47);
        h ^= h >> 29;
        h *= 0xBF58476D1CE4E5B9;
        h ^= h >> 32;
        return (int)h;
    }
}
