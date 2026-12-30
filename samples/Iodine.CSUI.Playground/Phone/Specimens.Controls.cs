using Iodine.CSUI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    /// <summary>What <c>eng/ios/uikit/Controls.m</c> has: buttons, fields, pickers and what they open.</summary>
    static (string Page, (string Name, Func<Node> Build)[] Items)[] ControlPages =>
    [
        ("buttons", Buttons),
        ("button-sizes", ButtonSizes),
        ("button-more", ButtonMore),
    ];
}
