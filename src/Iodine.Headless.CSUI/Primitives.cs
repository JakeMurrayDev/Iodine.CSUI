using Iodine.CSUI;

namespace Iodine.Headless.CSUI;

/// <summary>Settings the primitives read where they are built.</summary>
public static class Primitives
{
    /// <summary>
    /// Which way the layout reads, for the arrow keys: in a right-to-left layout Left moves forward through a
    /// horizontal group and Right back. Up, Down, Home and End don't change. Provide it around the part of the tree
    /// it applies to: <c>UI.Provide(Primitives.Direction, TextDirection.RightToLeft, () => content)</c>.
    /// </summary>
    public static readonly Context<TextDirection> Direction = new(TextDirection.LeftToRight);
}
