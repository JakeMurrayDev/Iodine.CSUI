using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    static readonly SvgDocument s_plus = Stroke("M10 2.5 V17.5 M2.5 10 H17.5");

    static readonly (string Name, IosButtonStyle Style)[] s_styles =
    [
        ("plain", IosButtonStyle.Plain), ("gray", IosButtonStyle.Gray), ("tinted", IosButtonStyle.Tinted), ("filled", IosButtonStyle.Filled),
        ("glass", IosButtonStyle.Glass), ("prominent-glass", IosButtonStyle.ProminentGlass), ("clear-glass", IosButtonStyle.ClearGlass),
    ];

    static readonly (string Name, IosControlSize Size)[] s_sizes =
        [("small", IosControlSize.Small), ("medium", IosControlSize.Medium), ("large", IosControlSize.Large)];

    static (string, Func<Node>)[] Buttons =>
    [
        .. s_styles.Select(static s => ("button-" + s.Name, (Func<Node>)(() => Ios.Button("Button", s.Style)))),
        .. s_styles.Select(static s => ($"button-{s.Name}-disabled", (Func<Node>)(() => Ios.Button("Button", s.Style, disabled: Yes)))),
    ];

    static (string, Func<Node>)[] ButtonSizes =>
    [
        .. s_sizes.SelectMany(static z => new (string, Func<Node>)[]
        {
            ("button-filled-" + z.Name, () => Ios.Button("Button", IosButtonStyle.Filled, size: z.Size)),
            ("button-glass-" + z.Name, () => Ios.Button("Button", IosButtonStyle.Glass, size: z.Size)),
            ("button-plain-" + z.Name, () => Ios.Button("Button", size: z.Size)),
            ("button-icon-" + z.Name, () => Ios.Button("Add", IosButtonStyle.Gray, size: z.Size, icon: s_plus)),
        }),
    ];

    static (string, Func<Node>)[] ButtonMore =>
    [
        ("button-wide", static () => Ios.Button("Continue", IosButtonStyle.Filled, size: IosControlSize.Large)),
        ("button-wide-glass", static () => Ios.Button("Continue", IosButtonStyle.ProminentGlass, size: IosControlSize.Large)),
    ];
}
