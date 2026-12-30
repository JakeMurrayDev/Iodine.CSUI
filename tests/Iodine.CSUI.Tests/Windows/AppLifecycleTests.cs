using SDL;

namespace Iodine.CSUI.Tests;

public class AppLifecycleTests
{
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
    public void What_the_app_was_started_with_waits_for_a_handler()
    {
        var posted = new Queue<Action>();
        var queue = new OpenQueue(posted.Enqueue);
        var opened = new List<string>();
        queue.Open("app://one");
        queue.Open("app://two");

        queue.Add(opened.Add);
        opened.Should().BeEmpty("a handler isn't called while it is being added");
        posted.Dequeue()();

        opened.Should().Equal("app://one", "app://two");
    }

    [Fact]
    public void Links_that_come_while_someone_listens_are_handed_over_at_once()
    {
        var queue = new OpenQueue(static _ => throw new InvalidOperationException("Nothing waited."));
        var opened = new List<string>();
        queue.Add(opened.Add);

        queue.Open("app://one");
        queue.Remove(opened.Add);
        queue.Open("app://two");

        opened.Should().Equal("app://one");
    }

    [Fact]
    public void A_handler_removed_before_its_turn_leaves_links_for_the_next()
    {
        var posted = new Queue<Action>();
        var queue = new OpenQueue(posted.Enqueue);
        var opened = new List<string>();
        queue.Open("app://one");
        queue.Add(opened.Add);
        queue.Remove(opened.Add);
        posted.Dequeue()();
        opened.Should().BeEmpty();

        queue.Add(opened.Add);
        posted.Dequeue()();

        opened.Should().Equal("app://one");
    }
}
