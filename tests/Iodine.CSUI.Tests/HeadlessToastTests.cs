using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Toasts as a person meets them: shown, read out, closing by themselves unless the pointer or focus is on the stack or
/// the app is in the background, limited, updated, reached with F6 and left with Tab, closed by Escape, a button or a
/// swipe, said urgently when they matter, and placed beside a node.
/// </summary>
public class HeadlessToastTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    sealed class App
    {
        public Node Before, Anchor;
        public readonly List<(string Message, LiveRegion Priority)> Said = new();
        public readonly Dictionary<Toast, Node> Roots = new();
    }

    // A page with a button and the stack: fixed at 964 across and 500 down, 300 wide, its toasts 60 high and 8 apart,
    // newest at the top. Each holds its title and description in a column, its action and a close button (20 by 20 at
    // its top right).
    static TestWindow ToastWindow(Toasts toasts, out App app, SwipeDirection[]? swipe = null)
    {
        var a = app = new App();
        var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
            a.Before = Div().W(80).H(30).Label("Before").OnClick(_ => { }),
            a.Anchor = Div().W(80).H(30).Label("Copy").OnClick(_ => { }),
            toasts.Viewport(Div().Fixed().Left(964).Top(500).W(300).FlexCol().Gap(8), t =>
                t.Anchor.IsAlive
                    ? toasts.Positioner(t, Div().W(120).H(40), new PositionerOptions { SideOffset = 6 })
                        .Child(toasts.Root(t, Div().SizeFull().Child(toasts.Title(t))))
                    : a.Roots[t] = toasts.Root(t, Div().W(300).H(60).FlexRow().Children(
                        Div().Flex1().FlexCol().Children(toasts.Title(t), toasts.Description(t)),
                        toasts.Action(t, Div().W(40).H(20).Label("Undo")),
                        toasts.Close(t, Div().W(20).H(20).Label("Close"))), swipe))));
        w.Window.Announced += (m, p) => a.Said.Add((m, p));
        return w;
    }

    // Where toast `i` of the stack is pressed to swipe it: in its text column, away from its buttons.
    static Point On(int i) => new(1000, 540 + 68 * i);

    static TestWindow Swipe(TestWindow w, Point from, float dx, float dy, int steps = 10, bool release = true,
        PointerKind pointer = PointerKind.Mouse)
    {
        if (pointer != PointerKind.Touch) w.Hover(from);
        w.Window.Dispatch(new MouseDownEvent(from, MouseButton.Left, Pointer: pointer));
        w.Window.Dispatch(new MouseMoveEvent(from, Pointer: pointer));   // the first move only sets where the drag starts
        w.Draw();
        return Drag(w, from, dx, dy, steps, release, pointer);
    }

    static TestWindow Drag(TestWindow w, Point from, float dx, float dy, int steps = 10, bool release = true,
        PointerKind pointer = PointerKind.Mouse)
    {
        var at = from;
        for (int i = 1; i <= steps; i++)
        {
            at = new Point(from.X + dx * i / steps, from.Y + dy * i / steps);
            w.Window.Dispatch(new MouseMoveEvent(at, Pointer: pointer));
            w.Draw();
        }
        if (release)
        {
            w.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Pointer: pointer));
            w.Draw();
        }
        return w;
    }

    // ---------------------------------------------------------------- showing and closing by itself

    [Fact]
    public void A_toast_shows_named_and_described_is_read_out_and_closes_after_five_seconds() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        int closed = 0, removed = 0;
        toasts.Add(new ToastOptions
        {
            Title = "Saved", Description = "Board.txt is in Documents", OnClose = () => closed++, OnRemove = () => removed++,
        });
        w.Draw();
        var dialog = w.Get(Role.Dialog, "Saved");
        Assert.Equal("Board.txt is in Documents", dialog.Description);
        Assert.NotNull(w.Query(Role.Region, "Notifications"));
        Assert.Equal([("Saved. Board.txt is in Documents", LiveRegion.Polite)], a.Said);
        var toast = toasts.List[0];
        Assert.Equal(TransitionStatus.None, toast.Status);   // Starting for its first frame only

        w.Advance(Ms(4900));
        Assert.NotNull(w.Query(Role.Dialog, "Saved"));
        w.Advance(Ms(200));
        Assert.Null(w.Query(Role.Dialog, "Saved"));
        Assert.Empty(toasts.List);                            // no transitions: gone a frame after closing
        Assert.Equal((1, 1), (closed, removed));
    });

    [Fact]
    public void A_toast_with_its_own_timeout_or_none_keeps_to_it() => TestWindow.Run(() =>
    {
        var toasts = new Toasts { Timeout = Ms(2000) };
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Quick" });
        toasts.Add(new ToastOptions { Title = "Stays", Timeout = TimeSpan.Zero });
        toasts.Add(new ToastOptions { Title = "Slow", Timeout = Ms(4000) });
        w.Advance(Ms(2100));
        Assert.Equal(["Slow", "Stays"], toasts.List.Select(t => t.Title));
        w.Advance(Ms(2000));
        Assert.Equal(["Stays"], toasts.List.Select(t => t.Title));
        w.Advance(Ms(60_000));
        Assert.Equal(["Stays"], toasts.List.Select(t => t.Title));
        toasts.List[0].Close();
        w.Advance(Ms(50));
        Assert.Empty(toasts.List);
    });

    // ---------------------------------------------------------------- waiting

    [Fact]
    public void The_time_waits_while_the_pointer_is_on_the_stack_and_goes_on_from_where_it_was() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved" });
        w.Advance(Ms(3000));
        w.Hover(On(0));
        Assert.True(toasts.Expanded);
        var stack = w.Get(Role.Region, "Notifications");
        w.Advance(Ms(20_000));
        Assert.Single(toasts.List);
        w.Hover(new Point(600, 100));
        Assert.False(toasts.Expanded);
        w.Advance(Ms(1900));
        Assert.Single(toasts.List);                           // two seconds were left
        w.Advance(Ms(200));
        Assert.Empty(toasts.List);
    });

    [Fact]
    public void The_time_waits_while_the_app_is_in_the_background_and_a_toast_shown_then_starts_afresh() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "First" });
        w.Advance(Ms(4000));
        w.Window.Dispatch(new WindowFocusEvent(false));
        toasts.Add(new ToastOptions { Title = "While away" });
        w.Advance(Ms(30_000));
        Assert.Equal(2, toasts.List.Count);
        w.Window.Dispatch(new WindowFocusEvent(true));
        w.Advance(Ms(1100));
        Assert.Equal(["While away"], toasts.List.Select(t => t.Title));   // a second was left
        w.Advance(Ms(4000));
        Assert.Empty(toasts.List);
    });

    // ---------------------------------------------------------------- the stack

    [Fact]
    public void The_newest_shows_in_front_and_past_the_limit_older_ones_are_inert_until_room_is_made() => TestWindow.Run(() =>
    {
        var toasts = new Toasts { Limit = 2 };
        using var w = ToastWindow(toasts, out _);
        string first = toasts.Add(new ToastOptions { Title = "One", Timeout = TimeSpan.Zero });
        toasts.Add(new ToastOptions { Title = "Two", Timeout = TimeSpan.Zero });
        toasts.Add(new ToastOptions { Title = "Three", Timeout = TimeSpan.Zero });
        w.Draw();
        Assert.Equal(["Three", "Two", "One"], toasts.List.Select(t => t.Title));
        Assert.Equal([0, 1, 2], toasts.List.Select(t => t.Index));
        Assert.Equal([false, true, true], toasts.List.Select(t => t.Behind));
        Assert.Equal([false, false, true], toasts.List.Select(t => t.Limited));
        Assert.Equal([0f, 60f, 120f], toasts.List.Select(t => t.OffsetY));
        Assert.Equal(60f, toasts.FrontmostHeight);
        Assert.Null(w.Query(Role.Dialog, "One"));            // inert: passed by
        Assert.NotNull(w.Query(Role.Dialog, "Two"));

        toasts.Close(toasts.List[0].Id);
        w.Draw();
        Assert.False(toasts.Find(first)!.Limited);
        Assert.NotNull(w.Query(Role.Dialog, "One"));
        toasts.Close();
        w.Advance(Ms(50));
        Assert.Empty(toasts.List);
    });

    [Fact]
    public void An_update_changes_only_what_it_sets_and_a_closed_toast_stays_closed() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        string id = toasts.Add(new ToastOptions { Title = "Uploading", Description = "Board.txt", Type = "loading" });
        w.Advance(Ms(10_000));
        Assert.Single(toasts.List);                           // loading: it waits

        toasts.Update(id, new ToastOptions { Title = "Uploaded", Type = "success" });
        w.Draw();
        var t = toasts.List[0];
        Assert.Equal(("Uploaded", "Board.txt", "success"), (t.Title, t.Description, t.Type));
        Assert.Equal("Uploaded. Board.txt", a.Said[^1].Message);
        Assert.NotNull(w.Query(Role.Dialog, "Uploaded"));
        w.Advance(Ms(5100));                                  // no longer loading: its time starts
        Assert.Empty(toasts.List);

        toasts.Update(id, new ToastOptions { Title = "Back" });
        toasts.Update(id, _ => throw new InvalidOperationException("not called for a closed toast"));
        Assert.Empty(toasts.List);
    });

    [Fact]
    public void Adding_with_the_id_of_a_toast_shown_updates_it_and_starts_its_time_again() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Id = "sync", Title = "Syncing" });
        w.Advance(Ms(4000));
        toasts.Add(new ToastOptions { Id = "sync", Title = "Synced" });
        w.Advance(Ms(4000));
        Assert.Equal(["Synced"], toasts.List.Select(t => t.Title));
        w.Advance(Ms(1100));
        Assert.Empty(toasts.List);
    });

    [Fact]
    public void A_promise_shows_loading_then_its_result_or_its_error() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        var done = new TaskCompletionSource<int>();
        var shown = toasts.Promise(done.Task, new ToastPromiseOptions<int>
        {
            Loading = "Counting…",
            Success = n => $"{n} cards",
            Error = e => new ToastOptions { Title = "Failed", Description = e.Message },
        });
        w.Advance(Ms(10_000));
        Assert.Equal(("Counting…", "loading"), (toasts.List[0].Description, toasts.List[0].Type));
        done.SetResult(12);
        w.Advance(Ms(100));
        Assert.True(shown.IsCompletedSuccessfully);
        Assert.Equal(("12 cards", "success"), (toasts.List[0].Description, toasts.List[0].Type));
        w.Advance(Ms(5000));
        Assert.Empty(toasts.List);

        var failing = new TaskCompletionSource<int>();
        var failed = toasts.Promise(failing.Task, new ToastPromiseOptions<int>
        {
            Loading = "Counting…", Success = n => $"{n} cards", Error = e => new ToastOptions { Title = "Failed", Description = e.Message },
        });
        failing.SetException(new IOException("disk full"));
        w.Advance(Ms(100));
        Assert.True(failed.IsFaulted);
        Assert.Equal(("Failed", "disk full", "error"), (toasts.List[0].Title, toasts.List[0].Description, toasts.List[0].Type));
    });

    // ---------------------------------------------------------------- the keyboard

    [Fact]
    public void F6_takes_focus_to_the_stack_Tab_walks_it_and_leaving_it_gives_focus_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One" });
        toasts.Add(new ToastOptions { Title = "Two" });
        w.Click(a.Before);
        w.Key(Key.F6);
        Assert.Equal("Notifications", FocusedName(w));
        Assert.True(toasts.Expanded);
        w.Advance(Ms(30_000));
        Assert.Equal(2, toasts.List.Count);                   // waiting while focus is there

        w.Tab();
        Assert.Equal("Two", FocusedName(w));
        w.Tab().Tab();
        Assert.Equal("Close", FocusedName(w));                // Undo, then Close
        w.Tab();
        Assert.Equal("One", FocusedName(w));
        w.Tab().Tab().Tab();                                  // Undo, Close, and out
        Assert.Equal("Before", FocusedName(w));
        Assert.False(toasts.Expanded);
        w.Advance(Ms(5100));
        Assert.Empty(toasts.List);                            // going on again
    });

    [Fact]
    public void Shift_Tab_from_the_stack_and_Tab_with_no_toast_to_take_it_give_focus_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One" });
        w.Click(a.Before).Key(Key.F6).Tab(backward: true);
        Assert.Equal("Before", FocusedName(w));
        w.Key(Key.F6).Tab();
        Assert.Equal("One", FocusedName(w));
        w.Tab(backward: true);
        Assert.Equal("Before", FocusedName(w));              // out the top of the stack
    });

    [Fact]
    public void Escape_closes_the_focused_toast_and_focus_goes_to_the_next_then_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One" });
        toasts.Add(new ToastOptions { Title = "Two" });
        w.Click(a.Before).Key(Key.F6).Tab();
        Assert.Equal("Two", FocusedName(w));
        w.Key(Key.Escape);
        Assert.Equal("One", FocusedName(w));
        w.Advance(Ms(50));
        Assert.Equal(["One"], toasts.List.Select(t => t.Title));
        w.Key(Key.Escape);
        Assert.Equal("Before", FocusedName(w));
        w.Advance(Ms(50));
        Assert.Empty(toasts.List);
    });

    [Fact]
    public void The_close_button_is_heard_only_once_the_stack_opens_and_closes_its_toast() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        bool undone = false;
        toasts.Add(new ToastOptions { Title = "Deleted", Action = new ToastAction("Undo", () => undone = true) });
        w.Draw();
        Assert.Null(w.Query(Role.Button, "Close"));
        w.Hover(On(0));
        var close = w.Get(Role.Button, "Close");
        w.Click(w.Get(Role.Button, "Undo"));
        Assert.True(undone);
        Assert.Single(toasts.List);                           // an action doesn't close it
        w.Click(close);
        w.Advance(Ms(50));
        Assert.Empty(toasts.List);
    });

    // ---------------------------------------------------------------- urgency

    [Fact]
    public void A_high_priority_toast_interrupts_and_is_an_alert_dialog_heard_in_the_stack_once_focus_is_there() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "Connection lost", Priority = ToastPriority.High });
        w.Draw();
        Assert.Equal([("Connection lost", LiveRegion.Assertive)], a.Said);
        Assert.Null(w.Query(Role.AlertDialog, "Connection lost"));   // said already: not read twice
        w.Click(a.Before).Key(Key.F6);
        Assert.NotNull(w.Query(Role.AlertDialog, "Connection lost"));
        toasts.Add(new ToastOptions { Title = "Reconnecting", Priority = ToastPriority.High });
        Assert.Equal(("Reconnecting", LiveRegion.Polite), a.Said[^1]);  // read with the rest while focus is there
    });

    // ---------------------------------------------------------------- swiping

    [Fact]
    public void A_swipe_down_past_40_px_closes_a_toast_and_a_shorter_one_lets_it_spring_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];

        Swipe(w, On(0), 0, 30, release: false);
        Assert.True(t.Swiping);
        Assert.Equal(new Point(0, 30), t.SwipeMovement);
        Assert.Equal(SwipeDirection.Down, t.SwipeDirection);
        Assert.True((a.Roots[t].States & (NodeStates.Dragging | NodeStates.Instant)) == (NodeStates.Dragging | NodeStates.Instant));
        w.Window.Dispatch(new MouseUpEvent(new Point(1000, 570), MouseButton.Left));
        w.Draw();
        Assert.False(t.Swiping);
        Assert.Equal(default, t.SwipeMovement);
        Assert.Null(t.SwipeDirection);
        Assert.Single(toasts.List);

        Swipe(w, On(0), 0, 50);
        Assert.Equal(SwipeDirection.Down, t.SwipeDirection);
        Assert.Equal(new Point(0, 50), t.SwipeMovement);      // kept for the exit to go on from
        w.Advance(Ms(50));
        Assert.Empty(toasts.List);
    });

    [Fact]
    public void A_swipe_locks_to_its_first_axis_and_a_way_it_cannot_go_resists() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];

        Swipe(w, On(0), 0, -36, release: false);              // up isn't allowed: the root of 36
        Assert.Equal(-6, t.SwipeMovement.Y, 3);
        Assert.Equal(0, t.SwipeMovement.X);
        Drag(w, new Point(1000, 504), 60, 0);                 // locked to the vertical: sideways moves nothing
        Assert.Equal(0, t.SwipeMovement.X);
        Assert.Single(toasts.List);

        Swipe(w, On(0), 60, 5);                               // sideways first: right, which closes
        Assert.Equal(SwipeDirection.Right, t.SwipeDirection);
        w.Advance(Ms(50));
        Assert.Empty(toasts.List);
    });

    [Fact]
    public void A_swipe_that_turns_back_springs_back_even_past_40_px() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _, swipe: [SwipeDirection.Up]);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];
        Swipe(w, On(0), 0, -60, release: false);
        Assert.Equal(SwipeDirection.Up, t.SwipeDirection);
        Drag(w, new Point(1000, 480), 0, 12, steps: 2);       // a change of mind
        Assert.Single(toasts.List);
        Assert.Equal(default, t.SwipeMovement);
        Assert.False(t.Swiping);
    });

    [Fact]
    public void A_press_on_a_button_in_a_toast_is_no_swipe() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];
        Swipe(w, new Point(1254, 510), 0, 60, release: false);   // on Close
        Assert.False(t.Swiping);
        Assert.Equal(default, t.SwipeMovement);
    });

    [Fact]
    public void A_finger_on_the_stack_keeps_it_open_until_it_lifts_and_one_elsewhere_lets_it_go_on() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved" });
        w.Draw();
        Swipe(w, On(0), 0, 10, release: false, pointer: PointerKind.Touch);
        Assert.True(toasts.Expanded);
        w.Advance(Ms(10_000));
        Assert.Single(toasts.List);
        Drag(w, new Point(1000, 550), 0, 0, steps: 1, pointer: PointerKind.Touch);
        w.Window.Dispatch(new MouseDownEvent(new Point(200, 200), MouseButton.Left, Pointer: PointerKind.Touch));
        w.Window.Dispatch(new MouseUpEvent(new Point(200, 200), MouseButton.Left, Pointer: PointerKind.Touch));
        Assert.False(toasts.Expanded);
        w.Advance(Ms(5100));
        Assert.Empty(toasts.List);
    });

    // ---------------------------------------------------------------- anchored

    [Fact]
    public void An_anchored_toast_sits_above_its_node_and_is_not_swiped() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "Copied", Anchor = a.Anchor, Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];
        var copy = w.Get(Role.Button, "Copy").Bounds;
        var toast = w.Get(Role.Dialog, "Copied").Bounds;
        Assert.Equal(Side.Top, t.Placement.Side);
        Assert.Equal(copy.Y - 6, toast.Y + toast.Height, 1);
        Assert.Equal(5, toast.X, 1);                           // centred on it would pass the window's edge: shifted in
        var at = new Point(toast.X + 10, toast.Y + 10);
        Swipe(w, at, 0, 60);
        Assert.False(t.Swiping);
        Assert.Single(toasts.List);
    });

    // ---------------------------------------------------------------- allocation

    [Fact]
    public void Hovering_the_stack_the_time_going_on_and_a_swipe_allocate_nothing() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.FromHours(1) });
        toasts.Add(new ToastOptions { Title = "Synced", Timeout = TimeSpan.FromHours(1) });
        w.Draw();
        var inside = new MouseMoveEvent(On(0));
        var outside = new MouseMoveEvent(new Point(600, 100));
        var down = new MouseDownEvent(On(0), MouseButton.Left);
        var up = new MouseUpEvent(new Point(1000, 550), MouseButton.Left);
        void Round()
        {
            w.Window.Dispatch(inside);
            w.Window.Draw();
            w.Window.Dispatch(down);
            w.Window.Dispatch(inside);
            for (int i = 1; i <= 10; i++)
            {
                w.Window.Dispatch(new MouseMoveEvent(new Point(1000, 540 + i)));
                w.Window.Draw();
            }
            w.Window.Dispatch(up);
            w.Window.Draw();
            w.Window.Dispatch(outside);
            w.Window.Draw();
            w.Advance(Ms(17));
        }
        // Warmed by time as well as count, so tiered compilation has optimized the paths before they are measured.
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int n = 0; n < 40 || System.Diagnostics.Stopwatch.GetElapsedTime(start) < Ms(400); n++) Round();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) Round();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(2, toasts.List.Count);
    });
}
