using System.Diagnostics;

namespace Iodine.CSUI.Tests;

public class FingerSlotsTests
{
    [Fact]
    public void Fingers_are_numbered_from_one_as_they_come_down()
    {
        var fingers = new FingerSlots();

        fingers.Down(0x7000_0000_0001).Should().Be(1);
        fingers.Down(0x7000_0000_0002).Should().Be(2);
        fingers.Find(0x7000_0000_0001).Should().Be(1);
        fingers.Count.Should().Be(2);
    }

    [Fact]
    public void A_lifted_fingers_number_goes_to_the_next_to_come_down()
    {
        var fingers = new FingerSlots();
        fingers.Down(10);
        fingers.Down(20);

        fingers.Up(10).Should().Be(1);

        fingers.Down(30).Should().Be(1);
        fingers.Find(20).Should().Be(2);
    }

    [Fact]
    public void A_finger_that_is_not_down_has_no_number()
    {
        var fingers = new FingerSlots();

        fingers.Find(10).Should().Be(0);
        fingers.Up(10).Should().Be(0);
        fingers.Find(0).Should().Be(0);
        fingers.Count.Should().Be(0);
    }

    [Fact]
    public void A_finger_that_comes_down_twice_keeps_its_number()
    {
        var fingers = new FingerSlots();

        fingers.Down(10).Should().Be(1);
        fingers.Down(10).Should().Be(1);

        fingers.Count.Should().Be(1);
    }

    [Fact]
    public void Fingers_past_the_most_are_left_out()
    {
        var fingers = new FingerSlots();
        for (ulong id = 1; id <= FingerSlots.Most; id++)
        {
            fingers.Down(id).Should().Be((byte)id);
        }

        fingers.Down(99).Should().Be(0);
        fingers.Up(99).Should().Be(0);
        fingers.Count.Should().Be(FingerSlots.Most);
    }

    [Fact]
    public void An_event_happened_as_long_ago_as_SDLs_clock_says()
    {
        long now = 10 * Stopwatch.Frequency;

        PlatformWindow.HappenedAt(5_000_000_000 - 8_000_000, 5_000_000_000, now).Should().Be(now - Stopwatch.Frequency / 125);
        PlatformWindow.HappenedAt(5_000_000_000, 5_000_000_000, now).Should().Be(now);
    }

    [Theory]
    [InlineData(0ul), InlineData(5_000_000_001ul), InlineData(3_000_000_000ul)]
    public void An_event_with_no_time_or_an_impossible_one_happened_now(ulong timestamp) =>
        PlatformWindow.HappenedAt(timestamp, 5_000_000_000, 77).Should().Be(77);
}
