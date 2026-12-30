namespace Iodine.CSUI;

/// <summary>Specifies why a popup opened, closed or moved without its usual transition.</summary>
/// <remarks>
/// Its parts hold <see cref="NodeStates.Instant"/> while it is anything but <see cref="None"/>, so their styles can
/// leave transitions off.
/// </remarks>
public enum PopupInstant : byte
{
    /// <summary>Specifies an ordinary open or close: transitions play.</summary>
    None,
    /// <summary>
    /// Specifies a tooltip opened at once because one in its group had just shown, or closed because another in its
    /// group opened.
    /// </summary>
    Delay,
    /// <summary>
    /// Specifies a popup opened because its trigger took focus from the keyboard, or a popover closed as focus left it.
    /// </summary>
    Focus,
    /// <summary>Specifies a popup dismissed by Escape or by a press on its trigger.</summary>
    Dismiss,
    /// <summary>Specifies a popover opened or closed from the keyboard: Enter or Space on its trigger.</summary>
    Click,
    /// <summary>
    /// Specifies a menu of a menubar opened or closed as another of the bar's took its place, or as focus moved between
    /// them.
    /// </summary>
    /// <remarks>The bar's menus swap without playing their transitions.</remarks>
    Group,
}

/// <summary>
/// Represents where a popup's positioner goes against its trigger: the side and alignment it asks for, the gaps, and
/// what it does when the window has no room there.
/// </summary>
/// <remarks>
/// <see cref="Anchoring"/> does the placing. Make one with <c>new()</c>, so that its defaults apply:
/// <c>new PositionerOptions { Side = Side.Right, SideOffset = 8 }</c>.
/// </remarks>
public record struct PositionerOptions()
{
    /// <summary>Gets or initializes the side of the trigger to go on.</summary>
    /// <value>The side, or <see langword="null"/> for the popup's own default: top for a tooltip, bottom
    /// otherwise.</value>
    public Side? Side { get; init; }

    /// <summary>Gets or initializes where along that side the popup goes.</summary>
    /// <value>The alignment, or <see langword="null"/> for the popup's own default: the start for a submenu, else
    /// centred.</value>
    public Alignment? Align { get; init; }

    /// <summary>Gets or initializes the gap between trigger and popup.</summary>
    /// <value>The gap, in logical pixels.</value>
    public float SideOffset { get; init; }

    /// <summary>Gets or initializes the shift along the side.</summary>
    /// <value>The shift, in logical pixels: toward the end for <see cref="Alignment.Start"/> and centre, toward the
    /// start for end.</value>
    public float AlignOffset { get; init; }

    /// <summary>Gets or initializes a function that works out the gap from the sizes and the side chosen.</summary>
    /// <value>The function, or <see langword="null"/> for none. It wins over <see cref="SideOffset"/>.</value>
    public OffsetFunction? SideOffsetBy { get; init; }

    /// <summary>Gets or initializes a function that works out the shift from the sizes and the side chosen.</summary>
    /// <value>The function, or <see langword="null"/> for none. It wins over <see cref="AlignOffset"/>.</value>
    public OffsetFunction? AlignOffsetBy { get; init; }

    /// <summary>Gets or initializes the node the popup keeps within, such as one pane of a split view.</summary>
    /// <value>The node, or <see langword="default"/>, the default, for the whole window.</value>
    /// <remarks>
    /// The popup flips, shifts and measures its room against the part of the node that shows in the window, and moves
    /// with it as it is laid out again. It is still drawn above everything, so one bigger than the node reaches past it.
    /// </remarks>
    public Node CollisionBoundary { get; init; }

    /// <summary>
    /// Gets or initializes how far the popup keeps from the edges of the window, or of <see cref="CollisionBoundary"/>.
    /// </summary>
    /// <value>The padding on each side; 5 logical pixels by default.</value>
    public Edges CollisionPadding { get; init; } = Edges.All(5);

    /// <summary>
    /// Gets or initializes what the popup does when its side or alignment doesn't fit: flip, shift or nothing.
    /// </summary>
    /// <value>The avoidance, or <see langword="null"/> for the popup's own default: flipping both for most, and for a
    /// menu flipping its side and sliding along it.</value>
    public CollisionAvoidance? CollisionAvoidance { get; init; }

    /// <summary>
    /// Gets or initializes a value indicating whether the popup stays in the window when it is shifted, even once its
    /// trigger has scrolled away.
    /// </summary>
    /// <value><see langword="true"/> to keep it in the window; otherwise, <see langword="false"/>.</value>
    public bool Sticky { get; init; }

    /// <summary>Gets or initializes how close the arrow may come to the popup's corners.</summary>
    /// <value>The padding, in logical pixels; 5 by default.</value>
    public float ArrowPadding { get; init; } = 5;

    /// <summary>
    /// Gets or initializes a value indicating whether the popup follows the trigger as views scroll and layouts move
    /// it.
    /// </summary>
    /// <value><see langword="true"/>, the default, to follow it; <see langword="false"/> to stay where it opened until
    /// its own size or the window's changes.</value>
    public bool TrackAnchor { get; init; } = true;

    /// <summary>Gets or initializes the popup's draw order among overlays.</summary>
    /// <value>The layer: higher above lower, then in tree order; 1000 by default.</value>
    public int Layer { get; init; } = 1000;

    /// <summary>Returns the box the popup keeps within, in window coordinates, for <see cref="AnchorRequest.Boundary"/>.</summary>
    /// <param name="anchor">Where the trigger is drawn, as <see cref="NodeLayout.WindowBounds"/> gives it: its window's size and insets are used.</param>
    /// <returns>
    /// What shows of <see cref="CollisionBoundary"/>, clear of what the system covers of the window; all of the window that is
    /// clear if there is none, or if it was removed, has no size or is out of sight. Where a folding phone bends through the
    /// window, it is the side the trigger is on.
    /// </returns>
    /// <remarks>Reading it inside a computation subscribes the computation to where the node is.</remarks>
    public readonly Bounds BoundaryIn(in WindowBounds anchor) => Within(anchor.Insets.ClearAreaBeside(anchor.Window, new Point(anchor.Box.X + anchor.Box.Width / 2, anchor.Box.Y + anchor.Box.Height / 2)));

    /// <summary>
    /// Returns the box the popup keeps within in a window of a size, in window coordinates, for <see cref="AnchorRequest.Boundary"/>.
    /// </summary>
    /// <param name="window">The size of the window.</param>
    /// <returns>
    /// What shows of <see cref="CollisionBoundary"/>; the whole window if there is none, or if it was removed, has no
    /// size or is scrolled out of sight.
    /// </returns>
    /// <remarks>
    /// A size doesn't say what the system covers of the window: <see cref="BoundaryIn(in WindowBounds)"/> keeps clear of that.
    /// Reading it inside a computation subscribes the computation to where the node is.
    /// </remarks>
    public readonly Bounds BoundaryIn(Size window) => Within(new Bounds(0, 0, window.Width, window.Height));

    readonly Bounds Within(Bounds window)
    {
        if (!CollisionBoundary.IsAlive)
        {
            return window;
        }

        var at = CollisionBoundary.WindowBounds();
        var shown = at.Box.Intersect(at.Clip).Intersect(window);
        return shown.IsEmpty ? window : shown;
    }
}

/// <summary>Specifies along which axes a popup follows the pointer over its trigger, rather than sitting against the whole trigger.</summary>
public enum CursorAxis : byte
{
    /// <summary>Specifies a popup placed against its trigger.</summary>
    None,
    /// <summary>Specifies a popup placed at the pointer across the trigger, and against the trigger's top and bottom.</summary>
    X,
    /// <summary>Specifies a popup placed at the pointer down the trigger, and against the trigger's sides.</summary>
    Y,
    /// <summary>Specifies a popup placed at the pointer, which the pointer can't reach.</summary>
    Both,
}

/// <summary>Specifies how a dialog or popover holds its window while it is open.</summary>
public enum PopupModal : byte
{
    /// <summary>
    /// Specifies no hold: the rest of the window works as usual, and focus moving out of a dialog closes it.
    /// </summary>
    None,
    /// <summary>
    /// Specifies that Tab keeps to the popup and assistive technology finds only it, but the pointer still reaches the
    /// rest of the window: a press there closes it.
    /// </summary>
    TrapFocus,
    /// <summary>
    /// Specifies that Tab keeps to the popup, assistive technology finds only it, and the pointer reaches nothing else:
    /// the views behind don't scroll, and a press outside it lands on its backdrop.
    /// </summary>
    Modal,
}

/// <summary>
/// Represents the rule by which a popup decides, as it opens or closes, whether to do so without its transition
/// (<see cref="Popup.Instant"/>).
/// </summary>
/// <param name="open"><see langword="true"/> if the popup is opening; <see langword="false"/> if it is closing.</param>
/// <param name="details">Why it is opening or closing.</param>
/// <param name="now">The instant it has now.</param>
/// <returns>The instant it opens or closes with; <see cref="PopupInstant.None"/> to play its transitions.</returns>
/// <remarks><see cref="PopupInstants"/> has the usual rules.</remarks>
public delegate PopupInstant PopupInstantRule(bool open, in ChangeDetails details, PopupInstant now);

/// <summary>Provides the usual rules for when a popup opens or closes without its transition.</summary>
public static class PopupInstants
{
    /// <summary>Represents the rule of a popup whose transitions always play, such as a dialog.</summary>
    public static readonly PopupInstantRule Never = static (bool _, in ChangeDetails _, PopupInstant _) => PopupInstant.None;

    /// <summary>Represents the rule of a hint, such as a tooltip or a preview card.</summary>
    /// <remarks>
    /// Opened by keyboard focus, or closed by a press or Escape, it skips its transition; a hover plays it; anything
    /// else keeps the instant it has, unless that came from its group.
    /// </remarks>
    public static readonly PopupInstantRule Hint = static (bool open, in ChangeDetails d, PopupInstant now) => d.Reason switch
    {
        ChangeReason.TriggerFocus when open => PopupInstant.Focus,
        ChangeReason.TriggerPress or ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
        ChangeReason.TriggerHover => PopupInstant.None,
        _ => now == PopupInstant.Delay ? PopupInstant.None : now,
    };

    /// <summary>Represents the rule of something pressed open, such as a popover; the default.</summary>
    /// <remarks>
    /// Enter or Space on its trigger, Escape and focus leaving skip the transition; the pointer plays it.
    /// </remarks>
    public static readonly PopupInstantRule Press = static (bool open, in ChangeDetails d, PopupInstant _) => d.Reason switch
    {
        ChangeReason.TriggerPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
        ChangeReason.EscapeKey when !open => PopupInstant.Dismiss,
        ChangeReason.FocusOut => PopupInstant.Focus,
        _ => PopupInstant.None,
    };

    /// <summary>
    /// Represents the rule of a menu: opened or chosen from the keyboard, or closed by Escape or from code, it skips
    /// its transition.
    /// </summary>
    public static readonly PopupInstantRule Menu = static (bool open, in ChangeDetails d, PopupInstant _) => d.Reason switch
    {
        ChangeReason.TriggerPress or ChangeReason.ItemPress when d.Pointer == PointerKind.Keyboard => PopupInstant.Click,
        ChangeReason.EscapeKey or ChangeReason.None when !open => PopupInstant.Dismiss,
        _ => PopupInstant.None,
    };

    /// <summary>
    /// Represents the rule of a menu of a bar: as <see cref="Menu"/>, and swapping with the bar's other menus, as the
    /// pointer or the keyboard moves along the bar, it skips its transition.
    /// </summary>
    public static readonly PopupInstantRule MenuInBar = static (bool open, in ChangeDetails d, PopupInstant now) =>
        d.Reason is ChangeReason.TriggerFocus or ChangeReason.FocusOut or ChangeReason.TriggerHover
            or ChangeReason.ListNavigation or ChangeReason.SiblingOpen
            ? PopupInstant.Group : Menu(open, in d, now);
}

/// <summary>Specifies which closings of a popup that took focus give focus back to its trigger.</summary>
public enum PopupFocusReturn : byte
{
    /// <summary>
    /// Specifies any closing but of one the pointer opened, which never took focus, or by focus leaving, which went
    /// where it was going.
    /// </summary>
    UnlessOpenedByHover,
    /// <summary>
    /// Specifies any closing but by a press elsewhere, a cancelled open or another popup taking its place, which leave
    /// focus where the pointer put it, or by focus leaving.
    /// </summary>
    /// <remarks>A menu uses it: one hover opened may still have taken focus by the keys.</remarks>
    UnlessClosedByPointer,
}
