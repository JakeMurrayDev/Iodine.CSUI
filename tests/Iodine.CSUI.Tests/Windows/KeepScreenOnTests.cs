using Iodine.CSUI.Testing;

using SDL;

using static Iodine.CSUI.UI;
using static SDL.SDL3;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The screen sleeps as the system is set to, unless something a window shows needs it on. What real windows do with that, and
/// what macOS says of it, is checked by <c>bench shell lifecycle</c>.
/// </summary>
public class KeepScreenOnTests
{
    static readonly Size Window = new(200, 200);

    [Fact]
    public unsafe void SDL_is_told_before_it_starts_that_the_screen_may_sleep()
    {
        Platform.SetHints();

        fixed (byte* hint = SDL_HINT_VIDEO_ALLOW_SCREENSAVER)
        {
            ((bool)SDL_GetHintBoolean(hint, false)).Should().BeTrue("without it, SDL keeps the screen on for as long as an app is open");
        }
    }

    [Fact]
    public void A_window_asks_nothing_of_the_screen_by_itself() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(static () => Div().SizeFull().Child(Text("Notes")), Window);
        w.Host.KeepsScreenOn.Should().BeFalse();
    });

    [Fact]
    public void The_screen_stays_on_while_a_function_says_so() => TestWindow.Run(() =>
    {
        var playing = Signal(false);
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Size(50).KeepScreenOn(() => playing.Value)), Window);
        w.Host.KeepsScreenOn.Should().BeFalse();
        foreach (bool on in new[] { true, false, true })
        {
            playing.Value = on;
            w.Draw();
            w.Host.KeepsScreenOn.Should().Be(on);
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_screen_may_sleep_once_what_needed_it_is_hidden_or_gone(bool hides) => TestWindow.Run(() =>
    {
        var here = Signal(true);
        using var w = new TestWindow(() => Div().SizeFull().Child(hides
            ? Div().Hidden(() => !here.Value).Child(Div().Size(50).KeepScreenOn())
            : Div().Show(() => here.Value, static () => Div().Size(50).KeepScreenOn())), Window);
        w.Host.KeepsScreenOn.Should().BeTrue();
        foreach (bool on in new[] { false, true, false })
        {
            here.Value = on;
            w.Draw();
            w.Host.KeepsScreenOn.Should().Be(on);
        }
    });

    [Fact]
    public void One_of_two_that_stops_leaves_the_screen_on_for_the_other() => TestWindow.Run(() =>
    {
        var (first, second) = (Signal(true), Signal(true));
        using var w = new TestWindow(() => Div().SizeFull().Children(
            Div().Size(50).KeepScreenOn(() => first.Value), Div().Size(50).KeepScreenOn(() => second.Value)), Window);
        first.Value = false;
        w.Draw();
        w.Host.KeepsScreenOn.Should().BeTrue();
        second.Value = false;
        w.Draw();
        w.Host.KeepsScreenOn.Should().BeFalse();
    });

    [Fact]
    public void A_page_under_another_in_a_stack_doesnt_keep_the_screen_on() => TestWindow.Run(() =>
    {
        var path = new ScreenPath<string>("recipe");
        using var w = new TestWindow(() => new ScreenStack<string>(path, static s => s.Value == "recipe" ? Div().SizeFull().KeepScreenOn() : Div().SizeFull())
            .Host(Div().SizeFull()), Window);
        w.Host.KeepsScreenOn.Should().BeTrue();
        path.Push("settings");
        w.Advance(TimeSpan.FromSeconds(1)).Draw();
        w.Host.KeepsScreenOn.Should().BeFalse();
        path.Pop();
        w.Advance(TimeSpan.FromSeconds(1)).Draw();
        w.Host.KeepsScreenOn.Should().BeTrue();
    });

    [Fact]
    public void Each_window_of_a_store_asks_for_what_it_shows_itself_and_stops_as_it_closes() => TestWindow.Run(() =>
    {
        using var film = new TestWindow(static () => Div().SizeFull().KeepScreenOn(), Window);
        using var notes = new TestWindow(static () => Div().SizeFull(), Window);
        notes.Draw();
        (film.Host.KeepsScreenOn, notes.Host.KeepsScreenOn).Should().Be((true, false));

        film.Window.Dispose();
        film.Host.KeepsScreenOn.Should().BeFalse();
    });
}
