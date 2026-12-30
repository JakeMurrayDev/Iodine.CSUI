namespace Iodine.CSUI.Tests;

/// <summary>Whose a key is that comes up, when the keyboard may have gone from the window to one of the system's views, or back, meanwhile.</summary>
public class HeldKeysTests
{
    const int A = 4, LastOfAll = 511;

    [Theory]
    [InlineData(A)]
    [InlineData(LastOfAll)]
    public void A_key_comes_up_where_it_went_down(int key)
    {
        var held = new HeldKeys();
        held.Down(key, elsewhere: true);
        held.Down(key + 1, elsewhere: false);
        held.Up(key + 1).Should().BeFalse();
        held.Up(key).Should().BeTrue();
        held.Up(key).Should().BeFalse("it is up already");
    }

    /// <summary>macOS never says that a key came up while Command was held, which left it held in the view for good.</summary>
    [Fact]
    public void A_key_that_goes_down_again_in_the_window_is_the_windows()
    {
        var held = new HeldKeys();
        held.Down(A, elsewhere: true);
        held.Down(A, elsewhere: false);
        held.Up(A).Should().BeFalse();
    }
}
