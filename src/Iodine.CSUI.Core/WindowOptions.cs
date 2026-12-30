namespace Iodine.CSUI;

/// <summary>Specifies how a window's title bar shows.</summary>
public enum TitleBarStyle : byte
{
    /// <summary>Specifies the platform's own title bar, above the content.</summary>
    Standard,

    /// <summary>
    /// Specifies a title bar the content runs under: on macOS the window's buttons stay, over the content's top-left
    /// corner (see <see cref="PlatformWindow.WindowControls"/>), and elsewhere the window has no title bar but can still
    /// be resized at its edges. The content makes its own title bar, marking where the window drags.
    /// </summary>
    Hidden,

    /// <summary>Specifies no title bar and no frame: a borderless window, such as a splash screen or a palette.</summary>
    None,
}

/// <summary>Specifies what shows behind a window's content where it draws nothing.</summary>
public enum WindowBackground : byte
{
    /// <summary>Specifies an opaque window, in its theme's background colour where the content draws nothing.</summary>
    Opaque,

    /// <summary>Specifies a transparent window: what is behind it shows where the content draws nothing or draws translucently.</summary>
    Transparent,

    /// <summary>
    /// Specifies the platform's window material, which blurs what is behind the window: vibrancy on macOS, Mica on
    /// Windows 11. Where the platform has none, the window is transparent.
    /// </summary>
    Material,
}

/// <summary>Specifies whether a window shows normally, minimized, maximized or full screen.</summary>
public enum WindowState : byte
{
    /// <summary>Specifies a window at its own size and place.</summary>
    Normal,

    /// <summary>Specifies a window minimized to the dock or taskbar.</summary>
    Minimized,

    /// <summary>Specifies a window maximized (zoomed, on macOS) to fill the screen's work area.</summary>
    Maximized,

    /// <summary>Specifies a window full screen.</summary>
    FullScreen,
}

/// <summary>Where a window is, how big it is and its state, as an app saves them to open the window there again.</summary>
/// <param name="Position">The window's top-left corner on the desktop, in logical pixels.</param>
/// <param name="Size">The size of the window's content, in logical pixels, when it is in <see cref="WindowState.Normal"/>.</param>
/// <param name="State">Whether the window is normal, maximized or full screen; a minimized window is saved as normal.</param>
public readonly record struct WindowPlacement(Point Position, Size Size, WindowState State);

/// <summary>How a window opens: its title, size and place, the limits on its size, and how it looks.</summary>
public sealed record WindowOptions
{
    /// <summary>Initializes a new instance of the <see cref="WindowOptions"/> record.</summary>
    /// <remarks>Every option starts at its default: an untitled, resizable 800 by 600 window, centred, with the OS's title bar, opaque.</remarks>
    public WindowOptions()
    {
    }

    /// <summary>Gets or initializes the window's title.</summary>
    /// <value>The title; empty by default.</value>
    public string Title { get; init; } = "";

    /// <summary>Gets or initializes the size of the window's content.</summary>
    /// <value>The size, in logical pixels; 800 by 600 by default.</value>
    public Size Size { get; init; } = new(800, 600);

    /// <summary>Gets or initializes the smallest size the window's content can be resized to.</summary>
    /// <value>The size, in logical pixels, or <see langword="null"/> for no limit, the default.</value>
    public Size? MinimumSize { get; init; }

    /// <summary>Gets or initializes the largest size the window's content can be resized to.</summary>
    /// <value>The size, in logical pixels, or <see langword="null"/> for no limit, the default.</value>
    public Size? MaximumSize { get; init; }

    /// <summary>Gets or initializes where the window's top-left corner opens on the desktop.</summary>
    /// <value>The position, in logical pixels, or <see langword="null"/> to centre the window on its screen, the default.</value>
    public Point? Position { get; init; }

    /// <summary>Gets or initializes the state the window opens in.</summary>
    /// <value>The state; <see cref="WindowState.Normal"/> by default.</value>
    public WindowState State { get; init; }

    /// <summary>Gets or initializes a value indicating whether the person can resize the window.</summary>
    /// <value><see langword="true"/> if the window can be resized, the default; otherwise, <see langword="false"/>.</value>
    public bool Resizable { get; init; } = true;

    /// <summary>Gets or initializes a value indicating whether the window stays above other apps' windows.</summary>
    /// <value><see langword="true"/> if the window stays on top; otherwise, <see langword="false"/>, the default.</value>
    public bool AlwaysOnTop { get; init; }

    /// <summary>Gets or initializes how the window's title bar shows.</summary>
    /// <value>The style; <see cref="TitleBarStyle.Standard"/> by default.</value>
    public TitleBarStyle TitleBar { get; init; }

    /// <summary>Gets or initializes what shows behind the window's content where it draws nothing.</summary>
    /// <value>The background; <see cref="WindowBackground.Opaque"/> by default.</value>
    public WindowBackground Background { get; init; }

    /// <summary>Gets or initializes which colors the window can show, beyond sRGB's.</summary>
    /// <value>The range; <see cref="ColorRange.Standard"/> by default. <see cref="PlatformWindow.ColorRange"/> changes it later.</value>
    public ColorRange ColorRange { get; init; }

    /// <summary>Returns options that open a window at a given placement, as saved from <see cref="PlatformWindow.Placement"/>.</summary>
    /// <param name="placement">The placement to open at.</param>
    /// <returns>These options with the placement's position, size and state.</returns>
    public WindowOptions At(WindowPlacement placement) =>
        this with { Position = placement.Position, Size = placement.Size, State = placement.State == WindowState.Minimized ? WindowState.Normal : placement.State };
}
