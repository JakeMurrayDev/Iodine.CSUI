using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

/// <summary>
/// The iPhone skin's controls as a screen shows them, in boxes named for what is in them. The Playground's iPhone page
/// draws it twice, in light and dark over the same values, and the Phone sample's Skin page once.
/// </summary>
static partial class IosControls
{
    /// <summary>What the controls hold, so that two drawings of them agree.</summary>
    public sealed class State
    {
        public readonly Signal<int> Presses = Signal(0);
        public readonly Signal<bool> Busy = Signal(false);
    }

    static readonly SvgDocument s_plus = Glyph("M10 2.5 V17.5 M2.5 10 H17.5");

    static SvgDocument Glyph(string path) =>
        SvgDocument.Parse($"""<svg viewBox="0 0 20 20"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    static bool Yes() => true;

    public static Node Build(State state) => Div().FlexCol().Gap(28).Children(
        Buttons(state));

    static Node Box(string title, params ReadOnlySpan<Node> content) =>
        Div().FlexCol().Gap(12).Role(Role.Group).Label(title)
            .Child(Ios.Label(title, IosTextStyle.Headline).Heading(2))
            .Children(content);

    static Node Row(params ReadOnlySpan<Node> items) => Div().FlexRow().FlexWrap().ItemsCenter().Gap(12).Children(items);

    static Node Buttons(State s) => Box("Buttons",
        Row(
            Ios.Button("Plain").OnClick(_ => s.Presses.Value++),
            Ios.Button("Gray", IosButtonStyle.Gray).OnClick(_ => s.Presses.Value++),
            Ios.Button("Tinted", IosButtonStyle.Tinted).OnClick(_ => s.Presses.Value++),
            Ios.Button("Filled", IosButtonStyle.Filled).OnClick(_ => s.Presses.Value++)),
        Row(
            Ios.Button("Glass", IosButtonStyle.Glass).OnClick(_ => s.Presses.Value++),
            Ios.Button("Prominent", IosButtonStyle.ProminentGlass).OnClick(_ => s.Presses.Value++),
            Ios.Button("Add", IosButtonStyle.Gray, icon: s_plus).OnClick(_ => s.Presses.Value++)),
        Row(
            Ios.Button("Small", IosButtonStyle.Tinted, size: IosControlSize.Small),
            Ios.Button("Delete", IosButtonStyle.Tinted, IosButtonRole.Destructive),
            Ios.Button("Disabled", IosButtonStyle.Filled, disabled: Yes)),
        Ios.Button("Large", IosButtonStyle.Filled, size: IosControlSize.Large),
        Ios.Label(() => $"Pressed {s.Presses.Value} times", IosTextStyle.Footnote).TextColor(IosColors.SecondaryLabel));
}
