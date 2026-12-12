namespace Iodine.CSUI.Skins.Mac;

/// <summary>Specifies the size of a control, as AppKit's control sizes do.</summary>
public enum MacControlSize
{
    /// <summary>Specifies the smallest controls, 16 points high, with text at 9 points.</summary>
    Mini,

    /// <summary>Specifies small controls, 20 points high, with text at 11 points.</summary>
    Small,

    /// <summary>Specifies the usual controls, 24 points high, with text at 13 points.</summary>
    Regular,

    /// <summary>Specifies large controls, 28 points high, with text at 13 points and fully rounded ends.</summary>
    Large,
}

/// <summary>Specifies what a push button does in its window, which decides how it looks and which key presses it.</summary>
public enum MacButtonRole
{
    /// <summary>Specifies a button that only acts when pressed.</summary>
    Normal,

    /// <summary>Specifies the window's default button, filled with the accent color and pressed by Return.</summary>
    Default,

    /// <summary>Specifies the button that cancels, pressed by Escape.</summary>
    Cancel,

    /// <summary>Specifies a button whose action destroys something, with its title in red.</summary>
    Destructive,
}
