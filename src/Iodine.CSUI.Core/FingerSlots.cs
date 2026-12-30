namespace Iodine.CSUI;

/// <summary>
/// Numbers the fingers on a window. The system names each touch with a number of any size; events carry the lowest number
/// from 1 that no other finger has, so the first finger down is always 1.
/// </summary>
internal sealed class FingerSlots
{
    /// <summary>How many fingers are told apart: more than a person has.</summary>
    internal const int Most = 16;

    readonly ulong[] _ids = new ulong[Most];

    /// <summary>Gets how many fingers are down.</summary>
    /// <value>The count.</value>
    internal int Count { get; private set; }

    /// <summary>Numbers a finger that came down.</summary>
    /// <param name="id">The system's name for the touch, not 0.</param>
    /// <returns>Its number, or 0 if too many are down.</returns>
    internal byte Down(ulong id)
    {
        byte there = Find(id);
        if (there != 0)
        {
            return there;
        }

        int free = Array.IndexOf(_ids, 0ul);
        if (free < 0)
        {
            return 0;
        }

        _ids[free] = id;
        Count++;
        return (byte)(free + 1);
    }

    /// <summary>Finds a finger that is down.</summary>
    /// <param name="id">The system's name for the touch.</param>
    /// <returns>Its number, or 0 if it isn't down.</returns>
    internal byte Find(ulong id) => id == 0 ? (byte)0 : (byte)(Array.IndexOf(_ids, id) + 1);

    /// <summary>Frees the number of a finger that was lifted.</summary>
    /// <param name="id">The system's name for the touch.</param>
    /// <returns>The number it had, or 0 if it wasn't down.</returns>
    internal byte Up(ulong id)
    {
        byte slot = Find(id);
        if (slot != 0)
        {
            _ids[slot - 1] = 0;
            Count--;
        }

        return slot;
    }
}
