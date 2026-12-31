using System.Globalization;
using System.Text.RegularExpressions;

using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>Assistive technology is told where nodes are drawn, once what moves them rests.</summary>
public class AccessPlacesTests
{
    static readonly Size Window = new(700, 700);

    static bool Near(Bounds a, Bounds b) =>
        MathF.Abs(a.X - b.X) < 0.05f && MathF.Abs(a.Y - b.Y) < 0.05f && MathF.Abs(a.Width - b.Width) < 0.05f && MathF.Abs(a.Height - b.Height) < 0.05f;

    /// <summary>Every node of the tree is where the framework draws it, and the tree kept is the one a walk of every node finds.</summary>
    static void AllAsDrawn(TestWindow w, string when)
    {
        foreach (var n in w.Tree.All)
        {
            Near(n.Bounds, n.Node.WindowBounds().Box).Should().BeTrue($"{when}, {n} is drawn at {n.Node.WindowBounds().Box}, not {n.Bounds}");
        }

        w.Window.AccessMissed().Should().BeEmpty(when);
    }

    /// <summary>Lets what moved rest for as long as it takes to be told of.</summary>
    static void Rest(TestWindow w) => w.Advance(TimeSpan.FromMilliseconds(270));

    static string Update(TestWindow w) => w.Window.AccessKitUpdate(full: false);

    static int Pushed(string update) => Regex.Count(update, @"\(#\d+, Node \{");

    /// <summary>The bounds the update gives the node with a label, or null if it isn't in it.</summary>
    static Bounds? Sent(string update, string label)
    {
        var m = Regex.Match(update, $"label: \"{label}\"[^{{]*bounds: Rect {{ x0: ([-\\d.e]+), y0: ([-\\d.e]+), x1: ([-\\d.e]+), y1: ([-\\d.e]+) }}");
        float At(int i) => float.Parse(m.Groups[i].ValueSpan, CultureInfo.InvariantCulture);
        return m.Success ? new Bounds(At(1), At(2), At(3) - At(1), At(4) - At(2)) : null;
    }

    internal static void NeedsAccessKit()
    {
        if (!AccessKit.Available)
        {
            throw Xunit.Sdk.SkipException.ForSkip("AccessKit's native library isn't shipped for this platform yet");
        }
    }

    [Fact]
    public void Moved_scaled_and_turned_nodes_are_where_they_are_drawn() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().SizeFull().Relative().Children(
            Div().Absolute().Left(100).Top(100).W(100).H(40).Label("Moved").Transform(Transform.Translate(30, -20)),
            Div().Absolute().Left(100).Top(200).W(100).H(40).Label("Scaled").Transform(Transform.Scale(2)),
            Div().Absolute().Left(100).Top(300).W(100).H(40).Label("Turned").Transform(Transform.Rotate(90)),
            Div().Absolute().Left(300).Top(300).W(100).H(100).Transform(Transform.Scale(2).About(0, 0)).Child(
                Div().W(20).H(10).Label("Nested").Transform(Transform.Translate(5, 0)))), Window);

        Bounds At(string label) => w.Get(Role.Group, label).Bounds;
        At("Moved").Should().Be(new Bounds(130, 80, 100, 40));
        At("Scaled").Should().Be(new Bounds(50, 180, 200, 80));
        Near(At("Turned"), new Bounds(130, 270, 40, 100)).Should().BeTrue();
        At("Nested").Should().Be(new Bounds(310, 300, 40, 20));
        AllAsDrawn(w, "at first");
    });

    [Fact]
    public void What_is_drawn_over_the_window_is_out_of_the_transforms_around_it() => TestWindow.Run(() =>
    {
        var moved = Signal(80f);
        using var w = new TestWindow(() => Div().SizeFull().Child(
            Div().Label("Moves").Transform(() => Transform.Translate(moved.Value, 0)).Children(
                Div().Size(100).Label("Within"),
                Div().Size(100).Label("Over").Overlay(),
                Div().Size(100).Label("Over and moved").Overlay().Transform(Transform.Translate(5, 0)))), Window, 2);
        foreach (float x in (float[])[80, 20])
        {
            moved.Value = x;
            AllAsDrawn(w, $"moved by {x}");
            w.Get(Role.Group, "Within").Bounds.X.Should().Be(x);
            w.Get(Role.Group, "Over").Bounds.X.Should().Be(0);
            w.Get(Role.Group, "Over and moved").Bounds.X.Should().Be(5);
        }
    });

    [Fact]
    public void A_node_scaled_to_nothing_and_back_in_a_view_that_scrolls() => TestWindow.Run(() =>
    {
        var size = Signal(1f);
        Node view = default;
        using var w = new TestWindow(() => view = Div().SizeFull().OverflowYScroll().FlexCol().Children(
            Div().Size(100).FlexNone().Label("First").Transform(() => Transform.Scale(size.Value)).Child(Div().Size(10).Label("In it")), Div().H(2000).FlexNone()), Window, 2);
        AllAsDrawn(w, "at first");
        w.Wheel(view, 40);
        AllAsDrawn(w, "scrolled");
        size.Value = 0;
        w.Get(Role.Group, "In it").Bounds.Should().Be(new Bounds(50, 10, 0, 0));
        size.Value = 1;
        AllAsDrawn(w, "back");
        w.Get(Role.Group, "In it").Bounds.Should().Be(new Bounds(0, -40, 10, 10));
    });

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(40);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Every_node_is_told_where_it_is_drawn_through_scrolls_clips_layouts_and_transforms(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var nodes = new List<Node>();

        Transform RandomTransform() => (rng.Next(5) switch
        {
            0 => Transform.Scale(0.4f + rng.NextSingle() * 1.4f),
            1 => Transform.Rotate(rng.Next(360)),
            2 => Transform.Scale(rng.Next(2) == 0 ? -1 : 1, 0.5f + rng.NextSingle()),
            3 => Transform.Skew(rng.Next(-30, 30), rng.Next(-20, 20)),
            _ => Transform.Translate(rng.Next(-40, 40), rng.Next(-40, 40)),
        }).About(rng.Next(3) * 0.5f, rng.Next(3) * 0.5f);

        Node Make(int depth)
        {
            var n = Div().FlexNone().W(rng.Next(40, 220)).H(rng.Next(30, 180)).P(rng.Next(8)).Border(rng.Next(3));
            switch (rng.Next(9))
            {
                case 0: n.Absolute().Left(rng.Next(120)).Top(rng.Next(120)); break;
                case 1: n.Fixed().Left(rng.Next(400)).Top(rng.Next(400)); break;
                case 2: n.Sticky(top: rng.Next(10)); break;
                case 3: n.Sticky(left: rng.Next(10), bottom: 0); break;
                case 4: n.Absolute().Left(rng.Next(700)).Top(rng.Next(700)).Overlay(rng.Next(3), snapToWindow: rng.Next(2) == 0); break;
            }

            if (rng.Next(3) == 0)
            {
                n.Transform(RandomTransform());
            }

            if (rng.Next(3) == 0)
            {
                n.OverflowScroll().Child(Div().FlexNone().W(300).H(40));
            }

            if (rng.Next(3) != 0)
            {
                n.Label("Node " + nodes.Count);
            }

            nodes.Add(n);
            for (int i = rng.Next(4); depth > 0 && i > 0; i--)
            {
                n.Child(Make(depth - 1));
            }

            return n;
        }

        var direction = seed % 2 == 0 ? TextDirection.LeftToRight : TextDirection.RightToLeft;
        using var w = new TestWindow(() => Provide(ReadingDirection, direction, () =>
            Div().SizeFull().FlexRow().FlexWrap().Children(Make(4), Make(4), Make(4))), Window);
        AllAsDrawn(w, "at first");
        for (int round = 0; round < 12; round++)
        {
            var n = nodes[rng.Next(nodes.Count)];
            string did = rng.Next(4) switch
            {
                0 => $"a transform of {n.Id}",
                1 => $"a size of {n.Id}",
                2 => $"a name of {n.Id}",
                _ => "scrolls",
            };
            switch (did[2])
            {
                case 't': n.Transform(rng.Next(3) == 0 ? Transform.Identity : RandomTransform()); break;
                case 's': n.W(rng.Next(40, 220)); break;
                case 'n': n.Label("Renamed " + round); break;
                default:
                    foreach (var view in nodes.Where(static n => n.Style.OverflowY == Overflow.Scroll))
                    {
                        view.ScrollOffset = new Point(rng.Next(60), rng.Next(120));
                    }

                    break;
            }

            AllAsDrawn(w, did);
        }
    });

    [Theory]
    [InlineData(TextDirection.LeftToRight)]
    [InlineData(TextDirection.RightToLeft)]
    public void A_slider_dragged_or_changed_by_the_app_is_where_its_thumb_is(TextDirection direction) => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var volume = Signal(0.0);
        using var w = new TestWindow(() => Provide(ReadingDirection, direction, () =>
        {
            var slider = new Slider(volume);
            return Div().SizeFull().P(50).Child(slider.Root(Div().W(220)).Child(slider.Control(Div().W(220).H(20)).Child(
                slider.Track(Div().SizeFull()).Children(slider.Indicator(Div()), slider.Thumb(Div().W(20).H(20)).Label("Volume")))));
        }), Window);
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        bool ltr = direction == TextDirection.LeftToRight;
        float left = ltr ? 50 : 430;
        void IsAt(double part)
        {
            float x = left + 220 * (float)(ltr ? part : 1 - part);
            var told = w.Get(Role.Slider, "Volume").Bounds;
            (told.X + told.Width / 2).Should().BeApproximately(x, 10.01f);
            told.Should().Be(w.Get(Role.Slider, "Volume").Node.WindowBounds().Box);
        }

        IsAt(0);
        volume.Value = 50;
        w.Draw();
        IsAt(0.5);

        w.PointerKind = PointerKind.Touch;
        w.Press(new Point(left + 110, 60)).Hover(new Point(left + 130, 60)).Hover(new Point(left + 176, 60));
        IsAt(ltr ? 0.8 : 0.2);
        w.Release();
        IsAt(ltr ? 0.8 : 0.2);
        volume.Value.Should().BeApproximately(ltr ? 80 : 20, 6);
    });

    [Fact]
    public void Nothing_is_walked_or_sent_while_a_transform_moves_and_all_it_moved_is_once_it_rests() => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var x = Signal(0f);
        var turn = Signal(0f);
        Node card = default;
        using var w = new TestWindow(() => Div().SizeFull().Relative().Children(
            card = Div().Absolute().Left(10).Top(10).W(100).H(40).Label("Card").Transform(() => Transform.Translate(x.Value, 0)).Child(
                Div().W(20).H(20).Label("In it")),
            Div().Absolute().Left(300).Top(300).W(50).H(50).Label("Forever").Transform(() => Transform.Rotate(turn.Value))), Window);
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        int summed = w.Window.AccessPositionsSummed;
        for (int i = 1; i <= 30; i++)
        {
            (x.Value, turn.Value) = (i * 5, i * 6);
            w.Draw();
            w.Window.AccessKitHasNews.Should().BeFalse("a frame of an animation tells nobody anything");
        }

        Pushed(Update(w)).Should().Be(0);
        w.Window.AccessPositionsSummed.Should().Be(summed);

        for (int i = 1; i <= 15; i++)
        {
            turn.Value += 5;
            w.Advance(TimeSpan.FromMilliseconds(17));
            w.Window.AccessKitHasNews.Should().Be(i == 15, "the card rests from the 250th millisecond, though something else goes on turning");
        }

        var rest = Update(w);
        Pushed(rest).Should().Be(2);
        Sent(rest, "Card").Should().Be(new Bounds(160, 10, 100, 40));
        Sent(rest, "In it").Should().Be(new Bounds(160, 10, 20, 20));

        int asked = w.Host.FramesRequested, timers = w.Dispatcher.TimerCount;
        Rest(w);
        w.Host.FramesRequested.Should().Be(asked, "it wakes when something will have rested, and draws nothing until then");
        w.Dispatcher.TimerCount.Should().Be(timers - 1);
        Near(Sent(Update(w), "Forever")!.Value, card.Store.PlaceOf(w.Get(Role.Group, "Forever").Node.Id).Drawn).Should().BeTrue();
        Rest(w);
        w.Window.AccessKitHasNews.Should().BeFalse();

        x.Value = 40;
        w.Get(Role.Group, "In it").Bounds.X.Should().Be(50, "who asks in the middle is told where it is now");
    });

    [Fact]
    public void A_window_nobody_reads_keeps_no_list_of_what_moves() => TestWindow.Run(() =>
    {
        var x = Signal(0f);
        Node card = default;
        using var w = new TestWindow(() => card = Div().Size(100).Label("Card").Transform(() => Transform.Translate(x.Value, 0)), Window);
        w.Draw();
        x.Value = 40;
        w.Draw();
        card.Store.InMotion.Should().BeEmpty();
        w.Window.Accessibility();
        x.Value = 50;
        w.Draw();
        card.Store.InMotion.Should().ContainSingle();
        Rest(w);
        card.Store.InMotion.Should().BeEmpty("one that rests leaves the list, reader or none");
    });

    [Fact]
    public void Two_windows_with_moving_nodes_wait_each_for_its_own_to_rest() => TestWindow.Run(() =>
    {
        var x = Signal(0f);
        TestWindow Make(string label) => new(() => Div().Size(100).Label(label).Transform(() => Transform.Translate(x.Value, 0)), Window);
        using var one = Make("One");
        using var other = Make("Other");
        foreach (var w in (TestWindow[])[one, other])
        {
            w.Draw();
            w.Window.AccessKitUpdate(full: true);
        }

        x.Value = 40;
        one.Draw();
        Rest(other);
        one.Window.AccessKitHasNews.Should().BeFalse("only the other window has had a frame since");
        other.Window.AccessKitHasNews.Should().BeTrue();
        one.Draw();
        one.Window.AccessKitHasNews.Should().BeTrue();
    });

    [Fact]
    public void A_screen_of_a_stack_is_told_where_it_comes_to_as_it_sets_out() => ScreenStackTests.OnPhone(() =>
    {
        NeedsAccessKit();
        using var app = new ScreenStackTests.App("Home").Show();
        var w = app.Window;
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        app.Path.Push("Next");
        w.Draw();
        Sent(Update(w), "Next of Next").Should().Be(new Bounds(0, 0, 100, 40));
        w.Advance(ScreenStackTests.Ms(100));
        w.Window.AccessKitHasNews.Should().BeFalse("the screens are on their way");
        var next = w.Get(Role.Button, "Next of Next");
        next.Node.WindowBounds().Box.X.Should().BeInRange(1, 399);
        next.Bounds.Should().Be(new Bounds(0, 0, 100, 40));

        w.Advance(ScreenStackTests.Ms(1000));
        AllAsDrawn(w, "at rest");
    });

    /// <summary>
    /// A finger that explores, or a test that taps by outlines, finds a screen's buttons where they are as soon as it is there,
    /// though a spinner on it goes on turning: also those of a screen that was read while it was elsewhere.
    /// </summary>
    [Fact]
    public void A_screen_of_a_stack_is_as_told_in_the_frame_it_arrives_in() => ScreenStackTests.OnPhone(() =>
    {
        NeedsAccessKit();
        using var app = new ScreenStackTests.App("Home").Show();
        var w = app.Window;
        using var turning = EveryFrame(static _ => { });
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        app.Path.Push("Next");
        w.Draw();
        Sent(Update(w), "Next of Next").Should().Be(new Bounds(0, 0, 100, 40));
        for (int i = 0; app.Stack.IsMoving; i++)
        {
            i.Should().BeLessThan(100);
            w.Window.AccessKitHasNews.Should().BeFalse("the screens are on their way");
            w.Advance(TimeSpan.FromMilliseconds(16));
        }

        AllAsDrawn(w, "it has arrived");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_card_is_told_as_a_transition_sets_out_or_an_animation_arrives(bool transition) => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var x = Signal(0f);
        var moving = new Animated<float>(0);
        using var w = new TestWindow(() =>
        {
            var card = Div().Size(20).Label("Card").Transform(() => Transform.Translate(transition ? x.Value : moving.Value, 0));
            return Div().Child(transition ? card.Transition(StyleProps.Transform, 200) : card);
        }, Window);
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        var node = w.Get(Role.Group, "Card").Node;
        foreach (float to in (float[])[300, 100])
        {
            x.Value = to;
            moving.AnimateTo(to, TimeSpan.FromMilliseconds(200));
            w.Draw();
            if (transition)
            {
                w.Window.AccessKitHasNews.Should().BeTrue("a transition says where it goes");
                Sent(Update(w), "Card").Should().Be(new Bounds(to, 0, 20, 20));
            }

            for (int i = 0; node.WindowBounds().Box.X != to; i++)
            {
                i.Should().BeLessThan(50);
                w.Window.AccessKitHasNews.Should().BeFalse("it is on its way");
                w.Advance(TimeSpan.FromMilliseconds(16));
            }

            if (!transition)
            {
                w.Window.AccessKitHasNews.Should().BeTrue();
                Sent(Update(w), "Card").Should().Be(new Bounds(to, 0, 20, 20));
            }

            AllAsDrawn(w, "it is there");
            w.Advance(TimeSpan.FromSeconds(1));
        }
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void What_opens_by_growing_or_sliding_is_told_at_once_where_it_will_be(bool grows, bool bound) => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var open = Signal(false);
        Node menu = default;
        using var w = new TestWindow(() =>
        {
            var presence = new Presence(() => open.Value);
            var small = grows ? Transform.Scale(0.2f) : Transform.Translate(30, 60);
            return Div().Child(Div().Show(() => presence.Mounted, () =>
            {
                menu = Div().W(100).H(80).FlexCol().Children(Div().H(20).Label("Item"), TextField("abc").W(100).H(20));
                return presence.Part((bound
                    ? menu.Transform(() => presence.Status is TransitionStatus.Starting ? small : Transform.Identity)
                    : menu.When(NodeStates.Starting, s => s.Transform(small))).Transition(StyleProps.Transform, 300));
            }));
        }, Window);
        w.Draw();
        w.Window.AccessKitUpdate(full: true);

        open.Value = true;
        w.Draw();

        w.Window.AccessKitHasNews.Should().BeTrue();
        string told = Update(w);
        if (bound)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
            w.Window.AccessKitHasNews.Should().BeTrue("only now is it known where it goes");
            told = Update(w);
        }

        Sent(told, "Item").Should().Be(new Bounds(0, 0, 100, 20));
        menu.WindowBounds().Box.Should().NotBe(new Bounds(0, 0, 100, 80), "it is on its way there");
        for (int i = 0; i < 60; i++)
        {
            w.Advance(TimeSpan.FromMilliseconds(16));
            if (w.Window.AccessKitHasNews)
            {
                Update(w).Should().Contain("nodes: []", "where it comes to is told");
            }
        }

        menu.WindowBounds().Box.Should().Be(new Bounds(0, 0, 100, 80));
    });

    [Fact]
    public void A_spinner_whose_steps_are_transitions_is_told_after_the_first_and_once_it_stops() => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var turn = Signal(0);
        using var w = new TestWindow(() => Div().P(50).Child(
            Div().Size(20).Label("Spinner").Transform(() => Transform.Rotate(turn.Value * 45)).Transition(StyleProps.Transform, 60)), Window);
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        int told = 0;
        for (int i = 1; i <= 160; i++)
        {
            turn.Value = i / 8;
            w.Advance(TimeSpan.FromMilliseconds(16));
            if (w.Window.AccessKitHasNews)
            {
                told++;
                Update(w);
            }
        }

        told.Should().Be(1);
        w.Advance(TimeSpan.FromMilliseconds(80));
        w.Window.AccessKitHasNews.Should().BeFalse("it may take another step");
        Rest(w);
        w.Window.AccessKitHasNews.Should().BeTrue();
        Sent(Update(w), "Spinner").Should().Be(w.Get(Role.Group, "Spinner").Node.WindowBounds().Box);
    });

    [Fact]
    public void A_turned_fields_characters_are_where_they_are_drawn() => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var turned = Signal(0f);
        using var w = new TestWindow(() => Div().SizeFull().P(100).Child(
            TextField("Ada").Label("Name").W(100).H(100).FlexNone().Transform(() => Transform.Rotate(turned.Value).About(0, 0))), Window);
        w.Click(w.Get(Role.TextField));
        var plain = w.Window.AccessKitUpdate(full: true);
        string runs = Regex.Match(plain, "role: TextRun.*?bounds: Rect \\{[^}]*\\}").Value;
        plain[plain.IndexOf("role: TextRun", StringComparison.Ordinal)..].Should().NotContain("transform:");

        turned.Value = 90;
        w.Draw();
        w.Window.AccessKitHasNews.Should().BeFalse("a field with the focus waits for its rest too");
        Rest(w);
        var sent = Update(w);
        Near(Sent(sent, "Name")!.Value, new Bounds(0, 100, 100, 100)).Should().BeTrue();
        sent.Should().Contain("role: TextRun").And.Contain(runs[runs.IndexOf("bounds:", StringComparison.Ordinal)..], "its characters stay where they are in the field");
        var m = Regex.Match(sent, "role: TextRun.*?transform: Affine\\(\\[([^]]*)\\]\\)").Groups[1].Value.Split(", ").Select(static v => MathF.Round(float.Parse(v, CultureInfo.InvariantCulture), 3));
        m.Should().Equal(0, 1, -1, 0, 200, 0);
        Pushed(Update(w)).Should().Be(0);

        turned.Value = 270;
        Rest(w);
        Update(w).Should().Contain("role: TextRun");
        turned.Value = 90;
        Rest(w);
        turned.Value = 91;
        turned.Value = 90;
        Rest(w);
        Update(w).Should().Contain("role: TextRun", "it was sent the other way up");
    });

    /// <summary>From every way up a square field has the same bounds in, so only its characters say which it is.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_field_turned_back_to_no_transform_sends_its_characters(bool around, bool dialog) => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var turned = Signal(true);
        var mode = Signal(ModalMode.None);
        Transform Turn() => turned.Value ? Transform.Rotate(180) : Transform.Identity;
        using var w = new TestWindow(() => Div().SizeFull().P(100).Modal(() => mode.Value).Child(Div().Size(100).FlexNone().Transform(() => around ? Turn() : Transform.Identity).Child(
            TextField("Ada").Label("Name").Size(100).FlexNone().Transform(() => around ? Transform.Identity : Turn()))), Window);
        w.Click(w.Get(Role.TextField));
        w.Window.AccessKitUpdate(full: true).Should().Contain("role: TextRun").And.Contain("transform: Affine([-1");
        turned.Value = false;
        w.Draw();
        string sent = "";
        if (dialog)
        {
            mode.Value = ModalMode.HideOthers;
            w.Draw();
            sent = Update(w);
        }

        Rest(w);
        (sent + Update(w)).Should().Contain("role: TextRun").And.NotContain("Affine([-1");
    });

    [Fact]
    public void What_a_spring_moves_is_told_where_the_app_says_it_goes_as_it_sets_out() => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        var x = new Animated<float>(300);
        Node card = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(card = Div().Size(40).FlexNone().Role(Role.Button).Label("Card")
            .Transform(() => Transform.Translate(x.Value, 0)).TransformGoal(Transform.Identity)), Window);
        w.Draw();
        w.Window.AccessKitUpdate(full: true).Should().Contain("x0: 0.0");
        x.SpringTo(0, SpringOptions.Default);
        w.Advance(TimeSpan.FromMilliseconds(32)).Draw();
        (card.WindowBounds().Box.X > 200, w.Get(Role.Button, "Card").Bounds.X).Should().Be((true, 0f));

        w.Advance(TimeSpan.FromSeconds(3)).Draw();
        Update(w);
        card.TransformGoal(Transform.Translate(100, 0));
        x.SpringTo(100, SpringOptions.Default);
        w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
        Update(w).Should().Contain("x0: 100.0", "it is told as it sets out");
        w.Advance(TimeSpan.FromSeconds(3)).Draw();
        Update(w).Should().NotContain("x0:", "there is no more to say once it is there");

        card.TransformGoal(null);
        x.Set(30);
        w.Get(Role.Button, "Card").Bounds.X.Should().Be(30, "without a goal it is where it is drawn");
    });

    [Theory]
    [InlineData(NodeStates.Open)]
    [InlineData(NodeStates.NestedOpen)]
    [InlineData(NodeStates.Dragging)]
    public void A_drawer_that_a_state_moves_is_told_where_it_is_drawn(NodeStates state) => TestWindow.Run(() =>
    {
        foreach (int seed in Enumerable.Range(0, 60))
        {
            var random = new Random(seed);
            PlatformConventions.Current = PlatformConventions.For((seed % 3) switch { 0 => PlatformKind.IOS, 1 => PlatformKind.MacOS, _ => PlatformKind.Windows });
            var way = (SwipeDirection)(seed % 4);
            bool spring = random.Next(2) == 0, eases = random.Next(2) == 0;
            float[]? snaps = random.Next(2) == 0 ? null : [0.5f, 1];
            var (outer, inner) = (new Drawer { SwipeDirection = way, SnapPoints = snaps, Spring = spring ? SpringOptions.Default : null }, new Drawer { SwipeDirection = way });
            Node Popup(Drawer d, Node box, string label) => d.Popup((way switch
            {
                SwipeDirection.Down => box.Fixed().Left(0).Bottom(0).W(600).H(400),
                SwipeDirection.Up => box.Fixed().Left(0).Top(0).W(600).H(400),
                SwipeDirection.Left => box.Fixed().Left(0).Top(0).H(600).W(400),
                _ => box.Fixed().Right(0).Top(0).H(600).W(400),
            }).Transition(StyleProps.Transform, eases ? 200 : 0).When(state, static s => s.Transform(Transform.Translate(0, -40).Then(Transform.Scale(0.9f))))).Child(Div().Size(50).Role(Role.Button).Label(label));
            using var w = new TestWindow(() => Div().SizeFull().Child(outer.Portal(() => Popup(outer, Div(), "In").Child(inner.Portal(() => Popup(inner, Div(), "Further in"))))), Window);
            w.Draw();
            _ = w.Tree;
            for (int step = 0; step < 8; step++)
            {
                string when = $"seed {seed}, step {step}, {way}, spring {spring}, eases {eases}";
                bool down = false;
                switch (random.Next(5))
                {
                    case 0 when outer.Open && inner.Open: inner.Hide(); break;
                    case 0 when outer.Open: inner.Show(); break;
                    case 1: outer.Hide(); break;
                    case 2 when outer.Open:
                        down = true;
                        w.TouchDown(1, new Point(350, 350)).Draw();
                        for (int i = 1; i <= 5; i++)
                        {
                            w.Advance(TimeSpan.FromMilliseconds(16)).TouchMove(1, new Point(350 + i * random.Next(-6, 7), 350 + i * random.Next(-6, 7))).Draw();
                        }

                        break;
                    default: outer.Show(); break;
                }

                w.Draw();
                for (int i = 0; i < 150; i++)
                {
                    w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
                }

                AllAsDrawn(w, when + (down ? ", held" : ""));
                if (down)
                {
                    w.TouchUp(1).Draw();
                    for (int i = 0; i < 150; i++)
                    {
                        w.Advance(TimeSpan.FromMilliseconds(16)).Draw();
                    }

                    AllAsDrawn(w, when + ", let go");
                }
            }
        }
    });

    [Theory]
    [InlineData("Linux")]
    [InlineData("Mac")]
    [InlineData("Windows")]
    [InlineData("iOS")]
    public void A_spinner_that_goes_on_is_told_no_new_place_and_draws_no_more_for_a_reader(string skin) => TestWindow.Run(() =>
    {
        NeedsAccessKit();
        int Frames(bool read)
        {
            using var w = new TestWindow(() => Div().SizeFull().P(50).Child(skin switch
            {
                "Linux" => Skins.Linux.Adw.Spinner(),
                "iOS" => Skins.iOS.Ios.ActivityIndicator(),
                "Mac" => Skins.Mac.Mac.Spinner(),
                _ => Skins.Windows.Win.ProgressRing(),
            }), Window);
            w.Draw();
            if (read)
            {
                w.Window.AccessKitUpdate(full: true);
            }

            for (int i = 0; i < 125; i++)
            {
                w.Advance(TimeSpan.FromMilliseconds(16));
                (read && w.Window.AccessKitHasNews).Should().BeFalse("it goes on turning");
            }

            int asked = w.Host.FramesRequested;
            var spinner = w.Get(Role.ProgressBar);
            spinner.Bounds.Should().Be(spinner.Node.WindowBounds().Box, "who asks is told where it is now");
            return asked;
        }

        Frames(read: true).Should().Be(Frames(read: false), "a reader changes nothing about what is drawn");
    });

    [Fact]
    public void Scrolling_a_moved_node_into_view_shows_it_where_it_is_drawn() => TestWindow.Run(() =>
    {
        using var w = new TestWindow(() => Div().Child(Div().W(200).H(200).OverflowYScroll().Child(Div().H(2000).FlexNone().Relative().Children(
            Div().Absolute().Top(0).W(50).H(20).Label("Far").Transform(Transform.Translate(0, 900)),
            Div().Absolute().Top(1200).W(50).H(20).Transform(Transform.Scale(2).About(0, 0)).Child(Div().Absolute().Top(100).W(50).H(20).Label("Nested"))))), Window);
        foreach (string label in (string[])["Far", "Nested"])
        {
            w.Do(w.Get(Role.Group, label), AccessAction.ScrollIntoView);
            var at = w.Get(Role.Group, label).Bounds;
            (at.Y >= 0 && at.Bottom <= 200.01f).Should().BeTrue($"{label} is at {at}");
        }
    });

    /// <summary>
    /// Shows a row that is 300 down in a view 200 high, and that a transform moves further, and has <paramref name="start"/> move
    /// it and scroll to it in one go. It has to be in view once at rest, <paramref name="rests"/> down.
    /// </summary>
    static void IsInViewAtRest(Func<float> y, float rests, Action<TestWindow, Node> start, Func<Node, Node>? styled = null) => TestWindow.Run(() =>
    {
        Node view = default, row = default;
        using var w = new TestWindow(() =>
        {
            row = Div().Absolute().Top(300).W(50).H(20).Label("Row").Focusable();
            styled?.Invoke(row);
            row.Transform(() => Transform.Translate(0, y()));
            return Div().Child(view = Div().W(200).H(200).OverflowYScroll().Child(Div().H(2000).FlexNone().Relative().Child(row)));
        }, Window);
        w.Draw();
        start(w, row);
        w.Draw();
        w.Advance(TimeSpan.FromSeconds(2));
        view.ScrollOffset.Y.Should().BeApproximately(rests + 20 - 200, 0.1f);
        row.WindowBounds().Box.Y.Should().BeApproximately(180, 0.1f);
    });

    [Theory]
    [InlineData("a curve")]
    [InlineData("a spring")]
    [InlineData("a memo of one")]
    [InlineData("a callback in every frame")]
    public void A_row_scrolled_to_as_an_animation_starts_to_slide_it_in(string by)
    {
        var y = new Animated<float>(400);
        var counted = Signal(400f);
        Memo<float> half = default;
        IsInViewAtRest(() => by switch { "a memo of one" => half.Value * 2, "a callback in every frame" => counted.Value, _ => y.Value }, 300, (_, row) =>
        {
            switch (by)
            {
                case "a callback in every frame":
                    FrameCallback? frames = null;
                    frames = EveryFrame(_ =>
                    {
                        counted.Value = MathF.Max(0, counted.Peek() - 20);
                        if (counted.Peek() == 0)
                        {
                            frames!.Dispose();
                        }
                    });
                    break;
                case "a spring": y.SpringTo(0); break;
                default: y.AnimateTo(0, TimeSpan.FromMilliseconds(250)); break;
            }

            row.ScrollIntoView();
        }, n =>
        {
            half = Memo(() => y.Value / 2);
            return n;
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_row_scrolled_to_as_it_is_moved_at_once_or_by_a_transition(bool transition)
    {
        var y = Signal(0f);
        IsInViewAtRest(() => y.Value, 1200, (_, row) =>
        {
            y.Value = 900;
            row.ScrollIntoView();
        }, n => transition ? n.Transition(StyleProps.Transform, 200) : n);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_moved_row_that_gets_the_focus_while_its_color_changes_or_not(bool transition) =>
        IsInViewAtRest(static () => 900, 1200, static (w, _) => w.Tab(),
            n => transition ? n.Focused(static s => s.Bg(Rgba.White)).Transition(StyleProps.Background, 200) : n);

    [Fact]
    public void A_row_scrolled_to_while_its_first_state_moves_it()
    {
        var shown = Signal(false);
        TestWindow.Run(() =>
        {
            Node view = default, row = default;
            using var w = new TestWindow(() =>
            {
                var presence = new Presence(() => shown.Value);
                return Div().Child(view = Div().W(200).H(200).OverflowYScroll().Child(Div().H(2000).FlexNone().Relative().Child(
                    Div().Show(() => presence.Mounted, () => row = presence.Part(Div().Absolute().Top(300).W(50).H(20).Label("Row")
                        .When(NodeStates.Starting, static s => s.Transform(Transform.Translate(0, 400))).Transition(StyleProps.Transform, 200))))));
            }, Window);
            w.Draw();
            shown.Value = true;
            row.ScrollIntoView();
            w.Draw();
            w.Advance(TimeSpan.FromSeconds(1));
            view.ScrollOffset.Y.Should().Be(120);
        });
    }
}
