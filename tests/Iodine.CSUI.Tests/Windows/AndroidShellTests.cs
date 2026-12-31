namespace Iodine.CSUI.Tests;

/// <summary>What Android tells the framework, by the numbers it uses.</summary>
public class AndroidShellTests
{
    [Theory]
    [InlineData(5, false, "the phone is a little short, and the app is in front")]
    [InlineData(10, true, "the phone is short while the app is in front")]
    [InlineData(15, true, "the phone is so short that it ends other apps")]
    [InlineData(20, false, "the app was merely hidden, which happens each time")]
    [InlineData(40, true, "the app is among those Android may end")]
    [InlineData(60, true, "the app is halfway to being ended")]
    [InlineData(80, true, "the app is next to be ended")]
    public void Memory_is_short_when_Android_may_end_apps_for_it(int level, bool isShort, string because) =>
        AndroidShell.IsShort(level).Should().Be(isShort, because);

    [Fact]
    public void What_Android_covers_is_what_it_last_said()
    {
        var before = AndroidShell.Insets;
        try
        {
            var insets = new WindowInsets(new Edges(136, 0, 126, 0), 850) { CornerRadius = 47 };
            AndroidShell.Cover(insets, sliding: true);

            AndroidShell.Insets.Should().Be(insets);
        }
        finally { AndroidShell.Cover(before, sliding: false); }
    }
}
