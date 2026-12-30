using System.Runtime.CompilerServices;

namespace Iodine.CSUI;

/// <summary>
/// The keys that went down in one of the system's views, held still: their coming up isn't the window's either, which never
/// heard them go down.
/// </summary>
internal struct HeldKeys
{
    const int Bits = 64, Words = 8;

    [InlineArray(Words)]
    struct Set
    {
        ulong _word;
    }

    Set _held;

    /// <summary>Notes a key that went down.</summary>
    /// <param name="scancode">The key, as SDL numbers them.</param>
    /// <param name="elsewhere">Whether it went down in one of the system's views, not in the window. Either way it isn't held from before.</param>
    public void Down(int scancode, bool elsewhere)
    {
        if ((uint)scancode < Words * Bits)
        {
            ref ulong word = ref _held[scancode / Bits];
            ulong key = 1UL << (scancode % Bits);
            word = elsewhere ? word | key : word & ~key;
        }
    }

    /// <summary>Notes a key that came up.</summary>
    /// <param name="scancode">The key.</param>
    /// <returns><see langword="true"/> if it had gone down in one of the system's views.</returns>
    public bool Up(int scancode)
    {
        if ((uint)scancode >= Words * Bits)
        {
            return false;
        }

        ref ulong word = ref _held[scancode / Bits];
        ulong key = 1UL << (scancode % Bits);
        bool held = (word & key) != 0;
        word &= ~key;
        return held;
    }
}
