using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Channel16;

/// <summary>One channel, as far as it has been fetched.</summary>
public sealed class Channel
{
    readonly Signal<int> _seen;

    internal Channel(Station station, IReadOnlyList<Message> latest)
    {
        Station = station;
        Messages = Signal(latest);
        _seen = Signal(latest is [.., var last] ? last.Id : 0);
    }

    /// <summary>The channel.</summary>
    public Station Station { get; }

    /// <summary>What has been said on it, the latest last: the last part of it, until the rest is scrolled to.</summary>
    public Signal<IReadOnlyList<Message>> Messages { get; }

    /// <summary>Who is writing on it now.</summary>
    public Signal<string?> Writing { get; } = Signal<string?>(null);

    /// <summary>What is being written here, kept while another channel is open.</summary>
    public Signal<string> Draft { get; } = Signal("");

    /// <summary>How many messages have come that have not been on screen.</summary>
    public int Unseen => Messages.Value is [.., var last] ? last.Id - _seen.Value : 0;

    /// <summary>The messages marked as understood by you.</summary>
    public RowState<Message, int, bool> Understood { get; } = RowState(false, static (Message m) => m.Id);

    internal void SeeAll() => _seen.Value = Messages.Peek() is [.., var last] ? last.Id : 0;

    internal void PutBefore(IReadOnlyList<Message> earlier)
    {
        if (earlier is [.., var last] && Messages.Peek() is [var first, ..] && last.Id == first.Id - 1)
        {
            Messages.Value = [.. earlier, .. Messages.Peek()];
        }
    }

    /// <summary>Whether a message is the first of its day, or the first there is.</summary>
    public bool StartsDay(int index) => Messages.Value is var all && (index <= 0 || all[index - 1].At.Date != all[index].At.Date);

    /// <summary>Whether a message follows none by the same person within the hour.</summary>
    public bool StartsTurn(int index) => Messages.Value is var all && (StartsDay(index) || all[index - 1].From != all[index].From || all[index].At - all[index - 1].At > TimeSpan.FromHours(1));
}
