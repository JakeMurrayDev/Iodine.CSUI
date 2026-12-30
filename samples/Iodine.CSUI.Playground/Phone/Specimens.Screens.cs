using Iodine.CSUI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    /// <summary>What <c>eng/ios/uikit/Screens.m</c> has: rows, bars and sheets.</summary>
    static (string Page, (string Name, Func<Node> Build)[] Items)[] ScreenPages => [.. RowPages];
}
