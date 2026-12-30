using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

// The iPhone skin: the screens the Phone sample shows too, drawn twice, in iOS's light and dark themes over one set of
// signals, so a change in one shows in the other.
static class IosPage
{
    public static Node Build(PlaygroundApp app)
    {
        var state = new IosControls.State();
        var tint = Signal<Func<Theme, Rgba>>(IosColors.SystemBlue);
        return Kit.Page("iPhone",
            "Iodine.CSUI.Skins.iOS: the headless controls drawn as UIKit draws its own on iOS 27, Liquid Glass included, " +
            "each as wide as an iPhone's screen. The same controls show in the light theme and the dark one, sharing their values.",
            Kit.Section("Tint",
                "An app has one tint, which its main button, its links and what is chosen are drawn in.",
                Kit.Segmented(tint, (IosColors.SystemBlue, "Blue"), (IosColors.SystemGreen, "Green"), (IosColors.SystemOrange, "Orange"),
                    (IosColors.SystemPink, "Pink"), (IosColors.SystemIndigo, "Indigo"))),
            Kit.Section("Controls",
                "Press and hold a button to see its pressed look; one on glass swells under the finger. Tab reaches every control, as an iPad's keyboard does.",
                Both(tint, () => IosControls.Build(state))));
    }

    static Node Both(Signal<Func<Theme, Rgba>> tint, Func<Node> build) =>
        Div().Flex().FlexWrap().ItemsStart().Gap(16).Children(
            ProvideTheme(() => Ios.ThemeFor(tint.Value, dark: false), () => Screen(build)),
            ProvideTheme(() => Ios.ThemeFor(tint.Value, dark: true), () => Screen(build)));

    static Node Screen(Func<Node> build) =>
        Ios.Root(Div().FlexCol().W(402).Px(20).Py(24).Rounded(32).Border(1).BorderColor(static t => t.Border).Child(build()));
}
