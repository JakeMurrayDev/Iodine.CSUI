using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What the menus of the four skins share: where the area of a context menu is in a layout.</summary>
public class SkinMenuTests
{
    static readonly TimeSpan Settled = TimeSpan.FromMilliseconds(400);

    static readonly string[] s_titles = ["Copy", "Paste"];

    static readonly Dictionary<string, Func<Node, Node>> s_areas = new()
    {
        ["Mac"] = static area => Of(area, static (area, menu) => Mac.ContextMenu(area, menu, () => [Mac.MenuItem(menu, "Copy"), Mac.MenuItem(menu, "Paste")])),
        ["Win"] = static area => Of(area, static (area, menu) => Win.ContextMenu(area, menu, () => [Win.MenuFlyoutItem(menu, "Copy"), Win.MenuFlyoutItem(menu, "Paste")])),
        ["Adw"] = static area => Of(area, static (area, menu) => Adw.ContextMenu(area, menu, () => [Adw.MenuItem(menu, "Copy"), Adw.MenuItem(menu, "Paste")])),
        ["Ios"] = static area => Of(area, static (area, menu) => Ios.ContextMenu(area, menu, () => [Ios.MenuItem(menu, "Copy"), Ios.MenuItem(menu, "Paste")])),
    };

    static Node Of(Node area, Func<Node, ContextMenu<string>, Node> give) =>
        give(area, new ContextMenu<string>(new ListCollection<string, string>(static () => s_titles, static t => t, static t => t)));

    public static TheoryData<string> Skins() => [.. s_areas.Keys];

    [Theory]
    [MemberData(nameof(Skins))]
    public void An_area_given_a_context_menu_is_laid_out_as_without_one(string skin) => TestWindow.Run(() =>
    {
        Node area = default, given = default, last = default;
        using var w = new TestWindow(() => Div().ItemsStart().Child(Div().W(300).H(200).FlexCol().Children(
            given = s_areas[skin](area = Div().Flex1().MinH(0).Label("Board").Role(Role.Group)), last = Div().Size(20).FlexNone())));
        given.Should().Be(area);
        (area.WindowBounds().Box.Width, area.WindowBounds().Box.Height, last.WindowPosition.Y).Should().Be((300, 180, 180));
        w.Click(area, MouseButton.Right).Advance(Settled);
        w.Get(Role.MenuItem, "Paste").Should().NotBeNull();
        (area.WindowBounds().Box.Height, last.WindowPosition.Y).Should().Be((180, 180), "nor does it move as it opens");
    });
}
