using System.Diagnostics;

namespace Iodine.CSUI.Flotilla;

/// <summary>What a client asks of the server.</summary>
enum RequestKind : byte
{
    LookAt,
    Page,
    Members,
    Media,
    Say,
    React,
    Storm,
}

/// <summary>Something a client asks, with the numbers and words that go with it.</summary>
readonly record struct Request(RequestKind Kind, int A = 0, int B = 0, int C = 0, string Words = "");

/// <summary>The server for one client: it answers what is asked, and makes things happen as often as it is told to.</summary>
/// <param name="world">What there is to begin with.</param>
/// <param name="send">Takes each thing it says, in order. It may be called on any thread.</param>
/// <param name="seed">What happens, and to whom, follows from this.</param>
sealed class Harbor(World world, Action<Event> send, int seed)
{
    public const int PageSize = 50;

    /// <summary>The person using the app.</summary>
    public const int Me = World.People;

    const int MembersAtOnce = 4_000;

    readonly Lock _busy = new();
    readonly Artist _artist = new();
    readonly DateTime _started = DateTime.UtcNow;
    readonly Dictionary<int, List<Message>> _said = [];
    readonly Dictionary<(int Channel, int Message), Reaction[]> _reactions = [];
    readonly Dictionary<int, Member[]> _members = [];
    readonly HashSet<(int Channel, int Person)> _speaking = [];
    Dice _dice = Dice.Of(seed, 99);
    int _looking = -1;
    double _due;

    /// <summary>How many things happen a second.</summary>
    public int Rate { get; private set; }

    public void Welcome() => send(new Welcomed(world.Shapes()));

    public void Take(Request request)
    {
        // a picture takes a while to draw the first time, and the members a while to put in order
        if (request.Kind == RequestKind.Media)
        {
            var media = new Media((MediaKind)request.A, request.B);
            send(new MediaFile(media, _artist.Draw(media)));
            return;
        }

        lock (_busy)
        {
            switch (request.Kind)
            {
                case RequestKind.LookAt:
                    _looking = request.A;
                    break;
                case RequestKind.Page:
                    send(new PageCame(request.A, request.B, PageOf(request.A, request.B)));
                    break;
                case RequestKind.Members:
                    var members = MembersOf(request.A);
                    for (int first = 0; first < members.Length; first += MembersAtOnce)
                    {
                        send(new MembersCame(request.A, first, members[first..Math.Min(first + MembersAtOnce, members.Length)]));
                    }

                    break;
                case RequestKind.Say when request.Words.Length > 0:
                    int id = CountOf(request.A);
                    Add(request.A, new Message(id, Me, "You", DateTime.UtcNow, request.Words, [new Piece(PieceKind.Words, 0, request.Words.Length)], null, []));
                    break;
                case RequestKind.React:
                    React(request.A, request.B, request.C, Me);
                    break;
                case RequestKind.Storm:
                    Rate = Math.Max(0, request.A);
                    _due = 0;
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Makes happen what is due after some time.</summary>
    public void Pass(TimeSpan time)
    {
        lock (_busy)
        {
            // a machine that slept, or a server held up, doesn't make up for all of it at once
            _due = Math.Min(_due + (Rate * time.TotalSeconds), Math.Max(1, Rate / 10.0));
            for (; _due >= 1; _due--)
            {
                Happen();
            }
        }
    }

    int CountOf(int channel) => world.MessagesOf(channel) + (_said.TryGetValue(channel, out var said) ? said.Count : 0);

    Message[] PageOf(int channel, int page)
    {
        int first = page * PageSize, before = world.MessagesOf(channel), end = Math.Min(first + PageSize, CountOf(channel));
        var messages = new Message[Math.Max(0, end - first)];
        for (int i = 0; i < messages.Length; i++)
        {
            messages[i] = MessageAt(channel, first + i, before);
        }

        return messages;
    }

    Message MessageAt(int channel, int id, int before)
    {
        // one each forty seconds up to when the server started
        var message = id < before ? world.Message(channel, id, _started.AddSeconds((id - before) * 40.0)) : _said[channel][id - before];
        return _reactions.TryGetValue((channel, id), out var reactions) ? message with { Reactions = reactions } : message;
    }

    Member[] MembersOf(int community)
    {
        if (!_members.TryGetValue(community, out var members))
        {
            _members[community] = members = world.Members(community);
        }

        return members;
    }

    void Add(int channel, Message message)
    {
        if (!_said.TryGetValue(channel, out var said))
        {
            _said[channel] = said = [];
        }

        said.Add(message);
        send(channel == _looking ? new Said(0, channel, message) : new SaidElsewhere(0, channel, false));
    }

    void React(int channel, int id, int emoji, int by)
    {
        int before = world.MessagesOf(channel);
        if (id < 0 || id >= CountOf(channel))
        {
            return;
        }

        _reactions[(channel, id)] = After(MessageAt(channel, id, before).Reactions, emoji, by == Me);
        send(new Reacted(0, channel, id, emoji, by));
    }

    /// <summary>The reactions on a message once somebody has put one more on it, or the person using the app has taken theirs back.</summary>
    public static Reaction[] After(Reaction[] was, int emoji, bool mine)
    {
        int at = Array.FindIndex(was, r => r.Emoji == emoji);
        if (at < 0)
        {
            return [.. was, new Reaction(emoji, 1, mine)];
        }

        bool back = mine && was[at].Mine;
        if (back && was[at].Count == 1)
        {
            return [.. was[..at], .. was[(at + 1)..]];
        }

        var now = was.ToArray();
        now[at] = was[at] with { Count = was[at].Count + (back ? -1 : 1), Mine = mine ? !back : was[at].Mine };
        return now;
    }

    /// <summary>One thing: of a thousand, 20 messages in the channel looked at and 130 in others, 150 reactions, 100 people starting to type, 150 starting or ceasing to speak, and 450 coming or going.</summary>
    void Happen()
    {
        int channel = _looking < 0 ? 0 : _looking, community = world.CommunityOf(channel), what = _dice.Next(1000);
        switch (what)
        {
            case < 20 when !world.IsVoice(channel):
                int id = CountOf(channel);
                Add(channel, world.Message(channel, id, DateTime.UtcNow));
                break;
            case < 150:
                int other = _dice.Next(world.Channels);
                if (other != channel && !world.IsVoice(other))
                {
                    if (!_said.TryGetValue(other, out var said))
                    {
                        _said[other] = said = [];
                    }

                    said.Add(world.Message(other, CountOf(other), DateTime.UtcNow));
                    send(new SaidElsewhere(0, other, _dice.Chance(3)));
                }

                break;
            case < 300 when !world.IsVoice(channel):
                React(channel, CountOf(channel) - 1 - _dice.Next(30), (community * World.EmojiPerCommunity) + _dice.Next(World.EmojiPerCommunity), PersonIn(community));
                break;
            case < 400:
                int typist = PersonIn(community);
                send(new Typing(0, _dice.Chance(20) ? channel : (community * world.Size.ChannelsEach) + _dice.Next(world.Size.ChannelsEach - 2), new Someone(typist, World.NameOf(typist))));
                break;
            case < 550:
                int call = ((community + 1) * world.Size.ChannelsEach) - 2;
                var people = world.PeopleIn(call);
                int speaker = people[_dice.Next(people.Length)].Person;
                bool on = _speaking.Add((call, speaker));
                if (!on)
                {
                    _speaking.Remove((call, speaker));
                }

                send(new Speaking(0, call, speaker, on));
                break;
            default:
                var members = MembersOf(community);
                int place = _dice.Next(members.Length);
                var next = _dice.Next(10) switch { < 5 => Attendance.Offline, < 8 => Attendance.Online, 8 => Attendance.Away, _ => Attendance.Busy };
                members[place] = members[place] with { Presence = next };
                send(new PresenceChanged(0, community, place, next));
                break;
        }
    }

    int PersonIn(int community) => world.PersonIn(community, _dice.Next(24));
}
