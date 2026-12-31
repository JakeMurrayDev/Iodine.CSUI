using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>What assistive technology holds after only the updates it was sent is the tree it would be sent whole.</summary>
public class AccessSentTests
{
    static readonly Size Window = new(700, 700);

    /// <summary>An adapter: it holds the nodes it was sent, by their id, and is asked nothing.</summary>
    sealed class Reader
    {
        readonly Dictionary<string, string> _nodes = [];
        string _focus = "";

        public Reader(TestWindow w) => Take(w.Window.AccessKitUpdate(full: true));

        public void Take(string update)
        {
            int at = 0;
            while (Regex.Match(update[at..], @"\((#\d+), Node \{") is { Success: true } m)
            {
                int start = at + m.Index + m.Length, end = EndOf(update, start);
                _nodes[m.Groups[1].Value] = update[start..end];
                at = end;
            }

            _focus = Regex.Match(update[at..], @"focus: (#\d+)").Groups[1].Value;
        }

        static int EndOf(string update, int i)
        {
            bool quoted = false;
            for (int depth = 1; ; i++)
            {
                switch (update[i])
                {
                    case '\\' when quoted: i++; break;
                    case '"': quoted = !quoted; break;
                    case '{' when !quoted: depth++; break;
                    case '}' when !quoted && --depth == 0: return i;
                }
            }
        }

        /// <summary>The nodes it can get to from the window's, by the children each names.</summary>
        Dictionary<string, string> Reached()
        {
            var got = new Dictionary<string, string>();
            void Go(string id)
            {
                if (got.TryAdd(id, _nodes.GetValueOrDefault(id, "never sent")))
                {
                    foreach (Match child in Regex.Matches(Regex.Match(got[id], @"children: \[([^\]]*)\]").Value, @"#\d+"))
                    {
                        Go(child.Value);
                    }
                }
            }

            Go("#1");
            return got;
        }

        /// <summary>What differs from another reader's tree, by more than a twentieth of a pixel.</summary>
        public List<string> Missed(Reader whole)
        {
            var (have, want) = (Reached(), whole.Reached());
            var missed = want.Where(n => !Same(have.GetValueOrDefault(n.Key, "not known"), n.Value))
                .Select(n => $"{n.Key} is\n  {have.GetValueOrDefault(n.Key, "not known")}\nnot\n  {n.Value}")
                .Concat(have.Keys.Where(id => !want.ContainsKey(id)).Select(id => $"{id} is still there: {have[id]}")).ToList();
            if (_focus != whole._focus)
            {
                missed.Add($"the focus is on {_focus}, not {whole._focus}");
            }

            return missed;
        }

        static bool Same(string a, string b)
        {
            const string Number = @"-?\d+(\.\d+)?(e-?\d+)?";
            static double Value(Match m) => double.Parse(m.ValueSpan, CultureInfo.InvariantCulture);
            return a == b || Regex.Replace(a, Number, "0") == Regex.Replace(b, Number, "0")
                && Regex.Matches(a, Number).Zip(Regex.Matches(b, Number)).All(static n => Math.Abs(Value(n.First) - Value(n.Second)) <= 0.05);
        }
    }

    /// <summary>A window and the adapter reading it, which is sent what a frame leaves it due.</summary>
    sealed class Read(TestWindow w)
    {
        Reader _reader = new(w);

        public TestWindow Window => w;

        public Read Draw()
        {
            if (w.Window.AccessIsDue(w.Window.Draw()))
            {
                _reader.Take(w.Window.AccessKitUpdate(full: false));
            }

            return this;
        }

        /// <summary>Lets everything come to rest, and compares what was sent on the way with the whole tree.</summary>
        public Read IsWhole(string when)
        {
            int asked, frames = 0;
            do
            {
                asked = w.Host.FramesRequested;
                for (int i = 0; i < 24; i++)
                {
                    w.Dispatcher.UseManualTime(w.Dispatcher.Now + Dispatcher.Ticks(TimeSpan.FromMilliseconds(16)));
                    w.Dispatcher.RunDue();
                    Draw();
                }

                (++frames).Should().BeLessThan(20, $"{when}, frames are asked for without end");
            }
            while (w.Host.FramesRequested != asked);

            var whole = new Reader(w);
            _reader.Missed(whole).Should().BeEmpty(when);
            _reader = whole;
            return this;
        }
    }

    static void IsKeptUp(Func<Node> app, Action<Read> change, WindowInsets insets = default) => TestWindow.Run(() =>
    {
        AccessPlacesTests.NeedsAccessKit();
        using var w = new TestWindow(app, Window);
        w.SetInsets(insets);
        w.Draw();
        var read = new Read(w);
        change(read);
        read.Draw().IsWhole("after the change");
    });

    [Fact]
    public void An_area_without_the_focus_that_scrolls()
    {
        Node area = default;
        IsKeptUp(() => Div().Child(area = TextArea(string.Join('\n', Enumerable.Range(0, 40))).W(200).H(100).Label("Area")),
            r => r.Window.Wheel(area, -60));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_field_whose_caret_is_set_as_the_focus_leaves_or_after(bool after)
    {
        Node field = default, other = default;
        IsKeptUp(() => Div().Children(field = TextField("hello world").W(200).Label("Field"), other = Div().Size(20).Focusable().Label("Other")), r =>
        {
            field.Focus();
            r.Draw();
            field.Select(8, 8);
            r.Draw();
            if (after)
            {
                other.Focus();
                r.Draw();
            }

            field.Select(3, 5);
            other.Focus();
        });
    }

    [Theory]
    [InlineData("label")]
    [InlineData("value")]
    [InlineData("checked")]
    public void What_only_a_reader_hears_that_changes_with_nothing_to_draw(string what) => TestWindow.Run(() =>
    {
        AccessPlacesTests.NeedsAccessKit();
        var on = Signal(false);
        using var w = new TestWindow(() =>
        {
            var node = Div().Size(20).Role(Role.CheckBox);
            return Div().Child(what switch
            {
                "label" => node.Label(() => on.Value ? "Pause" : "Play"),
                "value" => node.Label("Sound").AccessValue(() => on.Value ? "Loud" : "Soft"),
                _ => node.Label("Sound").Checked(() => on.Value),
            });
        }, Window);
        w.Draw();
        w.Window.AccessKitUpdate(full: true);
        w.Window.AccessIsDue(w.Window.Draw()).Should().BeFalse();
        on.Value = true;
        bool drew = w.Window.Draw();
        drew.Should().BeFalse();
        w.Window.AccessIsDue(drew).Should().BeTrue();
        w.Window.AccessKitUpdate(full: false).Should().Contain(what switch { "label" => "Pause", "value" => "Loud", _ => "toggled: True" });
        w.Window.AccessIsDue(w.Window.Draw()).Should().BeFalse();
    });

    [Fact]
    public void A_field_whose_text_moves_in_it()
    {
        Node field = default;
        IsKeptUp(() => Div().Child(field = TextField("hello").W(200).H(60).Label("Field")), _ => field.Pl(30).Pt(20));
    }

    [Theory]
    [InlineData(300, 0)]
    [InlineData(0, 300)]
    public void A_bar_that_sticks_above_the_keyboard_as_it_comes_and_goes(float before, float after)
    {
        var bars = new Edges(50, 0, 30, 0);
        IsKeptUp(() => Div().SizeFull().SafeArea(SafeAreaEdges.None).Child(Div().SizeFull().OverflowYScroll().SafeArea().Children(
            Div().H(3000).FlexNone().Label("Long"), Div().H(40).FlexNone().Sticky(bottom: 0).Label("Bar").Child(Div().Size(10).Label("In it")))),
            r => r.Window.SetInsets(new WindowInsets(bars, after)), new WindowInsets(bars, before));
    }

    [Fact]
    public void A_view_out_of_sight_whose_content_shrinks()
    {
        var tall = Signal(1000f);
        Node inner = default;
        IsKeptUp(() => Div().SizeFull().Child(Div().W(300).H(200).OverflowYScroll().Children(Div().H(900).FlexNone(),
            inner = Div().W(200).H(100).FlexNone().OverflowYScroll().Children(Div().H(20).FlexNone().Label("In it"), Div().H(() => tall.Value).FlexNone()))), r =>
        {
            inner.ScrollOffset = new Point(0, 500);
            r.Draw();
            tall.Value = 150;
        });
    }

    [Fact]
    public void A_bar_whose_holder_grows_while_it_sticks()
    {
        var tall = Signal(100f);
        Node view = default;
        IsKeptUp(() => Div().SizeFull().Child(view = Div().W(300).H(200).OverflowYScroll().Children(
            Div().FlexCol().FlexNone().Children(Div().H(30).FlexNone().Sticky(top: 0).Label("Bar"), Div().H(() => tall.Value).FlexNone()), Div().H(2000).FlexNone())), r =>
        {
            view.ScrollOffset = new Point(0, 120);
            r.Draw();
            tall.Value = 400;
        });
    }

    [Fact]
    public void A_box_pinned_to_the_window_and_let_go_where_it_was()
    {
        Node box = default;
        IsKeptUp(() => Div().SizeFull().Child(Div().Absolute().Left(100).Top(100).Size(300).Child(
            box = Div().Absolute().Left(10).Top(10).Size(50).Label("Box").Child(Div().Size(10).Label("In it")))), r =>
        {
            foreach (int times in (int[])[1, 2])
            {
                box.Fixed();
                r.Draw().IsWhole($"pinned {times}");
                box.Absolute();
                r.Draw().IsWhole($"let go {times}");
            }
        });
    }

    public static TheoryData<int> Seeds() => FuzzSeeds.Range(30);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Any_window_that_changes_any_way(int seed) => TestWindow.Run(() =>
    {
        AccessPlacesTests.NeedsAccessKit();
        var rng = new Random(seed);
        var nodes = new List<Node>();
        var fields = new List<Node>();
        var lists = new List<VirtualList<int>>();
        var shown = new List<Signal<bool>>();
        var items = new List<Signal<IReadOnlyList<int>>>();
        var modes = new List<Signal<ModalMode>>();
        var moving = new List<Animated<float>>();
        var texts = new List<Signal<string>>();

        Transform RandomTransform() => (rng.Next(6) switch
        {
            0 => Transform.Scale(0.4f + rng.NextSingle() * 1.4f),
            1 => Transform.Rotate(rng.Next(4) * 90),
            2 => Transform.Scale(rng.Next(2) == 0 ? -1 : 1, 0.5f + rng.NextSingle()),
            3 => Transform.Skew(rng.Next(-30, 30), rng.Next(-20, 20)),
            4 => Transform.Scale(0),
            _ => Transform.Translate(rng.Next(-40, 40), rng.Next(-40, 40)),
        }).About(rng.Next(3) * 0.5f, rng.Next(3) * 0.5f);

        T Added<T>(List<T> to, T it)
        {
            to.Add(it);
            return it;
        }

        Node Make(int depth)
        {
            var n = Added(nodes, Div().FlexNone().W(rng.Next(40, 220)).H(rng.Next(30, 180)).P(rng.Next(8)).Border(rng.Next(3)));
            switch (rng.Next(9))
            {
                case 0: n.Absolute().Left(rng.Next(120)).Top(rng.Next(120)); break;
                case 1: n.Fixed().Left(rng.Next(400)).Top(rng.Next(400)); break;
                case 2: n.Sticky(top: rng.Next(10)); break;
                case 3: n.Sticky(left: rng.Next(10), bottom: 0); break;
                case 4: n.Absolute().Left(rng.Next(700)).Top(rng.Next(700)).Overlay(rng.Next(3), snapToWindow: rng.Next(2) == 0); break;
            }

            switch (rng.Next(5))
            {
                case 0: n.Transform(RandomTransform()); break;
                case 1:
                    var a = Added(moving, new Animated<float>(rng.Next(50)));
                    int how = rng.Next(3);
                    n.Transform(() => how switch { 0 => Transform.Translate(a.Value, -a.Value), 1 => Transform.Rotate(a.Value * 3.6f), _ => Transform.Scale(a.Value / 50) });
                    break;
            }

            if (rng.Next(3) == 0)
            {
                n.OverflowScroll().Child(Div().FlexNone().W(300).H(40));
            }

            if (rng.Next(3) != 0)
            {
                n.Label("Node " + nodes.Count);
            }

            if (rng.Next(3) == 0)
            {
                n.Focusable();
            }

            switch (rng.Next(9))
            {
                case 0:
                    var on = Added(shown, Signal(rng.Next(2) == 0));
                    n.Child(Div().Show(() => on.Value, () => Make(depth - 1)));
                    break;
                case 1:
                    n.For(Added(items, Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, rng.Next(5))])),
                        static i => Div().W(40).H(12).FlexNone().Label("Item " + i).Child(Div().Size(5).Label("Dot")));
                    break;
                case 2:
                    var mode = Added(modes, Signal(ModalMode.None));
                    n.Modal(() => mode.Value);
                    break;
                case 3:
                    n.Child(Added(nodes, Added(fields, rng.Next(3) == 0 ? TextArea("one two\nthree four five").W(100).H(40) : TextField("שלום abc " + nodes.Count).W(80))));
                    break;
                case 4:
                    var list = Added(lists, UI.VirtualList(Added(items, Signal<IReadOnlyList<int>>([.. Enumerable.Range(0, 60)])), 20,
                        static r => Div().H(20).OnClick(static _ => { }).Child(Text(() => $"Row {r.Item}"))));
                    n.Child(list.W(100).H(60));
                    break;
                case 5:
                    var said = Added(texts, Signal("Text " + nodes.Count));
                    n.Child(rng.Next(2) == 0 ? Text(() => said.Value) : Div().Live().Child(Text(() => said.Value)));
                    break;
            }

            for (int i = rng.Next(4); depth > 0 && i > 0; i--)
            {
                n.Child(Make(depth - 1));
            }

            return n;
        }

        using var w = new TestWindow(() => Provide(ReadingDirection, seed % 2 == 0 ? TextDirection.LeftToRight : TextDirection.RightToLeft, () =>
            Div().SizeFull().FlexRow().FlexWrap().Children(Make(3), Make(3), Make(3), Make(3))), Window);
        w.Draw();
        var read = new Read(w).IsWhole("at first");
        var log = new StringBuilder();
        for (int round = 0; round < 60 * FuzzSeeds.Length; round++)
        {
            nodes.RemoveAll(static n => !n.IsAlive);
            fields.RemoveAll(static n => !n.IsAlive);
            var n = nodes[rng.Next(nodes.Count)];
            log.Append(CultureInfo.InvariantCulture, $", {Change(n, round)} {n.Id}");
            for (int k = rng.Next(4); k > 0; k--)
            {
                w.Dispatcher.UseManualTime(w.Dispatcher.Now + Dispatcher.Ticks(TimeSpan.FromMilliseconds(rng.Next(20))));
                w.Dispatcher.RunDue();
                read.Draw();
            }

            if (rng.Next(4) == 0)
            {
                read.Draw().IsWhole($"seed {seed}, round {round}{log}");
                log.Clear();
            }
        }

        string Change(Node n, int round)
        {
            static void Any<T>(List<T> of, Random rng, Action<T> change)
            {
                if (of.Count != 0)
                {
                    change(of[rng.Next(of.Count)]);
                }
            }

            switch (rng.Next(21))
            {
                case 0: n.Transform(rng.Next(3) == 0 ? Transform.Identity : RandomTransform()); return "transform";
                case 1: n.W(rng.Next(40, 220)); return "width";
                case 2: n.Label("Renamed " + round); return "name";
                case 3:
                    foreach (var view in nodes.Where(static n => n.Style.OverflowY == Overflow.Scroll))
                    {
                        view.ScrollOffset = new Point(rng.Next(60), rng.Next(120));
                    }

                    return "scrolls, not";
                case 4: Any(shown, rng, static s => s.Value = !s.Peek()); return "show, not";
                case 5: Any(items, rng, s => s.Value = [.. Enumerable.Range(0, rng.Next(70)).OrderBy(_ => rng.Next())]); return "list, not";
                case 6: Any(modes, rng, static m => m.Value = m.Peek() == ModalMode.None ? ModalMode.HideOthers : ModalMode.None); return "modal, not";
                case 7 or 8:
                    foreach (var a in moving.Where(_ => rng.Next(3) == 0))
                    {
                        a.AnimateTo(rng.Next(-60, 60), TimeSpan.FromMilliseconds(rng.Next(20, 300)));
                    }

                    return "animate, not";
                case 9: Any(fields, rng, static f => f.Focus()); return "focus a field, not";
                case 10: n.Focus(); return "focus";
                case 11: w.Window.Dispatch(new TextInputEvent(new Rune('x'))); return "type, not";
                case 12: w.Window.Dispatch(new KeyDownEvent(rng.Next(2) == 0 ? Key.Left : Key.Home)); return "caret, not";
                case 13: Any(lists, rng, l => l.ScrollToIndex(rng.Next(60))); return "scroll a list, not";
                case 14: Any(texts, rng, s => s.Value = "Text " + rng.Next(5)); return "text, not";
                case 15: w.Host.Resize(new Size(rng.Next(300, 800), rng.Next(300, 800))); return "resize, not";
                case 16: n.ScrollIntoView(); return "into view";
                case 17: n.Hidden(rng.Next(2) == 0); return "hide";
                case 18: _ = rng.Next(2) == 0 ? n.Sticky(top: rng.Next(20)) : n.Overlay(1); return "stick or overlay";
                case 19: n.P(rng.Next(20)); return "padding";
                default: _ = rng.Next(3) switch { 0 => n.Relative(), 1 => n.Absolute(), _ => n.Fixed() }; return $"{n.Style.Position}";
            }
        }
    });
}
