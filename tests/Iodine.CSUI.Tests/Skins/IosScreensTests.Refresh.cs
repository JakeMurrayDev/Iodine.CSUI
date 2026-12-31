using Iodine.CSUI;
using Iodine.CSUI.Skins.iOS;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.Tests.ScreenStackTests;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public partial class IosScreensTests
{
    sealed class Loading : IDisposable
    {
        public readonly TestWindow Window;
        public readonly List<TaskCompletionSource> Loads = [];
        public Node Content;
        readonly bool _list;

        public Loading(bool list = false)
        {
            _list = list;
            Window = Settle(Stack(new("Mail"), _ => Ios.Page(new() { Large = true, Refresh = Load }, () => Content = list ? VirtualRows() : Tall("Mail"))));
        }

        Task Load()
        {
            Loads.Add(new());
            return Loads[^1].Task;
        }

        static Node VirtualRows()
        {
            var items = Enumerable.Range(0, 60).ToArray();
            var rows = new Iodine.Headless.CSUI.ListBox<int>(new ListCollection<int, int>(() => items, static i => i, static i => $"Row {i}"));
            return Ios.List(IosListStyle.Plain, rows, () => items, static i => i, 52, static row => Ios.Row(Text(() => $"Row {row.Item}"), IosAccessory.None));
        }

        /// <summary>Where the page's large title is, which goes with everything below it.</summary>
        public float Title => Window.Get(Role.Heading, "Mail").Node.WindowBounds().Box.Y - (_list ? 0 : Content.Parent.ScrollState().Past.Y);

        public AccessNode? Spinner => Window.Query(Role.ProgressBar);

        public void Dispose() => Window.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_pulled_far_enough_loads_again_and_stands_under_its_spinner(bool list) => OnPhone(() =>
    {
        var felt = new List<Haptic>();
        Haptics.t_heard = (haptic, _) => felt.Add(haptic);
        using var p = new Loading(list);
        float top = p.Title;
        float First() => list ? p.Window.Get(Role.Option, "Row 0").Bounds.Y : p.Content.WindowBounds().Box.Y;
        float first = First();
        p.Spinner.Should().BeNull();
        Finger(p.Window, new(200, 400), 0, 120, lifts: false, rests: true);
        p.Spinner.Should().NotBeNull("it comes out as the page is pulled");
        float pulled = p.Title - top;
        pulled.Should().BeInRange(50, 80);
        (p.Loads.Count, felt.Count).Should().Be((0, 0), "not far enough yet");
        p.Window.TouchUp(1);
        Settle(p.Window);
        (p.Title, p.Loads.Count, p.Spinner is null).Should().Be((top, 0, true));

        Finger(p.Window, new(200, 400), 0, 290, lifts: false, rests: true);
        (p.Loads.Count, felt.Count).Should().Be((1, 1), "it begins under the finger");
        (p.Title - top).Should().BeInRange(110, 160, "and nothing jumps as it does");
        p.Window.TouchUp(1);
        Settle(p.Window);
        (p.Title - top, First() - first).Should().Be((60, 60), "it rests under the spinner");
        var spinner = p.Spinner!.Bounds;
        (spinner.Y + spinner.Height / 2).Should().BeApproximately(146, 0.1f);

        p.Loads[0].SetResult();
        p.Window.Advance(TimeSpan.FromMilliseconds(16)).Draw();
        (p.Title - top).Should().BeInRange(30, 60, "it goes back with a spring");
        Settle(p.Window);
        (p.Title, p.Spinner is null, p.Loads.Count, felt.Count).Should().Be((top, true, 1, 1));
    });

    [Fact]
    public void A_fling_that_goes_past_the_top_loads_nothing_and_a_pull_loads_once() => OnPhone(() =>
    {
        using var p = new Loading();
        float top = p.Title;
        Finger(p.Window, new(200, 700), 0, -500, rests: true);
        Settle(p.Window);
        Finger(p.Window, new(200, 200), 0, 500, steps: 3);
        Settle(p.Window, 3000);
        (p.Title, p.Loads.Count).Should().Be((top, 0));

        Finger(p.Window, new(200, 300), 0, 290, lifts: false, rests: true);
        p.Loads[0].SetResult();
        Settle(p.Window, 400);
        p.Window.TouchMove(1, new Point(200, 700)).Draw();
        Settle(p.Window, 100);
        p.Loads.Should().ContainSingle("the finger has to let go before it can pull again");
        p.Window.TouchUp(1);
        Settle(p.Window);
        Finger(p.Window, new(200, 300), 0, 290);
        p.Loads.Should().HaveCount(2);
    });

    [Fact]
    public void VoiceOver_and_a_keyboard_load_a_page_again() => OnPhone(() =>
    {
        using var p = new Loading();
        float top = p.Title;
        p.Window.Do(p.Window.Get(Role.Heading, "Mail"), IosStrings.Refresh);
        Settle(p.Window);
        (p.Loads.Count, p.Title - top).Should().Be((1, 60));
        p.Window.Key(Key.R, ModifierKeys.Primary);
        p.Loads.Should().ContainSingle("it goes on already");
        p.Loads[0].SetResult();
        Settle(p.Window);
        p.Title.Should().Be(top);
        p.Content.Parent.Focus();
        p.Window.Key(Key.R, ModifierKeys.Primary);
        Settle(p.Window);
        (p.Loads.Count, p.Title - top).Should().Be((2, 60));
    });

    [Fact]
    public void Work_that_fails_ends_the_refresh_all_the_same() => OnPhone(() =>
    {
        var errors = new List<Exception>();
        using var w = Stack(new("Mail"), _ => Div().SizeFull().ErrorBoundary(static () => Ios.Page(new() { Large = true, Refresh = static () => Task.FromException(new InvalidOperationException("no net")) }, static () => Tall("Mail")),
            (error, _) =>
            {
                errors.Add(error);
                return Div();
            }));
        Settle(w);
        w.Do(w.Get(Role.Heading, "Mail"), IosStrings.Refresh);
        Settle(w);
        errors.Should().ContainSingle();
    });

    [Theory]
    [InlineData(402, 874)]
    [InlineData(834, 1210)]
    public void A_page_shorter_than_its_window_can_be_pulled_too(float width, float height) => OnPhone(() =>
    {
        int loads = 0;
        using var w = new TestWindow(() => Ios.Root(Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Ios.Tabs(new(Signal(0),
        [
            new(static () => "Mail", s_dot, () => Ios.NavigationStack(new ScreenStack<string>(new("Mail"), s => Ios.Page(new()
            {
                Large = true,
                Refresh = () => { loads++; return Task.CompletedTask; },
            }, static () => Div().H(100).FlexNone())) { Title = static s => s })),
        ])))), new(width, height), 3).SetInsets(new(new Edges(32, 0, 20, 0), 0));
        Settle(w);
        Finger(w, new(200, height * 0.4f), 0, 330);
        Settle(w);
        loads.Should().Be(1);
    });

    [Fact]
    public void A_page_another_one_covers_ends_its_refresh_unseen() => OnPhone(() =>
    {
        var path = new ScreenPath<string>("Mail");
        var load = new TaskCompletionSource();
        using var w = Settle(Stack(path, s => Ios.Page(new() { Large = true, Refresh = s == "Mail" ? () => load.Task : null }, () => Tall(s))));
        float top = w.Get(Role.Heading, "Mail").Bounds.Y;
        w.Do(w.Get(Role.Heading, "Mail"), IosStrings.Refresh);
        Settle(w);
        path.Push("Letter");
        Settle(w);
        FramesAtRest(w).Should().BeLessThan(3, "nothing that shows moves");
        load.SetResult();
        Settle(w);
        path.Pop();
        Settle(w);
        w.Query(Role.ProgressBar).Should().BeNull();
        w.Get(Role.Heading, "Mail").Bounds.Y.Should().Be(top);
        FramesAtRest(w).Should().BeLessThan(3);
    });

    [Fact]
    public void A_page_that_leaves_as_it_refreshes_lets_go_of_it() => OnPhone(() =>
    {
        var path = new ScreenPath<string>("Boxes", "Mail");
        var load = new TaskCompletionSource();
        using var w = Settle(Stack(path, s => Ios.Page(new() { Large = true, Refresh = () => load.Task }, () => Tall(s))));
        w.Do(w.Get(Role.Heading, "Mail"), IosStrings.Refresh);
        Settle(w);
        path.Pop();
        Settle(w);
        load.SetResult();
        Settle(w);
        FramesAtRest(w).Should().BeLessThan(3);
    });

    [Fact]
    public void A_list_that_loaded_a_row_at_its_top_ends_with_that_row_under_the_title() => OnPhone(() =>
    {
        var load = new TaskCompletionSource();
        var rows = Signal<IReadOnlyList<string>>([.. Enumerable.Range(0, 30).Select(static i => "Row " + i)]);
        using var w = Settle(Stack(new("Mail"), _ => Ios.Page(new() { Large = true, Refresh = () => load.Task },
            () => Ios.List(IosListStyle.Plain, () => Ios.Section(() => rows.Value, static r => Ios.Row(r))))));
        float top = w.Get(Role.ListItem, "Row 0").Bounds.Y;
        Finger(w, new(200, 400), 0, 290, rests: true);
        Settle(w);
        rows.Value = ["New", .. rows.Peek()];
        load.SetResult();
        Settle(w);
        w.Get(Role.ListItem, "New").Bounds.Y.Should().Be(top);
    });

    static int FramesAtRest(TestWindow w)
    {
        int before = w.Host.FramesRequested;
        Settle(w);
        return w.Host.FramesRequested - before;
    }
}
