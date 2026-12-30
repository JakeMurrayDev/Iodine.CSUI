namespace Iodine.CSUI.Tests;

/// <summary>What a tablet's driver says of its pen, part by part, as the events a window hears.</summary>
public class PenTrackerTests
{
    readonly List<string> _heard = [];
    readonly PenTracker _pen;

    public PenTrackerTests() => _pen = new PenTracker((e, when) => _heard.Add(Say(e) + $" #{when}"));

    static string Say(InputEvent e) => e switch
    {
        MouseMoveEvent m => $"move {m.Position.X} [{Say(m.Pen!)}]",
        MouseDownEvent d => $"down {d.Button} {d.Position.X} x{d.ClickCount} [{Say(d.Pen!)}]",
        MouseUpEvent u => $"up {u.Button} {u.Position.X}{(u.IsCanceled ? " canceled" : "")} [{Say(u.Pen!)}]",
        PointerLeaveEvent => "leave",
        _ => "?",
    };

    static string Say(PenInput pen) => string.Join(" ", pen.Samples.ToArray().Select(s => $"{s.Position.X}@{s.Pressure}")) + (pen.IsEraser ? " eraser" : "");

    void At(ulong moment, Action says)
    {
        _pen.At(moment, (long)moment * 10);
        says();
    }

    [Fact]
    public void The_samples_of_moves_between_frames_come_with_one_move()
    {
        At(1, () => { _pen.Move(new(1, 0)); _pen.Hover(0.5f); });
        At(2, () => _pen.Move(new(2, 0)));
        At(3, () => _pen.Move(new(3, 0)));
        _heard.Should().BeEmpty("nothing is said until the frame");
        _pen.Waits.Should().BeTrue();
        _pen.Flush();
        _heard.Should().Equal("move 3 [1@0 2@0 3@0] #30");
        _pen.Waits.Should().BeFalse();
        _pen.Flush();
        _heard.Should().HaveCount(1);
    }

    [Fact]
    public void A_touch_has_the_pressure_of_its_moment_whichever_comes_first()
    {
        At(1, () => { _pen.Touch(true, false); _pen.Move(new(5, 0)); _pen.Press(0.25f); });
        At(2, () => { _pen.Press(0.75f); _pen.Move(new(6, 0)); });
        At(3, () => { _pen.Move(new(7, 0)); _pen.Press(0); _pen.Touch(false, false); });
        _pen.Flush();
        _heard.Should().Equal("down Left 5 x1 [5@0.25] #10", "move 6 [6@0.75] #30", "up Left 7 [7@0] #30");
    }

    [Fact]
    public void A_pen_that_tells_no_pressure_presses_halfway()
    {
        At(1, () => { _pen.Move(new(5, 0)); _pen.Touch(true, true); });
        At(2, () => _pen.Move(new(6, 0)));
        _pen.Flush();
        _heard.Should().Equal("move 5 [5@0] #10", "down Left 5 x1 [5@0.5 eraser] #10", "move 6 [6@0.5 eraser] #20");
    }

    [Fact]
    public void Two_taps_near_each_other_count_as_a_double_tap()
    {
        for (ulong i = 1; i < 5; i += 2)
        {
            At(i, () => { _pen.Move(new(5, 0)); _pen.Touch(true, false); });
            At(i + 1, () => _pen.Touch(false, false));
        }

        _pen.Flush();
        _heard.Where(h => h.StartsWith("down")).Should().Equal("down Left 5 x1 [5@0.5] #10", "down Left 5 x2 [5@0.5] #30");
    }

    [Fact]
    public void A_button_on_its_side_is_the_mouses()
    {
        At(1, () => _pen.Move(new(5, 0)));
        At(2, () => _pen.Button(MouseButton.Right, down: true));
        At(3, () => _pen.Button(MouseButton.Right, down: false));
        _heard.Should().Equal("move 5 [5@0] #20", "down Right 5 x1 [5@0] #20", "up Right 5 [5@0] #30");
    }

    [Fact]
    public void A_pen_taken_away_leaves_and_gives_up_its_press()
    {
        At(1, () => { _pen.Move(new(5, 0)); _pen.Touch(true, false); });
        At(2, _pen.Leave);
        At(3, () => _pen.Hover(1));
        _pen.Flush();
        _heard.Should().Equal("move 5 [5@0] #10", "down Left 5 x1 [5@0.5] #10", "up Left 5 canceled [5@0] #20", "leave #20");
    }
}
