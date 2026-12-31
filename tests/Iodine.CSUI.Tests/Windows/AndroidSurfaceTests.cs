using System.Diagnostics;

namespace Iodine.CSUI.Tests;

/// <summary>Android takes a window's surface on one thread while the app draws on it from another.</summary>
public class AndroidSurfaceTests
{
    static readonly Func<bool> s_alive = static () => true;

    static void Free()
    {
        AndroidSurface.LetGo();
        AndroidSurface.Goes(s_alive);
    }

    [Fact]
    public void Nothing_is_made_on_a_surface_that_isnt_there()
    {
        Free();
        bool asked = false;

        AndroidSurface.TryHold(() => asked = true).Should().BeFalse();

        asked.Should().BeFalse("configuring a surface that Android took ends the process");
        AndroidSurface.IsHere.Should().BeFalse();
    }

    [Fact]
    public async Task Android_waits_until_the_app_has_let_go()
    {
        Free();
        AndroidSurface.Came();
        AndroidSurface.TryHold(static () => true).Should().BeTrue();

        var going = Task.Run(static () => AndroidSurface.Goes(s_alive), TestContext.Current.CancellationToken);
        SpinWait.SpinUntil(static () => !AndroidSurface.IsHere, 1000).Should().BeTrue("the app must see at once that it can't draw");
        going.IsCompleted.Should().BeFalse();
        AndroidSurface.TryHold(static () => true).Should().BeFalse();

        AndroidSurface.LetGo();
        await going.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Android_doesnt_wait_for_an_app_that_ended()
    {
        Free();
        AndroidSurface.Came();
        AndroidSurface.TryHold(static () => true).Should().BeTrue();

        long began = Stopwatch.GetTimestamp();
        AndroidSurface.Goes(static () => false);

        Stopwatch.GetElapsedTime(began).Should().BeLessThan(TimeSpan.FromSeconds(1));
        AndroidSurface.LetGo();
    }

    [Fact]
    public void What_couldnt_be_made_is_not_waited_for()
    {
        Free();
        AndroidSurface.Came();
        AndroidSurface.TryHold(static () => false).Should().BeFalse();

        long began = Stopwatch.GetTimestamp();
        AndroidSurface.Goes(s_alive);

        Stopwatch.GetElapsedTime(began).Should().BeLessThan(TimeSpan.FromSeconds(1));
    }
}
