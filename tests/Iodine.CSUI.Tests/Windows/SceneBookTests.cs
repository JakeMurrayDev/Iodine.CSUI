namespace Iodine.CSUI.Tests;

public class SceneBookTests
{
    readonly SceneBook<string> _book = new();

    [Fact]
    public void The_first_window_takes_the_scene_the_app_was_started_in_whatever_it_showed_before()
    {
        var launch = _book.Connect("A", 1, "note 5", isExternal: false, ticket: 0);

        _book.For("inbox", isExternal: false).Should().BeSameAs(launch);
    }

    [Fact]
    public void A_further_window_leaves_a_scene_that_had_something_else_to_the_person_who_opened_it()
    {
        _book.Put("inbox", _book.Connect("A", 1, null, isExternal: false, ticket: 0));
        var restored = _book.Connect("B", 2, "note 5", isExternal: false, ticket: 0);

        _book.For("note 7", isExternal: false).Should().BeNull();
        _book.For(null, isExternal: false).Should().BeNull();
        _book.For("note 5", isExternal: false).Should().BeSameAs(restored);
        _book.NextFree().Should().BeSameAs(restored);
    }

    [Fact]
    public void A_scene_asked_for_goes_to_the_window_that_asked()
    {
        int first = _book.Wait("one", isExternal: false), second = _book.Wait("two", isExternal: false);

        _book.Connect("B", 2, null, isExternal: false, second).Window.Should().Be("two");
        _book.Connect("C", 3, null, isExternal: false, ticket: 0).Window.Should().BeNull("the person opened it");
        _book.Connect("A", 1, null, isExternal: false, first).Window.Should().Be("one");
    }

    [Fact]
    public void The_scene_on_offer_goes_to_the_window_opened_for_it()
    {
        _book.Put("inbox", _book.Connect("A", 1, null, isExternal: false, ticket: 0));
        _book.Connect("B", 2, null, isExternal: false, ticket: 0);
        var offered = _book.Connect("C", 3, "note 5", isExternal: false, ticket: 0);
        _book.Offered = offered;

        _book.For("another name for it", isExternal: false).Should().BeSameAs(offered);

        _book.Put("note", offered);
        _book.For(null, isExternal: false).Should().NotBeSameAs(offered, "an offer is for one window");
    }

    [Fact]
    public void A_window_keeps_its_place_while_the_system_has_its_scene_away()
    {
        var place = _book.Connect("A", 1, null, isExternal: false, ticket: 0);
        _book.Put("inbox", place);
        place.IsShown = true;

        _book.Disconnect(1).Should().Be("inbox");
        place.IsShown.Should().BeFalse();
        _book.HasWindows.Should().BeTrue();

        _book.Connect("A", 9, null, isExternal: false, ticket: 0).Should().BeSameAs(place);
        place.Scene.Should().Be(9);
        place.Window.Should().Be("inbox");
    }

    [Fact]
    public void A_scene_the_person_closed_says_which_window_goes()
    {
        _book.Put("inbox", _book.Connect("A", 1, null, isExternal: false, ticket: 0));
        _book.Disconnect(1);

        _book.Discard("A").Should().Be("inbox");
        _book.Discard("A").Should().BeNull();
        _book.HasWindows.Should().BeFalse();
    }

    [Fact]
    public void A_window_opened_as_another_closes_takes_its_scene()
    {
        var place = _book.Connect("A", 1, "splash", isExternal: false, ticket: 0);
        _book.Put("splash", place);

        _book.Release("splash").Should().BeSameAs(place);
        _book.NextFree().Should().BeNull("a scene that is going isn't offered");
        _book.For("inbox", isExternal: false).Should().BeSameAs(place);

        _book.Put("inbox", place);
        place.IsLeaving.Should().BeFalse();
    }

    [Fact]
    public void A_window_closed_while_it_waits_gets_no_scene()
    {
        int ticket = _book.Wait("one", isExternal: false);

        _book.Release("one").Should().BeNull();

        _book.Connect("A", 1, null, isExternal: false, ticket).Window.Should().BeNull();
    }

    [Fact]
    public void A_window_for_another_display_waits_for_each_that_comes()
    {
        _book.Put("inbox", _book.Connect("A", 1, null, isExternal: false, ticket: 0));
        _book.For(null, isExternal: true).Should().BeNull();
        _book.Wait("slides", isExternal: true);

        _book.Connect("X", 5, null, isExternal: true, ticket: 0).Window.Should().Be("slides");
        _book.WaitsForDisplay.Should().BeFalse();

        _book.Disconnect(5).Should().Be("slides");
        _book.WaitsForDisplay.Should().BeTrue();
        _book.Connect("Y", 6, null, isExternal: true, ticket: 0).Window.Should().Be("slides");
    }

    [Fact]
    public void A_display_nobody_asked_for_is_left_to_the_system()
    {
        _book.Connect("X", 5, null, isExternal: true, ticket: 0);

        _book.NextFree().Should().BeNull();
        _book.For(null, isExternal: false).Should().BeNull();
    }
}
