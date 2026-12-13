using Iodine.CSUI.Testing;

namespace IodineApp.Tests;

// A TestWindow runs the app's tree on a host with no GPU and no OS window: it finds nodes by what they say and clicks
// them as a person would, through hit testing and the accessibility tree.
public sealed class CounterTests
{
    [Fact]
    public void Each_click_adds_one() => TestWindow.Run(() =>
    {
        using var window = new TestWindow(Program.Counter);
        window.GetByText("Clicked 0 times");

        window.Click(window.GetByText("Add one"));
        window.Click(window.GetByText("Add one"));

        window.GetByText("Clicked 2 times").Name.Should().Be("Clicked 2 times");
    });
}
