namespace Iodine.CSUI;

/// <summary>Android's keys by their numbers (<c>KeyEvent.KEYCODE_</c>), which say what a key is as the US layout names it.</summary>
internal static class AndroidKeys
{
    /// <summary>The key a number of Android's stands for, or <see cref="Key.Unknown"/> for one the framework has no name for.</summary>
    public static Key Of(int code) => code switch
    {
        >= 7 and <= 16 => (Key)((int)Key.D0 + code - 7),
        19 => Key.Up,
        20 => Key.Down,
        21 => Key.Left,
        22 => Key.Right,
        >= 29 and <= 54 => (Key)((int)Key.A + code - 29),
        55 => Key.Comma,
        56 => Key.Period,
        57 => Key.AltLeft,
        58 => Key.AltRight,
        59 => Key.ShiftLeft,
        60 => Key.ShiftRight,
        61 => Key.Tab,
        62 => Key.Space,
        66 or 160 => Key.Enter,
        67 => Key.Backspace,
        68 => Key.Grave,
        69 => Key.Minus,
        70 => Key.Equal,
        71 => Key.LeftBracket,
        72 => Key.RightBracket,
        73 => Key.Backslash,
        74 => Key.Semicolon,
        75 => Key.Apostrophe,
        76 => Key.Slash,
        82 => Key.Menu,
        92 => Key.PageUp,
        93 => Key.PageDown,
        111 => Key.Escape,
        112 => Key.Delete,
        113 => Key.ControlLeft,
        114 => Key.ControlRight,
        115 => Key.CapsLock,
        117 => Key.SuperLeft,
        118 => Key.SuperRight,
        122 => Key.Home,
        123 => Key.End,
        124 => Key.Insert,
        >= 131 and <= 142 => (Key)((int)Key.F1 + code - 131),
        >= 144 and <= 153 => (Key)((int)Key.Numpad0 + code - 144),
        154 => Key.NumpadDivide,
        155 => Key.NumpadMultiply,
        156 => Key.NumpadSubtract,
        157 => Key.NumpadAdd,
        158 => Key.NumpadDecimal,
        _ => Key.Unknown,
    };

    /// <summary>
    /// Whether a key is to be heard in its turn among what is typed. Those held with others aren't, nor those Android or the
    /// device has a use for, such as the volume's.
    /// </summary>
    /// <param name="code">The key's number.</param>
    /// <param name="types">Whether it types something.</param>
    public static bool IsTyped(int code, bool types) => Of(code) is var key && (key == Key.Unknown ? types : key != Key.CapsLock && !key.IsModifier());

    /// <summary>What is held with a key, from Android's own set of flags (<c>KeyEvent.META_</c>).</summary>
    public static Modifiers Modifiers(int meta)
    {
        const int Shift = 0x1, Alt = 0x2, Control = 0x1000, Meta = 0x10000;
        return ((meta & Shift) != 0 ? Iodine.CSUI.Modifiers.Shift : 0) | ((meta & Alt) != 0 ? Iodine.CSUI.Modifiers.Alt : 0)
            | ((meta & Control) != 0 ? Iodine.CSUI.Modifiers.Control : 0) | ((meta & Meta) != 0 ? Iodine.CSUI.Modifiers.Super : 0);
    }
}
