using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>The path a stack of screens shows, which the app owns: what changes it, what it asks, and what it tells.</summary>
public class ScreenPathTests
{
    [Fact]
    public void It_starts_where_the_app_says_and_goes_on_and_back()
    {
        var path = new ScreenPath<string>("Inbox", "Message");
        path.Screens.Should().Equal("Inbox", "Message");
        path.Current.Should().Be("Message");
        path.Push("Sender").Should().BeTrue();
        path.Screens.Should().Equal("Inbox", "Message", "Sender");
        path.Pop().Should().BeTrue();
        path.Current.Should().Be("Message");
        path.CanGoBack.Should().BeTrue();
        path.PopToRoot().Should().BeTrue();
        path.CanGoBack.Should().BeFalse();
        path.Pop().Should().BeFalse("the root stays");
        path.PopToRoot().Should().BeFalse();
        path.Set("Inbox", "Search", "Result").Should().BeTrue();
        path.Set("Inbox", "Search", "Result").Should().BeFalse("it is the same");
        path.PopTo(1).Should().BeTrue();
        path.Screens.Should().Equal("Inbox", "Search");
        path.PopTo(1).Should().BeFalse();
        path.PopTo(-1).Should().BeFalse();
        path.PopTo(7).Should().BeFalse();
    }

    [Fact]
    public void A_path_without_a_root_is_refused()
    {
        FluentActions.Invoking(() => new ScreenPath<string>()).Should().Throw<ArgumentException>().WithMessage("Iodine: *");
        FluentActions.Invoking(() => new ScreenPath<string>("Inbox").Set()).Should().Throw<ArgumentException>().WithMessage("Iodine: *");
    }

    [Fact]
    public void The_app_is_asked_about_every_change_with_the_path_it_would_make_and_can_refuse()
    {
        var asked = new List<(string Path, ChangeReason Reason)>();
        bool refuse = false;
        var path = new ScreenPath<string>("Inbox")
        {
            OnChange = (next, ref details) =>
            {
                asked.Add((string.Join('/', next.ToArray()), details.Reason));
                if (refuse)
                {
                    details.Cancel();
                }
            },
        };

        path.Push("Message");
        var details = new ChangeDetails(ChangeReason.Swipe);
        path.Pop(ref details).Should().BeTrue();
        asked.Should().Equal(("Inbox/Message", ChangeReason.ImperativeAction), ("Inbox", ChangeReason.Swipe));

        refuse = true;
        path.Push("Message").Should().BeFalse();
        path.Screens.Should().Equal("Inbox");
        details = new ChangeDetails(ChangeReason.Keyboard);
        path.Push("Message", ref details).Should().BeFalse();
        details.IsCanceled.Should().BeTrue();
    }

    [Fact]
    public void What_reads_one_part_of_it_hears_only_of_that_part()
    {
        var path = new ScreenPath<string>("Inbox", "Message");
        int currents = 0, backs = 0;
        var owner = Root(owner =>
        {
            Effect(() => { _ = path.Current; currents++; });
            Effect(() => { _ = path.CanGoBack; backs++; });
            return owner;
        });
        path.Set("Inbox", "Search", "Message");
        (currents, backs).Should().Be((1, 1), "the last screen is equal, and one can still go back");
        path.Pop();
        (currents, backs).Should().Be((2, 1));
        path.Pop();
        (currents, backs).Should().Be((3, 2));
        owner.Dispose();
    }
}
