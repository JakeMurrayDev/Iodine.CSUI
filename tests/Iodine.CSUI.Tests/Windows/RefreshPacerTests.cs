namespace Iodine.CSUI.Tests;

public class RefreshPacerTests
{
    const long Now = 1_000_000_000_000;

    [Fact]
    public void The_first_frame_begins_at_once()
    {
        var pacer = new RefreshPacer();

        pacer.Holds(Now).Should().BeFalse();
        pacer.Due.Should().Be(0);
    }

    [Fact]
    public void The_next_frame_waits_for_the_refresh_after_the_last()
    {
        var pacer = new RefreshPacer();
        pacer.Presented(Now);

        pacer.Holds(Now + 1).Should().BeTrue();
        pacer.Refreshed().Should().BeTrue();

        pacer.Holds(Now + 2).Should().BeFalse();
    }

    [Fact]
    public void A_refresh_that_does_not_come_holds_a_frame_for_a_tenth_of_a_second_at_most()
    {
        var pacer = new RefreshPacer();
        pacer.Presented(Now);

        pacer.Due.Should().Be(Now + RefreshPacer.Patience);
        pacer.Holds(Now + RefreshPacer.Patience).Should().BeFalse();
    }

    [Fact]
    public void Refreshes_are_asked_for_while_frames_follow_one_another_and_a_little_longer()
    {
        var pacer = new RefreshPacer();
        for (int i = 0; i < 10; i++)
        {
            pacer.Presented(Now + i);
            pacer.Refreshed().Should().BeTrue();
        }

        for (int i = 1; i < RefreshPacer.Rests; i++)
        {
            pacer.Refreshed().Should().BeTrue("refresh {0} without a frame may be a short pause", i);
        }

        pacer.Refreshed().Should().BeFalse();
    }

    [Fact]
    public void The_display_goes_at_its_fastest_for_a_while_after_a_touch_only()
    {
        var pacer = new RefreshPacer();
        pacer.IsLively(Now, scarce: false).Should().BeFalse();

        pacer.Touched(Now);

        pacer.IsLively(Now + RefreshPacer.Lively - 1, scarce: false).Should().BeTrue();
        pacer.IsLively(Now + RefreshPacer.Lively, scarce: false).Should().BeFalse();
        pacer.IsLively(Now + 1, scarce: true).Should().BeFalse("Low Power Mode and a hot phone come first");
    }

    [Fact]
    public void An_app_back_from_the_background_draws_at_once()
    {
        var pacer = new RefreshPacer();
        pacer.Presented(Now);

        pacer.Rest();

        pacer.Holds(Now + 1).Should().BeFalse();
    }
}
