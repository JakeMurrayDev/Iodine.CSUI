using System.Text;

namespace Iodine.CSUI.Flotilla;

/// <summary>A picture as the file it came as.</summary>
sealed record MediaFile(Media Media, byte[] File) : Event(0);

/// <summary>How requests and events look as bytes: a number for the kind, then its parts in order.</summary>
static class Codec
{
    public static void Write(BinaryWriter to, Request request)
    {
        to.Write((byte)request.Kind);
        to.Write7BitEncodedInt(request.A);
        to.Write7BitEncodedInt(request.B);
        to.Write7BitEncodedInt(request.C);
        to.Write(request.Words);
    }

    public static Request ReadRequest(BinaryReader from) =>
        new((RequestKind)from.ReadByte(), from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.ReadString());

    /// <summary>Writes an event.</summary>
    /// <param name="to">Where to.</param>
    /// <param name="happened">What happened.</param>
    /// <param name="sent">When it leaves, by the clock both processes share.</param>
    public static void Write(BinaryWriter to, Event happened, long sent)
    {
        switch (happened)
        {
            case Welcomed e:
                to.Write((byte)0);
                Write(to, e.Communities, static (to, c) =>
                {
                    to.Write7BitEncodedInt(c.Id);
                    to.Write(c.Name);
                    to.Write7BitEncodedInt(c.Members);
                    Write(to, c.Emoji, static (to, name) => to.Write(name));
                    Write(to, c.Channels, static (to, channel) =>
                    {
                        to.Write7BitEncodedInt(channel.Id);
                        to.Write(channel.Name);
                        to.Write(channel.Topic);
                        to.Write(channel.Voice);
                        to.Write7BitEncodedInt(channel.Count);
                        to.Write7BitEncodedInt(channel.Unread);
                        Write(to, channel.People, Write);
                    });
                });
                break;
            case PageCame e:
                to.Write((byte)1);
                to.Write7BitEncodedInt(e.Channel);
                to.Write7BitEncodedInt(e.Page);
                Write(to, e.Messages, Write);
                break;
            case MembersCame e:
                to.Write((byte)2);
                to.Write7BitEncodedInt(e.Community);
                to.Write7BitEncodedInt(e.First);
                Write(to, e.Members, static (to, m) =>
                {
                    to.Write7BitEncodedInt(m.Person);
                    to.Write(m.Name);
                    to.Write((byte)((int)m.Presence | (m.Crew ? 8 : 0)));
                });
                break;
            case MediaFile e:
                to.Write((byte)3);
                Write(to, e.Media);
                to.Write7BitEncodedInt(e.File.Length);
                to.Write(e.File);
                break;
            case Said e:
                Start(4);
                to.Write7BitEncodedInt(e.Channel);
                Write(to, e.Message);
                break;
            case SaidElsewhere e:
                Start(5);
                to.Write7BitEncodedInt(e.Channel);
                to.Write(e.Mentions);
                break;
            case Reacted e:
                Start(6);
                to.Write7BitEncodedInt(e.Channel);
                to.Write7BitEncodedInt(e.Message);
                to.Write7BitEncodedInt(e.Emoji);
                to.Write7BitEncodedInt(e.By);
                break;
            case Typing e:
                Start(7);
                to.Write7BitEncodedInt(e.Channel);
                Write(to, e.Who);
                break;
            case PresenceChanged e:
                Start(8);
                to.Write7BitEncodedInt(e.Community);
                to.Write7BitEncodedInt(e.Place);
                to.Write((byte)e.Presence);
                break;
            case Speaking e:
                Start(9);
                to.Write7BitEncodedInt(e.Channel);
                to.Write7BitEncodedInt(e.Person);
                to.Write(e.On);
                break;
            default:
                throw new InvalidOperationException("Iodine: " + happened.GetType().Name + " doesn't go over the wire.");
        }

        void Start(byte kind)
        {
            to.Write(kind);
            to.Write(sent);
        }
    }

    public static Event ReadEvent(BinaryReader from)
    {
        byte kind = from.ReadByte();
        long sent = kind >= 4 ? from.ReadInt64() : 0;
        return kind switch
        {
            0 => new Welcomed(Read(from, static from => new CommunityShape(
                from.Read7BitEncodedInt(), from.ReadString(), from.Read7BitEncodedInt(), Read(from, static from => from.ReadString()),
                Read(from, static from => new ChannelShape(from.Read7BitEncodedInt(), from.ReadString(), from.ReadString(), from.ReadBoolean(), from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), Read(from, ReadSomeone)))))),
            1 => new PageCame(from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), Read(from, ReadMessage)),
            2 => new MembersCame(from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), Read(from, static from =>
            {
                int person = from.Read7BitEncodedInt();
                string name = from.ReadString();
                byte state = from.ReadByte();
                return new Member(person, name, (Attendance)(state & 7), (state & 8) != 0);
            })),
            3 => new MediaFile(ReadMedia(from), from.ReadBytes(from.Read7BitEncodedInt())),
            4 => new Said(sent, from.Read7BitEncodedInt(), ReadMessage(from)),
            5 => new SaidElsewhere(sent, from.Read7BitEncodedInt(), from.ReadBoolean()),
            6 => new Reacted(sent, from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.Read7BitEncodedInt()),
            7 => new Typing(sent, from.Read7BitEncodedInt(), ReadSomeone(from)),
            8 => new PresenceChanged(sent, from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), (Attendance)from.ReadByte()),
            9 => new Speaking(sent, from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.ReadBoolean()),
            _ => throw new InvalidDataException("Iodine: No event has the number " + kind + "."),
        };
    }

    static void Write<T>(BinaryWriter to, T[] all, Action<BinaryWriter, T> write)
    {
        to.Write7BitEncodedInt(all.Length);
        foreach (var one in all)
        {
            write(to, one);
        }
    }

    static T[] Read<T>(BinaryReader from, Func<BinaryReader, T> read)
    {
        int count = from.Read7BitEncodedInt();
        if (count == 0)
        {
            return [];
        }

        var all = new T[count];
        for (int i = 0; i < all.Length; i++)
        {
            all[i] = read(from);
        }

        return all;
    }

    static void Write(BinaryWriter to, Someone who)
    {
        to.Write7BitEncodedInt(who.Person);
        to.Write(who.Name);
    }

    static Someone ReadSomeone(BinaryReader from) => new(from.Read7BitEncodedInt(), from.ReadString());

    static void Write(BinaryWriter to, Media media)
    {
        to.Write((byte)media.Kind);
        to.Write7BitEncodedInt(media.Number);
    }

    static Media ReadMedia(BinaryReader from) => new((MediaKind)from.ReadByte(), from.Read7BitEncodedInt());

    static void Write(BinaryWriter to, Message m)
    {
        to.Write7BitEncodedInt(m.Id);
        to.Write7BitEncodedInt(m.By);
        to.Write(m.Name);
        to.Write(m.At.Ticks);
        to.Write(m.Words);
        Write(to, m.Pieces, static (to, p) =>
        {
            to.Write((byte)p.Kind);
            to.Write7BitEncodedInt(p.Start);
            to.Write7BitEncodedInt(p.Length);
            to.Write7BitEncodedInt(p.Id);
        });
        to.Write(m.Picture is not null);
        if (m.Picture is { } picture)
        {
            Write(to, picture.Media);
            to.Write7BitEncodedInt(picture.Width);
            to.Write7BitEncodedInt(picture.Height);
            to.Write(picture.Shows);
        }

        Write(to, m.Reactions, static (to, r) =>
        {
            to.Write7BitEncodedInt(r.Emoji);
            to.Write7BitEncodedInt(r.Count);
            to.Write(r.Mine);
        });
    }

    static Message ReadMessage(BinaryReader from) => new(
        from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.ReadString(), new DateTime(from.ReadInt64(), DateTimeKind.Utc), from.ReadString(),
        Read(from, static from => new Piece((PieceKind)from.ReadByte(), from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.Read7BitEncodedInt())),
        from.ReadBoolean() ? new Attachment(ReadMedia(from), from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.ReadString()) : null,
        Read(from, static from => new Reaction(from.Read7BitEncodedInt(), from.Read7BitEncodedInt(), from.ReadBoolean())));
}

/// <summary>Bytes to write one message into, used again for the next.</summary>
sealed class Parcel
{
    readonly MemoryStream _bytes = new();

    public Parcel()
    {
        To = new BinaryWriter(_bytes, Encoding.UTF8);
    }

    public BinaryWriter To { get; }

    public void Clear() => _bytes.SetLength(0);

    public ReadOnlyMemory<byte> Written
    {
        get
        {
            To.Flush();
            return _bytes.GetBuffer().AsMemory(0, (int)_bytes.Length);
        }
    }
}
