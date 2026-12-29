namespace Iodine.CSUI.Tests;

public class FramePacerTests
{
    const long Refresh = 5_557_000;
    const long Quick = 20_000;

    [Fact]
    public void A_window_that_has_not_presented_begins_at_once()
    {
        var pacer = new FramePacer();

        pacer.Holds(0).Should().BeFalse();
        pacer.Due.Should().Be(0);
    }

    [Fact]
    public void The_next_frame_waits_a_refresh_from_the_last_ones_beginning()
    {
        var pacer = new FramePacer();
        long began = 1_000_000_000;

        pacer.Presented(began, began + 200_000, began + 200_000 + Quick, Refresh);

        pacer.Holds(began + Refresh - 1).Should().BeTrue();
        pacer.Holds(began + Refresh).Should().BeFalse();
    }

    [Fact]
    public void Frames_that_begin_late_by_the_timer_do_not_push_the_grid()
    {
        var pacer = new FramePacer();
        long first = 1_000_000_000;
        pacer.Presented(first, first, first + Quick, Refresh);

        for (int i = 0; i < 1000; i++)
        {
            long began = pacer.Due + 60_000;
            pacer.Presented(began, began + 100_000, began + 100_000 + Quick, Refresh);
        }

        pacer.Due.Should().Be(first + (1001 * Refresh));
    }

    [Fact]
    public void A_frame_after_a_pause_starts_a_new_grid()
    {
        var pacer = new FramePacer();
        pacer.Presented(1_000_000_000, 1_000_000_000, 1_000_000_000 + Quick, Refresh);
        long later = 9_000_000_000;

        pacer.Holds(later).Should().BeFalse();
        pacer.Presented(later, later, later + Quick, Refresh);

        pacer.Due.Should().Be(later + Refresh);
    }

    [Fact]
    public void A_frame_that_took_longer_than_a_refresh_does_not_hold_the_next()
    {
        var pacer = new FramePacer();
        long began = 1_000_000_000;
        long asked = began + (Refresh * 3 / 2);

        pacer.Presented(began, asked, asked + Quick, Refresh);

        pacer.Holds(asked + Quick).Should().BeFalse();
    }

    [Fact]
    public void Frames_presented_outside_the_loop_do_not_hold_the_next_one_back_for_longer_each_time()
    {
        var pacer = new FramePacer();
        long began = 1_000_000_000;
        long asked = began;
        for (int i = 0; i < 1000; i++)
        {
            asked += 300_000;
            pacer.Presented(began, asked, asked + Quick, Refresh);
        }

        pacer.Due.Should().BeLessThanOrEqualTo(asked + Refresh);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(144)]
    [InlineData(180)]
    [InlineData(240)]
    public void After_a_wait_the_next_frame_begins_a_quarter_of_a_refresh_past_a_release(int hz)
    {
        var pacer = new FramePacer();
        long refresh = 1_000_000_000 / hz;
        long asked = 1_000_000_000;
        long got = asked + 10_100_000;

        pacer.Presented(asked - 200_000, asked, got, refresh);

        ((pacer.Due - asked) % refresh).Should().BeCloseTo(refresh / 4, 1);
        pacer.Due.Should().BeGreaterThan(got);
        (pacer.Due - got).Should().BeLessThan(refresh * 5 / 4);
    }

    [Fact]
    public void Frames_are_not_held_where_the_refresh_rate_is_unknown()
    {
        var pacer = new FramePacer();
        pacer.Presented(1_000_000_000, 1_000_000_000, 1_000_000_000 + Quick, Refresh);

        pacer.Presented(2_000_000_000, 2_000_000_000, 2_000_000_000 + Quick, 0);

        pacer.Due.Should().Be(0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(350)]
    [InlineData(-350)]
    public void Paced_frames_do_not_run_into_the_drivers_sleep_however_the_displays_clock_drifts(int partsPerMillion)
    {
        long shown = Refresh + (Refresh * partsPerMillion / 1_000_000);

        var (unpacedSleeps, _, _) = Animate(paced: false, shown);
        var (sleeps, frames, inputAge) = Animate(paced: true, shown);

        unpacedSleeps.Should().BeGreaterThan(Refreshes / 4);
        sleeps.Should().BeLessThan(Refreshes / 500);
        frames.Should().BeGreaterThan(Refreshes * 99 / 100);
        inputAge.Should().BeLessThan(1_000_000);
    }

    const int Refreshes = 10_000;

    /// <summary>
    /// A window that animates on a compositor which takes one frame a refresh and lets the frame before go half a
    /// millisecond into it, through a driver that takes the first of three surfaces that is let go, and sleeps 10 ms if
    /// the compositor isn't done with it at that moment.
    /// </summary>
    static (int Sleeps, int Frames, long InputAge) Animate(bool paced, long refresh)
    {
        const long Compositing = 500_000;
        const long Sleep = 10_000_000;
        var pacer = new FramePacer();
        var letGo = new long[3];
        long now = 1_000_000;
        long lastTaken = 0;
        int last = -1;
        int sleeps = 0;
        int frames = 0;
        long age = 0;
        while (now < Refreshes * refresh)
        {
            if (paced && pacer.Holds(now))
            {
                now = pacer.Due + 60_000;
            }

            long began = now;
            now += 100_000;
            long asked = now;
            now = Math.Max(now, letGo.Min());
            int surface = Array.FindIndex(letGo, at => at <= now);
            if (letGo[surface] + Compositing > now)
            {
                sleeps++;
                now += Sleep;
            }

            long got = now;
            now += 100_000;
            long taken = Math.Max((now / refresh) + 1, lastTaken + 1);
            if (last >= 0)
            {
                letGo[last] = taken * refresh;
            }

            letGo[surface] = long.MaxValue;
            (last, lastTaken) = (surface, taken);
            pacer.Presented(began, asked, got, Refresh);
            age += now - began;
            frames++;
        }

        return (sleeps, frames, age / frames);
    }
}
