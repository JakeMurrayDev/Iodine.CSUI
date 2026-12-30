using Iodine.CSUI.Playground;
using Iodine.CSUI.Skins.iOS;

namespace Iodine.CSUI.Phone;

/// <summary>Post, the example app of the iPhone skin's screens, which has the whole window. "Leave Post" at the end of its Settings goes back to the other pages.</summary>
static class PostPage
{
    /// <summary>What the app knows.</summary>
    public static readonly Post Post = new();

    public static Node Build()
    {
        Ios.UseThemes();
        var shown = Program.Shown.Value;
        return Ios.Root(IosScreens.Build(Post, () => shown?.Value = [Program.First]).SizeFull());
    }
}
