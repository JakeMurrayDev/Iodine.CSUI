namespace Iodine.CSUI.Flotilla;

/// <summary>What a line of the list of people is.</summary>
enum LineKind : byte
{
    Crew,
    Here,
    Gone,
    Person,
}

/// <summary>A line of the list of people: a heading over a group with how many are in it, or someone.</summary>
/// <param name="Of">Whose people. A row may still show a line of one community as the next one opens, and a place means someone else there.</param>
/// <param name="Kind">Which.</param>
/// <param name="At">The person's place among the community's members, or how many a heading is over.</param>
readonly record struct RosterLine(Roster Of, LineKind Kind, int At);

/// <summary>
/// The people of a community in groups: the crew who are there, the others who are, and those who aren't, each in the order
/// of their names. A hundred thousand people come and go hundreds of times a second, so what is kept is not three lists but
/// which group each person is in, with a tree of counts for each: who is where in a group, and moving someone to another
/// one, both take a few steps.
/// </summary>
sealed class Roster : IReadOnlyList<RosterLine>
{
    const int Groups = 3;

    readonly Member[] _members;
    readonly int[][] _trees = new int[Groups][];
    readonly int[] _counts = new int[Groups];
    readonly int _top;
    int _loaded;

    public Roster(int members)
    {
        _members = new Member[members];
        for (int g = 0; g < Groups; g++)
        {
            _trees[g] = new int[members + 1];
        }

        for (_top = 1; _top * 2 <= members; _top *= 2)
        {
        }
    }

    /// <summary>Changes when anybody does.</summary>
    public Signal<int> Version { get; } = new(0);

    /// <summary>How many people are there.</summary>
    public int Here => _counts[0] + _counts[1];

    public bool IsWhole => _loaded == _members.Length;

    public Member At(int place) => _members[place];

    static int GroupOf(Member m) => m.Presence == Attendance.Offline ? 2 : m.Crew ? 0 : 1;

    /// <summary>Takes the members that come next, in the order of their names.</summary>
    public void Add(int first, Member[] members)
    {
        // or an answer to an earlier question, whose list was let go of before it was whole
        if (first != _loaded)
        {
            return;
        }

        for (int i = 0; i < members.Length; i++)
        {
            _members[first + i] = members[i];
            Move(first + i, GroupOf(members[i]), 1);
        }

        _loaded += members.Length;
        Version.Value++;
    }

    /// <summary>Someone comes or goes.</summary>
    public void Set(int place, Attendance presence)
    {
        if (place >= _loaded)
        {
            return;
        }

        var was = _members[place];
        var now = _members[place] = was with { Presence = presence };
        if (GroupOf(was) != GroupOf(now))
        {
            Move(place, GroupOf(was), -1);
            Move(place, GroupOf(now), 1);
        }

        Version.Value++;
    }

    void Move(int place, int group, int by)
    {
        _counts[group] += by;
        int[] tree = _trees[group];
        for (int i = place + 1; i < tree.Length; i += i & -i)
        {
            tree[i] += by;
        }
    }

    /// <summary>The place of a group's person, by how many of the group come before.</summary>
    int PlaceOf(int group, int before)
    {
        int[] tree = _trees[group];
        int at = 0;
        for (int step = _top; step > 0; step /= 2)
        {
            if (at + step < tree.Length && tree[at + step] <= before)
            {
                at += step;
                before -= tree[at];
            }
        }

        return at;
    }

    public int Count
    {
        get
        {
            int lines = 0;
            foreach (int count in _counts)
            {
                lines += count > 0 ? count + 1 : 0;
            }

            return lines;
        }
    }

    public RosterLine this[int index]
    {
        get
        {
            for (int g = 0; g < Groups; g++)
            {
                if (_counts[g] == 0)
                {
                    continue;
                }

                if (index == 0)
                {
                    return new RosterLine(this, (LineKind)g, _counts[g]);
                }

                if (index <= _counts[g])
                {
                    return new RosterLine(this, LineKind.Person, PlaceOf(g, index - 1));
                }

                index -= _counts[g] + 1;
            }

            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    public IEnumerator<RosterLine> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
