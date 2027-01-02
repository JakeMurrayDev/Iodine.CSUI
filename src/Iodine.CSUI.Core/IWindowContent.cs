namespace Iodine.CSUI;

/// <summary>
/// What the system asks a window's content about a place in it, before it does something of its own there: iOS shapes its
/// pointer, lifts what a finger holds and shows its menus for views, and the window is one view to it. Android asks it to go back.
/// </summary>
internal interface IWindowContent
{
    /// <summary>Says how the system's pointer looks at a place.</summary>
    /// <param name="at">The place, in logical pixels.</param>
    /// <returns>The shape, and the node that asked for it; the default for the system's own pointer.</returns>
    PointerLook PointerAt(Point at);

    /// <summary>Picks up what a finger, or the pointer, holds: iOS asks as it is about to lift it for a drag that can leave the app.</summary>
    /// <param name="at">Where it holds, in logical pixels.</param>
    /// <returns>What the drag carries, or <see langword="null"/> where there is nothing to pick up, or the hold is something else's.</returns>
    SystemDragItem? DragAt(Point at);

    /// <summary>A drag of the system's is over the window: shows where it would drop.</summary>
    /// <param name="at">Where it is, in logical pixels.</param>
    /// <param name="own">What it carries, if it began in this app; otherwise, none.</param>
    /// <param name="files">Whether it has files of another app's.</param>
    /// <param name="texts">Whether it has text of another app's.</param>
    /// <returns>Whether a node there takes any of it.</returns>
    bool DragOver(Point at, IReadOnlyList<SystemDragItem> own, bool files, bool texts);

    /// <summary>The drag left the window, or has been dropped.</summary>
    void DragLeft();

    /// <summary>Drops what a drag of this app's carries on the node under it that takes its type.</summary>
    /// <returns>Whether one did: if not, what the item has for other apps may still be taken (<see cref="TakerAt"/>).</returns>
    bool DropOwn(Point at, SystemDragItem item);

    /// <summary>
    /// Finds who takes a file or text dropped at a place. Another app's takes a while to arrive, and what is under the place
    /// may have moved by then, so the nodes are noted as it is dropped.
    /// </summary>
    /// <param name="at">Where it is dropped.</param>
    /// <param name="file">Whether it is a file.</param>
    /// <returns>What to call with the file's path, or with the text, on the UI thread; <see langword="null"/> if nothing there takes one.</returns>
    Action<string>? TakerAt(Point at, bool file);

    /// <summary>Makes the menu of the node at a place, which iOS shows for a long press and a secondary click.</summary>
    /// <param name="at">The place, in logical pixels.</param>
    /// <returns>The menu, or <see langword="null"/> if there is none, or the hold is something else's.</returns>
    SystemMenu? MenuAt(Point at);

    /// <summary>Says where a node is now, for the system to put back what it lifted.</summary>
    /// <param name="node">The node's number.</param>
    /// <param name="region">Where it is seen, in logical pixels.</param>
    /// <param name="radius">How round its corners are.</param>
    /// <returns><see langword="false"/> if the node is gone or out of sight.</returns>
    bool PlaceOf(long node, out Bounds region, out float radius);

    /// <summary>The system has the pointer's press for itself: a drag began, or a menu opened. The mouse's button says nothing of it.</summary>
    void PressTaken();

    /// <summary>Says which of the system's own views a pointer meets at a place.</summary>
    /// <param name="at">The place, in logical pixels.</param>
    /// <param name="touch">Whether a finger is about to land there, which the window may want for itself where a view would take it.</param>
    /// <returns>The view's item, or <see langword="null"/> where something of the window's own lies over them and takes the pointer.</returns>
    NativeItem? NativeAt(Point at, bool touch);

    /// <summary>A pointer went down on one of the system's own views, which takes it from the window.</summary>
    /// <param name="press">The press.</param>
    void NativePressed(MouseDownEvent press);

    /// <summary>One of the system's own views took the keyboard from the field that had the focus.</summary>
    void KeyboardTaken();

    /// <summary>The person went back, by Android's button or its swipe from the screen's edge.</summary>
    /// <returns><see langword="true"/> if something was closed or left; <see langword="false"/> to leave the app.</returns>
    bool GoBack();
}

/// <summary>What the system's drag carries of one node.</summary>
/// <param name="node">The node's number.</param>
/// <param name="type">The key of the payload's type, for the app's own nodes.</param>
/// <param name="payload">The payload.</param>
/// <param name="data">What it is to other apps.</param>
/// <param name="region">Where the node is, in logical pixels, for the picture of it that is dragged.</param>
/// <param name="radius">How round its corners are.</param>
internal sealed class SystemDragItem(long node, int type, object payload, DragData data, Bounds region, float radius)
{
    public readonly long Node = node;
    public readonly int Type = type;
    public readonly object Payload = payload;
    public readonly DragData Data = data;
    public readonly Bounds Region = region;
    public readonly float Radius = radius;
}

/// <summary>A node's menu for the system to show, with the state of each item as it opens.</summary>
/// <param name="node">The node's number.</param>
/// <param name="region">Where the node is, in logical pixels.</param>
/// <param name="radius">How round its corners are.</param>
/// <param name="title">The menu's title, shown above it, or an empty string.</param>
/// <param name="items">Its items.</param>
internal sealed class SystemMenu(long node, Bounds region, float radius, string title, IReadOnlyList<SystemMenuItem> items)
{
    public readonly long Node = node;
    public readonly Bounds Region = region;
    public readonly float Radius = radius;
    public readonly string Title = title;
    public readonly IReadOnlyList<SystemMenuItem> Items = items;
}

/// <summary>An item of a menu the system shows: one that runs something, one with a menu of its own, or a line between groups.</summary>
internal sealed class SystemMenuItem
{
    public string Label = "";
    public string? Symbol;
    public bool Enabled = true, Checked, Destructive, Separator;
    public Action? Run;
    public IReadOnlyList<SystemMenuItem>? Items;

    /// <summary>The app's item that this shows, where the app draws the menu itself.</summary>
    public object? Of;
}

/// <summary>How the system's pointer looks over a node.</summary>
/// <param name="Node">A number that is the node's alone while it lives, or 0 for no node.</param>
/// <param name="Region">Where it looks so, in logical pixels.</param>
/// <param name="Cursor">The shape the node asks for.</param>
/// <param name="Effect">What the pointer does with the node.</param>
/// <param name="Radius">How round the node's corners are.</param>
/// <param name="Line">How tall a line of the node's text is, for the I-beam.</param>
internal readonly record struct PointerLook(long Node, Bounds Region, CursorStyle Cursor, PointerEffect Effect, float Radius, float Line);
