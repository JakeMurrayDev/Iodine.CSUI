using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What a control sets on the nodes an app gives it stands beside what the app sets on them, in either order.</summary>
public class HeadlessPartTests
{
    static readonly string[] Parts = ["positioner", "backdrop", "panel", "tab panel", "empty", "toggle", "corner"];

    public static TheoryData<string, bool, bool> Cases()
    {
        var all = new TheoryData<string, bool, bool>();
        foreach (var part in Parts)
        {
            all.Add(part, false, false);
            all.Add(part, true, false);
            all.Add(part, true, true);
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_part_is_hidden_while_its_control_or_the_app_says_so(string part, bool appLast, bool styled) => TestWindow.Run(() =>
    {
        var shows = Signal(true);
        var appHides = Signal(false);
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(Make()));
        foreach (bool control in (bool[])[true, false, true, false])
        {
            foreach (bool app in (bool[])[false, true, false])
            {
                shows.Value = control;
                appHides.Value = app;
                w.Advance(TimeSpan.FromMilliseconds(50)).Draw();
                node.Style.Hidden.Should().Be(!control || app, $"the control {(control ? "shows" : "hides")} it and the app {(app ? "hides" : "shows")} it");
            }
        }

        Node Given() => appLast ? Box() : Hides(Box());
        Node Box() => styled ? Div().W(40).H(20).Hover(static s => s.Bg(Rgba.White)) : Div().W(40).H(20);
        Node Hides(Node n) => n.Hidden(() => appHides.Value);
        Node Made(Node n) => node = appLast ? Hides(n) : n;

        Node Make()
        {
            switch (part)
            {
                case "positioner":
                    var pop = new Popover(shows);
                    return Div().Children(pop.Trigger(Text("Open")),
                        pop.Portal(() => Made(pop.Positioner(Given()).Child(pop.Popup(Div().W(30).H(10)))), keepMounted: true));
                case "backdrop":
                    var dialog = new Dialog(shows);
                    return dialog.Portal(() => Div().Children(Made(dialog.Backdrop(Given())), dialog.Popup(Div().W(30).H(10))), keepMounted: true);
                case "panel":
                    var details = new Collapsible(shows);
                    return details.Panel(Div(), () => Made(Given()), keepMounted: true);
                case "tab panel":
                    var chosen = Signal("One");
                    var tabs = new Tabs<string>(chosen);
                    Effect(() => chosen.Value = shows.Value ? "One" : "Two");
                    return tabs.Panel(Div(), "One", () => Made(Given()), keepMounted: true);
                case "empty":
                    var list = new ListBox<string>(new ListCollection<string, string>(() => shows.Value ? [] : ["A"], static s => s, static s => s));
                    return Made(list.Empty(Given()));
                case "toggle":
                    var tree = new Tree<string, string>(new TreeCollection<string, string>(static () => ["A"], s => s == "A" && shows.Value ? ["B"] : [], static s => s));
                    return Made(tree.Toggle(Given(), "A"));
                default:
                    var area = new ScrollArea();
                    return area.Root(Div().W(100).H(100)).Children(
                        area.Viewport(Div().SizeFull()).Child(Div().W(() => shows.Value ? 500 : 50).H(500)),
                        area.Scrollbar(Div().W(8)), Made(area.Corner(Given())));
            }
        }
    });
}
