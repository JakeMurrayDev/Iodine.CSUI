using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>
/// Styles stored once and shared between nodes. A node refers to a style by id.
/// <list type="bullet">
/// <item><b>Interned</b> styles are deduplicated by content: every node with an identical style shares one entry.</item>
/// <item><b>Private</b> styles belong to one node and can be changed in place.</item>
/// <item>Changing a shared style copies it first (copy-on-write). The copy remembers the interned style it
/// came from, so a change that is undone (a row selected, then deselected) can rejoin it.</item>
/// </list>
/// Styles hold no references, so the whole table is a few arrays the GC never has to trace.
/// Content equality is byte equality: identical bytes always mean identical styles, and the rare
/// equal-but-not-identical pair (say, -0 and +0) just stays unshared.
/// </summary>
public sealed class StyleTable
{
    /// <summary>The default style, interned and never freed.</summary>
    public const int DefaultId = 1;

    struct Meta
    {
        public int Refs;      // nodes using this entry; 0 = free
        public int Hash;      // valid while interned
        public int Next;      // next entry in the hash bucket, or the next free entry
        public int Origin;    // private copies: the interned entry they were copied from (0 = none)
        public bool Interned;
    }

    Style[] _styles = new Style[64];
    Meta[] _meta = new Meta[64];
    int[] _buckets = new int[64];      // power of two; 0 = empty
    int _top = DefaultId + 1, _free, _live, _interned;

    public StyleTable()
    {
        _styles[DefaultId] = Style.Default;
        _meta[DefaultId].Refs = 1;
        _live = 1;
        Link(DefaultId, Hash(in _styles[DefaultId]));
    }

    public int LiveCount => _live;
    public int InternedCount => _interned;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly Style Get(int id) => ref _styles[id];

    public bool IsInterned(int id) => _meta[id].Interned;
    public int RefCount(int id) => _meta[id].Refs;

    // ------------------------------------------------------------------ ownership

    /// <summary>Store <paramref name="style"/> as a new private entry owned by one node.</summary>
    public int AddPrivate(in Style style)
    {
        var copy = style;              // the source may live in this table, which can grow below
        int id = AllocEntry();
        _styles[id] = copy;
        return id;
    }

    public void AddRef(int id)
    {
        if (id != DefaultId)
        {
            _meta[id].Refs++;
        }
    }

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

    /// <summary>Return an entry the caller may change in place: <paramref name="id"/> itself when it is
    /// private to the caller, otherwise a private copy (the caller's reference moves to the copy).</summary>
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

    /// <summary>Share a private entry with every identical style: returns the id the caller should use.</summary>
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

    /// <summary>If a private copy is identical again to the interned style it came from, rejoin it.
    /// One comparison, no hashing, so it is cheap enough to call after every bound change.</summary>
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

    /// <summary>Free everything except the default style (for trees rebuilt every frame).</summary>
    public void Clear()
    {
        if (_interned > 1)
        {
            Array.Clear(_buckets);
        }

        Array.Clear(_meta, DefaultId + 1, _top - DefaultId - 1);
        _top = DefaultId + 1;
        _free = 0;
        _live = 1;
        if (_interned > 1)
        {
            _interned = 0;
            Link(DefaultId, _meta[DefaultId].Hash);
        }
    }

    // ------------------------------------------------------------------ internals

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
