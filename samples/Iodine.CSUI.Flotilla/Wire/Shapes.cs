namespace Iodine.CSUI.Flotilla;

enum PieceKind : byte
{
    Words,
    Bold,
    Code,
    Mention,
    Channel,
    Emoji,
}

/// <summary>A stretch of a message that looks one way: words, a name, or an emoji of the community's own.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Start">Where its characters start in the message's words. An emoji's are its name, between colons.</param>
/// <param name="Length">How many there are.</param>
/// <param name="Id">The person, channel or emoji meant.</param>
readonly record struct Piece(PieceKind Kind, int Start, int Length, int Id = 0);

enum MediaKind : byte
{
    None,
    Avatar,
    Emoji,
    Sticker,
    Gif,
    Photo,
    Portrait,
}

/// <summary>A picture the server has.</summary>
readonly record struct Media(MediaKind Kind, int Number);

/// <summary>What a message shows under its words.</summary>
/// <param name="Media">The picture.</param>
/// <param name="Width">How wide it is, in points, known before it is here so that nothing moves when it comes.</param>
/// <param name="Height">How tall it is.</param>
/// <param name="Shows">What it shows, in words.</param>
sealed record Attachment(Media Media, int Width, int Height, string Shows);

/// <summary>An emoji people have put on a message.</summary>
readonly record struct Reaction(int Emoji, int Count, bool Mine);

/// <summary>What someone said.</summary>
/// <param name="Id">Its place in its channel, from 0.</param>
/// <param name="By">Who said it.</param>
/// <param name="Name">What they are called.</param>
/// <param name="At">When.</param>
/// <param name="Words">All of its words.</param>
/// <param name="Pieces">How the words look, in order.</param>
/// <param name="Picture">What shows under them.</param>
/// <param name="Reactions">What people put on it.</param>
sealed record Message(int Id, int By, string Name, DateTime At, string Words, Piece[] Pieces, Attachment? Picture, Reaction[] Reactions)
{
    /// <summary>Whether it is nothing but emoji, a few of them, which then show large.</summary>
    public bool OnlyEmoji { get; } = Pieces.Length is > 0 and <= 5 && Pieces.All(static p => p.Kind == PieceKind.Emoji);
}

enum Attendance : byte
{
    Offline,
    Away,
    Busy,
    Online,
}

/// <summary>Someone in a community.</summary>
/// <param name="Person">Who.</param>
/// <param name="Name">What they are called. A community's members come in the order of their names.</param>
/// <param name="Presence">Whether they are there.</param>
/// <param name="Crew">Whether they run the community.</param>
readonly record struct Member(int Person, string Name, Attendance Presence, bool Crew);

/// <summary>A channel as the server first tells of it.</summary>
/// <param name="Id">Its number, which no channel of another community has.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Topic">What it is for.</param>
/// <param name="Voice">Whether people talk in it, rather than write.</param>
/// <param name="Count">How many messages it has.</param>
/// <param name="Unread">How many of them came since it was last looked at.</param>
/// <param name="People">Who is in it, for one people talk in.</param>
sealed record ChannelShape(int Id, string Name, string Topic, bool Voice, int Count, int Unread, Someone[] People);

/// <summary>A person by number and name.</summary>
readonly record struct Someone(int Person, string Name);

/// <summary>A community as the server first tells of it.</summary>
sealed record CommunityShape(int Id, string Name, int Members, string[] Emoji, ChannelShape[] Channels);

/// <summary>Something the server says. <paramref name="Sent"/> is when, by the clock both processes share, or 0 for an answer.</summary>
abstract record Event(long Sent);

sealed record Welcomed(CommunityShape[] Communities) : Event(0);
sealed record PageCame(int Channel, int Page, Message[] Messages) : Event(0);
sealed record MembersCame(int Community, int First, Member[] Members) : Event(0);
sealed record MediaCame(Media Media, ImageData? Image) : Event(0);
sealed record Said(long Sent, int Channel, Message Message) : Event(Sent);
sealed record SaidElsewhere(long Sent, int Channel, bool Mentions) : Event(Sent);
sealed record Reacted(long Sent, int Channel, int Message, int Emoji, int By) : Event(Sent);
sealed record Typing(long Sent, int Channel, Someone Who) : Event(Sent);
sealed record PresenceChanged(long Sent, int Community, int Place, Attendance Presence) : Event(Sent);
sealed record Speaking(long Sent, int Channel, int Person, bool On) : Event(Sent);
sealed record Dropped(string Why) : Event(0);

/// <summary>How the app asks a server for things. The answers come as events, whenever they come.</summary>
interface ILink : IDisposable
{
    void LookAt(int channel);

    void AskPage(int channel, int page);

    void AskMembers(int community);

    void AskMedia(Media media);

    void Say(int channel, string words);

    void React(int channel, int message, int emoji);

    /// <summary>How many events a second there are from now on.</summary>
    void Storm(int rate);
}
