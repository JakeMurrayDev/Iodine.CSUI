using Iodine.CSUI;

namespace Iodine.CSUI.Playground;

static partial class Specimens
{
    /// <summary>What <c>eng/ios/uikit</c> has in all files but <c>Screens.m</c>: buttons, fields, pickers and what they open.</summary>
    static (string Page, (string Name, Func<Node> Build)[] Items)[] ControlPages =>
    [
        ("buttons", Buttons),
        ("button-sizes", ButtonSizes),
        ("button-more", ButtonMore),
        ("toggles", Toggles),
        ("sliders", Sliders),
        ("steppers", Steppers),
        ("segments", Segments),
        ("pages", Dots),
        ("progress", Progress),
        ("fields", Fields),
        ("searches", Searches),
        ("wheels", Wheels),
        ("dates", Dates),
        ("date-wheels", DateWheels),
        ("calendars", Calendars),
    ];
}
