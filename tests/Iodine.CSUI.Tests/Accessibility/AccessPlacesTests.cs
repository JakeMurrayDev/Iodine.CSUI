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

    static string Update(TestWindow w) => w.Window.AccessKitUpdate(full: false);

    static int Pushed(string update) => Regex.Count(update, @"\(#\d+, Node \{");

    /// <summary>The bounds the update gives the node with a label, or null if it isn't in it.</summary>
    static Bounds? Sent(string update, string label)
    {
        var m = Regex.Match(update, $"label: \"{label}\"[^{{]*bounds: Rect {{ x0: ([-\\d.e]+), y0: ([-\\d.e]+), x1: ([-\\d.e]+), y1: ([-\\d.e]+) }}");
        float At(int i) => float.Parse(m.Groups[i].ValueSpan, CultureInfo.InvariantCulture);
        return m.Success ? new Bounds(At(1), At(2), At(3) - At(1), At(4) - At(2)) : null;
    }

    static void NeedsAccessKit()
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

        int asked = w.Host.FramesRequested;
        turn.Value = 200;
        w.Draw();
        w.Host.FramesRequested.Should().BeGreaterThan(asked, "the frame after the last tells where it came to rest");
        w.Window.AccessKitHasNews.Should().BeTrue("the card rested, though something else goes on turning");
        var rest = Update(w);
        Pushed(rest).Should().Be(2);
        Sent(rest, "Card").Should().Be(new Bounds(160, 10, 100, 40));
        Sent(rest, "In it").Should().Be(new Bounds(160, 10, 20, 20));

        w.Draw();
        Near(Sent(Update(w), "Forever")!.Value, card.Store.PlaceOf(w.Get(Role.Group, "Forever").Node.Id).Drawn).Should().BeTrue();
        asked = w.Host.FramesRequested;
        w.Draw();
        w.Host.FramesRequested.Should().Be(asked, "nothing moves any more");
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
        w.Draw();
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
        other.Draw();
        other.Draw();
        one.Window.AccessKitHasNews.Should().BeFalse("only the other window has had a frame in which nothing moved");
        other.Window.AccessKitHasNews.Should().BeTrue();
        one.Draw();
        one.Window.AccessKitHasNews.Should().BeTrue();
    });

    [Fact]
    public void A_screen_of_a_stack_is_told_where_it_is_and_once_at_rest_where_it_came_to() => ScreenStackTests.OnPhone(() =>
    {
        NeedsAccessKit();
        using var app = new ScreenStackTests.App("Home").Show();
        var w = app.Window;
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        app.Path.Push("Next");
        w.Draw();
        Update(w);
        w.Advance(ScreenStackTests.Ms(100));
        w.Window.AccessKitHasNews.Should().BeFalse("the screens are on their way");
        var next = w.Get(Role.Button, "Next of Next");
        next.Bounds.X.Should().BeInRange(1, 399);
        next.Bounds.Should().Be(next.Node.WindowBounds().Box);
        Update(w);

        w.Advance(ScreenStackTests.Ms(1000));
        Sent(Update(w), "Next of Next").Should().Be(new Bounds(0, 0, 100, 40));
        AllAsDrawn(w, "at rest");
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
        w.Draw();
        var sent = Update(w);
        Near(Sent(sent, "Name")!.Value, new Bounds(0, 100, 100, 100)).Should().BeTrue();
        sent.Should().Contain("role: TextRun").And.Contain(runs[runs.IndexOf("bounds:", StringComparison.Ordinal)..], "its characters stay where they are in the field");
        var m = Regex.Match(sent, "role: TextRun.*?transform: Affine\\(\\[([^]]*)\\]\\)").Groups[1].Value.Split(", ").Select(static v => MathF.Round(float.Parse(v, CultureInfo.InvariantCulture), 3));
        m.Should().Equal(0, 1, -1, 0, 200, 0);
        Pushed(Update(w)).Should().Be(0);

        turned.Value = 270;
        w.Draw();
        w.Draw();
        Update(w).Should().Contain("role: TextRun");
        turned.Value = 90;
        w.Draw();
        w.Draw();
        turned.Value = 91;
        turned.Value = 90;
        w.Draw();
        w.Draw();
        Update(w).Should().Contain("role: TextRun", "it was sent the other way up");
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
}
