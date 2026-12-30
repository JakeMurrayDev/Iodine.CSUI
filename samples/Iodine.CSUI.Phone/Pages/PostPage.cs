using Iodine.CSUI.Playground;
using Iodine.CSUI.Skins.iOS;

namespace Iodine.CSUI.Phone;

/// <summary>Post, the example app of the iPhone skin's screens, which has the whole window. "Leave Post" at the end of its Settings goes back to the other pages.</summary>
static class PostPage
{
    static readonly Post s_post = new();

    public static Node Build()
    {
        Ios.UseThemes();
        var shown = Program.Shown.Value;
        return Ios.Root(IosScreens.Build(s_post, () => shown?.Value = [Program.First]).SizeFull());
    }
}
