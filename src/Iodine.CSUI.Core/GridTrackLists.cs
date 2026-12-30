namespace Iodine.CSUI;

/// <summary>
/// Every list of grid tracks in use, found by its content, so equal lists are one number. A list made as a
/// <see cref="GridTracks"/> value is kept for good, since nothing says when the app is done with it. One that only a
/// store's styles use belongs to that store, which lets it go when a <see cref="Sweep"/> finds no style using it, and
/// its place and arrays go to the next new list with as many tracks: a track dragged across the screen allocates nothing a
/// frame, whatever other grids do meanwhile.
/// </summary>
internal static class GridTrackLists
{
    struct Entry
    {
        public GridTrack[] Tracks;
        public GridLineName[] Names;
        public int Hash, Next, Generation;
        public bool Fill, Subgrid, Used;

        /// <summary>The <see cref="StyleTable.Number"/> of the table it belongs to, or 0 for nobody: a table must not live on here.</summary>
        public int Owner;
    }

    /// <summary>A list, read in place.</summary>
    internal readonly ref struct View(ReadOnlySpan<GridTrack> tracks, ReadOnlySpan<GridLineName> names, bool fill, bool subgrid)
    {
        public readonly ReadOnlySpan<GridTrack> Tracks = tracks;
        public readonly ReadOnlySpan<GridLineName> Names = names;
        public readonly bool Fill = fill, Subgrid = subgrid;
    }

    const int IndexBits = 24, IndexMask = (1 << IndexBits) - 1, Generations = 128;

    static readonly Lock s_gate = new();
    static volatile Entry[] s_entries = [new Entry { Tracks = [], Names = [] }, default, default, default];
    static int[] s_buckets = new int[16];
    static int s_top = 1;

    /// <summary>The first place let go for each number of tracks, so a new list finds an array its size. Long lists share the last.</summary>
    static readonly int[] s_free = new int[17];

    /// <summary>How many lists are held, the empty one aside.</summary>
    internal static int Count
    {
        get
        {
            lock (s_gate)
            {
                int free = 0;
                foreach (int first in s_free)
                {
                    for (int at = first; at != 0; at = s_entries[at].Next)
                    {
                        free++;
                    }
                }

                return s_top - 1 - free;
            }
        }
    }

    /// <summary>How many places there are, the empty list's among them, before the table has to grow.</summary>
    internal static int Room => s_entries.Length;

    /// <summary>The list with this number; the empty one for a number whose list was let go.</summary>
    internal static View At(int id)
    {
        ref readonly var e = ref s_entries[id & IndexMask];
        return e.Generation == id >> IndexBits ? new View(e.Tracks, e.Names, e.Fill, e.Subgrid) : default;
    }

    /// <summary>
    /// The number of the list with this content. A new one belongs to <paramref name="owner"/>; one that another store or
    /// a value asks for too belongs to nobody, and stays.
    /// </summary>
    internal static int Find(ReadOnlySpan<GridTrack> tracks, ReadOnlySpan<GridLineName> names, bool fill, bool subgrid, StyleTable? owner)
    {
        if (tracks.Length == 0 && names.Length == 0 && !fill && !subgrid)
        {
            return 0;
        }

        int hash = Hash(tracks, names, fill, subgrid);
        lock (s_gate)
        {
            var entries = s_entries;
            for (int at = s_buckets[hash & (s_buckets.Length - 1)]; at != 0; at = entries[at].Next)
            {
                ref var e = ref entries[at];
                if (e.Hash != hash || e.Fill != fill || e.Subgrid != subgrid || !Same(e.Tracks, tracks) || !names.SequenceEqual(e.Names))
                {
                    continue;
                }

                if (e.Owner != (owner?.Number ?? 0))
                {
                    e.Owner = 0;
                }

                return at | e.Generation << IndexBits;
            }

            return Add(tracks, names, fill, subgrid, owner, hash);
        }
    }

    static int Add(ReadOnlySpan<GridTrack> tracks, ReadOnlySpan<GridLineName> names, bool fill, bool subgrid, StyleTable? owner, int hash)
    {
        ref int free = ref FreeOf(tracks.Length);
        int at = free;
        if (at != 0)
        {
            free = s_entries[at].Next;
        }
        else
        {
            if (s_top == s_entries.Length)
            {
                Grow();
            }

            at = s_top++;
        }

        ref var e = ref s_entries[at];
        if (e.Tracks?.Length == tracks.Length)
        {
            tracks.CopyTo(e.Tracks);
        }
        else
        {
            e.Tracks = tracks.ToArray();
        }

        e.Names = names.Length == 0 ? [] : names.ToArray();
        (e.Fill, e.Subgrid, e.Used, e.Hash, e.Owner) = (fill, subgrid, false, hash, owner?.Number ?? 0);
        if (owner is not null)
        {
            owner.TrackLists++;
        }

        ref int bucket = ref s_buckets[hash & (s_buckets.Length - 1)];
        e.Next = bucket;
        bucket = at;
        return at | e.Generation << IndexBits;
    }

    static ref int FreeOf(int tracks) => ref s_free[Math.Min(tracks, s_free.Length - 1)];

    /// <summary>Makes room for twice as many. Only lists in use go in the new buckets: those let go keep their own chains.</summary>
    static void Grow()
    {
        if (s_top > IndexMask / 2)
        {
            throw new InvalidOperationException("Iodine: Too many different lists of grid tracks are kept as GridTracks values. Give nodes the tracks themselves for sizes that change.");
        }

        var grown = new Entry[s_entries.Length * 2];
        s_entries.CopyTo(grown, 0);
        var buckets = new int[grown.Length * 2];
        foreach (int first in s_buckets)
        {
            for (int at = first, next; at != 0; at = next)
            {
                ref var e = ref grown[at];
                next = e.Next;
                ref int bucket = ref buckets[e.Hash & (buckets.Length - 1)];
                e.Next = bucket;
                bucket = at;
            }
        }

        s_buckets = buckets;
        s_entries = grown;
    }

    /// <summary>
    /// Lets go of the lists of a store that none of its styles uses: name each one in use with <see cref="Sweep.Use(in Style)"/>,
    /// then dispose it.
    /// </summary>
    internal ref struct Sweep
    {
        readonly StyleTable _owner;
        Lock.Scope _held;

        public Sweep(StyleTable owner)
        {
            _owner = owner;
            _held = s_gate.EnterScope();
        }

        public readonly void Use(in Style style)
        {
            Use(style.Columns);
            Use(style.Rows);
        }

        static void Use(GridTracks tracks)
        {
            if (tracks.Id != 0)
            {
                s_entries[tracks.Id & IndexMask].Used = true;
            }
        }

        public void Dispose()
        {
            int kept = 0, owner = _owner.Number;
            for (int at = 1; at < s_top; at++)
            {
                ref var e = ref s_entries[at];
                if (e.Used || e.Owner != owner)
                {
                    kept += e.Owner == owner ? 1 : 0;
                    e.Used = false;
                    continue;
                }

                Unlink(at);
                e.Generation = (e.Generation + 1) % Generations;
                e.Owner = 0;
                ref int free = ref FreeOf(e.Tracks.Length);
                e.Next = free;
                free = at;
            }

            _owner.TrackLists = kept;
            _owner.SweepTrackListsAt = Math.Max(StyleTable.FirstTrackListSweep, kept * 2);
            _held.Dispose();
        }

        static void Unlink(int at)
        {
            ref int from = ref s_buckets[s_entries[at].Hash & (s_buckets.Length - 1)];
            while (from != at)
            {
                from = ref s_entries[from].Next;
            }

            from = s_entries[at].Next;
        }
    }

    static bool Same(ReadOnlySpan<GridTrack> a, ReadOnlySpan<GridTrack> b)
    {
        if (a.Length != b.Length)
        {
            return false;
        }

        for (int i = 0; i < a.Length; i++)
        {
            if (a[i].MinKind != b[i].MinKind || a[i].MaxKind != b[i].MaxKind || Bits(a[i].Min) != Bits(b[i].Min) || Bits(a[i].Max) != Bits(b[i].Max))
            {
                return false;
            }
        }

        return true;
    }

    static int Bits(float v) => BitConverter.SingleToInt32Bits(v);

    static int Hash(ReadOnlySpan<GridTrack> tracks, ReadOnlySpan<GridLineName> names, bool fill, bool subgrid)
    {
        const uint Prime = 16777619;
        uint h = 2166136261 ^ (fill ? 1u : 0) ^ (subgrid ? 2u : 0);
        foreach (ref readonly var t in tracks)
        {
            h = (h ^ (uint)t.MinKind ^ (uint)t.MaxKind << 8) * Prime;
            h = (h ^ (uint)Bits(t.Min)) * Prime;
            h = (h ^ (uint)Bits(t.Max)) * Prime;
        }

        foreach (var n in names)
        {
            h = (h ^ (uint)n.Line ^ (uint)n.Name << 16) * Prime;
        }

        h ^= h >> 15;
        h *= 0x85EBCA6B;
        return (int)(h ^ h >> 13);
    }
}
