using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A stack of screens without a finger on it: what is built and kept, what a covered screen costs, and how a push and a way back run.</summary>
public class ScreenStackTests
{
    internal static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    /// <summary>A stack whose screens are named by strings, on a phone 400 wide, with what the tests look at on each.</summary>
    internal sealed class App : IDisposable
    {
        public readonly ScreenPath<string> Path;
        public ScreenStack<string> Stack = null!;
        public readonly Dictionary<string, Node> Pages = [];
        public readonly Dictionary<string, Signal<string>> Fields = [];
        public readonly List<string> Built = [], Dropped = [];
        public Node Host;
        public TestWindow Window = null!;
        public Point Finger;

        public App(params ReadOnlySpan<string> screens) => Path = new ScreenPath<string>(screens);

        public App(ScreenPath<string> path) => Path = path;

        public App Show(Func<Screen<string>, Node>? page = null, Action<ScreenStack<string>>? set = null, Func<Node, Node>? around = null)
        {
            Window = new TestWindow(() =>
            {
                Stack = new ScreenStack<string>(Path, screen =>
                {
                    Built.Add(screen.Value);
                    OnCleanup(() => Dropped.Add(screen.Value));
                    return Pages[screen.Value] = (page ?? Plain)(screen);
                })
                { Title = static s => s };
                set?.Invoke(Stack);
                Host = Stack.Host(Div().SizeFull());
                return around?.Invoke(Host) ?? Host;
            }, new Size(400, 800));
            return this;
        }

        public Node Plain(Screen<string> screen)
        {
            var text = Fields[screen.Value] = Signal("");
            return Div().SizeFull().FlexCol().Bg(Rgba.White).Children(
                Div().H(40).W(100).Label($"Next of {screen.Value}").Role(Role.Button).Focusable().OnClick(_ => Path.Push(screen.Value + "+")),
                TextField(text).H(40).W(200).Label($"Field of {screen.Value}"),
                Div().Flex1().OverflowYScroll().FlexCol().Child(Div().H(5000).FlexNone().Child(Text($"Text of {screen.Value}"))));
        }

        public Node Holder(string screen) => Pages[screen].Parent;

        public float X(string screen) => ShiftOf(Holder(screen));

        /// <summary>How far a screen is dimmed or let through: its own opacity.</summary>
        public float Opacity(string screen) => Holder(screen) is var n && System.Runtime.CompilerServices.Unsafe.IsNullRef(ref n.Store.EffectsOf(n.Id)) ? 1 : n.Store.EffectsOf(n.Id).Opacity;

        public int InTree => Window.Window.Root.Store.ChildrenOf(Host).Count();

        public App Settle()
        {
            Window.Advance(TimeSpan.FromSeconds(1));
            Stack.IsMoving.Should().BeFalse();
            return this;
        }

        public void Dispose() => Window.Dispose();
    }

    internal static float ShiftOf(Node n) => n.Store.EffectsRef(n.Id).Transform is { } t ? t.Matrix.M31 : 0;

    internal static void OnPhone(Action test) => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.IOS;
        test();
    });

    [Fact]
    public void It_builds_the_last_screen_of_its_path_first_and_the_others_when_one_goes_back_to_them() => OnPhone(() =>
    {
        using var a = new App("A", "B", "C").Show();
        a.Built.Should().Equal("C");
        a.InTree.Should().Be(1);
        a.Stack.Front.Value.Should().Be("C");
        a.Stack.Front.State.Should().Be(ScreenState.Shown);
        a.Path.Pop();
        a.Window.Draw();
        a.Built.Should().Equal("C", "B");
        a.Settle();
        a.Dropped.Should().Equal("C");
        a.Path.Set("A", "B", "D");
        a.Settle();
        a.Built.Should().Equal("C", "B", "D");
        a.Dropped.Should().Equal("C");
        a.Path.PopToRoot();
        a.Settle();
        a.Built.Should().Equal("C", "B", "D", "A");
        a.Dropped.Order().Should().Equal("B", "C", "D");
    });

    [Fact]
    public void It_goes_back_to_its_root_unless_a_screen_it_would_leave_says_no() => OnPhone(() =>
    {
        bool stays = true;
        using var a = new App(new ScreenPath<string>("A", "B", "C") { OnChange = (_, ref details) => { if (stays) { details.Cancel(); } } }).Show();
        var details = new ChangeDetails(ChangeReason.TriggerPress);
        a.Stack.GoToRoot(ref details).Should().BeFalse();
        details.IsCanceled.Should().BeTrue();
        stays = false;
        details = new ChangeDetails(ChangeReason.TriggerPress);
        a.Stack.GoToRoot(ref details).Should().BeTrue();
        a.Settle();
        a.Path.Screens.Should().Equal("A");
        details = new ChangeDetails(ChangeReason.TriggerPress);
        a.Stack.GoToRoot(ref details).Should().BeFalse("it is there");
    });

    [Fact]
    public void A_push_slides_in_from_the_end_as_UIKit_does_and_is_a_transform_alone() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        a.Window.Draw();
        a.Path.Push("B");
        a.Window.Draw();
        a.X("B").Should().Be(400);
        a.X("A").Should().Be(0);
        a.Stack.Arriving!.Value.Should().Be("B");
        a.Stack.Leaving!.Value.Should().Be("A");
        a.Stack.Front.State.Should().Be(ScreenState.Arriving);
        a.Stack.Behind!.State.Should().Be(ScreenState.Leaving);

        using var profile = a.Window.Window.StartFrameProfile(200);
        float last = 400;
        for (int i = 0; i < 12; i++)
        {
            a.Window.Advance(Ms(16));
            a.X("B").Should().BeLessThan(last);
            last = a.X("B");
            a.X("A").Should().BeApproximately(-0.3f * (400 - last), 0.01f);
            a.Stack.Cover.Should().BeApproximately(1 - (last / 400), 0.001f);
        }

        for (int i = 0; i < profile.Count; i++)
        {
            (profile[i].LayoutPasses, profile[i].PaintPasses).Should().Be((0, 0), $"frame {i} only moves layers ({profile[i].Reasons})");
        }

        a.Settle();
        a.X("B").Should().Be(0);
        a.InTree.Should().Be(1);
        a.Stack.Behind.Should().BeNull();
        a.Stack.Cover.Should().Be(1);
        a.Stack.Front.State.Should().Be(ScreenState.Shown);
    });

    [Fact]
    public void A_push_takes_as_long_as_UIKits() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        a.Path.Push("B");
        a.Window.Draw();
        int ms = 0;
        while (a.Stack.IsMoving && ms < 2000)
        {
            a.Window.Advance(Ms(8));
            ms += 8;
            if (ms == 96)
            {
                a.Stack.Cover.Should().BeApproximately(0.64f, 0.05f, "UIKit's is 64% of the way in after 96 ms");
            }
        }

        ms.Should().BeInRange(380, 560);
    });

    [Fact]
    public void A_covered_screen_keeps_its_state_its_scroll_and_its_text() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        var view = a.Pages["A"].Store.ChildrenOf(a.Pages["A"]).Last();
        view.ScrollOffset = new Point(0, 700);
        a.Window.Click(a.Window.Get(Role.TextField, "Field of A")).Type("kept");
        view.ScrollOffset.Y.Should().Be(700);
        var page = a.Pages["A"];
        a.Path.Push("B");
        a.Settle();
        a.Window.Query(Role.TextField, "Field of A").Should().BeNull();
        a.Window.Query(Role.TextField, "Field of B").Should().NotBeNull();
        a.Holder("A").Parent.IsAlive.Should().BeFalse("it is out of the tree");
        a.Path.Pop();
        a.Settle();
        a.Pages["A"].Should().Be(page);
        view.ScrollOffset.Y.Should().Be(700);
        a.Fields["A"].Value.Should().Be("kept");
        a.Built.Should().Equal("A", "B");
    });

    [Fact]
    public void A_covered_screen_costs_nothing_until_it_is_seen_again() => OnPhone(() =>
    {
        var width = Signal(50f);
        using var a = new App("A").Show(s => Div().SizeFull().Child(Div().W(() => width.Value).H(20).Bg(Rgba.Black)));
        a.Path.Push("B");
        a.Settle();
        a.Path.Push("C");
        a.Settle();
        a.Window.Draw();
        var box = a.Pages["A"].Store.ChildrenOf(a.Pages["A"]).First();
        using var profile = a.Window.Window.StartFrameProfile(20);
        a.Window.Window.IsDirty.Should().BeFalse();
        box.W(80);
        a.Window.Window.IsDirty.Should().BeFalse("a covered screen's changes ask for no frame");
        a.Path.PopToRoot();
        a.Settle();
        box.Store.Tree.Box(box.Id).Width.Should().Be(80);
    });

    [Fact]
    public void A_way_back_during_a_push_turns_it_round_where_it_is() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(100));
        float at = a.X("B");
        at.Should().BeInRange(50, 350);
        a.Path.Pop();
        a.Window.Draw();
        a.X("B").Should().BeApproximately(at, 40, "it goes on from there, slowing first");
        a.Stack.Arriving!.Value.Should().Be("A");
        a.Stack.Front.State.Should().Be(ScreenState.Leaving);
        a.Settle();
        a.Stack.Front.Value.Should().Be("A");
        a.X("A").Should().Be(0);
        a.Dropped.Should().Equal("B");
        a.InTree.Should().Be(1);
    });

    [Fact]
    public void Two_quick_pushes_end_the_first_at_once() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(50));
        a.Path.Push("C");
        a.Window.Draw();
        a.Stack.Front.Value.Should().Be("C");
        a.Stack.Behind!.Value.Should().Be("B");
        a.X("C").Should().Be(400);
        a.X("B").Should().Be(0);
        a.Settle();
        a.Path.Push("D");
        a.Path.Push("E");
        a.Path.Pop();
        a.Stack.IsMoving.Should().BeFalse("E hadn't come in at all, so there is nothing to take out");
        a.Stack.Front.Value.Should().Be("D");
        a.Dropped.Should().Contain("E");
        a.Path.Push("F");
        a.Settle();
        a.Stack.Front.Value.Should().Be("F");
        a.InTree.Should().Be(1);
        a.Path.Screens.Should().Equal("A", "B", "C", "D", "F");
        a.Path.PopToRoot();
        a.Settle();
        a.Dropped.Order().Should().Equal("B", "C", "D", "E", "F");
    });

    [Fact]
    public void Equal_screens_are_each_their_own() => OnPhone(() =>
    {
        using var a = new App("A", "B").Show();
        a.Path.Push("A");
        a.Settle();
        a.Path.Push("B");
        a.Settle();
        a.Built.Should().Equal("B", "A", "B");
        a.Path.Pop();
        a.Settle();
        a.Stack.Front.Index.Should().Be(2);
        a.Path.PopTo(1);
        a.Settle();
        a.Built.Should().Equal("B", "A", "B");
        a.Stack.Front.Index.Should().Be(1);
    });

    [Fact]
    public void A_path_put_in_place_of_another_keeps_the_screens_both_have() => OnPhone(() =>
    {
        using var a = new App("A", "B").Show();
        var page = a.Pages["B"];
        a.Path.Set("A", "X", "B");
        a.Window.Draw();
        a.Stack.IsMoving.Should().BeFalse("the person sees the same screen");
        a.Pages["B"].Should().Be(page);
        a.Stack.Front.Index.Should().Be(2);
        a.Path.Set("Z");
        a.Window.Draw();
        a.Stack.Front.Value.Should().Be("Z", "a screen that wasn't there comes in");
        a.Settle();
        a.Dropped.Should().Equal("B");
    });

    [Fact]
    public void A_screen_can_refuse_to_be_left_and_is_not_asked_when_it_is_covered() => OnPhone(() =>
    {
        var asked = new List<string>();
        bool refuse = true;
        using var a = new App("A");
        a.Show(s =>
        {
            Screen.Current.Should().BeSameAs(s);
            s.OnLeaving = (Screen screen, ref ChangeDetails details) =>
            {
                asked.Add(((Screen<string>)screen).Value);
                if (refuse && s.Value == "B")
                {
                    details.Cancel();
                }
            };
            return a.Plain(s);
        });
        a.Path.Push("B");
        a.Settle();
        a.Path.Push("C");
        a.Settle();
        asked.Should().BeEmpty();
        a.Path.PopToRoot().Should().BeFalse();
        asked.Should().Equal("C", "B");
        a.Stack.Front.Value.Should().Be("C");
        a.Path.Pop().Should().BeTrue();
        a.Settle();
        a.Path.Pop().Should().BeFalse();
        a.Stack.IsMoving.Should().BeFalse();
        refuse = false;
        a.Path.Pop().Should().BeTrue();
        a.Settle();
        a.Stack.Front.Value.Should().Be("A");
    });

    [Fact]
    public void With_less_motion_it_fades() => OnPhone(() =>
    {
        Preferences.ReduceMotion = true;
        try
        {
            using var a = new App("A").Show();
            a.Path.Push("B");
            a.Window.Draw().Advance(Ms(250));
            (a.X("A"), a.X("B")).Should().Be((0, 0));
            a.Opacity("B").Should().BeApproximately(0.5f, 0.05f);
            a.Opacity("A").Should().BeApproximately(0.5f, 0.05f);
            a.Settle();
            a.Opacity("B").Should().Be(1);
            a.Path.Pop();
            a.Window.Draw().Advance(Ms(250));
            a.Opacity("A").Should().BeApproximately(0.5f, 0.05f);
            a.Settle();
            a.Opacity("A").Should().Be(1);
        }
        finally
        {
            Preferences.ReduceMotion = false;
        }
    });

    [Fact]
    public void On_a_desktop_it_fades_quickly_and_the_app_can_say_otherwise() => TestWindow.Run(() =>
    {
        PlatformConventions.Current = PlatformConventions.Windows;
        using var a = new App("A").Show();
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(75));
        a.X("B").Should().Be(0);
        a.Opacity("B").Should().BeInRange(0.2f, 0.8f);
        a.Window.Advance(Ms(100));
        a.Stack.IsMoving.Should().BeFalse();
        a.Stack.Motion = ScreenMotion.None;
        a.Path.Push("C");
        a.Window.Draw();
        a.Stack.IsMoving.Should().BeFalse();
        a.Stack.Motion = ScreenMotion.Slide;
        a.Path.Push("D");
        a.Window.Draw();
        a.X("D").Should().Be(400);
    });

    [Fact]
    public void From_right_to_left_it_is_mirrored() => OnPhone(() =>
    {
        TestWindow? window = null;
        var path = new ScreenPath<string>("A");
        var pages = new Dictionary<string, Node>();
        using var w = window = new TestWindow(() => Provide(ReadingDirection, TextDirection.RightToLeft, () =>
            new ScreenStack<string>(path, s => pages[s.Value] = Div().SizeFull()).Host(Div().SizeFull())), new Size(400, 800));
        path.Push("B");
        w.Draw().Advance(Ms(60));
        float x = ShiftOf(pages["B"].Parent);
        x.Should().BeInRange(-390, -20);
        ShiftOf(pages["A"].Parent).Should().BeApproximately(0.3f * (400 + x), 0.01f);
    });

    [Fact]
    public void Everything_goes_with_the_stack() => OnPhone(() =>
    {
        var shown = Signal(true);
        var path = new ScreenPath<string>("A", "B");
        ScreenStack<string>? stack = null;
        var dropped = new List<string>();
        using var w = new TestWindow(() => Div().SizeFull().Show(() => shown.Value, () =>
            (stack = new ScreenStack<string>(path, s =>
            {
                OnCleanup(() => dropped.Add(s.Value));
                return Div().SizeFull().Child(Text(s.Value));
            })).Host(Div().SizeFull())), new Size(400, 800));
        w.Draw();
        int nodes = UiStoreOf(w).LiveCounts.Nodes;
        path.Push("C");
        w.Draw().Advance(TimeSpan.FromSeconds(1));
        path.Push("D");
        w.Draw().Advance(Ms(50));
        shown.Value = false;
        w.Draw();
        dropped.Order().Should().Equal("B", "C", "D");
        UiStoreOf(w).LiveCounts.Nodes.Should().BeLessThan(nodes);
        path.Pop().Should().BeTrue("the path outlives its stack");
        shown.Value = true;
        w.Draw();
        stack!.Front.Value.Should().Be("C");
        w.Draw();
        UiStoreOf(w).LiveCounts.Nodes.Should().Be(nodes);
    });

    static UiStore UiStoreOf(TestWindow w) => w.Window.Root.Store;

    [Fact]
    public void Another_node_cannot_show_the_same_stack() => OnPhone(() =>
        FluentActions.Invoking(() => new TestWindow(() =>
        {
            var stack = new ScreenStack<string>(new ScreenPath<string>("A"), static _ => Div());
            return Div().Children(stack.Host(Div()), stack.Host(Div()));
        })).Should().Throw<InvalidOperationException>().WithMessage("Iodine: *"));

    [Fact]
    public void While_it_moves_it_is_as_round_as_the_corners_of_the_window_it_is_in() => OnPhone(() =>
    {
        using var a = new App("A").Show();
        a.Window.SetInsets(new WindowInsets(default, 0) { CornerRadius = 62 });
        a.Path.Push("B");
        a.Window.Draw();
        a.Holder("B").Style.CornerRadii.Should().Be(Corners.All(62));
        a.Holder("A").Style.CornerRadii.Should().Be(default(Corners));
        a.Settle();
        a.Holder("B").Style.CornerRadii.Should().Be(default(Corners), "at rest nothing is cut from it");
        a.Stack.Motion = ScreenMotion.Slide with { Corner = 10 };
        a.Path.Push("C");
        a.Window.Draw();
        a.Holder("C").Style.CornerRadii.Should().Be(Corners.All(10));

        using var below = new App("A").Show(around: host => Div().SizeFull().FlexCol().Children(Div().H(44).FlexNone(), host.H(0).Flex1()));
        below.Window.SetInsets(new WindowInsets(default, 0) { CornerRadius = 62 });
        below.Path.Push("B");
        below.Window.Draw();
        below.Holder("B").Style.CornerRadii.Should().Be(new Corners(0, 0, 62, 62), "it reaches the lower corners alone");
    });

    [Theory, InlineData(PopupModal.None), InlineData(PopupModal.Modal)]
    public void A_popup_that_a_screen_left_open_is_not_over_the_next_one(PopupModal modality) => OnPhone(() =>
    {
        var open = Signal(true);
        using var a = new App("A").Show(s => s.Value != "A" ? Div().SizeFull() : Div().SizeFull().Child(
            new Popup(open) { Anchored = false, Modality = modality } is var popup ? popup.Portal(() => popup.Surface(Div().Fixed().Top(200).Left(0).H(300).W(400).Label("Menu"), Role.Dialog)) : default));
        a.Window.Draw();
        a.Window.Get(Role.Dialog, "Menu");
        a.Path.Push("B");
        a.Settle();
        a.Window.Query(Role.Dialog, "Menu").Should().BeNull();
        a.Window.Get(Role.Group, "B");
        a.Window.Key(Key.Escape);
        a.Path.Current.Should().Be("A", "nothing of A's is in the way of going back from B");
        a.Settle();
        a.Window.Get(Role.Dialog, "Menu");
    });

    [Fact]
    public void A_push_taken_back_before_a_frame_leaves_the_stack_still()
    {
        OnPhone(Test);
        TestWindow.Run(() =>
        {
            PlatformConventions.Current = PlatformConventions.Windows;
            Test();
        });

        static void Test()
        {
            using var a = new App("A").Show();
            a.Window.Draw();
            a.Path.Push("B");
            a.Path.Pop();
            a.Stack.IsMoving.Should().BeFalse();
            a.InTree.Should().Be(1);
            a.Dropped.Should().Equal("B");
        }
    }

    [Fact]
    public void A_stack_that_goes_in_mid_motion_takes_a_replaced_screen_with_it() => OnPhone(() =>
    {
        var shown = Signal(true);
        using var a = new App("Login");
        a.Window = new TestWindow(() => Div().SizeFull().Show(() => shown.Value, () =>
        {
            a.Stack = new ScreenStack<string>(a.Path, s =>
            {
                OnCleanup(() => a.Dropped.Add(s.Value));
                return a.Pages[s.Value] = Div().SizeFull();
            });
            return a.Stack.Host(Div().SizeFull());
        }), new Size(400, 800));
        a.Window.Draw();
        var login = a.Holder("Login");
        a.Path.Set("Home");
        a.Window.Draw().Advance(Ms(50));
        a.Stack.IsMoving.Should().BeTrue();
        shown.Value = false;
        a.Window.Draw();
        a.Dropped.Order().Should().Equal("Home", "Login");
        login.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void A_screen_that_cannot_be_built_leaves_the_stack_working() => OnPhone(() =>
    {
        bool fails = true;
        using var a = new App("A", "B").Show(s => s.Value == "X" && fails ? throw new InvalidOperationException("no X") : Div().SizeFull());
        a.Window.Draw();
        FluentActions.Invoking(() => a.Path.Set("A", "X")).Should().Throw<InvalidOperationException>().WithMessage("no X");
        a.Window.Draw();
        (a.Stack.Front.Value, a.Stack.IsMoving).Should().Be(("B", false), "the person goes on seeing what there was");
        a.Path.Pop();
        a.Settle();
        a.Stack.Front.Value.Should().Be("A");
        a.Built.Count(static s => s == "X").Should().Be(1, "it isn't built to be left");
        a.Dropped.Order().Should().Equal("B", "X");
        FluentActions.Invoking(() => a.Path.Push("X")).Should().Throw<InvalidOperationException>();
        fails = false;
        a.Path.Push("C");
        a.Settle();
        a.Stack.Front.Value.Should().Be("C");
        a.Path.Pop();
        a.Settle();
        a.Stack.Front.Value.Should().Be("X", "it is tried again when it is wanted again");
        a.InTree.Should().Be(1);
    });

    [Fact]
    public void Screens_that_leave_the_path_as_another_fails_are_let_go_of() => OnPhone(() =>
    {
        using var a = new App("A").Show(s => s.Value == "X" ? throw new InvalidOperationException("no X") : Div().SizeFull());
        a.Path.Push("B");
        a.Settle();
        a.Path.Push("C");
        a.Settle();
        FluentActions.Invoking(() => a.Path.Set("A", "X")).Should().Throw<InvalidOperationException>();
        a.Dropped.Should().Contain("B").And.NotContain("C", "it is what the person sees");
        a.Path.Pop();
        a.Settle();
        a.Dropped.Should().Contain("C");
    });

    [Theory, InlineData(true), InlineData(false)]
    public void A_press_on_the_screen_that_leaves_goes_no_further_and_on_the_other_is_its_own(bool slides) => OnPhone(() =>
    {
        if (!slides)
        {
            PlatformConventions.Current = PlatformConventions.Windows;
        }

        var clicked = new List<string>();
        using var a = new App("A", "B").Show(s => Div().SizeFull().Focusable().OnClick(_ => clicked.Add(s.Value)));
        a.Window.Draw();
        a.Path.Pop();
        a.Window.Draw().Advance(Ms(slides ? 100 : 50));
        a.Stack.IsMoving.Should().BeTrue();
        var focused = a.Window.Focused;
        var pointer = slides ? PointerKind.Touch : PointerKind.Mouse;
        Press(new(390, 400));
        clicked.Should().BeEmpty("what is under a screen that goes isn't what the person pressed");
        a.Window.Focused.Should().Be(focused);
        if (slides)
        {
            a.X("B").Should().BeGreaterThan(20);
            Press(new(5, 400));
            clicked.Should().Equal("A");
        }

        a.Settle();
        Press(new(390, 400));
        clicked.Last().Should().Be("A");

        void Press(Point at)
        {
            a.Window.Window.Dispatch(new MouseDownEvent(at, MouseButton.Left, Pointer: pointer));
            a.Window.Window.Dispatch(new MouseUpEvent(at, MouseButton.Left, Pointer: pointer));
        }
    });

    [Theory, InlineData(PopupModal.None), InlineData(PopupModal.Modal)]
    public void A_popup_is_over_the_screen_it_is_on_and_under_the_one_that_covers_it(PopupModal modality) => OnPhone(() =>
    {
        var open = Signal(true);
        int clicks = 0;
        using var a = new App("A").Show(s => s.Value != "A" ? Div().SizeFull().Bg(Rgba.White).OnClick(_ => clicks++) : Div().SizeFull().Child(
            new Popup(open) { Anchored = false, Modality = modality } is var popup ? popup.Portal(() => popup.Surface(Div().Fixed().Top(200).Left(0).H(300).W(400).Bg(Rgba.Black), Role.Dialog)) : default));
        a.Window.Draw();
        a.Path.Push("B");
        a.Window.Draw().Advance(Ms(150));
        a.Stack.IsMoving.Should().BeTrue();
        float at = a.X("B");
        at.Should().BeInRange(20, 380);
        a.Window.Window.Dispatch(new MouseDownEvent(new(395, 300), MouseButton.Left, Pointer: PointerKind.Touch));
        a.Window.Window.Dispatch(new MouseUpEvent(new(395, 300), MouseButton.Left, Pointer: PointerKind.Touch));
        clicks.Should().Be(1, "B is over all of A");
        var (menu, front) = DrawnIn(a);
        menu.Should().BeInRange(0, front, "it is drawn before the screen that covers it");
        a.Settle();
        open.Value = true;
        a.Path.Pop();
        a.Window.Draw().Advance(Ms(100));
        (menu, front) = DrawnIn(a);
        menu.Should().BeInRange(0, front, "and as that one uncovers it");
    });

    /// <summary>When a moving stack draws the black popup of the screen behind, and when the white screen in front.</summary>
    static (int Popup, int Front) DrawnIn(App a)
    {
        var scene = a.Window.Window.Scene;
        int popup = -1, front = -1;
        for (int i = 0; i < scene.QuadCount; i++)
        {
            ref readonly var q = ref scene.Quad(i);
            popup = popup < 0 && q.Background == Rgba.Black && q.Bounds.Size.Height > 200 ? i : popup;
            front = q.Background == Rgba.White ? i : front;
        }

        return (popup, front);
    }
}
