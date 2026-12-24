using System.Diagnostics;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>A channel, as the app knows it.</summary>
sealed class ChannelState
{
    public ChannelState(CommunityState community, ChannelShape shape)
    {
        (Community, Shape, Unread) = (community, shape, new(shape.Unread));
        People = [.. shape.People.Select(static p => new Speaker(p.Person, p.Name))];
    }

    public CommunityState Community { get; }

    public ChannelShape Shape { get; }

    /// <summary>How many messages came since it was last looked at.</summary>
    public Signal<int> Unread { get; }

    /// <summary>How many of them speak to the person using the app.</summary>
    public Signal<int> Mentions { get; } = new(0);

    public TypingList Typing { get; } = new();

    /// <summary>Who is in it, for a channel people talk in.</summary>
    public Speaker[] People { get; }

    /// <summary>Its messages, once it has been looked at.</summary>
    public Log? Log { get; set; }
}

/// <summary>Someone in a call.</summary>
sealed class Speaker(int person, string name)
{
    public int Person => person;

    public string Name => name;

    public Signal<bool> Speaks { get; } = new(false);
}

/// <summary>Who is writing in a channel. Nobody says when they stop, so each is there for a few seconds from the last time.</summary>
sealed class TypingList
{
    public const int Lasts = 5, Named = 3;

    readonly List<(Someone Who, long Until)> _people = [];

    /// <summary>Changes when anybody starts or stops.</summary>
    public Signal<int> Count { get; } = new(0);

    public Signal<int> Version { get; } = new(0);

    public Someone this[int index] => _people[index].Who;

    public void Add(Someone who, long until)
    {
        int at = _people.FindIndex(p => p.Who.Person == who.Person);
        if (at >= 0)
        {
            _people[at] = (who, until);
            return;
        }

        _people.Add((who, until));
        Told();
    }

    /// <summary>Lets go of those whose time is up, and of someone whose message came.</summary>
    /// <returns>Whether anyone is left.</returns>
    public bool Sweep(long now, int person = -1)
    {
        int kept = 0;
        for (int i = 0; i < _people.Count; i++)
        {
            if (_people[i].Until > now && _people[i].Who.Person != person)
            {
                _people[kept++] = _people[i];
            }
        }

        if (kept < _people.Count)
        {
            _people.RemoveRange(kept, _people.Count - kept);
            Told();
        }

        return kept > 0;
    }

    void Told()
    {
        Count.Value = _people.Count;
        Version.Value++;
    }
}

/// <summary>A community, as the app knows it.</summary>
sealed class CommunityState
{
    public CommunityState(CommunityShape shape)
    {
        Shape = shape;
        Channels = [.. shape.Channels.Select(c => new ChannelState(this, c))];
        Emoji = [.. shape.Emoji.Select(static name => ":" + name + ":")];
        Open = Channels[0];
        Unread = new(Channels.Count(static c => c.Unread.Peek() > 0));
    }

    public CommunityShape Shape { get; }

    public ChannelState[] Channels { get; }

    /// <summary>The names of its emoji, between colons.</summary>
    public string[] Emoji { get; }

    /// <summary>The channel looked at last.</summary>
    public ChannelState Open { get; set; }

    /// <summary>How many of its channels have something new.</summary>
    public Signal<int> Unread { get; }

    public Signal<int> Mentions { get; } = new(0);

    /// <summary>Its people, once it has been looked at.</summary>
    public Roster? People { get; set; }
}

/// <summary>Everything the app knows of what is on the server: what it was told, and what it asked for.</summary>
sealed class Fleet
{
    /// <summary>How many pages of messages are kept, over all channels.</summary>
    const int MostPages = 240;

    /// <summary>How many communities' people are kept.</summary>
    const int MostRosters = 4;

    readonly List<Log.Page> _pages = [];
    readonly List<CommunityState> _peopled = [];
    readonly HashSet<ChannelState> _typing = [];
    readonly Signal<ChannelState?> _open = Signal<ChannelState?>(null);
    readonly Signal<IReadOnlyList<CommunityState>> _communities = Signal<IReadOnlyList<CommunityState>>([]);
    ChannelState[] _channels = [];
    TimerHandle _sweep;
    bool _sweeping;

    public Fleet()
    {
        Pictures = new PictureStore(this);
        Call = new Call(this);
    }

    /// <summary>The server. It is set once, before anything else happens.</summary>
    public ILink Link { get; set; } = null!;

    public PictureStore Pictures { get; }

    public Call Call { get; }

    public Meter Meter { get; } = new();

    public IReadOnlyList<CommunityState> Communities => _communities.Value;

    /// <summary>The channel that is looked at.</summary>
    public ChannelState? Open => _open.Value;

    /// <summary>Why the server is gone, when it is.</summary>
    public Signal<string?> Trouble { get; } = Signal<string?>(null);

    /// <summary>Counts what is used, to tell what was used last.</summary>
    public long Now { get; private set; }

    public ChannelState ChannelOf(int id) => _channels[id];

    /// <summary>An emoji's name, between colons.</summary>
    public string EmojiName(int emoji) => _communities.Peek()[emoji / World.EmojiPerCommunity].Emoji[emoji % World.EmojiPerCommunity];

    /// <summary>Goes to a channel.</summary>
    public void LookAt(ChannelState channel)
    {
        if (channel == _open.Peek())
        {
            return;
        }

        Now++;
        using var together = BatchScope();
        Link.LookAt(channel.Shape.Id);
        var community = channel.Community;
        community.Open = channel;
        if (community.People is null)
        {
            community.People = new Roster(community.Shape.Members);
            Link.AskMembers(community.Shape.Id);
        }

        _peopled.Remove(community);
        _peopled.Add(community);
        if (_peopled.Count > MostRosters)
        {
            _peopled[0].People = null;
            _peopled.RemoveAt(0);
        }

        channel.Log ??= new Log(this, channel);
        Seen(channel);
        _open.Value = channel;
    }

    static void Seen(ChannelState channel)
    {
        if (channel.Unread.Peek() > 0)
        {
            channel.Community.Unread.Value--;
            channel.Unread.Value = 0;
        }

        if (channel.Mentions.Peek() is > 0 and var mentions)
        {
            channel.Community.Mentions.Value -= mentions;
            channel.Mentions.Value = 0;
        }
    }

    public void Say(string words)
    {
        if (_open.Peek() is { } channel && words.Trim() is { Length: > 0 } said)
        {
            Link.Say(channel.Shape.Id, said);
        }
    }

    public void React(Spot spot, int emoji) => Link.React(spot.Log.Channel.Shape.Id, spot.Index, emoji);

    /// <summary>Takes what the server said since the last time.</summary>
    public void Take(List<Event> events)
    {
        Now++;
        using var together = BatchScope();
        foreach (var happened in events)
        {
            Take(happened);
            Meter.Took(happened.Sent);
        }
    }

    void Take(Event happened)
    {
        switch (happened)
        {
            case Welcomed e:
                CommunityState[] all = [.. e.Communities.Select(static c => new CommunityState(c))];
                _channels = [.. all.SelectMany(static c => c.Channels)];
                _communities.Value = all;
                LookAt(all[0].Open);
                break;
            case PageCame e:
                _channels[e.Channel].Log?.Take(e.Page, e.Messages);
                break;
            case MembersCame e:
                _communities.Peek()[e.Community].People?.Add(e.First, e.Members);
                break;
            case MediaCame e:
                Pictures.Take(e.Media, e.Image);
                break;
            case Said e:
                _channels[e.Channel].Log?.Add(e.Message);
                _channels[e.Channel].Typing.Sweep(0, e.Message.By);
                break;
            case SaidElsewhere e:
                Missed(_channels[e.Channel], e.Mentions);
                break;
            case Reacted e:
                _channels[e.Channel].Log?.React(e.Message, e.Emoji, e.By == Harbor.Me);
                break;
            case Typing e:
                var channel = _channels[e.Channel];
                channel.Typing.Add(e.Who, Stopwatch.GetTimestamp() + (TypingList.Lasts * Stopwatch.Frequency));
                _typing.Add(channel);
                if (!_sweeping)
                {
                    _sweeping = true;
                    _sweep = Every(TimeSpan.FromSeconds(1), Sweep);
                }

                break;
            case PresenceChanged e:
                _communities.Peek()[e.Community].People?.Set(e.Place, e.Presence);
                break;
            case Speaking e:
                foreach (var person in _channels[e.Channel].People)
                {
                    if (person.Person == e.Person)
                    {
                        person.Speaks.Value = e.On;
                    }
                }

                break;
            case Dropped e:
                Trouble.Value = e.Why;
                break;
            default:
                break;
        }
    }

    void Missed(ChannelState channel, bool mentions)
    {
        channel.Log?.Miss();
        if (channel == _open.Peek())
        {
            return;
        }

        if (channel.Unread.Peek() == 0)
        {
            channel.Community.Unread.Value++;
        }

        channel.Unread.Value++;
        if (mentions)
        {
            channel.Mentions.Value++;
            channel.Community.Mentions.Value++;
        }
    }

    void Sweep()
    {
        long now = Stopwatch.GetTimestamp();
        using var together = BatchScope();
        _typing.RemoveWhere(c => !c.Typing.Sweep(now));
        if (_typing.Count == 0)
        {
            _sweeping = false;
            _sweep.Cancel();
        }
    }

    /// <summary>Keeps a page of messages, and lets go of those used longest ago when there are too many.</summary>
    internal void Keep(Log.Page page)
    {
        _pages.Add(page);
        if (_pages.Count <= MostPages)
        {
            return;
        }

        _pages.Sort(static (a, b) => b.Used.CompareTo(a.Used));
        for (int i = MostPages * 3 / 4; i < _pages.Count; i++)
        {
            // one just made has no time of use yet
            if (_pages[i] != page)
            {
                _pages[i].Log.Forget(_pages[i]);
            }
        }

        _pages.RemoveRange(MostPages * 3 / 4, _pages.Count - (MostPages * 3 / 4));
        if (!_pages.Contains(page))
        {
            _pages.Add(page);
        }
    }
}
