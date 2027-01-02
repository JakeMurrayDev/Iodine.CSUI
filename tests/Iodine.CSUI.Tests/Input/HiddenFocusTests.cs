using System.Text;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What had focus stops showing, or is taken out of the window: it hears that it lost focus, once, nothing typed reaches it
/// any more, and Tab goes on from where it was.
/// </summary>
public sealed class HiddenFocusTests
{
    static Node Stop(string name) => Div().H(20).Focusable().Label(name);

    static string? At(TestWindow w) => w.Tree.Focus?.Name;

    /// <summary>The ways an app has of making what a node holds go away.</summary>
    public static TheoryData<string> Ways =>
        ["hidden", "hidden around", "hidden by a signal", "hidden set", "hidden by its style", "hidden by a state", "hidden part", "show", "show value", "for", "for one", "suspense", "boundary"];

    /// <summary>A node holding what <paramref name="field"/> makes, which goes away in one of the <see cref="Ways"/> when <paramref name="here"/> turns off.</summary>
    static Node Leaving(string way, Signal<bool> here, Func<Node> field)
    {
        Node made = default;
        switch (way)
        {
            case "hidden": return Div().Child(field().Hidden(() => !here.Value));
            case "hidden around": return Div().Child(Div().Hidden(() => !here.Value).Child(Div().Child(field())));
            case "hidden by a signal":
                var gone = Signal(false);
                return Div().Child(field().Hidden(gone)).Bind(() => here.Value, (_, on) => gone.Value = !on);
            case "hidden set": return Div().Child(made = field()).Bind(() => here.Value, (_, on) => made.Hidden(!on));
            case "hidden by its style": return Div().Child(made = Div().Child(field())).Bind(() => here.Value, (_, on) => made.StyleRef.Hidden = !on);
            case "hidden by a state": return Div().Child(Div().State(NodeStates.Ending, () => !here.Value).When(NodeStates.Ending, static s => s.Hidden()).Child(field()));
            case "hidden part": return Div().Child(Div().Hover(static s => s.Bg(Rgba.Black)).PartHidden(() => !here.Value).Child(field()));
            case "show": return Div().Show(() => here.Value, field);
            case "show value": return Div().Show(() => here.Value ? "x" : null, _ => Div().Child(field()));
            case "for": return Div().For(() => here.Value ? (int[])[1] : [], _ => Div().Child(field()));
            case "for one": return Div().For(() => here.Value ? (int[])[1, 2, 3, 4] : [1, 4], i => i == 3 ? Div().Child(field()) : Div().H(5));
            case "suspense":
                var load = new TaskCompletionSource<string>();
                var loading = Resource(() => here.Value ? null : (int?)1, (int? _, CancellationToken _) => load.Task);
                return Div().Suspense(() => Div().Children(Text(() => loading.Value ?? "-"), field()), () => Div().H(5));
            case "boundary":
                return Div().ErrorBoundary(() => Div().Children(Text(() => here.Value ? "-" : throw new InvalidOperationException("broken")), field()), (_, _) => Div().H(5));
            default: throw new ArgumentOutOfRangeException(nameof(way), way, null);
        }
    }

    [Theory, MemberData(nameof(Ways))]
    public void A_field_that_goes_away_hears_once_that_it_lost_focus(string way) => TestWindow.Run(() =>
    {
        var here = Signal(true);
        var text = Signal("a");
        var heard = new List<bool>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Stop("Before"), Leaving(way, here, () => field = TextField(text).Label("Name").OnFocus(heard.Add)), Stop("After")));
        w.Click(field).Type("b");
        text.Value.Should().Be("ab");
        heard.Should().Equal(true);

        here.Value = false;
        w.Draw();
        w.Type("c").Draw();

        heard.Should().Equal([true, false], "it lost focus, and hears so once");
        text.Value.Should().Be("ab", "nothing typed reaches a field no one sees");
        w.Focused.IsAlive.Should().BeFalse("nothing around it takes focus");
        At(w).Should().BeNull();
        w.Host.TextInput.Should().BeFalse("the input method and the on-screen keyboard go with the field");
    });

    [Theory, MemberData(nameof(Ways))]
    public void What_is_typed_before_the_next_frame_reaches_no_field_that_went_away(string way) => TestWindow.Run(() =>
    {
        if (way == "hidden by a state")
        {
            return;
        }

        var here = Signal(true);
        var text = Signal("a");
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Child(Leaving(way, here, () => field = TextField(text).Label("Name"))));
        w.Click(field);
        here.Value = false;
        w.Window.Dispatch(new TextInputEvent(new Rune('c'))).Should().BeFalse();
        text.Value.Should().Be("a");
    });

    [Theory, MemberData(nameof(Ways))]
    public void Tab_goes_on_from_where_what_went_away_was(string way) => TestWindow.Run(() =>
    {
        foreach (bool backward in new[] { false, true })
        {
            var here = Signal(true);
            Node field = default;
            using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
                Stop("First"), Stop("Before"), Leaving(way, here, () => field = TextField("").Label("Name")), Stop("After"), Stop("Last")));
            w.Click(field);
            here.Value = false;
            w.Draw();
            w.Tab(backward);
            At(w).Should().Be(backward ? "Before" : "After");
        }
    });

    [Theory, MemberData(nameof(Ways))]
    public void Focus_goes_to_the_nearest_node_around_that_takes_it_and_Tab_on_from_inside_it(string way) => TestWindow.Run(() =>
    {
        var here = Signal(true);
        var around = new List<bool>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Stop("First"),
            Div().Focusable().Label("Around").OnFocus(around.Add).FlexCol().Children(Stop("Before"), Leaving(way, here, () => field = TextField("").Label("Name")), Stop("After")),
            Stop("Last")));
        w.Click(field);
        here.Value = false;
        w.Draw();
        At(w).Should().Be("Around");
        around.Should().Equal(true);
        w.Tab();
        At(w).Should().Be("After", "Tab goes on from where the field was, not from the start of what holds it");
        w.Tab(backward: true).Tab(backward: true);
        At(w).Should().Be("Around", "what Tab went on from is done with once focus moved");
    });

    [Theory, MemberData(nameof(Ways))]
    public void A_field_that_saves_as_it_loses_focus_saves_what_was_typed_and_composed(string way) => TestWindow.Run(() =>
    {
        var here = Signal(true);
        var text = Signal("a");
        var saved = new List<string>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Child(
            Leaving(way, here, () => field = TextField(text).Label("Name").OnFocus(on =>
            {
                if (!on)
                {
                    saved.Add(text.Value);
                }
            }))));
        w.Click(field);
        w.Window.Dispatch(new CompositionEvent("にほ", 2, 0)).Should().BeTrue();
        here.Value = false;
        w.Draw();
        w.Window.Dispatch(new CompositionEvent(""));
        w.Draw();
        saved.Should().Equal(["aにほ"], "what was being composed is kept, as it is when focus moves on");
        text.Value.Should().Be("aにほ");
    });

    [Theory, MemberData(nameof(Ways))]
    public void Where_the_app_moves_focus_in_the_same_step_is_where_it_goes(string way) => TestWindow.Run(() =>
    {
        foreach (bool first in new[] { false, true })
        {
            var here = Signal(true);
            var heard = new List<bool>();
            Node field = default, other = default;
            using var w = new TestWindow(() => Div().SizeFull().Focusable().Label("Around").FlexCol().Children(
                Leaving(way, here, () => field = TextField("").Label("Name").OnFocus(heard.Add)),
                Stop("Between"), other = Stop("Other"), Stop("Next")));
            w.Click(field);
            using (BatchScope())
            {
                if (first)
                {
                    other.Focus();
                }

                here.Value = false;
                if (!first)
                {
                    other.Focus();
                }
            }

            w.Draw();
            At(w).Should().Be("Other");
            heard.Should().Equal(true, false);
            w.Tab();
            At(w).Should().Be("Next", "Tab goes on from what has focus now");
        }
    });

    [Fact]
    public void An_effect_that_moves_focus_after_what_had_it_went_has_its_way() => TestWindow.Run(() =>
    {
        var editing = Signal(true);
        var heard = new List<bool>();
        Node field = default, edit = default;
        using var w = new TestWindow(() => Div().SizeFull().Focusable().Label("Around").FlexCol()
            .Show(() => editing.Value, () => field = TextField("").OnFocus(heard.Add))
            .Child(edit = Stop("Edit"))
            .Bind(() => editing.Value, (_, on) =>
            {
                if (!on)
                {
                    edit.Focus();
                }
            }));
        w.Click(field);
        editing.Value = false;
        w.Focused.Should().Be(edit);
        w.Draw();
        w.Focused.Should().Be(edit);
        heard.Should().Equal(true, false);
    });

    [Fact]
    public void The_handler_that_hears_of_it_can_move_focus_but_not_back_into_what_is_going() => TestWindow.Run(() =>
    {
        foreach (string way in new[] { "hidden around", "show", "for one" })
        {
            foreach (bool back in new[] { false, true })
            {
                var here = Signal(true);
                int lost = 0;
                Node field = default, other = default;
                using var w = new TestWindow(() => Div().SizeFull().Focusable().Label("Around").FlexCol().Children(
                    Leaving(way, here, () =>
                    {
                        var made = TextField("").Label("Name");
                        field = made;
                        return made.OnFocus(on =>
                        {
                            if (!on)
                            {
                                lost++;
                                (back ? made : other).Focus();
                            }
                        });
                    }),
                    other = Stop("Other")));
                w.Click(field);
                here.Value = false;
                w.Draw();
                w.Draw();
                At(w).Should().Be(back ? "Around" : "Other", way);
                lost.Should().Be(1, way);
            }
        }
    });

    [Fact]
    public void Its_states_and_its_ring_go_with_the_focus() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        Node button = default, holder = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Child(
            holder = Div().When(NodeStates.FocusWithin, static s => s.Bg(Rgba.Black)).Child(
                button = Stop("Save").When(NodeStates.Focused, static s => s.Bg(Rgba.White)).Hidden(hidden))));
        w.Tab();
        (button.States & (NodeStates.Focused | NodeStates.FocusVisible)).Should().Be(NodeStates.Focused | NodeStates.FocusVisible);
        hidden.Value = true;
        w.Draw();
        button.States.Should().Be(NodeStates.None);
        holder.States.Should().Be(NodeStates.None);
        hidden.Value = false;
        w.Draw();
        button.States.Should().Be(NodeStates.None, "showing again doesn't give it focus back");
        w.Focused.IsAlive.Should().BeFalse();
    });

    [Fact]
    public void Removing_what_had_focus_leaves_no_focus_state_behind_when_the_app_moves_focus_at_once() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        Node button = default, holder = default, other = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            holder = Div().When(NodeStates.FocusWithin, static s => s.Bg(Rgba.Black)).Show(() => shown.Value, () => button = Stop("Save")),
            other = Stop("Other")));
        button.Focus();
        w.Draw();
        holder.States.Should().Be(NodeStates.FocusWithin);
        shown.Value = false;
        other.Focus();
        w.Draw();
        holder.States.Should().Be(NodeStates.None);
    });

    [Fact]
    public void A_node_given_focus_while_hidden_keeps_it_as_it_shows() => TestWindow.Run(() =>
    {
        var hidden = Signal(true);
        var heard = new List<bool>();
        Node field = default, button = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            button = Stop("Edit").OnClick(_ =>
            {
                field.Focus();
                hidden.Value = false;
            }),
            Div().Hidden(hidden).Child(field = TextField("").Label("Name").OnFocus(heard.Add))));
        w.Click(button);
        w.Draw();
        At(w).Should().Be("Name");
        heard.Should().Equal(true);
    });

    [Fact]
    public void What_is_hidden_and_shown_again_before_the_frame_keeps_focus() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        var heard = new List<bool>();
        Node field = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(Div().Hidden(hidden).Child(field = TextField("").Label("Name").OnFocus(heard.Add))));
        w.Click(field);
        hidden.Value = true;
        hidden.Value = false;
        w.Draw();
        At(w).Should().Be("Name");
        heard.Should().Equal(true);
    });

    [Fact]
    public void A_tabs_panel_kept_while_hidden_gives_up_focus_and_Tab_goes_on_in_the_one_that_shows() => TestWindow.Run(() =>
    {
        var chosen = Signal("one");
        var text = Signal("");
        var heard = new List<bool>();
        Node field = default;
        using var w = new TestWindow(() =>
        {
            var tabs = new Tabs<string>(chosen);
            var root = tabs.Root(Div().SizeFull().FlexCol()).Child(tabs.List(Div().FlexRow()).Children(
                tabs.Tab(Div().W(60).H(20).Label("One"), "one"), tabs.Tab(Div().W(60).H(20).Label("Two"), "two")));
            tabs.Panel(root, "one", () => Div().Child(field = TextField(text).Label("Name").OnFocus(heard.Add)), PanelMount.Always);
            return tabs.Panel(root, "two", () => Div().Child(TextField("").Label("Town")), PanelMount.Always);
        });
        w.Click(field).Type("a");
        chosen.Value = "two";
        w.Advance(TimeSpan.FromMilliseconds(50));
        w.Type("b");
        text.Value.Should().Be("a");
        heard.Should().Equal(true, false);
        w.Tab();
        w.Focused.Should().Be(w.Get(Role.TabPanel).Node, "the panel that shows now comes after the one that had focus");
        w.Tab();
        At(w).Should().Be("Town");
    });

    [Fact]
    public void Tab_goes_on_from_there_though_more_around_it_goes() => TestWindow.Run(() =>
    {
        foreach (bool backward in new[] { false, true })
        {
            var rows = Signal<IReadOnlyList<string>>(["a", "b", "c", "d"]);
            var shown = Signal(true);
            using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
                Stop("Before"),
                Div().Show(() => shown.Value, () => Div().For(() => rows.Value, Stop)),
                Stop("After")));
            w.GetByText("c").Node.Focus();
            rows.Value = ["a", "b", "d"];
            w.Draw();
            rows.Value = ["a", "d"];
            w.Draw();
            w.Tab(backward);
            At(w).Should().Be(backward ? "a" : "d");

            w.GetByText("d").Node.Focus();
            rows.Value = ["a"];
            shown.Value = false;
            w.Draw();
            w.Tab(backward);
            At(w).Should().Be(backward ? "Before" : "After");
        }
    });

    [Fact]
    public void Tab_wraps_from_the_end_when_what_went_away_came_last() => TestWindow.Run(() =>
    {
        foreach (bool backward in new[] { false, true })
        {
            var shown = Signal(true);
            Node last = default;
            using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(Stop("First"), Stop("Middle"), Stop("Before"))
                .Show(() => shown.Value, () => last = Stop("Gone")));
            last.Focus();
            shown.Value = false;
            w.Draw();
            w.Tab(backward);
            At(w).Should().Be(backward ? "Before" : "First");
        }
    });

    [Fact]
    public void What_takes_the_place_of_what_went_is_the_next_Tab_stop() => TestWindow.Run(() =>
    {
        var editing = Signal(false);
        Node edit = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Stop("Before"),
            Div().Show(() => editing.Value, () => TextField("").Label("Name"), () => edit = Stop("Edit")),
            Stop("After")));
        edit.Focus();
        editing.Value = true;
        w.Draw();
        w.Focused.IsAlive.Should().BeFalse();
        w.Tab();
        At(w).Should().Be("Name");
    });

    [Fact]
    public void A_press_on_nothing_ends_where_Tab_would_have_gone_on() => TestWindow.Run(() =>
    {
        var shown = Signal(true);
        Node gone = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Stop("First"), Stop("Before"), Div().Show(() => shown.Value, () => gone = Stop("Gone")), Stop("After"), Div().Flex1()));
        gone.Focus();
        shown.Value = false;
        w.Draw();
        w.Click(new Point(200, 250));
        w.Tab();
        At(w).Should().Be("First");
    });

    [Fact]
    public void An_error_as_the_focus_goes_leaves_the_removal_whole_and_reaches_the_boundary_around() => TestWindow.Run(() =>
    {
        foreach (string way in new[] { "hidden", "show", "for" })
        {
            var here = Signal(true);
            Node field = default;
            using var w = new TestWindow(() => Div().SizeFull().ErrorBoundary(
                () => Leaving(way, here, () => field = TextField("").OnFocus(on =>
                {
                    if (!on)
                    {
                        throw new InvalidOperationException("can't save");
                    }
                })),
                (error, _) => Text(error.Message).Label(error.Message)));
            w.Click(field);
            here.Value = false;
            w.Draw();
            w.GetByText("can't save").Should().NotBeNull();
            w.Window.CheckInvariants();
        }

        var shown = Signal(true);
        Node alone = default, root = default;
        var u = new TestWindow(() => root = Div().SizeFull().Show(() => shown.Value, () => alone = TextField("").OnFocus(on =>
        {
            if (!on)
            {
                throw new InvalidOperationException("can't save");
            }
        })));
        u.Click(alone);
        FluentActions.Invoking(() =>
        {
            shown.Value = false;
            u.Draw();
        }).Should().Throw<InvalidOperationException>().WithMessage("can't save", "without a boundary the app hears of it");
        root.ChildNodes.Should().BeEmpty("the field went all the same");
        u.Draw();
        u.Dispose();
    });

    /// <summary>A handler that fails, as one that saves a field may, leaves focus where it shows, and everything else told.</summary>
    [Theory]
    [InlineData("leaving"), InlineData("arriving"), InlineData("both")]
    public void Focus_moves_whole_though_a_handler_fails(string who) => TestWindow.Run(() =>
    {
        foreach (bool boundary in new[] { false, true })
        {
            List<string> heard = [];
            Node a = default, b = default;
            Node Named(string name, bool fails) => Div().H(20).Focusable().Label(name).OnFocus(on =>
            {
                heard.Add($"{name} {on}");
                if (fails && on == (name == "b"))
                {
                    throw new InvalidOperationException(name + " can't");
                }
            });
            Node Both() => Div().Children(a = Named("a", who != "arriving"), b = Named("b", who != "leaving"));
            using var w = new TestWindow(() => Div().SizeFull().Child(boundary ? Div().ErrorBoundary(Both, static (e, _) => Text(e.Message)) : Both()));
            a.Focus();
            heard.Clear();
            var moves = FluentActions.Invoking(() => b.Focus());
            if (boundary)
            {
                moves.Should().NotThrow();
                heard.Take(2).Should().Equal("a False", "b True");
                w.Draw();
                w.GetByText(who == "arriving" ? "b can't" : "a can't").Should().NotBeNull();
                continue;
            }

            moves.Should().Throw<InvalidOperationException>().WithMessage(who == "arriving" ? "b can't" : "a can't");
            heard.Should().Equal("a False", "b True");
            (a.IsFocused, b.IsFocused).Should().Be((false, true));
            w.Focused.Should().Be(b);
            w.Draw();
            w.Window.CheckInvariants();
        }
    });

    [Fact]
    public void A_popup_that_closes_gives_focus_back_and_its_field_hears_once() => TestWindow.Run(() =>
    {
        foreach (bool keepMounted in new[] { false, true })
        {
            var heard = new List<bool>();
            Node trigger = default, field = default;
            var popover = new Popover();
            using var w = new TestWindow(() => Div().SizeFull().P(50).FlexCol().ItemsStart().Children(
                popover.Trigger(trigger = Div().W(80).H(30).Label("Open")),
                popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(Div().W(120).H(40)
                    .Transition(StyleProps.Opacity, TimeSpan.FromMilliseconds(100)).When(NodeStates.Ending, static s => s.Opacity(0))
                    .Child(field = TextField("").Label("Name").OnFocus(heard.Add)))), keepMounted)));
            w.Click(trigger).Advance(TimeSpan.FromMilliseconds(200));
            field.Focus();
            heard.Should().Equal(true);
            w.Key(Key.Escape);
            w.Focused.Should().Be(trigger);
            w.Advance(TimeSpan.FromMilliseconds(300));
            w.Focused.Should().Be(trigger);
            heard.Should().Equal(true, false);
        }
    });

    [Fact]
    public void A_screen_taken_from_the_path_tells_what_had_focus_in_it() => TestWindow.Run(() =>
    {
        var heard = new List<bool>();
        var path = new ScreenPath<string>("A", "B");
        Node field = default;
        using var w = new TestWindow(() => new ScreenStack<string>(path, s => s.Value == "B" ? Div().SizeFull().Child(field = TextField("").Label("Name").OnFocus(heard.Add)) : Div().SizeFull().Child(Stop("A stop")))
            .Host(Div().SizeFull()), new Size(400, 800));
        field.Focus();
        path.Pop();
        w.Advance(TimeSpan.FromSeconds(2));
        heard.Should().Equal(true, false);
    });

    [Fact]
    public void Assistive_technology_that_moved_focus_finds_it_where_it_went() => TestWindow.Run(() =>
    {
        var hidden = Signal(false);
        Node around = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(around = Div().Role(Role.Group).Focusable().Label("Filters").Child(
            Div().Hidden(hidden).Child(Div().H(20).Role(Role.Button).Label("Clear").Focusable().OnClick(_ => hidden.Value = true)))));
        var clear = w.Get(Role.Button, "Clear");
        w.Do(clear, AccessAction.Focus);
        w.Tree.Focus!.Name.Should().Be("Clear");
        w.Do(clear, AccessAction.Click);
        w.Tree.Focus!.Node.Should().Be(around);
        w.Get(Role.Group, "Filters").States.Should().HaveFlag(AccessStates.Focused);
    });

    [Fact]
    public void Tab_goes_on_in_a_popup_and_on_from_what_follows_its_trigger() => TestWindow.Run(() =>
    {
        foreach (bool backward in new[] { false, true })
        {
            var shown = Signal(true);
            Node trigger = default, gone = default;
            var popover = new Popover();
            using var w = new TestWindow(() => Div().SizeFull().P(50).FlexCol().ItemsStart().Children(
                popover.Trigger(trigger = Div().W(80).H(30).Label("Open")),
                popover.Portal(() => popover.Positioner(Div()).Child(popover.Popup(Div().W(120).H(80)).Children(
                    Stop("In one"), Div().Show(() => shown.Value, () => gone = Stop("Gone")), Stop("In two")))),
                Stop("After")));
            w.Click(trigger).Advance(TimeSpan.FromMilliseconds(300));
            gone.Focus();
            shown.Value = false;
            w.Draw();
            w.Tab(backward);
            At(w).Should().Be(backward ? "In one" : "In two");
        }
    });

    [Fact]
    public void Tab_goes_on_from_a_control_that_was_disabled() => TestWindow.Run(() =>
    {
        var busy = Signal(false);
        var heard = new List<bool>();
        Node save = default;
        using var w = new TestWindow(() => Div().SizeFull().FlexCol().Children(
            Stop("First"), save = Stop("Save").OnFocus(heard.Add).OnClick(_ => busy.Value = true).Disabled(() => busy.Value), Stop("After")));
        w.Click(save);
        w.Draw();
        w.Focused.IsAlive.Should().BeFalse();
        heard.Should().Equal(true, false);
        w.Tab();
        At(w).Should().Be("After");
    });

    /// <summary>Hiding what has focus, moving it on and going on with Tab cost no memory, and nothing at all happens where nothing is hidden.</summary>
    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void Focus_that_moves_out_of_what_is_hidden_allocates_nothing() => TestWindow.Run(() =>
        {
            var hidden = Signal(false);
            Node field = default;
            int lost = 0;
            using var w = new TestWindow(() => Div().SizeFull().Focusable().Label("Around").FlexCol().Children(
                Stop("Before"),
                Div().Hidden(hidden).Child(field = TextField("").Label("Name").OnFocus(on => lost += on ? 0 : 1)),
                Stop("After")));
            int steps = 0;
            w.CheckAllocations(i =>
            {
                steps++;
                hidden.Value = false;
                field.Focus();
                w.Window.Draw();
                hidden.Value = true;
                w.Window.Draw();
                w.Window.Dispatch(new KeyDownEvent(Key.Tab));
            });
            lost.Should().Be(steps);
            At(w).Should().Be("After");
        });
    }
}
