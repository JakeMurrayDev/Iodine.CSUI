namespace Iodine.CSUI.Fathom;

/// <summary>
/// A list that only grows, kept in blocks that never move: one thread adds while another reads what was already added.
/// The reader learns how much that is by other means, such as a signal set once a batch is in.
/// </summary>
sealed class Chunks<T>(int bits = 12)
{
    T[][] _blocks = [];

    /// <summary>How many items there are. Only the adding thread reads it.</summary>
    public int Count { get; private set; }

    public ref T this[int i] => ref Volatile.Read(ref _blocks)[i >> bits][i & ((1 << bits) - 1)];

    public ref T Add(T item)
    {
        int i = Count, block = i >> bits;
        if (block == _blocks.Length)
        {
            var blocks = new T[block + 1][];
            _blocks.CopyTo(blocks, 0);
            blocks[block] = new T[1 << bits];
            Volatile.Write(ref _blocks, blocks);
        }

        ref T at = ref _blocks[block][i & ((1 << bits) - 1)];
        at = item;
        Count = i + 1;
        return ref at;
    }
}

/// <summary>Short runs of bytes one after another, each whole in one block of 64 KB. An address is a block and an offset.</summary>
sealed class ByteChunks
{
    const int Size = 1 << 16;

    readonly Chunks<byte[]> _blocks = new(6);
    int _used = Size;

    public int Add(ReadOnlySpan<byte> bytes)
    {
        if (_used + bytes.Length > Size)
        {
            _blocks.Add(new byte[Size]);
            _used = 0;
        }

        int block = _blocks.Count - 1, at = (block << 16) | _used;
        bytes.CopyTo(_blocks[block].AsSpan(_used));
        _used += bytes.Length;
        return at;
    }

    public ReadOnlySpan<byte> Get(int at, int length) => _blocks[(int)((uint)at >> 16)].AsSpan(at & (Size - 1), length);
}
