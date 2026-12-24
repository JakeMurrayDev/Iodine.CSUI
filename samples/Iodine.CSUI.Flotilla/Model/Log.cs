namespace Iodine.CSUI.Flotilla;

/// <summary>A message by where it is: its channel's log, and its place in it.</summary>
readonly record struct Spot(Log Log, int Index);

/// <summary>The messages of a channel, of which it keeps the pages that were looked at lately.</summary>
sealed class Log
{
    /// <summary>Messages next to each other that are asked for together.</summary>
    internal sealed class Page(Log log, int number)
    {
        public Log Log { get; } = log;

        public int Number { get; } = number;

        public Message?[] Messages { get; } = new Message?[Harbor.PageSize];

        public Signal<int> Version { get; } = new(0);

        /// <summary>Asked for, and not here yet.</summary>
        public bool Asked { get; set; }

        /// <summary>The server has more of it than this.</summary>
        public bool Behind { get; set; } = true;

        public long Used { get; set; }
    }

    readonly Fleet _fleet;
    readonly Dictionary<int, Page> _pages = [];
    readonly Signal<IReadOnlyList<Spot>> _spots;

    public Log(Fleet fleet, ChannelState channel)
    {
        (_fleet, Channel, Count) = (fleet, channel, channel.Shape.Count);
        _spots = new(new Spots(this, Count));
    }

    public ChannelState Channel { get; }

    /// <summary>Every message's spot, whether or not the message is here.</summary>
    public IReadOnlyList<Spot> All => _spots.Value;

    public int Count { get; private set; }

    /// <summary>The message at a place, or <see langword="null"/> until it is here: reading it asks for it.</summary>
    public Message? At(int index)
    {
        if (index < 0 || index >= Count)
        {
            return null;
        }

        var page = PageOf(index / Harbor.PageSize);
        _ = page.Version.Value;
        var message = page.Messages[index % Harbor.PageSize];
        if (page.Behind && !page.Asked)
        {
            page.Asked = true;
            _fleet.Link.AskPage(Channel.Shape.Id, page.Number);
        }

        return message;
    }

    Page PageOf(int number)
    {
        if (!_pages.TryGetValue(number, out var page))
        {
            _pages[number] = page = new Page(this, number);
            _fleet.Keep(page);
        }

        page.Used = _fleet.Now;
        return page;
    }

    internal void Forget(Page page) => _pages.Remove(page.Number);

    /// <summary>A page came.</summary>
    public void Take(int number, Message[] messages)
    {
        if (!_pages.TryGetValue(number, out var page))
        {
            return;
        }

        messages.CopyTo(page.Messages, 0);
        (page.Asked, page.Behind) = (false, false);
        page.Version.Value++;
        Grow((number * Harbor.PageSize) + messages.Length);
    }

    /// <summary>Something was said in the channel while it is looked at.</summary>
    public void Add(Message message)
    {
        if (message.Id == Count && Count % Harbor.PageSize == 0)
        {
            // the first of a page, which is all there is of it, so there is nothing to ask for
            PageOf(Count / Harbor.PageSize).Behind = false;
        }

        if (_pages.TryGetValue(message.Id / Harbor.PageSize, out var page))
        {
            page.Messages[message.Id % Harbor.PageSize] = message;
            page.Version.Value++;
        }

        Grow(message.Id + 1);
    }

    /// <summary>Something was said in the channel, and what it was will be asked for when it is looked at.</summary>
    public void Miss()
    {
        if (_pages.TryGetValue(Count / Harbor.PageSize, out var page))
        {
            page.Behind = true;
            page.Version.Value++;
        }

        Grow(Count + 1);
    }

    void Grow(int count)
    {
        if (count > Count)
        {
            Count = count;
            _spots.Value = new Spots(this, count);
        }
    }

    public void React(int id, int emoji, bool mine)
    {
        if (_pages.TryGetValue(id / Harbor.PageSize, out var page) && page.Messages[id % Harbor.PageSize] is { } message)
        {
            page.Messages[id % Harbor.PageSize] = message with { Reactions = Harbor.After(message.Reactions, emoji, mine) };
            page.Version.Value++;
        }
    }

    sealed class Spots(Log log, int count) : IReadOnlyList<Spot>
    {
        public int Count => count;

        public Spot this[int index] => new(log, index);

        public IEnumerator<Spot> GetEnumerator()
        {
            for (int i = 0; i < count; i++)
            {
                yield return this[i];
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
