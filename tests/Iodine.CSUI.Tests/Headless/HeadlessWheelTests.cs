using Iodine.CSUI;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// The headless wheel: a column of rows that turns under a finger and stops with one in the middle, how it coasts, gives way
/// at its ends and goes round, what the keys and a screen reader do to it, and that turning it costs nothing.
/// </summary>
public class HeadlessWheelTests
{
    static readonly string[] Names = [.. Enumerable.Range(0, 60).Select(static i => $"Row {i}")];

    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    /// <summary>A wheel of rows 32 high, of which five show, with its nodes.</summary>
    sealed class Rig : IDisposable
    {
        public readonly Signal<int> Row, Count;
        public readonly List<Node> Rows = [];
        public Wheel Wheel = null!;
        public Node Root;
        public readonly TestWindow W;

        public Rig(int row = 5, int count = 20, bool loops = false, ChangeHandler<int>? onChange = null, Func<bool>? disabled = null)
        {
            Row = Signal(row);
            Count = Signal(count);
            W = new TestWindow(() =>
            {
                Wheel = new Wheel(Row, () => Count.Value) { RowText = static i => Names[i], Loops = loops, OnChange = onChange, Disabled = disabled };
                return Div().SizeFull().P(50).Child(Root = Wheel.Root(Wheel.Rows(Div().Relative().W(100).H(160).OverflowHidden().Label("Row"), 7, r =>
                {
                    var node = Div().Absolute().Left(0).Right(0).Top(64).H(32).Transform(() => Transform.Translate(0, r.Place * 32)).Child(Text(() => r.Text));
                    Rows.Add(node);
                    return node;
                })));
            });
        }

        public Point At(float y)
        {
            var box = Root.WindowBounds().Box;
            return new(box.X + box.Width / 2, box.Y + box.Height / 2 + y);
        }

        /// <summary>The text of the row in the middle.</summary>
        public string Middle() => Rows.Single(n => MathF.Abs(n.WindowBounds().Box.Y - Root.WindowBounds().Box.Y - 64) < 1).TextContent();

        public void Rest() => W.Advance(TimeSpan.FromSeconds(3));

        /// <summary>Drags by a finger that moves this far in steps of 16 ms, and lets go still moving or at rest.</summary>
        public void Drag(float by, int steps = 8, bool rest = true)
        {
            W.TouchDown(1, At(0));
            for (int i = 1; i <= steps; i++)
            {
                W.Advance(Ms(16));
                W.TouchMove(1, At(by * i / steps));
            }

            if (rest)
            {
                W.Advance(Ms(200));
            }

            W.TouchUp(1);
        }

        public void Dispose() => W.Dispose();
    }

    [Fact]
    public void A_drag_turns_it_and_it_stops_on_the_nearest_row() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Drag(-32 * 2.3f);
        r.Row.Value.Should().Be(5, "the value changes as it comes to rest");
        r.Wheel.Turning.Should().BeTrue();
        r.Rest();
        r.Row.Value.Should().Be(7);
        r.Wheel.Position.Should().Be(7);
        r.Wheel.Turning.Should().BeFalse();
    });

    [Fact]
    public void Let_go_in_motion_it_coasts_as_far_as_a_view_of_UIKits() => TestWindow.Run(() =>
    {
        using var r = new Rig(count: 60);
        r.Drag(-128, steps: 8, rest: false);
        r.W.Advance(Ms(1000));
        r.Wheel.Turning.Should().BeTrue();
        r.W.Advance(Ms(1100));
        r.Wheel.Turning.Should().BeFalse("it is on its row two seconds later at the latest");
        r.Row.Value.Should().BeInRange(20, 28, "1000 points a second carry it 500 points, near 16 rows, past the 4 of the drag");
    });

    [Fact]
    public void Past_an_end_it_gives_way_less_and_comes_back() => TestWindow.Run(() =>
    {
        using var r = new Rig(row: 1);
        r.W.TouchDown(1, r.At(0)).TouchMove(1, r.At(60)).TouchMove(1, r.At(192));
        r.Wheel.Position.Should().BeInRange(-2.5f, -1);
        r.W.TouchUp(1);
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((0, 0));
    });

    [Fact]
    public void One_that_loops_goes_on_past_its_last_row() => TestWindow.Run(() =>
    {
        using var r = new Rig(row: 19, loops: true);
        r.Drag(-64);
        r.Rest();
        r.Row.Value.Should().Be(1);
        r.Row.Value = 18;
        r.Rest();
        r.Wheel.Position.Should().Be(18, "it goes back the shorter way, three rows");
    });

    [Fact]
    public void A_press_on_a_row_brings_it_to_the_middle_and_a_press_on_a_turning_wheel_stops_it() => TestWindow.Run(() =>
    {
        using var r = new Rig(count: 60);
        r.W.TouchDown(1, r.At(32)).TouchUp(1);
        r.Rest();
        r.Row.Value.Should().Be(6);

        r.Drag(-128, rest: false);
        r.W.Advance(Ms(100));
        float at = r.Wheel.Position;
        r.W.TouchDown(1, r.At(64));
        r.W.Advance(Ms(300));
        r.Wheel.Position.Should().Be(at, "held, it stays");
        r.W.TouchUp(1);
        r.Rest();
        r.Row.Value.Should().Be((int)MathF.Round(at), "it is left on the row it was stopped at, not on the one pressed");
    });

    [Fact]
    public void The_keys_and_a_mouses_wheel_step_it() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.Root.Focus();
        foreach (var (key, row) in new[] { (Key.Down, 6), (Key.Down, 7), (Key.Up, 6), (Key.PageDown, 11), (Key.End, 19), (Key.Down, 19), (Key.PageUp, 14), (Key.Home, 0), (Key.Up, 0) })
        {
            r.W.Key(key);
            r.Row.Value.Should().Be(row, $"{key} chooses at once");
        }

        r.Rest();
        r.Wheel.Position.Should().Be(0);
    });

    [Fact]
    public void A_screen_reader_hears_the_row_and_steps_it() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        var node = r.W.Get(Role.SpinButton, "Row");
        node.Value.Should().Be("Row 5");
        r.W.Do(node, AccessAction.Increment);
        r.Row.Value.Should().Be(6);
        r.W.Do(node, AccessAction.Decrement).Do(node, AccessAction.Decrement);
        r.W.Get(Role.SpinButton, "Row").Value.Should().Be("Row 4");
    });

    [Fact]
    public void Rows_go_where_others_left_and_there_are_none_past_the_ends() => TestWindow.Run(() =>
    {
        using var r = new Rig(row: 1);
        string[] Shown() => [.. r.Rows.Where(static n => !n.Style.Hidden).Select(static n => n.TextContent()).Order(StringComparer.Ordinal)];
        Shown().Should().Equal("Row 0", "Row 1", "Row 2", "Row 3", "Row 4");
        r.Row.Value = 10;
        r.Rest();
        Shown().Should().Equal("Row 10", "Row 11", "Row 12", "Row 13", "Row 7", "Row 8", "Row 9");
        r.Rows.Should().HaveCount(7);
    });

    [Fact]
    public void Fewer_rows_leave_it_on_the_last() => TestWindow.Run(() =>
    {
        using var r = new Rig(row: 19);
        r.Count.Value = 10;
        r.Rest();
        r.Wheel.Position.Should().Be(9);
        r.Row.Value.Should().Be(9);
    });

    [Fact]
    public void A_change_that_is_refused_turns_it_back() => TestWindow.Run(() =>
    {
        var asked = new List<(int, ChangeReason)>();
        using var r = new Rig(onChange: (row, ref details) =>
        {
            asked.Add((row, details.Reason));
            details.Cancel();
        });
        r.Drag(-64);
        r.Rest();
        asked.Should().Equal((7, ChangeReason.Drag));
        (r.Row.Value, r.Wheel.Position).Should().Be((5, 5));
    });

    [Fact]
    public void A_flick_goes_on_when_the_rows_are_counted_again() => TestWindow.Run(() =>
    {
        using var r = new Rig(count: 60);
        r.Drag(-128, rest: false);
        r.W.Advance(Ms(100));
        r.Count.Value = 58;
        r.Rest();
        r.Row.Value.Should().BeInRange(20, 28, "the row it was going to is still there");

        r.Drag(-128, rest: false);
        r.W.Advance(Ms(100));
        r.Count.Value = 30;
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((29, 29), "the row it was going to is gone, so it goes to the last");
    });

    [Fact]
    public void One_that_loops_shows_the_same_row_when_there_are_fewer() => TestWindow.Run(() =>
    {
        using var r = new Rig(row: 25, count: 31, loops: true);
        r.Drag(-32 * 9);
        r.Rest();
        r.Row.Value.Should().Be(3, "it went past the last of 31");
        r.Count.Value = 28;
        r.Rest();
        (r.Row.Value, r.Middle()).Should().Be((3, "Row 3"));

        r.Drag(-128, rest: false);
        r.W.Advance(Ms(100));
        float before = r.Wheel.Position;
        r.Count.Value = 30;
        r.Wheel.Position.Should().BeApproximately(before, 0.01f, "it doesn't jump");
        r.Rest();
        r.Row.Value.Should().BeInRange(17, 26);
    });

    [Fact]
    public void A_change_that_is_always_refused_asks_once_when_there_are_fewer_rows() => TestWindow.Run(() =>
    {
        int asked = 0;
        using var r = new Rig(row: 19, onChange: (_, ref details) =>
        {
            asked++;
            details.Cancel();
        });
        r.Count.Value = 10;
        r.Rest();
        (r.Row.Value, r.Wheel.Position, asked).Should().Be((19, 9, 1), "it shows the nearest there is, and leaves the app's row alone");
        r.Root.Focus();
        r.W.Key(Key.Up);
        r.Rest();
        (r.Row.Value, r.Wheel.Position, asked).Should().Be((19, 9, 2));
        r.Count.Value = 20;
        r.Rest();
        (r.Row.Value, r.Wheel.Position, asked).Should().Be((19, 19, 2), "the app's row is there again");
    });

    [Theory]
    [InlineData(-1, 0), InlineData(25, 19)]
    public void A_row_there_isnt_is_shown_as_the_nearest_and_left_as_it_is(int row, int at) => TestWindow.Run(() =>
    {
        using var r = new Rig(row: row);
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((row, at), "building a wheel never writes the app's value");
        r.Row.Value = 4;
        r.Rest();
        r.Row.Value = row;
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((row, at), "nor does following it");
        r.W.TouchDown(1, r.At(0)).TouchUp(1);
        r.Rest();
        r.Row.Value.Should().Be(at, "a press on the row chooses it");
    });

    [Theory]
    [InlineData(25, Key.Up, 18), InlineData(25, Key.Down, 19), InlineData(-1, Key.Down, 1), InlineData(-1, Key.Up, 0)]
    public void A_step_from_a_row_there_isnt_goes_from_the_one_it_shows(int row, Key key, int to) => TestWindow.Run(() =>
    {
        using var r = new Rig(row: row);
        r.Rest();
        r.Root.Focus();
        r.W.Key(key);
        r.Rest();
        r.Row.Value.Should().Be(to);
    });

    [Theory]
    [InlineData(false), InlineData(true)]
    public void It_goes_where_the_app_sets_it_under_a_resting_finger(bool turning) => TestWindow.Run(() =>
    {
        using var r = new Rig(count: 60);
        if (turning)
        {
            r.Drag(-128, rest: false);
            r.W.Advance(Ms(100));
        }

        r.W.TouchDown(1, r.At(32));
        r.W.Advance(Ms(50));
        r.Row.Value = 12;
        r.Rest();
        r.Wheel.Position.Should().Be(12);
        r.W.TouchUp(1);
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((12, 12), "lifting the finger isn't a press on a row that came under it");

        r.W.TouchDown(1, r.At(0));
        r.Row.Value = 30;
        r.W.Advance(Ms(16));
        r.W.TouchUp(1);
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((30, 30), "lifted on the way, it goes on");
    });

    [Fact]
    public void A_finger_that_drags_keeps_it_from_the_app() => TestWindow.Run(() =>
    {
        using var r = new Rig();
        r.W.TouchDown(1, r.At(0)).TouchMove(1, r.At(-32)).TouchMove(1, r.At(-64));
        r.Row.Value = 12;
        r.W.Advance(Ms(200));
        r.Wheel.Position.Should().Be(7);
        r.W.TouchUp(1);
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((7, 7));
    });

    [Theory]
    [InlineData("coast"), InlineData("drag"), InlineData("trackpad")]
    public void One_disabled_as_it_turns_goes_back_and_chooses_nothing(string how) => TestWindow.Run(() =>
    {
        var off = Signal(false);
        using var r = new Rig(count: 60, disabled: () => off.Value);
        switch (how)
        {
            case "coast":
                r.Drag(-128, rest: false);
                break;
            case "drag":
                r.W.TouchDown(1, r.At(0)).TouchMove(1, r.At(-32)).TouchMove(1, r.At(-96));
                break;
            default:
                r.W.Window.Dispatch(new ScrollWheelEvent(r.At(0), new Point(0, -100), Precise: true));
                break;
        }

        r.W.Advance(Ms(50));
        r.Wheel.Position.Should().BeGreaterThan(6);
        off.Value = true;
        r.W.Advance(Ms(50));
        if (how == "drag")
        {
            r.W.TouchMove(1, r.At(-128)).TouchUp(1);
        }

        r.Rest();
        (r.Row.Value, r.Wheel.Position, r.Wheel.Turning).Should().Be((5, 5, false));
        r.Row.Value = 9;
        r.Rest();
        r.Wheel.Position.Should().Be(9, "it still goes where the app sets it");
    });

    [Fact]
    public void A_disabled_one_doesnt_turn() => TestWindow.Run(() =>
    {
        using var r = new Rig(disabled: static () => true);
        r.Drag(-64);
        r.W.TouchDown(1, r.At(32)).TouchUp(1);
        FluentActions.Invoking(() => r.W.Do(r.W.Get(Role.SpinButton, "Row"), AccessAction.Increment)).Should().Throw<InvalidOperationException>("nothing takes it");
        r.Rest();
        (r.Row.Value, r.Wheel.Position).Should().Be((5, 5));
    });

    [Fact]
    public void Someone_who_asks_for_less_motion_sees_it_jump() => TestWindow.Run(() =>
    {
        Preferences.ReduceMotion = true;
        using var r = new Rig();
        r.Row.Value = 12;
        r.W.Draw();
        r.Wheel.Position.Should().Be(12);
    });

    [Fact]
    public void A_finger_feels_each_row_that_passes_and_a_mouse_none() => TestWindow.Run(() =>
    {
        var felt = new List<Haptic>();
        PlatformConventions.Current = TestWindow.Conventions with { TouchFeedback = true };
        Haptics.t_heard = (haptic, _) => felt.Add(haptic);
        try
        {
            using var r = new Rig();
            r.Drag(-96);
            r.Rest();
            felt.Should().Equal(Haptic.Selection, Haptic.Selection, Haptic.Selection);
            felt.Clear();
            r.W.Drag(r.At(0), r.At(64));
            r.Rest();
            r.Row.Value.Should().Be(6);
            felt.Should().BeEmpty();
        }
        finally { Haptics.t_heard = null; }
    });

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        /// <summary>Turning a wheel under a finger, and the frames of one that coasts, allocate nothing.</summary>
        [Theory]
        [InlineData("drag"), InlineData("coast")]
        public void Turning_allocates_nothing(string scenario) => TestWindow.Run(() =>
        {
            using var r = new Rig(count: 60, loops: true);
            r.W.TouchDown(1, r.At(0)).TouchMove(1, r.At(20));
            Action<int> step = i => r.W.TouchMove(1, r.At(i % 80 < 40 ? 20 - i % 40 * 4 : -140 + i % 40 * 4));
            if (scenario == "coast")
            {
                r.W.TouchUp(1);
                step = i =>
                {
                    if (i % 30 == 0)
                    {
                        r.Row.Value = i % 60 == 0 ? 30 : 5;
                    }

                    r.W.Advance(TimeSpan.FromMilliseconds(1000 / 60.0));
                };
            }

            long bytes = Allocation.Steady(step, 240, 240);
            (bytes == 0).Should().BeTrue($"{scenario}: {bytes} bytes over 240 steps");
        });
    }
}
