using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Rows swiped aside, shut again and deleted, while something else goes on: that each delete is done once, for its own row, and that no row is left half open.</summary>
public partial class IosScreensTests
{
    static void Tap(TestWindow w, Point at) => w.TouchDown(1, at).TouchUp(1).Draw();

    /// <summary>Swipes Ben aside far enough to show its buttons, and not to do the first.</summary>
    static void Open(Mail m, string name = "Ben")
    {
        Finger(m.Window, m.At(name), -110, rests: true);
        Settle(m.Window);
        m.Shows("Delete").Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_row_pushed_shut_is_shut_and_the_next_tap_is_the_apps(bool rests) => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Finger(m.Window, new Point(60, m.At("Ben").Y), 260, rests: rests);
        Settle(m.Window);
        m.Shows("Delete").Should().BeFalse();
        Tap(m.Window, m.At("Cleo"));
        m.Done.Should().Equal("open Cleo");
        Finger(m.Window, new Point(60, m.At("Ben").Y), 60, rests: true);
        Settle(m.Window);
        m.Shows("Read").Should().BeTrue("it opens the other way too");
    });

    [Fact]
    public void Only_a_row_that_stands_open_keeps_a_tap_from_the_others() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, m.At("Cleo"));
        m.Window.Advance(TimeSpan.FromMilliseconds(48)).Draw();
        m.Done.Should().BeEmpty("that one closed the row");
        Tap(m.Window, m.At("Cleo"));
        m.Done.Should().Equal("open Cleo");

        Finger(m.Window, m.At("Ben"), -110, rests: true);
        Finger(m.Window, new Point(60, m.At("Ben").Y), 260, lifts: false, rests: true);
        m.Window.TouchDown(2, m.At("Cleo")).TouchUp(2).Draw();
        m.Done.Should().Equal("open Cleo", "open Cleo");
        m.Window.TouchUp(1);
    });

    [Fact]
    public void A_row_on_its_way_out_isnt_deleted_a_second_time() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(32)).Draw();
        m.Done.Should().BeEmpty();
        m.Window.Do(m.Window.Get(Role.ListItem, "Ben"), "Delete");
        m.Window.Do(m.Window.Get(Role.ListItem, "Ben"), "Flag");
        Settle(m.Window);
        m.Done.Should().Equal("delete Ben");
    });

    [Theory]
    [InlineData(874, 402)]
    [InlineData(300, 874)]
    public void A_row_is_deleted_though_the_window_turns_as_it_slides_out(float width, float height) => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(48)).Draw();
        m.Window.Resize(new(width, height));
        Settle(m.Window);
        m.Done.Should().Equal("delete Ben");
        m.Has("Ben").Should().BeFalse();
        Tap(m.Window, m.At("Cleo"));
        m.Done.Should().Equal("delete Ben", "open Cleo");
    });

    [Fact]
    public void A_swipe_that_ends_at_the_far_edge_deletes() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Finger(m.Window, new Point(400, m.At("Ben").Y), -402, rests: true);
        Settle(m.Window);
        m.Done.Should().Equal("delete Ben");
    });

    [Fact]
    public void With_less_motion_a_row_is_gone_at_once_and_deleted_once() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(16)).Draw();
        m.Done.Should().Equal("delete Ben");
        m.Has("Ben").Should().BeFalse();
    });

    [Fact]
    public void Rows_are_deleted_one_right_after_the_other() => TestWindow.Run(() =>
    {
        using var m = Mail.Open();
        Open(m);
        Tap(m.Window, Middle(m.Window.Get(Role.Button, "Delete")));
        m.Window.Advance(TimeSpan.FromMilliseconds(48)).Draw();
        Finger(m.Window, new Point(390, m.At("Cleo").Y), -340, rests: true);
        Settle(m.Window);
        m.Done.Should().BeEquivalentTo("delete Ben", "delete Cleo");
        m.Items.Peek().Should().Equal("Ana");
    });

    [Fact]
    public void The_minus_sign_opens_a_row_again_and_again() => TestWindow.Run(() =>
    {
        var (w, _, editing) = Playlist();
        using var _w = w;
        editing.Value = true;
        Settle(w);
        IReadOnlyList<AccessNode> Deletes() => [.. w.Get(Role.ListItem, "Two").QueryAll(Role.Button, "Delete").OrderBy(static b => b.Bounds.X)];
        for (int i = 0; i < 2; i++)
        {
            w.Do(Deletes()[0], AccessAction.Click);
            Settle(w);
            Deletes().Should().HaveCount(2, "the minus sign and the button it shows");
            Deletes()[1].Bounds.Right.Should().BeInRange(300, 390);
            w.Do(Deletes()[0], AccessAction.Click);
            Settle(w);
            Deletes().Should().HaveCount(2, "it stays open");
            Tap(w, Middle(w.Get(Role.ListItem, "Four")));
            Settle(w);
            Deletes().Should().HaveCount(1);
        }
    });
}
