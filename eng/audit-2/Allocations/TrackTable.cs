using System.Numerics;
using System.Runtime.InteropServices;

namespace Harbor.Allocations;

/// <summary>
/// <c>GridTracks</c>' table looked up by the tracks themselves, not by a string made from them. Only a list never seen
/// before allocates. An illustration of the fix, not the fix: it keeps every list, so a track that animates still
/// needs to live on its node.
/// </summary>
public sealed class TrackTable
{
    readonly List<Iodine.CSUI.GridTrack[]> _lists = [];
    readonly int[] _buckets = new int[256];
    int[] _next = new int[16];

    public int Count => _lists.Count;

    [AllocationFree]
    public int Repeat(int count, Iodine.CSUI.GridTrack track)
    {
        Span<Iodine.CSUI.GridTrack> tracks = stackalloc Iodine.CSUI.GridTrack[Math.Min(count, 64)];
        tracks.Fill(track);
        return Find(tracks);
    }

    [AllocationFree]
    int Find(ReadOnlySpan<Iodine.CSUI.GridTrack> tracks)
    {
        uint hash = 2166136261;
        foreach (byte b in MemoryMarshal.AsBytes(tracks))
        {
            hash = (hash ^ b) * 16777619;
        }

        for (int at = _buckets[hash & (_buckets.Length - 1)]; at != 0; at = _next[at])
        {
            if (Same(at, tracks))
            {
                return at;
            }
        }

        return Add(tracks, hash);
    }

    [MayAllocate("never: it compares a kept list in place")]
    bool Same(int at, ReadOnlySpan<Iodine.CSUI.GridTrack> tracks) => MemoryMarshal.AsBytes(_lists[at - 1].AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(tracks));

    [MayAllocate("a list seen for the first time is kept")]
    int Add(ReadOnlySpan<Iodine.CSUI.GridTrack> tracks, uint hash)
    {
        _lists.Add(tracks.ToArray());
        int id = _lists.Count;
        if (id >= _next.Length)
        {
            Array.Resize(ref _next, (int)BitOperations.RoundUpToPowerOf2((uint)id + 1));
        }

        ref int bucket = ref _buckets[hash & (_buckets.Length - 1)];
        _next[id] = bucket;
        bucket = id;
        return id;
    }
}
