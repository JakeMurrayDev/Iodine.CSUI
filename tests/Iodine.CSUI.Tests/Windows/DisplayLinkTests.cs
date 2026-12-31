namespace Iodine.CSUI.Tests;

/// <summary>When a phone's display is asked for its refreshes, and what a frame waits for.</summary>
public class DisplayLinkTests
{
    const long Now = 1_000_000_000_000;

    sealed class Display : DisplayLink
    {
        public List<string> Asked { get; } = [];

        public bool Heard { get; set; }

        public void Refreshes() => Refresh();

        protected override void Run(bool on) => Asked.Add(on ? "on" : "off");

        protected override void Hear()
        {
            if (Heard)
            {
                Heard = false;
                Refresh();
            }
        }

        protected override void Hurry(bool fast) => Asked.Add(fast ? "fast" : "calm");

        public override void Dispose() => Stop();
    }

    [Fact]
    public void The_display_is_asked_from_the_first_frame_until_soon_after_the_last()
    {
        using var display = new Display();
        display.Holds(Now).Should().BeFalse("nothing moves, so a frame may begin at once");
        display.Presented(Now);
        display.Presented(Now + 1);
        display.IsRunning.Should().BeTrue();

        for (int i = 0; i <= RefreshPacer.Rests; i++)
        {
            display.Refreshes();
        }

        display.IsRunning.Should().BeFalse("an app that does nothing costs nothing");
        display.Asked.Should().Equal("on", "off");
    }

    [Fact]
    public void A_refresh_another_thread_heard_lets_the_next_frame_begin()
    {
        using var display = new Display();
        display.Presented(Now);
        display.Holds(Now + 1).Should().BeTrue();

        display.Heard = true;

        display.Holds(Now + 2).Should().BeFalse();
    }

    [Fact]
    public void A_refresh_that_comes_after_the_link_stopped_is_passed_over()
    {
        using var display = new Display();
        display.Presented(Now);
        display.Stop();

        display.Refreshes();

        display.IsRunning.Should().BeFalse();
        display.Asked.Should().Equal("on", "off");
    }

    [Fact]
    public void A_touch_asks_for_the_full_rate()
    {
        using var display = new Display();
        display.Touched(Now);
        display.Presented(Now + 1);

        display.Asked.Should().Contain(SystemPower.Now.IsScarce ? "on" : "fast");
    }
}
