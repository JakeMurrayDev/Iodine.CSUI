using System.Buffers.Binary;
using System.Buffers.Text;
using System.Text;

namespace Iodine.CSUI.Fathom;

/// <summary>
/// The commits of a repository in the order git lists them, about 100 bytes each. One background thread adds what git
/// writes; the UI thread reads the rows it has been told of (see <see cref="Parse"/>).
/// </summary>
/// <remarks>
/// A commit is known by its row, its place in the list, and before that by an id, given when its hash is first seen, which
/// for a parent is before its row comes. Hashes are kept as bytes and found through a table of ids, with no object a commit.
/// </remarks>
sealed class CommitLog
{
    /// <summary>What git is asked for: hash, parents, seconds, author, address, subject.</summary>
    public const string Format = "--format=%H%x00%P%x00%at%x00%an%x00%ae%x00%s";

    /// <summary>The rows between two lane snapshots, from which a page of the graph is worked out again.</summary>
    public const int PageRows = 256;

    public const int MostSubject = 1000;
    const int HashesABlock = 2048;

    struct Row
    {
        public int Id, Author, Text, Parents;
        public uint Time;
        public ushort Length, ParentCount;
    }

    readonly Chunks<Row> _rows = new();
    readonly ByteChunks _text = new();
    readonly Chunks<byte[]> _hashes = new(6);
    readonly Chunks<int> _rowOf = new();
    readonly Chunks<int> _parents = new();
    readonly Chunks<int[]> _lanes = new(8);
    readonly Lanes _state = new();
    readonly Dictionary<string, int> _authorIndex = new(StringComparer.Ordinal);
    readonly Chunks<(string Name, string Address)> _authors = new(8);
    readonly Lock _finding = new();
    readonly byte[] _binary = new byte[32];
    int[] _table = new int[1 << 10];
    int _hashSize;
    byte[] _rest = [];
    int _restLength;
    (byte[] Bytes, int Author) _lastAuthor = ([], -1);

    /// <summary>How many commits have been read so far. Only the thread that parses reads it.</summary>
    public int Read => _rows.Count;

    /// <summary>The most lanes the graph has needed at once.</summary>
    public int MostLanes { get; private set; }

    /// <summary>Takes the next bytes git wrote, which may end anywhere.</summary>
    public void Parse(ReadOnlySpan<byte> bytes)
    {
        lock (_finding)
        {
            if (_restLength > 0)
            {
                int end = bytes.IndexOf((byte)'\n');
                if (end < 0)
                {
                    Keep(bytes);
                    return;
                }

                Keep(bytes[..end]);
                Commit(_rest.AsSpan(0, _restLength));
                _restLength = 0;
                bytes = bytes[(end + 1)..];
            }

            int next;
            while ((next = bytes.IndexOf((byte)'\n')) >= 0)
            {
                Commit(bytes[..next]);
                bytes = bytes[(next + 1)..];
            }

            Keep(bytes);
        }
    }

    void Keep(ReadOnlySpan<byte> bytes)
    {
        if (_restLength + bytes.Length > _rest.Length)
        {
            Array.Resize(ref _rest, Math.Max(_restLength + bytes.Length, _rest.Length * 2));
        }

        bytes.CopyTo(_rest.AsSpan(_restLength));
        _restLength += bytes.Length;
    }

    static ReadOnlySpan<byte> Field(ref ReadOnlySpan<byte> line)
    {
        int end = line.IndexOf((byte)0);
        if (end < 0)
        {
            throw new GitException("git log wrote a line Fathom can't read");
        }

        var field = line[..end];
        line = line[(end + 1)..];
        return field;
    }

    void Commit(ReadOnlySpan<byte> line)
    {
        var hash = Field(ref line);
        var parents = Field(ref line);
        var time = Field(ref line);
        int address = line.IndexOf((byte)0) + 1;
        int author = AuthorOf(line[..(address + line[address..].IndexOf((byte)0))], address - 1);
        Field(ref line);
        Field(ref line);
        var subject = line.Length > MostSubject ? line[..MostSubject] : line;
        Utf8Parser.TryParse(time, out long seconds, out _);
        int row = _rows.Count, id = IdOf(hash);
        _rowOf[id] = row;
        int first = _parents.Count, count = 0;
        while (parents.Length > 0)
        {
            int end = parents.IndexOf((byte)' ');
            _parents.Add(IdOf(end < 0 ? parents : parents[..end]));
            count++;
            parents = end < 0 ? default : parents[(end + 1)..];
        }

        _rows.Add(new Row
        {
            Id = id,
            Author = author,
            Text = _text.Add(subject),
            Length = (ushort)subject.Length,
            Parents = first,
            ParentCount = (ushort)Math.Min(count, ushort.MaxValue),
            Time = (uint)Math.Clamp(seconds, 0, uint.MaxValue),
        });
        if (row % PageRows == 0)
        {
            _lanes.Add(_state.Snapshot());
        }

        _state.Step(this, row, null);
        MostLanes = Math.Max(MostLanes, _state.Count);
    }

    int AuthorOf(ReadOnlySpan<byte> bytes, int nameLength)
    {
        if (_lastAuthor.Author >= 0 && bytes.SequenceEqual(_lastAuthor.Bytes))
        {
            return _lastAuthor.Author;
        }

        string key = Encoding.UTF8.GetString(bytes);
        if (!_authorIndex.TryGetValue(key, out int author))
        {
            author = _authors.Count;
            _authors.Add((Encoding.UTF8.GetString(bytes[..nameLength]), Encoding.UTF8.GetString(bytes[(nameLength + 1)..])));
            _authorIndex.Add(key, author);
        }

        _lastAuthor = (bytes.ToArray(), author);
        return author;
    }

    int IdOf(ReadOnlySpan<byte> hex)
    {
        if (_hashSize == 0)
        {
            _hashSize = hex.Length / 2;
        }

        if (hex.Length != _hashSize * 2 || Convert.FromHexString(hex, _binary, out _, out _) != System.Buffers.OperationStatus.Done)
        {
            throw new GitException("git log wrote a hash Fathom can't read");
        }

        var hash = _binary.AsSpan(0, _hashSize);
        int slot = Slot(_table, hash);
        if (_table[slot] != 0)
        {
            return _table[slot] - 1;
        }

        int id = _rowOf.Count;
        _rowOf.Add(-1);
        if (id % HashesABlock == 0)
        {
            _hashes.Add(new byte[HashesABlock * _hashSize]);
        }

        hash.CopyTo(HashAt(id));

        _table[slot] = id + 1;
        if ((id + 1) * 3L > _table.Length * 2L)
        {
            var table = new int[_table.Length * 2];
            for (int i = 0; i <= id; i++)
            {
                table[Slot(table, HashAt(i))] = i + 1;
            }

            _table = table;
        }

        return id;
    }

    Span<byte> HashAt(int id) => _hashes[id / HashesABlock].AsSpan(id % HashesABlock * _hashSize, _hashSize);

    int Slot(int[] table, ReadOnlySpan<byte> hash)
    {
        int slot = BinaryPrimitives.ReadInt32LittleEndian(hash) & (table.Length - 1);
        while (table[slot] != 0 && !HashAt(table[slot] - 1).SequenceEqual(hash))
        {
            slot = (slot + 1) & (table.Length - 1);
        }

        return slot;
    }

    /// <summary>The row of the commit with a hash, or -1 while git hasn't listed it.</summary>
    public int Find(ReadOnlySpan<char> hex)
    {
        Span<byte> hash = stackalloc byte[32];
        lock (_finding)
        {
            if (_hashSize == 0 || hex.Length != _hashSize * 2 || Convert.FromHexString(hex, hash, out _, out _) != System.Buffers.OperationStatus.Done)
            {
                return -1;
            }

            int found = _table[Slot(_table, hash[.._hashSize])];
            return found == 0 ? -1 : _rowOf[found - 1];
        }
    }

    /// <summary>How many letters a hash has, once a commit has been read.</summary>
    public int HashLength => _hashSize * 2;

    /// <summary>Writes a commit's hash, or as much of it as there is room for.</summary>
    public void WriteHash(int row, Span<char> into)
    {
        var hash = HashAt(_rows[row].Id);
        for (int i = 0; i < into.Length; i++)
        {
            int half = (i & 1) == 0 ? hash[i / 2] >> 4 : hash[i / 2] & 15;
            into[i] = (char)(half < 10 ? '0' + half : 'a' + half - 10);
        }
    }

    public string HashOf(int row) => string.Create(_hashSize * 2, (Log: this, row), static (s, of) => of.Log.WriteHash(of.row, s));

    public ReadOnlySpan<byte> SubjectOf(int row) => _text.Get(_rows[row].Text, _rows[row].Length);

    public (string Name, string Address) AuthorOf(int row) => _authors[_rows[row].Author];

    public DateTime TimeOf(int row) => DateTime.UnixEpoch.AddSeconds(_rows[row].Time);

    public int ParentCountOf(int row) => _rows[row].ParentCount;

    /// <summary>The row of one of a commit's parents, or -1 when git hasn't listed it (yet, or ever in a shallow clone).</summary>
    public int ParentOf(int row, int parent) => _rowOf[_parents[_rows[row].Parents + parent]];

    internal int IdAt(int row) => _rows[row].Id;

    internal int ParentIdAt(int row, int parent) => _parents[_rows[row].Parents + parent];

    /// <summary>Works out the graph of a page of rows again, from the lanes kept at its start.</summary>
    /// <param name="page">Which page, of <see cref="PageRows"/> rows.</param>
    /// <param name="rows">How many rows have been read.</param>
    /// <param name="into">What to fill.</param>
    public void ReadGraph(int page, int rows, GraphPage into)
    {
        into.Begin(page);
        into.Lanes.Restore(_lanes[page]);
        int end = Math.Min(rows, (page + 1) * PageRows);
        for (int row = page * PageRows; row < end; row++)
        {
            into.Lanes.Step(this, row, into);
        }
    }
}
