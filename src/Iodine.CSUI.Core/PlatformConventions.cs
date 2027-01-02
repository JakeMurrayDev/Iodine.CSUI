using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>Specifies an operating system whose conventions an app follows.</summary>
public enum PlatformKind : byte
{
    /// <summary>Specifies macOS.</summary>
    MacOS,

    /// <summary>Specifies Windows.</summary>
    Windows,

    /// <summary>Specifies Linux, with GNOME's conventions.</summary>
    Linux,

    /// <summary>Specifies iOS and iPadOS.</summary>
    IOS,

    /// <summary>Specifies Android.</summary>
    Android,
}

/// <summary>Which conventions Apple's platforms share, for code that would otherwise ask only for macOS.</summary>
/// <remarks>
/// <see cref="OperatingSystem.IsMacOS"/> stays the question for what is AppKit's or needs the Mac itself.
/// </remarks>
internal static class ApplePlatforms
{
    /// <summary>
    /// Whether a platform is Apple's: its keyboards have ⌘ and ⌥, which shortcuts use and menus show as symbols, and its
    /// menus say Quit and Zoom. An iPad's or an iPhone's keyboard is the Mac's.
    /// </summary>
    public static bool IsApple(this PlatformKind platform) => platform is PlatformKind.MacOS or PlatformKind.IOS;

    /// <summary>Whether the app runs on one of them.</summary>
    public static bool Running => PlatformConventions.RunningPlatform.IsApple();
}

/// <summary>Specifies which controls the Tab key reaches.</summary>
public enum KeyboardReach : byte
{
    /// <summary>Specifies that Tab reaches every control that takes focus.</summary>
    AllControls,

    /// <summary>Specifies that Tab reaches text fields and lists only, as macOS does while its keyboard navigation setting is off.</summary>
    TextAndLists,
}

/// <summary>Specifies where a dialog puts the button that confirms it.</summary>
public enum ButtonOrder : byte
{
    /// <summary>Specifies that the confirming button comes last, after Cancel, as on macOS and GNOME.</summary>
    AffirmativeLast,

    /// <summary>Specifies that the confirming button comes first, before Cancel, as on Windows.</summary>
    AffirmativeFirst,
}

/// <summary>Specifies how a press on an item of a list changes the selection.</summary>
public enum SelectionBehavior : byte
{
    /// <summary>Specifies that a press replaces the selection with the item, and a press with the toggle modifier adds or removes it, as desktop lists do.</summary>
    Replace,

    /// <summary>Specifies that a press adds or removes the item, as check boxes and touch lists do.</summary>
    Toggle,
}

/// <summary>Specifies what extending a list's selection to an item does with the range, the items from the one selected last to it, and with what was selected before.</summary>
public enum RangeSelection : byte
{
    /// <summary>Specifies that the range replaces the selection, as Shift has it on Windows and GNOME.</summary>
    Replace,

    /// <summary>Specifies that the range takes the place of the one extended to just before, and the items outside both stay selected, as Shift has it on macOS.</summary>
    Move,

    /// <summary>Specifies that the range is added to the selection, as Ctrl with Shift has it on Windows.</summary>
    Add,

    /// <summary>Specifies that the range takes the state of the item it starts from, selected or not, and the others keep theirs, as Ctrl with Shift has it on GNOME, and Shift over check boxes.</summary>
    Match,
}

/// <summary>
/// Represents the conventions of one platform that controls follow: which controls Tab reaches, where a dialog puts
/// its buttons, when a context menu opens, how lists select, and how long hovers and typing wait.
/// </summary>
/// <remarks>
/// Controls read <see cref="Current"/> when they act, so an app can follow another platform's conventions, or change
/// one, by setting it. Each platform's preset mimics what its own controls do; it does not reproduce every detail.
/// </remarks>
public sealed record PlatformConventions
{
    [ThreadStatic]
    private static PlatformConventions? t_current;

    private static PlatformConventions? s_default;

    /// <summary>Initializes a new instance of the <see cref="PlatformConventions"/> record.</summary>
    /// <remarks>Every convention starts at its default; set them with an object initializer, or start from a preset with <c>with</c>.</remarks>
    public PlatformConventions()
    {
    }

    /// <summary>Gets or initializes the platform the conventions come from.</summary>
    /// <value>The platform.</value>
    public PlatformKind Platform { get; init; }

    /// <summary>Gets or initializes which controls Tab reaches.</summary>
    /// <value>The controls Tab reaches.</value>
    public KeyboardReach KeyboardReach { get; init; }

    /// <summary>Gets or initializes where a dialog puts the button that confirms it.</summary>
    /// <value>Where the confirming button goes.</value>
    public ButtonOrder ButtonOrder { get; init; }

    /// <summary>Gets or initializes a value indicating whether a context menu opens as the secondary button comes up, rather than as it goes down.</summary>
    /// <value><see langword="true"/> if a context menu opens on release; otherwise, <see langword="false"/>.</value>
    public bool ContextMenuOnRelease { get; init; }

    /// <summary>Gets or initializes a value indicating whether Alt with a letter presses the control whose access key it is.</summary>
    /// <value><see langword="true"/> if access keys work; otherwise, <see langword="false"/>.</value>
    public bool AccessKeys { get; init; }

    /// <summary>Gets or initializes the modifier that adds an item to a list's selection or takes it out: ⌘ on Apple's platforms, Ctrl elsewhere.</summary>
    /// <value>The modifier.</value>
    public Modifiers ToggleModifier { get; init; }

    /// <summary>Gets or initializes how a press on an item of a list changes the selection.</summary>
    /// <value>How a press changes the selection.</value>
    public SelectionBehavior ListSelection { get; init; }

    /// <summary>Gets or initializes what Shift does with a press or an arrow key in a list that selects several items.</summary>
    /// <value>What becomes of the range and of the rest of the selection: <see cref="RangeSelection.Move"/> on macOS, <see cref="RangeSelection.Replace"/> on Windows and GNOME, the default.</value>
    /// <remarks>Where a press adds or removes its item (<see cref="SelectionBehavior.Toggle"/>), a range always has <see cref="RangeSelection.Match"/>.</remarks>
    public RangeSelection ShiftSelection { get; init; }

    /// <summary>Gets or initializes what Shift together with <see cref="ToggleModifier"/> does in a list that selects several items.</summary>
    /// <value>
    /// What becomes of the range and of the rest of the selection: <see cref="RangeSelection.Add"/> on Windows,
    /// <see cref="RangeSelection.Match"/> on GNOME. <see langword="null"/>, the default, where a press then adds or removes
    /// its own item alone and a key extends as Shift does, as on macOS.
    /// </value>
    public RangeSelection? ToggleShiftSelection { get; init; }

    /// <summary>Gets or initializes a value indicating whether a list's item acts on a double click, rather than on a single press.</summary>
    /// <value><see langword="true"/> if an item acts on a double click; otherwise, <see langword="false"/>.</value>
    public bool ActivateOnDoubleClick { get; init; }

    /// <summary>Gets or initializes how long the pointer rests on a control before its tooltip shows.</summary>
    /// <value>The delay before a tooltip shows.</value>
    public TimeSpan TooltipDelay { get; init; }

    /// <summary>Gets or initializes how long the pointer rests on a submenu's item before the submenu opens.</summary>
    /// <value>The delay before a submenu opens.</value>
    public TimeSpan SubmenuDelay { get; init; }

    /// <summary>
    /// Gets or initializes how long a finger rests on a button that opens a menu before the menu opens under it, so that the
    /// finger can slide to an item and choose it by lifting there.
    /// </summary>
    /// <value>
    /// The delay: 150 ms on iOS, as UIKit has it; zero where a menu opens only as the finger lifts. The default is zero.
    /// </value>
    /// <remarks>
    /// Inside a view that scrolls the finger rests twice as long, since it may be about to scroll. Where the delay isn't zero, a
    /// finger that opened a context menu by holding can slide to an item too.
    /// </remarks>
    public TimeSpan MenuHoldDelay { get; init; }

    /// <summary>Gets or initializes how long typing to jump to an item waits for the next character before it starts again.</summary>
    /// <value>The time typing waits for the next character.</value>
    public TimeSpan TypeaheadTimeout { get; init; }

    /// <summary>Gets or initializes the character a password field shows for each character of its text.</summary>
    /// <value>The mask: a bullet (U+2022) on Apple's platforms and Android, a black circle (U+25CF) on Windows and Linux.</value>
    public char MaskCharacter { get; init; } = '\u25CF';

    /// <summary>Gets or initializes a value indicating whether a trackpad or a finger that scrolls past a view's end stretches it, and it springs back.</summary>
    /// <value><see langword="true"/> on Apple's platforms; otherwise, <see langword="false"/>.</value>
    public bool ElasticScroll { get; init; }

    /// <summary>Gets or initializes a value indicating whether a pen presses as a finger does: it scrolls what it drags, and a tap chooses as it lifts.</summary>
    /// <value><see langword="true"/> on iOS and Android; <see langword="false"/> where a pen drags and selects as the mouse does. The default is <see langword="false"/>.</value>
    /// <remarks>A pen that hovers is like the mouse either way.</remarks>
    public bool PenTouches { get; init; }

    /// <summary>Determines whether a press is one that a finger's rules go for.</summary>
    /// <param name="pointer">What presses, as the press's event says.</param>
    /// <returns><see langword="true"/> for a finger, and for a pen where <see cref="PenTouches"/>; otherwise, <see langword="false"/>.</returns>
    /// <remarks>Ask it of a press rather than <c>Pointer == PointerKind.Touch</c>, so that a pen on a tablet works as a finger there.</remarks>
    public bool Touches(PointerKind pointer) => pointer == PointerKind.Touch || pointer == PointerKind.Pen && PenTouches;

    /// <summary>Gets or initializes a value indicating whether the framework's components answer a finger with feedback the hand feels.</summary>
    /// <value><see langword="true"/> on iOS; otherwise, <see langword="false"/>.</value>
    /// <remarks>
    /// To turn it off for the whole app, as when the person asks in the app's own settings, set <see cref="Default"/>:
    /// <c>PlatformConventions.Default = PlatformConventions.Default with { TouchFeedback = false };</c>. What the app plays
    /// itself with <see cref="Haptics.Play"/> stays. A mouse, a key or a pen never causes any.
    /// </remarks>
    public bool TouchFeedback { get; init; }

    /// <summary>Gets or initializes the key that goes back to the screen before, with <see cref="BackModifier"/>.</summary>
    /// <value>The key: <c>[</c> on Apple's platforms, the left arrow elsewhere. Where the tree reads from right to left, an arrow is the other one.</value>
    public Key BackKey { get; init; } = Key.Left;

    /// <summary>Gets or initializes the modifier held with <see cref="BackKey"/>.</summary>
    /// <value>The modifier: ⌘ on Apple's platforms, Alt elsewhere.</value>
    public Modifiers BackModifier { get; init; } = Modifiers.Alt;

    /// <summary>Gets or initializes a value indicating whether Escape goes back to the screen before, once no dialog, menu or control wants it.</summary>
    /// <value><see langword="true"/> on iOS, where VoiceOver's two-finger scrub is one, and on Android, where the system's back is; <see langword="false"/> on a desktop.</value>
    public bool EscapeGoesBack { get; init; }

    /// <summary>
    /// Gets how long a view flung by a finger takes to slow by e: UIKit's lists lose 0.2% of their speed each
    /// millisecond (<c>UIScrollViewDecelerationRateNormal</c>), and the other platforms slow as a dragged view always has here.
    /// </summary>
    /// <value>The time, in seconds.</value>
    internal float TouchFlingSeconds => Platform == PlatformKind.IOS ? 0.4995f : FlingSeconds;

    /// <summary>
    /// Gets a value indicating whether a view a trackpad scrolled coasts by itself once the fingers lift: iOS says when they
    /// do and how fast they went, where macOS goes on scrolling for them.
    /// </summary>
    /// <value><see langword="true"/> on iOS; otherwise, <see langword="false"/>.</value>
    internal bool TrackpadCoasts => Platform == PlatformKind.IOS;

    /// <summary>How long a view flung by the mouse or a pen takes to slow by e, in seconds.</summary>
    internal const float FlingSeconds = 0.325f;

    /// <summary>Gets the conventions of macOS, with its keyboard navigation setting off, as it ships.</summary>
    /// <value>The macOS preset.</value>
    public static PlatformConventions MacOS { get; } = new()
    {
        Platform = PlatformKind.MacOS,
        KeyboardReach = KeyboardReach.TextAndLists,
        ButtonOrder = ButtonOrder.AffirmativeLast,
        ContextMenuOnRelease = false,
        AccessKeys = false,
        ToggleModifier = Modifiers.Super,
        ListSelection = SelectionBehavior.Replace,
        ShiftSelection = RangeSelection.Move,
        ActivateOnDoubleClick = true,
        TooltipDelay = TimeSpan.FromMilliseconds(1000),
        SubmenuDelay = TimeSpan.FromMilliseconds(100),
        TypeaheadTimeout = TimeSpan.FromMilliseconds(1000),
        MaskCharacter = '\u2022',
        ElasticScroll = true,
        BackKey = Key.LeftBracket,
        BackModifier = Modifiers.Super,
    };

    /// <summary>Gets the conventions of Windows.</summary>
    /// <value>The Windows preset.</value>
    public static PlatformConventions Windows { get; } = new()
    {
        Platform = PlatformKind.Windows,
        KeyboardReach = KeyboardReach.AllControls,
        ButtonOrder = ButtonOrder.AffirmativeFirst,
        ContextMenuOnRelease = true,
        AccessKeys = true,
        ToggleModifier = Modifiers.Control,
        ListSelection = SelectionBehavior.Replace,
        ShiftSelection = RangeSelection.Replace,
        ToggleShiftSelection = RangeSelection.Add,
        ActivateOnDoubleClick = true,
        TooltipDelay = TimeSpan.FromMilliseconds(500),
        SubmenuDelay = TimeSpan.FromMilliseconds(400),
        TypeaheadTimeout = TimeSpan.FromMilliseconds(1000),
    };

    /// <summary>Gets the conventions of Linux, following GNOME.</summary>
    /// <value>The Linux preset.</value>
    public static PlatformConventions Linux { get; } = new()
    {
        Platform = PlatformKind.Linux,
        KeyboardReach = KeyboardReach.AllControls,
        ButtonOrder = ButtonOrder.AffirmativeLast,
        ContextMenuOnRelease = false,
        AccessKeys = true,
        ToggleModifier = Modifiers.Control,
        ListSelection = SelectionBehavior.Replace,
        ShiftSelection = RangeSelection.Replace,
        ToggleShiftSelection = RangeSelection.Match,
        ActivateOnDoubleClick = true,
        TooltipDelay = TimeSpan.FromMilliseconds(500),
        SubmenuDelay = TimeSpan.FromMilliseconds(200),
        TypeaheadTimeout = TimeSpan.FromMilliseconds(1000),
    };

    /// <summary>Gets the conventions of iOS and iPadOS, for touch.</summary>
    /// <value>The iOS preset.</value>
    public static PlatformConventions IOS { get; } = MacOS with
    {
        Platform = PlatformKind.IOS,
        PenTouches = true,
        KeyboardReach = KeyboardReach.AllControls,
        ListSelection = SelectionBehavior.Toggle,
        ActivateOnDoubleClick = false,
        TouchFeedback = true,
        EscapeGoesBack = true,
        MenuHoldDelay = TimeSpan.FromMilliseconds(150),
    };

    /// <summary>Gets the conventions of Android, for touch.</summary>
    /// <value>The Android preset.</value>
    public static PlatformConventions Android { get; } = Linux with
    {
        Platform = PlatformKind.Android,
        PenTouches = true,
        ButtonOrder = ButtonOrder.AffirmativeLast,
        AccessKeys = false,
        ListSelection = SelectionBehavior.Toggle,
        ActivateOnDoubleClick = false,
        MaskCharacter = '\u2022',
        ElasticScroll = false,
        EscapeGoesBack = true,
    };

    /// <summary>Gets or sets the conventions of the platform the app runs on, read once from the platform's settings where they say more than its preset.</summary>
    /// <value>The conventions threads use until they set <see cref="Current"/> themselves.</value>
    public static PlatformConventions Default
    {
        get => s_default ??= Detect();
        set
        {
            s_default = value;
            CSUI.Platform.ConventionsChanged();
        }
    }

    /// <summary>Gets or sets the conventions controls follow on the calling thread.</summary>
    /// <value>The thread's own conventions if it set some, else <see cref="Default"/>.</value>
    public static PlatformConventions Current
    {
        get => t_current ?? Default;
        set
        {
            t_current = value;
            CSUI.Platform.ConventionsChanged();
        }
    }

    /// <summary>Returns the preset of a platform.</summary>
    /// <param name="platform">The platform.</param>
    /// <returns>The platform's conventions as it ships, without reading its settings.</returns>
    public static PlatformConventions For(PlatformKind platform) => platform switch
    {
        PlatformKind.MacOS => MacOS,
        PlatformKind.Windows => Windows,
        PlatformKind.IOS => IOS,
        PlatformKind.Android => Android,
        _ => Linux,
    };

    /// <summary>Gets the platform the app runs on.</summary>
    /// <value>The running platform; Linux for any platform without a preset of its own.</value>
    public static PlatformKind RunningPlatform =>
        OperatingSystem.IsMacOS() ? PlatformKind.MacOS
        : OperatingSystem.IsWindows() ? PlatformKind.Windows
        : OperatingSystem.IsIOS() ? PlatformKind.IOS
        : OperatingSystem.IsAndroid() ? PlatformKind.Android
        : PlatformKind.Linux;

    private static PlatformConventions Detect()
    {
        var preset = For(RunningPlatform);
        if (OperatingSystem.IsMacOS() && MacKeyboardNavigationOn())
        {
            preset = preset with { KeyboardReach = KeyboardReach.AllControls };
        }

        return preset;
    }

    private static bool MacKeyboardNavigationOn()
    {
        try
        {
            var defaults = ObjC.Send(ObjC.Class("NSUserDefaults"), ObjC.Selector("standardUserDefaults"));
            var key = ObjC.NewString("AppleKeyboardUIMode");
            nint mode = ObjC.GetInt(defaults, ObjC.Selector("integerForKey:"), key);
            ObjC.Release(key);
            return (mode & 2) != 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            return false;
        }
    }
}
