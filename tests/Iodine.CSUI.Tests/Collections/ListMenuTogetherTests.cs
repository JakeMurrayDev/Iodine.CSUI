using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Skins.Linux;
using Iodine.CSUI.Skins.Mac;
using Iodine.CSUI.Skins.Windows;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public sealed class ListMenuTogetherTests
{
    sealed record Remove;

    [Theory]
    [InlineData("Adw", PlatformKind.Linux)]
    [InlineData("Win", PlatformKind.Windows)]
    [InlineData("Mac", PlatformKind.MacOS)]
    [InlineData("Ios", PlatformKind.IOS)]
    public void A_skins_drawn_menu_over_a_list_is_for_the_row(string skin, PlatformKind platform) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.For(platform);
        var rows = Signal<IReadOnlyList<int>>([.. Enumerable.Range(1, 6)]);
        var made = new List<string>();
        var from = new List<Node>();
        var box = new ListBox<int>(new ListCollection<int, int>(() => rows.Value, static k => k), new SelectionModel<int>(SelectionMode.Multiple));
        NativeMenu? Make()
        {
            if (!box.List.TrySelectForMenu(out int key))
            {
                made.Add("none");
                return null;
            }

            made.Add($"{key} of {string.Join(",", box.List.Selected)}");
            return new NativeMenu("", NativeMenuItem.For("Delete", new Remove()));
        }

        Node list = default;
        using var w = new TestWindow(() =>
        {
            list = box.Root(Div().FlexCol().W(200).H(200)).For(() => rows.Value, k => box.Item(Div().H(20).W(200), k).OnAction<Remove>(_ => from.Add(box.List.RowOf(k))));
            return Div().FlexCol().Child(skin switch
            {
                "Adw" => Adw.ContextMenu(list, Make),
                "Win" => Win.ContextMenu(list, Make),
                "Mac" => Mac.ContextMenu(list, Make),
                _ => Ios.ContextMenu(list, Make),
            });
        });
        w.Draw();
        w.Click(box.List.RowOf(3), MouseButton.Right).Draw();
        made.Should().Equal("3 of 3");
        w.Key(Key.Down).Key(Key.Enter).Draw();
        from.Should().Equal(box.List.RowOf(3));
        w.Draw();
        w.Focused.Should().Be(box.List.RowOf(3));

        w.Hover(box.List.RowOf(6)).Key(Key.Down);
        int at = box.List.Collection.KeyAt(box.List.FocusedIndex);
        at.Should().Be(4);
        w.Key(Key.F10, Modifiers.Shift).Draw();
        made[^1].Should().Be("4 of 4");
        w.Key(Key.Down).Key(Key.Enter).Draw();
        from.Should().Equal(box.List.RowOf(3), box.List.RowOf(4));

        w.Click(new Point(50, 180), MouseButton.Right).Draw();
        made[^1].Should().Be("none");
    });
}
