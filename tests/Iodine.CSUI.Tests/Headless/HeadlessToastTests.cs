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

    static readonly ToastAction Undo = new("Undo", static () => { });

    static string FocusedName(TestWindow w) => w.Tree.Focus?.Name ?? "";

    sealed class App
    {
        public Node Before, Anchor;
        public readonly List<(string Message, LiveRegion Priority)> Said = new();
        public readonly Dictionary<Toast, Node> Roots = new();
    }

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

    static Point On(int i) => new(1000, 540 + 68 * i);

    static TestWindow Swipe(TestWindow w, Point from, float dx, float dy, int steps = 10, bool release = true,
        PointerKind pointer = PointerKind.Mouse)
    {
        if (pointer != PointerKind.Touch)
        {
            w.Hover(from);
        }

        w.Window.Dispatch(new MouseDownEvent(from, MouseButton.Left, Pointer: pointer));
        w.Window.Dispatch(new MouseMoveEvent(from, Pointer: pointer));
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

    [Fact]
    public void A_toast_shows_named_and_described_is_read_out_and_closes_after_five_seconds() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        int closed = 0, removed = 0;
        toasts.Add(new ToastOptions
        {
            Title = "Saved",
            Description = "Board.txt is in Documents",
            OnClose = () => closed++,
            OnRemove = () => removed++,
        });
        w.Draw();
        var dialog = w.Get(Role.Dialog, "Saved");
        dialog.Description.Should().Be("Board.txt is in Documents");
        w.Query(Role.Region, "Notifications").Should().NotBeNull();
        a.Said.Should().Equal([("Saved. Board.txt is in Documents", LiveRegion.Polite)]);
        var toast = toasts.List[0];
        w.Advance(Ms(20));
        toast.Status.Should().Be(TransitionStatus.None);

        w.Advance(Ms(4900));
        w.Query(Role.Dialog, "Saved").Should().NotBeNull();
        w.Advance(Ms(200));
        w.Query(Role.Dialog, "Saved").Should().BeNull();
        toasts.List.Should().BeEmpty();
        ((closed, removed)).Should().Be((1, 1));
    });

    [Fact]
    public void A_toast_shows_a_frame_where_it_starts_and_moves_in_from_there() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        Node root = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(toasts.Viewport(Div().Fixed().Left(100).Top(100).W(300), t =>
            root = toasts.Root(t, Div().W(300).H(60).When(NodeStates.Starting, static s => s.Opacity(0))
                .Transform(() => Transform.Translate(0, t.Status == TransitionStatus.Starting ? 200 : 0))
                .Transition(StyleProps.Transform, 200, Easing.Linear).Child(toasts.Title(t))))));
        w.Draw();
        toasts.Add(new ToastOptions { Title = "Saved" });
        toasts.List[0].Status.Should().Be(TransitionStatus.Starting);
        root.States.HasFlag(NodeStates.Starting).Should().BeTrue();
        w.Window.Draw();
        root.WindowPosition.Y.Should().Be(300);
        var seen = new List<float>();
        for (int i = 0; i < 14; i++)
        {
            w.Advance(TimeSpan.FromSeconds(1.0 / 60));
            seen.Add(root.WindowPosition.Y);
        }

        toasts.List[0].Status.Should().Be(TransitionStatus.None);
        seen.Should().BeInDescendingOrder();
        seen.Count(static y => y is > 100 and < 300).Should().BeGreaterThan(8);
        seen[^1].Should().Be(100);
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
        toasts.List.Select(t => t.Title).Should().Equal(["Slow", "Stays"]);
        w.Advance(Ms(2000));
        toasts.List.Select(t => t.Title).Should().Equal(["Stays"]);
        w.Advance(Ms(60_000));
        toasts.List.Select(t => t.Title).Should().Equal(["Stays"]);
        toasts.List[0].Close();
        w.Advance(Ms(50));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void The_time_waits_while_the_pointer_is_on_the_stack_and_goes_on_from_where_it_was() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved" });
        w.Advance(Ms(3000));
        w.Hover(On(0));
        toasts.Expanded.Should().BeTrue();
        var stack = w.Get(Role.Region, "Notifications");
        w.Advance(Ms(20_000));
        toasts.List.Should().ContainSingle();
        w.Hover(new Point(600, 100));
        toasts.Expanded.Should().BeFalse();
        w.Advance(Ms(1900));
        toasts.List.Should().ContainSingle();
        w.Advance(Ms(200));
        toasts.List.Should().BeEmpty();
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
        toasts.List.Count.Should().Be(2);
        w.Window.Dispatch(new WindowFocusEvent(true));
        w.Advance(Ms(1100));
        toasts.List.Select(t => t.Title).Should().Equal(["While away"]);
        w.Advance(Ms(4000));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void The_newest_shows_in_front_and_past_the_limit_older_ones_are_inert_until_room_is_made() => TestWindow.Run(() =>
    {
        var toasts = new Toasts { Limit = 2 };
        using var w = ToastWindow(toasts, out _);
        string first = toasts.Add(new ToastOptions { Title = "One", Timeout = TimeSpan.Zero });
        toasts.Add(new ToastOptions { Title = "Two", Timeout = TimeSpan.Zero });
        toasts.Add(new ToastOptions { Title = "Three", Timeout = TimeSpan.Zero });
        w.Draw();
        toasts.List.Select(t => t.Title).Should().Equal(["Three", "Two", "One"]);
        toasts.List.Select(t => t.Index).Should().Equal([0, 1, 2]);
        toasts.List.Select(t => t.Behind).Should().Equal([false, true, true]);
        toasts.List.Select(t => t.Limited).Should().Equal([false, false, true]);
        toasts.List.Select(t => t.OffsetY).Should().Equal([0f, 60f, 120f]);
        toasts.FrontmostHeight.Should().Be(60f);
        w.Query(Role.Dialog, "One").Should().BeNull();
        w.Query(Role.Dialog, "Two").Should().NotBeNull();

        toasts.Close(toasts.List[0].Id);
        toasts.FrontmostHeight.Should().Be(60f, "the one behind is in front once the first is leaving");
        w.Draw();
        toasts.Find(first)!.Limited.Should().BeFalse();
        w.Query(Role.Dialog, "One").Should().NotBeNull();
        toasts.Close();
        w.Advance(Ms(50));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void An_update_changes_only_what_it_sets_and_a_closed_toast_stays_closed() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        string id = toasts.Add(new ToastOptions { Title = "Uploading", Description = "Board.txt", Type = "loading" });
        w.Advance(Ms(10_000));
        toasts.List.Should().ContainSingle();

        toasts.Update(id, new ToastOptions { Title = "Uploaded", Type = "success" });
        w.Draw();
        var t = toasts.List[0];
        ((t.Title, t.Description, t.Type)).Should().Be(("Uploaded", "Board.txt", "success"));
        a.Said[^1].Message.Should().Be("Uploaded. Board.txt");
        w.Query(Role.Dialog, "Uploaded").Should().NotBeNull();
        w.Advance(Ms(5100));
        toasts.List.Should().BeEmpty();

        toasts.Update(id, new ToastOptions { Title = "Back" });
        toasts.Update(id, _ => throw new InvalidOperationException("not called for a closed toast"));
        toasts.List.Should().BeEmpty();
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
        toasts.List.Select(t => t.Title).Should().Equal(["Synced"]);
        w.Advance(Ms(1100));
        toasts.List.Should().BeEmpty();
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
        ((toasts.List[0].Description, toasts.List[0].Type)).Should().Be(("Counting…", "loading"));
        done.SetResult(12);
        w.Advance(Ms(100));
        shown.IsCompletedSuccessfully.Should().BeTrue();
        ((toasts.List[0].Description, toasts.List[0].Type)).Should().Be(("12 cards", "success"));
        w.Advance(Ms(5000));
        toasts.List.Should().BeEmpty();

        var failing = new TaskCompletionSource<int>();
        var failed = toasts.Promise(failing.Task, new ToastPromiseOptions<int>
        {
            Loading = "Counting…",
            Success = n => $"{n} cards",
            Error = e => new ToastOptions { Title = "Failed", Description = e.Message },
        });
        failing.SetException(new IOException("disk full"));
        w.Advance(Ms(100));
        failed.IsFaulted.Should().BeTrue();
        ((toasts.List[0].Title, toasts.List[0].Description, toasts.List[0].Type)).Should().Be(("Failed", "disk full", "error"));
    });

    /// <summary>A press takes focus from a field, which may then save and have the same toast say so: the press was for what it said before.</summary>
    [Theory]
    [InlineData(PointerKind.Mouse), InlineData(PointerKind.Touch)]
    public void A_press_runs_the_action_the_toast_showed_as_it_began(PointerKind pointer) => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        List<string> ran = [];
        void Tell(string what) => toasts.Add(new ToastOptions { Id = "last", Title = what, Action = new ToastAction("Undo", () => ran.Add(what)) });
        using var w = ToastWindow(toasts, out var app);
        bool saves = true;
        app.Before.OnFocus(on =>
        {
            if (!on && saves)
            {
                Tell("Saved");
            }
        });
        Tell("Deleted");
        w.Draw();
        app.Before.Focus();
        Press();
        ran.Should().Equal("Deleted");
        toasts.List.Should().ContainSingle().Which.Title.Should().Be("Saved");
        w.Draw();
        saves = false;
        Press();
        ran.Should().Equal("Deleted", "Saved");
        w.GetByText("Undo").Node.Focus();
        Tell("Renamed");
        w.Key(Key.Enter);
        ran.Should().Equal("Deleted", "Saved", "Renamed");

        void Press()
        {
            var undo = w.GetByText("Undo");
            _ = pointer == PointerKind.Touch ? w.TouchDown(1, undo).TouchUp(1) : w.Click(undo);
        }
    });

    [Fact]
    public void An_action_button_of_the_apps_own_is_there_while_the_toast_has_an_action() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        string id = toasts.Add(new ToastOptions { Title = "Deleted" });
        w.Draw().Key(Key.F6);
        w.Query(Role.Button, "Undo").Should().BeNull("it has nothing to do");
        toasts.Update(id, new ToastOptions { Action = Undo });
        w.Draw();
        w.Get(Role.Button, "Undo").Should().NotBeNull();
        toasts.Update(id, new ToastOptions { Action = null });
        w.Draw();
        w.Query(Role.Button, "Undo").Should().BeNull();
    });

    [Fact]
    public void A_toast_follows_work_that_gives_no_value() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        var says = new ToastPromiseOptions { Loading = "Saving", Success = "Saved", Error = static e => new ToastOptions { Title = "Not saved", Description = e.Message } };
        var done = new TaskCompletionSource();
        var shown = toasts.Promise(done.Task, says);
        w.Advance(Ms(10_000));
        (toasts.List[0].Description, toasts.List[0].Type).Should().Be(("Saving", "loading"));
        done.SetResult();
        w.Advance(Ms(100));
        shown.IsCompletedSuccessfully.Should().BeTrue();
        (toasts.List[0].Description, toasts.List[0].Type).Should().Be(("Saved", "success"));
        w.Advance(Ms(5000)).Advance(Ms(50));
        toasts.List.Should().BeEmpty();

        var failed = toasts.Promise(ValueTask.FromException(new IOException("disk full")), says);
        w.Advance(Ms(100));
        failed.Exception!.InnerException.Should().BeOfType<IOException>();
        (toasts.List[0].Title, toasts.List[0].Description, toasts.List[0].Type).Should().Be(("Not saved", "disk full", "error"));

        var counted = toasts.Promise(ValueTask.FromResult(3), new ToastPromiseOptions<int> { Loading = "Counting", Success = static n => $"{n} cards", Error = static e => e.Message });
        w.Advance(Ms(100));
        counted.Result.Should().Be(3);
        toasts.List[0].Description.Should().Be("3 cards");
    });

    [Fact]
    public void F6_takes_focus_to_the_stack_Tab_walks_it_and_leaving_it_gives_focus_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One", Action = Undo });
        toasts.Add(new ToastOptions { Title = "Two", Action = Undo });
        w.Click(a.Before);
        w.Key(Key.F6);
        FocusedName(w).Should().Be("Notifications");
        toasts.Expanded.Should().BeTrue();
        w.Advance(Ms(30_000));
        toasts.List.Count.Should().Be(2);

        w.Tab();
        FocusedName(w).Should().Be("Two");
        w.Tab().Tab();
        FocusedName(w).Should().Be("Close");
        w.Tab();
        FocusedName(w).Should().Be("One");
        w.Tab().Tab().Tab();
        FocusedName(w).Should().Be("Before");
        toasts.Expanded.Should().BeFalse();
        w.Advance(Ms(5100));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void Tab_in_page_order_reaches_the_stack_after_the_page_and_opens_it() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One", Action = Undo });
        w.Click(a.Before).Tab();
        FocusedName(w).Should().Be("Copy");
        toasts.Expanded.Should().BeFalse();
        w.Tab();
        FocusedName(w).Should().Be("One");
        toasts.Expanded.Should().BeTrue();
        w.Tab().Tab().Tab();
        FocusedName(w).Should().Be("Before");
        toasts.Expanded.Should().BeFalse();
    });

    [Fact]
    public void A_modal_dialog_leaves_the_stack_within_reach_and_drawn_above_it() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        var dialog = new Dialog();
        Node open = default, behind = default, inside = default;
        var closes = new Dictionary<string, Node>();
        int behindClicks = 0;
        using var w = new TestWindow(() => Div().SizeFull().P(20).FlexCol().Gap(10).ItemsStart().Children(
            dialog.Trigger(open = Div().W(80).H(30).Label("Edit")),
            behind = Div().W(80).H(30).Label("Behind").OnClick(_ => behindClicks++),
            dialog.Portal(() => dialog.Popup(Div().Fixed().Left(0).Top(0).W(1280).H(720).P(40).Children(
                dialog.Title(Text("Edit profile")),
                inside = Div().W(60).H(20).Label("Name").OnClick(_ => { })))),
            toasts.Viewport(Div().Fixed().Left(964).Top(500).W(300).FlexCol().Gap(8), t => toasts.Root(t, Div().W(300).H(60).FlexRow().Children(
                Div().Flex1().Child(toasts.Title(t)),
                toasts.Action(t, Div().W(40).H(20).Label("Undo")),
                closes[t.Title!] = toasts.Close(t, Div().W(20).H(20).Label("Close")))))));
        w.Click(open);
        dialog.Open.Should().BeTrue();
        toasts.Add(new ToastOptions { Title = "Saved", Action = Undo, Timeout = TimeSpan.Zero });
        toasts.Add(new ToastOptions { Title = "Synced", Action = Undo, Timeout = TimeSpan.Zero });
        w.Draw();
        w.Query(Role.Button, "Behind").Should().BeNull();
        w.Query(Role.Region, "Notifications").Should().NotBeNull();
        w.Query(Role.Dialog, "Saved").Should().NotBeNull();
        w.Query(Role.Dialog, "Edit profile").Should().NotBeNull();

        w.Key(Key.F6).Tab();
        FocusedName(w).Should().Be("Synced");
        w.Tab().Tab().Tab();
        FocusedName(w).Should().Be("Saved");
        w.Tab().Tab().Tab();
        w.Window.Focused.Should().Be(inside);

        w.Click(closes["Synced"]);
        w.Advance(Ms(50));
        toasts.List.Select(t => t.Title).Should().Equal(["Saved"]);
        dialog.Open.Should().BeTrue();
        w.Click(behind);
        behindClicks.Should().Be(0);
    });

    [Fact]
    public void Shift_Tab_from_the_stack_and_Tab_with_no_toast_to_take_it_give_focus_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One" });
        w.Click(a.Before).Key(Key.F6).Tab(backward: true);
        FocusedName(w).Should().Be("Before");
        w.Key(Key.F6).Tab();
        FocusedName(w).Should().Be("One");
        w.Tab(backward: true);
        FocusedName(w).Should().Be("Before");
    });

    [Fact]
    public void Escape_closes_the_focused_toast_and_focus_goes_to_the_next_then_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One" });
        toasts.Add(new ToastOptions { Title = "Two" });
        w.Click(a.Before).Key(Key.F6).Tab();
        FocusedName(w).Should().Be("Two");
        w.Key(Key.Escape);
        FocusedName(w).Should().Be("One");
        w.Advance(Ms(50));
        toasts.List.Select(t => t.Title).Should().Equal(["One"]);
        w.Key(Key.Escape);
        FocusedName(w).Should().Be("Before");
        w.Advance(Ms(50));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void F6_again_from_inside_the_stack_keeps_where_focus_goes_back_to_and_closing_them_all_sends_it_there() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "One", Action = Undo });
        toasts.Add(new ToastOptions { Title = "Two", Action = Undo });
        w.Click(a.Before).Key(Key.F6).Tab().Tab().Tab();
        FocusedName(w).Should().Be("Close");
        w.Key(Key.F6);
        FocusedName(w).Should().Be("Notifications");
        w.Tab().Tab().Tab();
        FocusedName(w).Should().Be("Close");
        toasts.Close();
        w.Advance(Ms(50)).Advance(Ms(50));
        toasts.List.Should().BeEmpty();
        FocusedName(w).Should().Be("Before");
        toasts.Expanded.Should().BeFalse();
        toasts.Add(new ToastOptions { Title = "Three", Timeout = TimeSpan.FromSeconds(1) });
        w.Advance(Ms(16)).Advance(Ms(1100)).Advance(Ms(50));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void The_close_button_is_heard_only_once_the_stack_opens_and_closes_its_toast() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        bool undone = false;
        toasts.Add(new ToastOptions { Title = "Deleted", Action = new ToastAction("Undo", () => undone = true) });
        w.Draw();
        w.Query(Role.Button, "Close").Should().BeNull();
        w.Hover(On(0));
        var close = w.Get(Role.Button, "Close");
        w.Click(w.Get(Role.Button, "Undo"));
        undone.Should().BeTrue();
        toasts.List.Should().ContainSingle();
        w.Click(close);
        w.Advance(Ms(50));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void A_high_priority_toast_interrupts_and_is_an_alert_dialog_heard_in_the_stack_once_focus_is_there() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "Connection lost", Priority = ToastPriority.High });
        w.Draw();
        a.Said.Should().Equal([("Connection lost", LiveRegion.Assertive)]);
        w.Query(Role.AlertDialog, "Connection lost").Should().BeNull();
        w.Click(a.Before).Key(Key.F6);
        w.Query(Role.AlertDialog, "Connection lost").Should().NotBeNull();
        toasts.Add(new ToastOptions { Title = "Reconnecting", Priority = ToastPriority.High });
        a.Said[^1].Should().Be(("Reconnecting", LiveRegion.Polite));
        a.Said.Clear();
        w.Click(a.Before);
        a.Said.Should().Equal([("Reconnecting", LiveRegion.Assertive), ("Connection lost", LiveRegion.Assertive)]);
        w.Query(Role.AlertDialog, "Connection lost").Should().BeNull();
    });

    [Fact]
    public void A_swipe_down_past_40_px_closes_a_toast_and_a_shorter_one_lets_it_spring_back() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out var a);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];

        Swipe(w, On(0), 0, 30, release: false);
        t.Swiping.Should().BeTrue();
        t.SwipeMovement.Should().Be(new Point(0, 30));
        t.SwipeDirection.Should().Be(SwipeDirection.Down);
        ((a.Roots[t].States & (NodeStates.Dragging | NodeStates.Instant)) == (NodeStates.Dragging | NodeStates.Instant)).Should().BeTrue();
        w.Window.Dispatch(new MouseUpEvent(new Point(1000, 570), MouseButton.Left));
        w.Draw();
        t.Swiping.Should().BeFalse();
        t.SwipeMovement.Should().Be(default(Point));
        t.SwipeDirection.Should().BeNull();
        toasts.List.Should().ContainSingle();

        Swipe(w, On(0), 0, 50);
        t.SwipeDirection.Should().Be(SwipeDirection.Down);
        t.SwipeMovement.Should().Be(new Point(0, 50));
        w.Advance(Ms(50));
        toasts.List.Should().BeEmpty();
    });

    [Fact]
    public void A_swipe_locks_to_its_first_axis_and_a_way_it_cannot_go_resists() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];

        Swipe(w, On(0), 0, -36, release: false);
        t.SwipeMovement.Y.Should().BeApproximately(-6, MathF.Pow(10, -3));
        t.SwipeMovement.X.Should().Be(0);
        Drag(w, new Point(1000, 504), 60, 0);
        t.SwipeMovement.X.Should().Be(0);
        toasts.List.Should().ContainSingle();

        Swipe(w, On(0), 60, 5);
        t.SwipeDirection.Should().Be(SwipeDirection.Right);
        w.Advance(Ms(50));
        toasts.List.Should().BeEmpty();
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
        t.SwipeDirection.Should().Be(SwipeDirection.Up);
        Drag(w, new Point(1000, 480), 0, 12, steps: 2);
        toasts.List.Should().ContainSingle();
        t.SwipeMovement.Should().Be(default(Point));
        t.Swiping.Should().BeFalse();
    });

    [Fact]
    public void A_press_on_a_button_in_a_toast_is_no_swipe() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved", Timeout = TimeSpan.Zero });
        w.Draw();
        var t = toasts.List[0];
        Swipe(w, new Point(1254, 510), 0, 60, release: false);
        t.Swiping.Should().BeFalse();
        t.SwipeMovement.Should().Be(default(Point));
    });

    [Fact]
    public void A_finger_on_the_stack_keeps_it_open_until_it_lifts_and_one_elsewhere_lets_it_go_on() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        using var w = ToastWindow(toasts, out _);
        toasts.Add(new ToastOptions { Title = "Saved" });
        w.Draw();
        Swipe(w, On(0), 0, 10, release: false, pointer: PointerKind.Touch);
        toasts.Expanded.Should().BeTrue();
        w.Advance(Ms(10_000));
        toasts.List.Should().ContainSingle();
        Drag(w, new Point(1000, 550), 0, 0, steps: 1, pointer: PointerKind.Touch);
        w.Window.Dispatch(new MouseDownEvent(new Point(200, 200), MouseButton.Left, Pointer: PointerKind.Touch));
        w.Window.Dispatch(new MouseUpEvent(new Point(200, 200), MouseButton.Left, Pointer: PointerKind.Touch));
        toasts.Expanded.Should().BeFalse();
        w.Advance(Ms(5100));
        toasts.List.Should().BeEmpty();
    });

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
        t.Placement.Side.Should().Be(Side.Top);
        (toast.Y + toast.Height).Should().BeApproximately(copy.Y - 6, MathF.Pow(10, -1));
        toast.X.Should().BeApproximately(5, MathF.Pow(10, -1));
        var at = new Point(toast.X + 10, toast.Y + 10);
        Swipe(w, at, 0, 60);
        t.Swiping.Should().BeFalse();
        toasts.List.Should().ContainSingle();
    });

    [Fact]
    public void An_anchored_toast_keeps_within_the_node_it_is_told_to() => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        Node pane = default, anchor = default, box = default;
        using var w = new TestWindow(() =>
        {
            pane = Div().Absolute().Left(300).Top(200).W(300).H(200);
            return Div().SizeFull().Children(
                pane,
                anchor = Div().Absolute().Left(310).Top(210).W(80).H(30),
                toasts.Viewport(Div().Fixed(), t => box = toasts.Positioner(t, Div().W(120).H(40), new() { CollisionBoundary = pane })
                    .Child(toasts.Root(t, Div().SizeFull().Child(toasts.Title(t))))));
        });
        toasts.Add(new ToastOptions { Title = "Copied", Anchor = anchor, Timeout = TimeSpan.Zero });
        w.Draw();
        box.WindowBounds().Box.Should().Be(new Bounds(305, 240, 120, 40), "there is no room above it in the pane, nor to its left");
        toasts.List[0].Placement.Side.Should().Be(Side.Bottom);
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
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
            Allocation.Steady(_ => Round(), 40, 100).Should().Be(0);
            toasts.List.Count.Should().Be(2);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Toasts_shown_in_two_windows_work_on_in_the_one_left(bool firstGoes) => TestWindow.Run(() =>
    {
        var toasts = new Toasts();
        Node Page() => Div().SizeFull().Children(
            Div().W(50).H(20).Role(Role.Button).Label("Before").Focusable(),
            toasts.Viewport(Div().Fixed().Left(100).Top(100).W(300).FlexCol(), t => toasts.Root(t, Div().W(300).H(60).FlexRow().Children(
                toasts.Title(t), toasts.Close(t, Div().W(20).H(20).Label("Close"))))));
        var (one, two) = (new TestWindow(Page), new TestWindow(Page));
        toasts.Add(new ToastOptions { Title = "Saved" });
        one.Draw();
        two.Draw();
        (firstGoes ? one : two).Dispose();
        using var left = firstGoes ? two : one;
        left.Get(Role.Button, "Before").Node.Focus();
        left.Draw().Key(Key.F6).Draw();
        left.Focused.Should().Be(left.Get(Role.Region, "Notifications").Node);
        left.Key(Key.Tab).Draw().Key(Key.Tab).Draw();
        left.Focused.Should().Be(left.Get(Role.Button, "Close").Node);
        left.Key(Key.Enter).Advance(TimeSpan.FromSeconds(1)).Draw();
        toasts.List.Should().BeEmpty();
        left.Focused.Should().Be(left.Get(Role.Button, "Before").Node);
    });
}
