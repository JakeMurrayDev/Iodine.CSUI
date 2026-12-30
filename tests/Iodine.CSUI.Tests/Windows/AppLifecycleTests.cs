using SDL;

namespace Iodine.CSUI.Tests;

public class AppLifecycleTests
{
    static readonly OpenRequest One = new("app://one", null), Two = new("app://two", null);

    [Fact]
    public void An_app_put_away_and_brought_back_goes_through_each_state_once()
    {
        var states = new List<AppState>();
        void Changed() => states.Add(Platform.AppState);
        Platform.AppStateChanged += Changed;
        try
        {
            foreach (var type in new[]
            {
                SDL_EventType.SDL_EVENT_WILL_ENTER_BACKGROUND, SDL_EventType.SDL_EVENT_DID_ENTER_BACKGROUND,
                SDL_EventType.SDL_EVENT_WILL_ENTER_FOREGROUND, SDL_EventType.SDL_EVENT_DID_ENTER_FOREGROUND,
            })
            {
                Platform.Lifecycle(type);
                Platform.Lifecycle(type);
            }
        }
        finally { Platform.AppStateChanged -= Changed; }

        states.Should().Equal(AppState.Inactive, AppState.Background, AppState.Inactive, AppState.Active);
    }

    [Fact]
    public void A_desktop_opens_several_windows() => Platform.SupportsMultipleWindows.Should().BeTrue();

    [Fact]
    public void What_the_app_was_started_with_waits_for_a_handler()
    {
        var posted = new Queue<Action>();
        var queue = new OpenQueue(posted.Enqueue);
        var opened = new List<OpenRequest>();
        queue.Open(One);
        queue.Open(Two);

        queue.Add(opened.Add);
        opened.Should().BeEmpty("a handler isn't called while it is being added");
        posted.Dequeue()();

        opened.Should().Equal(One, Two);
    }

    [Fact]
    public void Links_that_come_while_someone_listens_are_handed_over_at_once()
    {
        var queue = new OpenQueue(static _ => throw new InvalidOperationException("Nothing waited."));
        var opened = new List<OpenRequest>();
        queue.Add(opened.Add);

        queue.Open(One);
        queue.Remove(opened.Add);
        queue.Open(Two);

        opened.Should().Equal(One);
    }

    [Fact]
    public void A_handler_removed_before_its_turn_leaves_links_for_the_next()
    {
        var posted = new Queue<Action>();
        var queue = new OpenQueue(posted.Enqueue);
        var opened = new List<OpenRequest>();
        queue.Open(One);
        queue.Add(opened.Add);
        queue.Remove(opened.Add);
        posted.Dequeue()();
        opened.Should().BeEmpty();

        queue.Add(opened.Add);
        posted.Dequeue()();

        opened.Should().Equal(One);
    }
}
