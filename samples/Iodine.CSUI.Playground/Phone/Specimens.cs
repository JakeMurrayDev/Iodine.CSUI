using Iodine.CSUI;

namespace Iodine.CSUI.Playground;

/// <summary>
/// The iPhone skin's controls one by one, each under the name of UIKit's own in <c>eng/ios/uikit</c>, so that the two can be
/// drawn at the same place and compared. The Phone sample has the same files, and shows them on its Skin page.
/// </summary>
static partial class Specimens
{
    /// <summary>The pages, as <c>eng/ios/uikit/measure.sh</c> names them, with what is on each.</summary>
    public static (string Page, (string Name, Func<Node> Build)[] Items)[] Pages => [.. ControlPages, .. ScreenPages];

    public static Func<Node>? Find(string name)
    {
        foreach (var (_, items) in Pages)
        {
            foreach (var (n, build) in items)
            {
                if (n == name)
                {
                    return build;
                }
            }
        }

        return Array.Find(s_opened, o => o.Name == name).Build;
    }

    static bool Yes() => true;

    static SvgDocument Stroke(string path) =>
        SvgDocument.Parse($"""<svg viewBox="0 0 20 20"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>""");
}
