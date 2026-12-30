using Iodine.CSUI.Playground;
using Iodine.CSUI.Skins.iOS;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>The iPhone skin's controls, which the Playground's iPhone page shows too, in the system's light or dark and its text size.</summary>
static class SkinPage
{
    /// <summary>What the controls hold.</summary>
    public static readonly IosControls.State State = new();

    public static Node Build()
    {
        Ios.UseThemes();
        return Ios.Root(Div().SizeFull().OverflowYScroll().Child(Div().FlexCol().Px(20).Py(16).Child(IosControls.Build(State))));
    }
}
