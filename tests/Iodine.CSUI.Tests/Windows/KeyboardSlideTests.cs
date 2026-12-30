namespace Iodine.CSUI.Tests;

/// <summary>When the on-screen keyboard has come to rest, from where it shows at each frame.</summary>
public class KeyboardSlideTests
{
    static long At(int ms) => ms * System.Diagnostics.Stopwatch.Frequency / 1000;

    [Fact]
    public void It_is_read_until_it_has_stood_still_for_a_fifth_of_a_second()
    {
        var keyboard = new KeyboardSlide();
        keyboard.Moves.Should().BeFalse();
        keyboard.Begin();
        int ms = 0;
        for (; ms <= 320; ms += 16)
        {
            keyboard.Shows(ms, At(ms));
            keyboard.Moves.Should().BeTrue();
        }

        int rests = ms;
        while (keyboard.Moves)
        {
            keyboard.Shows(320, At(ms += 16));
        }

        (ms - rests).Should().BeInRange(180, 240);
        keyboard.Height.Should().Be(320);
        keyboard.Begin();
        keyboard.Moves.Should().BeTrue("it may move again");
    }

    [Fact]
    public void A_slow_pass_before_it_sets_off_isnt_taken_for_its_rest()
    {
        var keyboard = new KeyboardSlide();
        keyboard.Begin();
        keyboard.Shows(0, At(900));
        keyboard.Shows(0, At(1400));
        keyboard.Shows(0, At(1416));
        keyboard.Moves.Should().BeTrue("it was read three times only");
        keyboard.Shows(40, At(1432));
        keyboard.Height.Should().Be(40);
        keyboard.Moves.Should().BeTrue();
    }
}
