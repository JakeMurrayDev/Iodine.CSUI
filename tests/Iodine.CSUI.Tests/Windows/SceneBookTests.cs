using SDL;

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
    public void A_scene_that_is_there_keeps_its_place_though_the_system_says_its_session_was_discarded()
    {
        var launch = _book.Connect("A", 1, "inbox", isExternal: false, ticket: 0);

        _book.Discard("A").Should().BeNull("iOS says so of the session it has just started the app in, by the same identifier");
        _book.For("inbox", isExternal: false).Should().BeSameAs(launch);
        _book.Put("inbox", launch);
        _book.Discard("A").Should().BeNull();
        _book.At(1).Should().BeSameAs(launch, "the window hears by it of coming to the front and going away");
        _book.Of("inbox").Should().BeSameAs(launch);
    }

    [Fact]
    public void A_window_closes_once_its_session_was_discarded_and_its_scene_is_gone_whichever_comes_first()
    {
        var place = _book.Connect("A", 1, null, isExternal: false, ticket: 0);
        _book.Put("inbox", place);

        _book.Discard("A").Should().BeNull();
        place.IsDiscarded.Should().BeTrue();
        _book.Disconnect(1).Should().Be("inbox");
        _book.Discard("A").Should().Be("inbox");
        _book.HasWindows.Should().BeFalse();
    }

    [Fact]
    public void What_was_said_of_a_session_before_its_window_opened_doesnt_close_the_window()
    {
        var launch = _book.Connect("A", 1, null, isExternal: false, ticket: 0);
        _book.Discard("A");
        _book.Put("inbox", launch);

        launch.IsDiscarded.Should().BeFalse("the scene may go for a while and come back");
        _book.Disconnect(1).Should().Be("inbox");
        _book.Connect("A", 2, null, isExternal: false, ticket: 0).Should().BeSameAs(launch);
    }

    [Fact]
    public void A_scene_that_comes_after_the_word_that_its_session_was_discarded_has_a_place()
    {
        _book.Discard("A").Should().BeNull();

        var launch = _book.Connect("A", 1, null, isExternal: false, ticket: 0);
        _book.NextFree().Should().BeSameAs(launch);

        _book.Put("inbox", launch);
        _book.Disconnect(1);
        _book.Discard("A").Should().Be("inbox");
        _book.Put("another", _book.Connect("A", 2, null, isExternal: false, ticket: 0));
        _book.Of("inbox").Should().BeNull();
        _book.At(2)!.Window.Should().Be("another");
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

    [Fact]
    public void A_window_opened_as_another_closes_does_not_take_over_what_that_showed()
    {
        var place = _book.Connect("A", 1, "note 5", isExternal: false, ticket: 0);
        _book.Put("note", place);

        _book.Release("note");

        _book.For(null, isExternal: false).Should().BeSameAs(place);
        place.Key.Should().BeNull();
    }

    [Fact]
    public void A_scene_that_comes_for_a_window_closed_meanwhile_is_not_taken_for_one_the_person_opened()
    {
        int ticket = _book.Wait("one", isExternal: false);
        _book.Release("one");

        var place = _book.Connect("A", 1, null, isExternal: false, ticket);

        place.IsLeaving.Should().BeTrue();
        _book.NextFree().Should().BeNull();
    }

    [Fact]
    public void Two_windows_that_show_the_same_ask_for_a_scene_each()
    {
        _book.IsTaken("S").Should().BeFalse();
        int first = _book.Wait("one", isExternal: false, id: "S");
        _book.IsTaken("S").Should().BeTrue("the system keeps one session by that name, and a window asked for it");
        int second = _book.Wait("two", isExternal: false);

        _book.Connect("S", 1, "note 5", isExternal: false, first).Window.Should().Be("one");
        _book.Connect("N", 2, null, isExternal: false, second).Window.Should().Be("two");

        _book.Disconnect(1);
        _book.IsTaken("S").Should().BeTrue("a window is still in it, though the system has its scene away");
        _book.Discard("S");
        _book.IsTaken("S").Should().BeFalse();
    }

    [Fact]
    public void A_window_gets_the_scene_it_asked_for_though_the_person_opens_it_first()
    {
        _book.Wait("another", isExternal: false);
        _book.Wait("note", isExternal: false, id: "S");

        _book.Connect("S", 1, "note 5", isExternal: false, ticket: 0).Window.Should().Be("note");
        _book.NextFree().Should().BeNull();
    }

    [Fact]
    public void Another_display_is_needed_until_the_last_window_for_one_closes()
    {
        _book.NeedsDisplay.Should().BeFalse();
        _book.Wait("slides", isExternal: true);
        _book.NeedsDisplay.Should().BeTrue();
        _book.Connect("X", 5, null, isExternal: true, ticket: 0);
        _book.NeedsDisplay.Should().BeTrue();

        _book.Release("slides");

        _book.NeedsDisplay.Should().BeFalse("the system mirrors the screen there again");
    }

    [Theory]
    [InlineData("b", "ab", "b", "the one used last")]
    [InlineData("b", "a", "a", "the one used last is out of sight")]
    [InlineData(null, "b", "b", "the first in sight")]
    [InlineData(null, "", "a", "the first there is, though none is in sight")]
    [InlineData(null, "x", "a", "the one in sight takes no input")]
    [InlineData("x", "xb", "b", "the one used last takes no input")]
    public void The_window_in_front_is_one_the_person_can_press(string? last, string seen, string front, string why)
    {
        var byUse = new List<string> { "x", "a", "b" };
        if (last is not null)
        {
            SceneBook<string>.Use(byUse, last);
        }

        SceneBook<string>.Front(byUse, static w => w != "x", w => seen.Contains(w)).Should().Be(front, why);
    }

    [Fact]
    public void The_window_used_before_is_next_when_the_one_in_front_closes()
    {
        var byUse = new List<string> { "1", "b", "c" };
        SceneBook<string>.Use(byUse, "b");
        SceneBook<string>.Use(byUse, "c");
        SceneBook<string>.Use(byUse, "1");
        byUse.Remove("1");

        SceneBook<string>.Front(byUse, static _ => true, static _ => false).Should().Be("c", "nobody sees either, and c was used after b");
    }

    [Fact]
    public void As_a_window_closes_the_next_is_asked_for_unless_one_is_on_its_way()
    {
        _book.Put("a", _book.Connect("A", 1, null, isExternal: false, ticket: 0));
        _book.Put("b", _book.Connect("B", 2, null, isExternal: false, ticket: 0));
        _book.Next("a").Should().Be("a", "the system says late that nobody sees it");

        _book.Coming = "b";
        _book.Next("a").Should().Be("b", "the app asked for that one");
        _book.Release("b");
        _book.Next("a").Should().Be("a", "the one asked for closed");

        int ticket = _book.Wait("c", isExternal: false);
        _book.Next("a").Should().BeNull("a new one comes to the front with its scene");
        _book.Connect("C", 3, null, isExternal: false, ticket);
        _book.Next("a").Should().Be("c", "its scene has come, and isn't in front yet");

        _book.Wait("slides", isExternal: true);
        _book.Connect("X", 4, null, isExternal: true, ticket: 0);
        _book.Next("a").Should().Be("c", "a window on another display takes nothing away here");
    }

    [Fact]
    public void No_window_is_in_front_if_the_only_one_takes_no_input() =>
        SceneBook<string>.Front(["x"], static _ => false, static _ => true).Should().BeNull();

    [Fact]
    public void A_limit_that_is_cleared_gives_the_scene_its_own_back()
    {
        var own = new SceneLimits(320, 400, 10_000, 9_000);

        var limited = own.With(new Size(500, 600), new Size(800, 700), points: 2);
        (limited.MinWidth, limited.MinHeight, limited.MaxWidth, limited.MaxHeight).Should().Be((1000, 1200, 1600, 1400));

        var cleared = own.With(null, new Size(800, 700), points: 2);
        (cleared.MinWidth, cleared.MinHeight, cleared.MaxWidth, cleared.MaxHeight).Should().Be((320, 400, 1600, 1400));
    }

    [Fact]
    public void A_display_that_is_really_there_stands_in_for_no_scene()
    {
        const SDL_DisplayID Own = (SDL_DisplayID)1, Real = (SDL_DisplayID)2, StandIn = (SDL_DisplayID)3;

        SceneDisplays.Find([Own, Real], [], Own, []).Should().Be(Own);
        SceneDisplays.Find([Own, Real], [Own], Own, []).Should().BeNull("a television is no place for an iPad's second window");
        SceneDisplays.Find([Own, Real, StandIn], [Own], Own, [StandIn]).Should().Be(StandIn);
    }
}
