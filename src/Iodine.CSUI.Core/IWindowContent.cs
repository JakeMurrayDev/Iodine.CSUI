namespace Iodine.CSUI;

/// <summary>
/// What the system asks a window's content about a place in it, before it does something of its own there: iOS shapes its
/// pointer, lifts what a finger holds and shows its menus for views, and the window is one view to it.
/// </summary>
internal interface IWindowContent
{
    /// <summary>Says how the system's pointer looks at a place.</summary>
    /// <param name="at">The place, in logical pixels.</param>
    /// <returns>The shape, and the node that asked for it; the default for the system's own pointer.</returns>
    PointerLook PointerAt(Point at);
}

/// <summary>How the system's pointer looks over a node.</summary>
/// <param name="Node">A number that is the node's alone while it lives, or 0 for no node.</param>
/// <param name="Region">Where it looks so, in logical pixels.</param>
/// <param name="Cursor">The shape the node asks for.</param>
/// <param name="Effect">What the pointer does with the node.</param>
/// <param name="Radius">How round the node's corners are.</param>
/// <param name="Line">How tall a line of the node's text is, for the I-beam.</param>
internal readonly record struct PointerLook(long Node, Bounds Region, CursorStyle Cursor, PointerEffect Effect, float Radius, float Line);
