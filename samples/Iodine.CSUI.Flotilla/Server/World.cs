using System.Text;

namespace Iodine.CSUI.Flotilla;

/// <summary>Numbers that look random and are the same every time for the same seed.</summary>
struct Dice(ulong seed)
{
    ulong _state = seed;

    public static Dice Of(int seed, int a, int b = 0, int c = 0)
    {
        var dice = new Dice((ulong)(uint)seed);
        dice = new Dice(dice.Roll() ^ (uint)a);
        dice = new Dice(dice.Roll() ^ (uint)b);
        return new Dice(dice.Roll() ^ (uint)c);
    }

    ulong Roll()
    {
        ulong z = _state += 0x9E3779B97F4A7C15;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return z ^ (z >> 31);
    }

    /// <summary>A whole number from 0 up to, and not including, <paramref name="end"/>.</summary>
    public int Next(int end) => (int)(Roll() % (uint)end);

    public bool Chance(int percent) => Next(100) < percent;

    public string Pick(string[] from) => from[Next(from.Length)];
}

/// <summary>Everything there is before the server starts, worked out from a seed when it is asked for rather than stored.</summary>
sealed class World(int seed, WorldSize size)
{
    public const int EmojiPerCommunity = 40, People = 250_000;

    static readonly string[] s_starts = ["Ma", "Jo", "El", "Ar", "Ta", "Ni", "Ro", "Sa", "Li", "Da", "Ke", "Vi", "Mi", "An", "Be", "Yu", "Ha", "Os", "Pe", "Ca", "Im", "Lu", "Fre", "Sol", "Ing", "Tho", "Isa", "Ze", "Ode", "Wil", "Ama", "Kai"];
    static readonly string[] s_ends = ["ren", "na", "ric", "la", "ko", "mi", "sha", "vin", "dis", "ra", "to", "line", "mar", "ya", "bert", "len", "ne", "rin", "das", "va", "wen", "lo", "ki", "nor", "sen", "tis", "bel", "do", "nik", "rie", "ston", "gan"];
    static readonly string[] s_houses = ["Hol", "Berg", "Oke", "Sand", "Var", "Lind", "Mar", "Quin", "Ash", "Dela", "Nor", "Ito", "Wes", "Fal", "Gal", "Har", "Bel", "Tor", "Kra", "Sil", "Pen", "Rey", "Stra", "Mori"];
    static readonly string[] s_homes = ["t", "man", "kow", "gren", "ley", "by", "ton", "rose", "ford", "stad", "nes", "moto", "vik", "dal", "field", "ova", "sson", "well", "mont", "ker", "wood", "ridge", "len", "shaw"];

    static readonly string[] s_places = ["Pilot Cutters", "Night Ferry", "Model Harbor", "Salvage Yard", "Lightkeepers", "Tidewater", "Longshore", "Rope Walk", "Deep Survey", "Regatta", "Weather Ship", "Drydock", "Kelp Forest", "Signal Hill", "Cable Layers", "Icebreakers", "Oyster Bar", "Canal Boats", "Storm Glass", "Lock and Weir"];
    static readonly string[] s_rooms = ["general", "arrivals", "small-talk", "photos", "tide-tables", "engine-room", "help", "for-sale", "music", "maps", "weather", "kitchen", "books", "jobs", "off-watch", "repairs", "logbook", "introductions"];
    static readonly string[] s_topics = ["Anything that fits nowhere else", "Who is coming in, and when", "Say hello", "Pictures only, please", "Times, heights and corrections", "What broke and how you fixed it", "Ask here first", "Things that need a new home"];
    static readonly string[] s_calls = ["Bridge", "Crew Mess"];

    static readonly string[] s_openers = ["just saw", "has anyone tried", "we finally fixed", "nobody told me about", "I'm still waiting on", "you can leave", "we should move", "I'd keep an eye on", "somebody left", "they're bringing in", "I found", "can we talk about"];
    static readonly string[] s_things = ["the starboard winch", "the new charts", "that old ferry", "the fog signal", "a crate of oranges", "the harbor camera", "the tide gauge", "two spare fenders", "the north pontoon", "the radio check", "a very calm seal", "the coffee machine", "the diesel pump", "the visiting tall ship", "the lamp on the breakwater", "the ferry timetable"];
    static readonly string[] s_tails = ["before the wind turns", "by the fuel dock", "since this morning", "and it works now", "but only on the ebb", "for the weekend", "near berth twelve", "in the rain", "if anyone has a van", "and I have questions", "until Thursday", "with the lights off", "again", "at slack water", "for once", "without asking"];
    static readonly string[] s_shorts = ["yes", "agreed", "on it", "no way", "that's the one", "thanks!", "give me ten minutes", "ha", "same here", "who has the key?", "looks good to me", "see you there", "not today", "wait, really?"];
    static readonly string[] s_code = ["tide --at 06:40", "ls /mnt/charts", "VHF 16", "speed = 4.5kn", "git blame winch.c", "berth[12]"];
    static readonly string[] s_marks = ["wave", "anchor", "gull", "knot", "buoy", "foghorn", "crab", "sail", "lamp", "eel", "tug", "oar", "squall", "moon", "rope", "whale", "kettle", "flag", "spray", "bell"];
    static readonly string[] s_moods = ["happy", "sleepy", "loud", "tiny", "wet", "proud", "lost", "spinning"];

    public WorldSize Size => size;

    public int Channels => size.Communities * size.ChannelsEach;

    public static bool IsAnimated(int emoji) => (emoji & 1) == 1;

    public static int PhotoHeight(int number) => 380 + (number % 5 * 60);

    public int CommunityOf(int channel) => channel / size.ChannelsEach;

    public bool IsVoice(int channel) => channel % size.ChannelsEach >= size.ChannelsEach - s_calls.Length;

    public int MembersOf(int community) => community == 0 ? size.Members : Math.Min(size.Members, 400 + Dice.Of(seed, 1, community).Next(Math.Max(1, size.Members / 5)));

    /// <summary>How many messages a channel has when the server starts. The first channel is the busiest.</summary>
    public int MessagesOf(int channel) => IsVoice(channel) ? 0 : channel == 0 ? size.Messages : Math.Min(size.Messages, 200 + Dice.Of(seed, 2, channel).Next(Math.Max(1, size.Messages / 25)));

    public static string NameOf(int person)
    {
        int n = (int)(person * 330_271L % (1024 * 576));
        return s_starts[n & 31] + s_ends[(n >> 5) & 31] + " " + s_houses[(n >> 10) % 24] + s_homes[(n >> 10) / 24];
    }

    public string EmojiName(int emoji)
    {
        int n = Dice.Of(seed, 3, emoji / EmojiPerCommunity).Next(160) + (emoji % EmojiPerCommunity * 7);
        return s_moods[n / 20 % 8] + "_" + s_marks[n % 20];
    }

    public string Channel(int channel)
    {
        int at = channel % size.ChannelsEach;
        return IsVoice(channel) ? s_calls[at - (size.ChannelsEach - s_calls.Length)] : s_rooms[at % s_rooms.Length] + (at < s_rooms.Length ? "" : "-" + ((at / s_rooms.Length) + 1));
    }

    public string Community(int community) => s_places[community % s_places.Length] + (community < s_places.Length ? "" : " " + ((community / s_places.Length) + 1));

    public CommunityShape[] Shapes()
    {
        var all = new CommunityShape[size.Communities];
        for (int c = 0; c < all.Length; c++)
        {
            var channels = new ChannelShape[size.ChannelsEach];
            for (int i = 0; i < channels.Length; i++)
            {
                int id = (c * size.ChannelsEach) + i;
                var dice = Dice.Of(seed, 4, id);
                bool voice = IsVoice(id);
                channels[i] = new ChannelShape(id, Channel(id), dice.Pick(s_topics), voice, MessagesOf(id), voice || id == 0 || dice.Next(3) > 0 ? 0 : 1 + dice.Next(40), voice ? PeopleIn(id) : []);
            }

            string[] emoji = [.. Enumerable.Range(c * EmojiPerCommunity, EmojiPerCommunity).Select(EmojiName)];
            all[c] = new CommunityShape(c, Community(c), MembersOf(c), emoji, channels);
        }

        return all;
    }

    /// <summary>Who is in a channel people talk in: nine in the first of a community, fewer in the others.</summary>
    public Someone[] PeopleIn(int channel)
    {
        var dice = Dice.Of(seed, 5, channel);
        int count = channel % size.ChannelsEach == size.ChannelsEach - s_calls.Length ? 9 : dice.Next(5);
        return [.. Enumerable.Range(0, count).Select(i => PersonIn(CommunityOf(channel), i)).Select(static p => new Someone(p, NameOf(p)))];
    }

    /// <summary>A community's members by a number of their own, from 0. No two are the same person.</summary>
    public int PersonIn(int community, int number) => (int)(((community * 7919L) + (number * 13L)) % People);

    public Member[] Members(int community)
    {
        var all = new Member[MembersOf(community)];
        for (int i = 0; i < all.Length; i++)
        {
            int person = PersonIn(community, i);
            var dice = Dice.Of(seed, 6, community, i);
            int there = dice.Next(100);
            all[i] = new Member(person, NameOf(person), there < 62 ? Attendance.Offline : there < 90 ? Attendance.Online : there < 97 ? Attendance.Away : Attendance.Busy, i is > 0 and < 12);
        }

        Array.Sort(all, static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        return all;
    }

    /// <summary>Who says a message: the same few people in a channel, often several times in a row.</summary>
    int SpeakerOf(int channel, int message)
    {
        for (int back = 0; back < 6 && message > back; back++)
        {
            var dice = Dice.Of(seed, 7, channel, message - back);
            if (!dice.Chance(45))
            {
                return dice.Next(24);
            }
        }

        return message % 24;
    }

    /// <summary>What a channel's message says, whether it was said before the server started or comes later.</summary>
    public Message Message(int channel, int id, DateTime at)
    {
        int community = CommunityOf(channel), by = PersonIn(community, SpeakerOf(channel, id));
        var dice = Dice.Of(seed, 8, channel, id);
        var words = new StringBuilder();
        var pieces = new List<Piece>();
        int kind = dice.Next(100);
        bool emoji = kind < 33;
        if (kind < 4)
        {
            for (int i = 0, count = 1 + dice.Next(4); i < count; i++)
            {
                Emoji();
            }
        }
        else if (dice.Chance(22))
        {
            Say(PieceKind.Words, dice.Pick(s_shorts));
            if (emoji)
            {
                Say(PieceKind.Words, " ");
                Emoji();
            }
        }
        else
        {
            for (int i = 0, count = dice.Chance(8) ? 4 + dice.Next(5) : 1 + dice.Next(2); i < count; i++)
            {
                Say(PieceKind.Words, i > 0 ? ", and " : "");
                int style = dice.Next(100);
                if (style < 8)
                {
                    int person = PersonIn(community, dice.Next(24));
                    Say(PieceKind.Mention, "@" + NameOf(person), person);
                    Say(PieceKind.Words, " ");
                }

                Say(PieceKind.Words, dice.Pick(s_openers) + " ");
                Say(style is >= 8 and < 18 ? PieceKind.Bold : PieceKind.Words, dice.Pick(s_things));
                Say(PieceKind.Words, " " + dice.Pick(s_tails));
                if (style is >= 18 and < 24)
                {
                    Say(PieceKind.Words, ": ");
                    Say(PieceKind.Code, dice.Pick(s_code));
                }
                else if (style is >= 24 and < 28)
                {
                    int to = (community * size.ChannelsEach) + dice.Next(size.ChannelsEach - s_calls.Length);
                    Say(PieceKind.Words, ", see ");
                    Say(PieceKind.Channel, "#" + Channel(to), to);
                }

                if (emoji && i < 3)
                {
                    Say(PieceKind.Words, " ");
                    Emoji();
                }
            }
        }

        var reactions = dice.Chance(14) ? new Reaction[1 + dice.Next(4)] : [];
        for (int i = 0, first = dice.Next(EmojiPerCommunity); i < reactions.Length; i++)
        {
            reactions[i] = new Reaction((community * EmojiPerCommunity) + ((first + (i * 7)) % EmojiPerCommunity), 1 + dice.Next(24), dice.Chance(10));
        }

        return new Message(id, by, NameOf(by), at, words.ToString(), [.. pieces], dice.Chance(5) ? Picture(ref dice) : null, reactions);

        void Say(PieceKind kind, string what, int means = 0)
        {
            if (what.Length == 0)
            {
                return;
            }

            if (kind == PieceKind.Words && pieces.Count > 0 && pieces[^1] is { Kind: PieceKind.Words } last)
            {
                pieces[^1] = last with { Length = last.Length + what.Length };
            }
            else
            {
                pieces.Add(new Piece(kind, words.Length, what.Length, means));
            }

            words.Append(what);
        }

        void Emoji()
        {
            int at = (community * EmojiPerCommunity) + dice.Next(EmojiPerCommunity);
            Say(PieceKind.Emoji, ":" + EmojiName(at) + ":", at);
        }
    }

    static Attachment Picture(ref Dice dice)
    {
        int number = dice.Next(400);
        return dice.Next(3) switch
        {
            0 => new Attachment(new Media(MediaKind.Photo, number), 400, PhotoHeight(number) / 2, "The sea under a low sun"),
            1 => new Attachment(new Media(MediaKind.Gif, number), 300, 200, "Waves moving under a low sun"),
            _ => new Attachment(new Media(MediaKind.Sticker, number % 60), 160, 160, "A small boat riding a wave"),
        };
    }
}

/// <summary>How large a world is.</summary>
/// <param name="Communities">How many communities there are.</param>
/// <param name="ChannelsEach">How many channels each has, two of them for talking.</param>
/// <param name="Members">How many people the largest has.</param>
/// <param name="Messages">How many messages the busiest channel has.</param>
sealed record WorldSize(int Communities, int ChannelsEach, int Members, int Messages)
{
    public static readonly WorldSize Full = new(100, 20, 100_000, 1_000_000);

    /// <summary>A small one, for tests.</summary>
    public static readonly WorldSize Small = new(4, 8, 600, 3_000);
}
