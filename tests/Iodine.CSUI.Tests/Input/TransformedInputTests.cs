using System.Numerics;

using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Positions through transforms: a control does the same scaled, turned or mirrored as it does plain, pressed at the
/// same spot of it as drawn, and what is placed beside a node goes beside it as drawn.
/// </summary>
public class TransformedInputTests
{
    static readonly Size Window = new(700, 700);

    static readonly Dictionary<string, (Transform Outer, Transform Inner)> s_transforms = new()
    {
        ["half"] = (Transform.Scale(0.5f), Transform.Identity),
        ["bigger"] = (Transform.Scale(1.7f), Transform.Identity),
        ["wide"] = (Transform.Scale(1.5f, 0.75f), Transform.Identity),
        ["turned"] = (Transform.Rotate(30), Transform.Identity),
        ["upright"] = (Transform.Rotate(90), Transform.Identity),
        ["mirrored"] = (Transform.Scale(-1, 1), Transform.Identity),
        ["skewed"] = (Transform.Skew(15, 5), Transform.Identity),
        ["moved"] = (Transform.Translate(37, -23), Transform.Identity),
        ["nested"] = (Transform.Scale(1.4f).About(0, 0), Transform.Rotate(-20)),
    };

    /// <summary>A 300 by 300 box in the middle of the window, its transforms, and the pointer aimed at places in it as drawn.</summary>
    sealed class Stage
    {
        readonly Matrix3x2 _map;

        public Node Inner;
        public TestWindow W = null!;
        public readonly List<string> Seen = [];

        Stage(Matrix3x2 map) => _map = map;

        static Matrix3x2 About(Transform t)
        {
            var origin = new Vector2(200 + 300 * t.OriginX, 200 + 300 * t.OriginY);
            return Matrix3x2.CreateTranslation(-origin) * t.Matrix * Matrix3x2.CreateTranslation(origin);
        }

        public static List<string> Run(Transform outer, Transform inner, Func<Node> app, Action<Stage> script)
        {
            var stage = new Stage(About(inner) * About(outer));
            using var w = new TestWindow(() => Div().SizeFull().Child(
                Div().Absolute().Left(200).Top(200).W(300).H(300).Transform(outer).Child(
                    stage.Inner = Div().SizeFull().Relative().Transform(inner).Child(app()))), Window);
            stage.W = w;
            w.Draw();
            script(stage);
            return stage.Seen;
        }

        public Point Map(Point p)
        {
            var v = Vector2.Transform(new Vector2(p.X, p.Y), _map);
            return new Point(v.X, v.Y);
        }

        /// <summary>A spot in a node, from its top-left corner, as laid out with no transform and then drawn.</summary>
        public Point At(Node n, float x, float y)
        {
            float left = 200 + x, top = 200 + y;
            for (; n != Inner; n = n.Parent)
            {
                left += n.Layout.X - n.Parent.ScrollOffset.X;
                top += n.Layout.Y - n.Parent.ScrollOffset.Y;
            }

            return Map(new Point(left, top));
        }

        public void See(object? value) => Seen.Add(FormattableString.Invariant($"{value}"));
    }

    static readonly Dictionary<string, Func<(Func<Node> App, Action<Stage> Script)>> s_controls = new()
    {
        ["slider"] = static () => SliderCase(Orientation.Horizontal, TextDirection.LeftToRight),
        ["vertical slider"] = static () => SliderCase(Orientation.Vertical, TextDirection.LeftToRight),
        ["slider right to left"] = static () => SliderCase(Orientation.Horizontal, TextDirection.RightToLeft),
        ["scroll area track"] = static () => ScrollAreaCase(thumb: false),
        ["scroll area thumb"] = static () => ScrollAreaCase(thumb: true),
        ["scrub area"] = static () =>
        {
            var number = new NumberField(Signal<double?>(0));
            Node area = default;
            return (() => number.Root(Div().W(200).Children(area = number.ScrubArea(Div().W(60).H(20)), number.Input(TextField("")))), s =>
            {
                s.W.Press(s.At(area, 10, 10));
                foreach (int x in new[] { 40, 30, 55 })
                {
                    s.W.Hover(s.At(area, x, 10));
                    s.See(number.Value is { } v ? Math.Round(v) : null);
                }

                s.W.Release();
            });
        },
        ["scrollbar"] = static () =>
        {
            Node view = default;
            return (() => view = Div().W(200).H(100).OverflowYScroll().Child(Div().H(1000).FlexNone()), s =>
            {
                s.W.Wheel(s.At(view, 50, 50), 10);
                s.See(view.ScrollOffset.Y);
                s.W.Press(s.At(view, 194, 10));
                foreach (int y in new[] { 30, 60, 20 })
                {
                    s.W.Hover(s.At(view, 194, y));
                    s.See(MathF.Round(view.ScrollOffset.Y));
                }

                s.W.Release();
            });
        },
        ["drag scrolling"] = static () =>
        {
            Node view = default;
            return (() => view = Div().W(200).H(200).OverflowScroll().DragScroll().Child(Div().W(900).H(900).FlexNone()), s =>
            {
                s.W.Press(s.At(view, 150, 150));
                foreach (int to in new[] { 100, 40, 90 })
                {
                    s.W.Hover(s.At(view, to, to));
                    s.See($"{MathF.Round(view.ScrollOffset.X)},{MathF.Round(view.ScrollOffset.Y)}");
                }
            });
        },
        ["text field"] = static () =>
        {
            Node field = default;
            return (() => field = TextField("The quick brown fox").W(250), s =>
            {
                foreach (int x in new[] { 20, 70, 120 })
                {
                    s.W.Click(s.At(field, x, field.Layout.Height / 2));
                    s.See(field.Selection);
                }

                s.W.Press(s.At(field, 30, field.Layout.Height / 2)).Hover(s.At(field, 110, field.Layout.Height / 2)).Release();
                s.See(field.Selection);
            });
        },
        ["text area"] = static () =>
        {
            Node area = default;
            return (() => area = TextArea("one two three\nfour five six\nseven eight").W(250).H(120), s =>
            {
                foreach (int y in new[] { 14, 32, 50 })
                {
                    s.W.Click(s.At(area, 50, y));
                    s.See(area.Selection);
                }
            });
        },
        ["selectable text"] = static () =>
        {
            Node text = default;
            return (() => text = Text("one two three\nfour five six\nseven eight").Selectable(), s =>
            {
                s.W.Press(s.At(text, 20, 8));
                foreach (int y in new[] { 8, 26, 44 })
                {
                    s.W.Hover(s.At(text, 60, y));
                    s.See(text.Selection);
                }
            });
        },
        ["handlers"] = static () =>
        {
            Node box = default;
            var seen = new List<string>();
            void See(string what, Point p) => seen.Add($"{what} {MathF.Round(p.X)},{MathF.Round(p.Y)}");
            return (() => Div().P(20).Child(Div().H(150).OverflowYScroll().Children(Div().H(60).FlexNone(),
                box = Div().W(100).H(60).FlexNone().Border(3).P(5)
                    .OnMouseDown(e => See("down", e.LocalPosition)).OnMouseMove(e => See("move", e.LocalPosition))
                    .OnMouseUp(e => See("up", e.LocalPosition)).OnClick(e => See("click", e.LocalPosition))
                    .OnWheel(e => { See("wheel", e.LocalPosition); return true; }).OnPinch(e => { See("pinch", e.LocalPosition); return true; }),
                Div().H(600).FlexNone())), s =>
            {
                var view = box.Parent;
                view.ScrollOffset = new Point(0, 40);
                s.W.Draw();
                s.W.Click(s.At(box, 30, 20)).Wheel(s.At(box, 90, 50), 10).Pinch(s.At(box, 5, 55), 1.5f);
                s.W.Key(Key.Enter);
                s.Seen.AddRange(seen);
            });
        },
    };

    static (Func<Node>, Action<Stage>) SliderCase(Orientation orientation, TextDirection direction)
    {
        bool vertical = orientation == Orientation.Vertical;
        Slider slider = null!;
        Node control = default;
        Node Build()
        {
            slider = new Slider(0) { Orientation = orientation };
            return slider.Root(Div().SizeFull().P(10).Child(
                control = slider.Control(Div().W(vertical ? 20 : 200).H(vertical ? 200 : 20).P(2).Child(
                    slider.Track(Div().SizeFull().Children(slider.Indicator(Div()), slider.Thumb(Div().W(20).H(20))))))));
        }

        return (() => Provide(ReadingDirection, direction, Build), s =>
        {
            Point Along(float at) => vertical ? s.At(control, 10, at) : s.At(control, at, 10);
            s.W.Press(Along(60));
            s.See(slider.Value);
            foreach (int at in new[] { 150, 100, 190 })
            {
                s.W.Hover(Along(at));
                s.See(slider.Value);
            }

            s.W.Release().Press(Along(185));
            s.See(slider.Value);
            s.W.Hover(Along(125)).Release();
            s.See(slider.Value);
        });
    }

    static (Func<Node>, Action<Stage>) ScrollAreaCase(bool thumb)
    {
        var area = new ScrollArea();
        Node view = default, bar = default;
        return (() => area.Root(Div().W(200).H(100).Children(
            view = area.Viewport(Div().SizeFull().OverflowScroll().Child(area.Content(Div().H(1000)))),
            bar = area.Scrollbar(Div().Absolute().Top(0).Right(0).Bottom(0).W(10).P(2), keepMounted: true).Child(area.Thumb(Div().W(6))))), s =>
        {
            s.W.Press(s.At(bar, 5, thumb ? 8 : 61));
            s.See(MathF.Round(view.ScrollOffset.Y));
            foreach (int y in new[] { 40, 70, 25 })
            {
                s.W.Hover(s.At(bar, 5, y));
                s.See(MathF.Round(view.ScrollOffset.Y));
            }
        });
    }

    public static TheoryData<string, string> Controls()
    {
        var data = new TheoryData<string, string>();
        foreach (string control in s_controls.Keys)
        {
            foreach (string transform in s_transforms.Keys)
            {
                data.Add(control, transform);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public void A_control_does_the_same_through_a_transform_as_without_one(string control, string transform) => TestWindow.Run(() =>
    {
        List<string> Under(Transform outer, Transform inner)
        {
            var (app, script) = s_controls[control]();
            return Stage.Run(outer, inner, app, script);
        }

        var plain = Under(Transform.Identity, Transform.Identity);
        plain.Distinct().Count().Should().BeGreaterThan(2, "the script has to move something to say anything");

        var (outer, inner) = s_transforms[transform];
        Under(outer, inner).Should().Equal(plain);
    });

    public static TheoryData<string> Transforms() => [.. s_transforms.Keys];

    [Theory]
    [MemberData(nameof(Transforms))]
    public void A_popup_opens_beside_its_trigger_as_drawn_and_follows_it(string transform) => TestWindow.Run(() =>
    {
        var popover = new Popover();
        Node trigger = default, positioner = default;
        Transform now = default;
        var (outer, inner) = s_transforms[transform];
        var turn = Signal(inner);
        Stage.Run(outer, Transform.Identity, () => Div().SizeFull().Transform(() => turn.Value).Children(
            trigger = popover.Trigger(Div().Absolute().Left(120).Top(130).W(60).H(30)),
            popover.Portal(() => positioner = popover.Positioner(Div().Child(popover.Popup(Div().W(40).H(20))), new PositionerOptions { SideOffset = 5 }))), s =>
        {
            void Beside()
            {
                var about = new Vector2(200 + 300 * now.OriginX, 200 + 300 * now.OriginY);
                var own = Matrix3x2.CreateTranslation(-about) * now.Matrix * Matrix3x2.CreateTranslation(about);
                Point Corner(float x, float y)
                {
                    var p = Vector2.Transform(new Vector2(320 + x, 330 + y), own);
                    return s.Map(new Point(p.X, p.Y));
                }

                Point[] corners = [Corner(0, 0), Corner(60, 0), Corner(0, 30), Corner(60, 30)];
                float left = corners.Min(static c => c.X), right = corners.Max(static c => c.X), bottom = corners.Max(static c => c.Y);
                var box = trigger.WindowBounds().Box;
                box.X.Should().BeApproximately(left, 0.01f);
                box.Bottom.Should().BeApproximately(bottom, 0.01f);
                positioner.WindowPosition.Y.Should().BeApproximately(bottom + 5, 0.01f);
                positioner.WindowPosition.X.Should().BeApproximately((left + right) / 2 - 20, 0.01f);
            }

            now = inner;
            s.W.Click(trigger);
            popover.Open.Should().BeTrue("a click on the node lands on it as drawn");
            Beside();

            now = turn.Value = Transform.Translate(8, 0).Then(Transform.Scale(1.2f));
            s.W.Draw();
            Beside();
        });
    });

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(40);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void What_a_press_hits_is_where_the_press_was_in_it(int seed) => TestWindow.Run(() =>
    {
        var rng = new Random(seed);
        var sizes = new Dictionary<Node, List<Point>>();
        int presses = 0;

        Transform RandomTransform() => (rng.Next(6) switch
        {
            0 => Transform.Scale(0.4f + rng.NextSingle() * 1.4f),
            1 => Transform.Rotate(rng.Next(360)),
            2 => Transform.Scale(rng.Next(2) == 0 ? -1 : 1, 0.5f + rng.NextSingle()),
            3 => Transform.Skew(rng.Next(-30, 30), rng.Next(-20, 20)),
            4 => Transform.Translate(rng.Next(-40, 40), rng.Next(-40, 40)),
            _ => Transform.Rotate(rng.Next(-45, 45)).Then(Transform.Scale(0.7f)),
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
                case 4: n.Absolute().Left(rng.Next(400)).Top(rng.Next(400)).Overlay(rng.Next(3), snapToWindow: rng.Next(2) == 0); break;
            }

            if (rng.Next(2) == 0)
            {
                n.Transform(RandomTransform());
            }

            if (rng.Next(3) == 0)
            {
                n.OverflowScroll().Child(Div().FlexNone().W(300).H(40));
            }

            var heard = sizes[n] = [];
            n.OnMouseDown(e => heard.Add(e.LocalPosition));
            for (int i = rng.Next(4); depth > 0 && i > 0; i--)
            {
                n.Child(Make(depth - 1));
            }

            return n;
        }

        using var w = new TestWindow(() => Div().SizeFull().FlexRow().FlexWrap().Children(Make(4), Make(4), Make(4)), Window);
        for (int round = 0; round < 4; round++)
        {
            foreach (var n in sizes.Keys.Where(static n => n.Style.OverflowY == Overflow.Scroll))
            {
                n.ScrollOffset = new Point(rng.Next(60), rng.Next(120));
            }

            if (round > 1)
            {
                sizes.Keys.ElementAt(rng.Next(sizes.Count)).Transform(RandomTransform());
            }

            w.Draw();
            for (int i = 0; i < 60; i++)
            {
                var at = new Point(rng.NextSingle() * 700, rng.NextSingle() * 700);
                w.Press(at).Release();
                foreach (var (n, heard) in sizes)
                {
                    foreach (var p in heard)
                    {
                        presses++;
                        var box = n.Layout;
                        (p.X >= -0.6f && p.Y >= -0.6f && p.X <= box.Width + 0.6f && p.Y <= box.Height + 0.6f).Should()
                            .BeTrue($"a press at {at} that hit a {box.Width} by {box.Height} node can't be at {p} in it");
                        var back = n.ToWindow(p);
                        (MathF.Abs(back.X - at.X) < 0.1f && MathF.Abs(back.Y - at.Y) < 0.1f).Should().BeTrue($"{p} goes back to {at}, not {back}");
                    }

                    heard.Clear();
                }
            }
        }

        presses.Should().BeGreaterThan(0);
    });

    [Fact]
    public void A_node_scaled_to_nothing_gives_no_position_that_is_not_a_number() => TestWindow.Run(() =>
    {
        Node box = default;
        using var w = new TestWindow(() => Div().Child(Div().W(100).H(100).Transform(Transform.Scale(0)).Child(box = Div().W(50).H(50))));
        w.Draw();

        var at = box.ToLocal(new Point(20, 30));

        at.Should().Be(new Point(20, 30));
        box.WindowBounds().Box.Should().Be(new Bounds(50, 50, 0, 0));
    });

    [Fact]
    public void The_input_method_s_window_goes_by_a_scaled_field_s_caret_as_drawn() => TestWindow.Run(() =>
    {
        Node field = default;
        var host = new WindowHostTests.RecordingHost(TextSystem.CreateDefault());
        using var w = SignalWindow.Mount(host, () => Div().SizeFull().Child(
            Div().W(200).H(100).Transform(Transform.Scale(1.5f).About(0, 0)).Child(field = TextField("hello").W(160))));
        w.Draw();
        field.Focus();
        w.Draw();
        w.Draw();

        host.TextArea.X.Should().BeApproximately(0, 0.01f);
        host.TextArea.Width.Should().BeApproximately(240, 0.01f);
    });

    [Fact]
    public void A_sticky_node_s_place_is_where_it_sticks() => TestWindow.Run(() =>
    {
        Node view = default, header = default;
        var at = new List<float>();
        using var w = new TestWindow(() => view = Div().W(200).H(100).OverflowYScroll().Children(
            Div().H(50).FlexNone(), header = Div().H(20).FlexNone().Sticky(top: 0),
            Div().H(900).FlexNone().Bind(() => header.WindowBounds().Box.Y, (_, y) => at.Add(y))));
        w.Draw();
        view.ScrollOffset = new Point(0, 30);
        w.Draw();
        view.ScrollOffset = new Point(0, 300);
        w.Draw();

        at.Should().Equal(0, 50, 20, 0);
        header.WindowPosition.Should().Be(new Point(0, 0));
    });
}
