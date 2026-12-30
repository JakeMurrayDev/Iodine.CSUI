using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>
/// What a finger feels of the framework's own components, and that nothing else is ever felt: not under a mouse, a key or
/// code, and not where the app or the platform has it off.
/// </summary>
public class HapticsTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    static Point By(Node n, float x, float y)
    {
        var box = n.WindowBounds().Box;
        return new(box.X + box.Width / 2 + x, box.Y + box.Height / 2 + y);
    }

    /// <summary>Runs a test with what would be felt noted down, on a phone unless said.</summary>
    static void Feeling(Action<List<Haptic>> test, bool on = true) => TestWindow.Run(() =>
    {
        var felt = new List<Haptic>();
        PlatformConventions.Current = TestWindow.Conventions with { TouchFeedback = on };
        Haptics.t_heard = (haptic, _) => felt.Add(haptic);
        try { test(felt); }
        finally { Haptics.t_heard = null; }
    });

    [Fact]
    public void Only_a_phone_gives_feedback_by_itself()
    {
        PlatformConventions.IOS.TouchFeedback.Should().BeTrue();
        foreach (var desktop in (PlatformConventions[])[PlatformConventions.MacOS, PlatformConventions.Windows, PlatformConventions.Linux])
        {
            desktop.TouchFeedback.Should().BeFalse();
        }
    }

    [Fact]
    public void A_switch_is_felt_under_a_finger_alone() => Feeling(felt =>
    {
        var toggle = new Switch();
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().P(50).Child(node = toggle.Root(Div().Size(50))));
        w.TouchDown(1, node);
        felt.Should().BeEmpty("it hasn't turned yet");
        w.TouchUp(1);
        toggle.Checked.Should().BeTrue();
        felt.Should().Equal(Haptic.LightImpact);

        w.Click(node);
        node.Focus();
        w.Key(Key.Space);
        toggle.Toggle();
        toggle.Checked.Should().BeFalse("it turned three times more");
        felt.Should().ContainSingle();
    });

    [Fact]
    public void A_switch_that_may_not_turn_is_not_felt() => Feeling(felt =>
    {
        Node refused = default, locked = default;
        var no = new Switch { OnChange = (bool _, ref ChangeDetails d) => d.Cancel() };
        var still = new Switch { ReadOnly = () => true };
        using var w = new TestWindow(() => Div().SizeFull().P(50).Children(refused = no.Root(Div().Size(50)), locked = still.Root(Div().Size(50))));
        w.TouchDown(1, refused).TouchUp(1).TouchDown(1, locked).TouchUp(1);
        felt.Should().BeEmpty();
    });

    [Fact]
    public void An_app_turns_it_off() => Feeling(felt =>
    {
        var toggle = new Switch();
        Node node = default, held = default;
        using var w = new TestWindow(() => Div().SizeFull().P(50).Children(node = toggle.Root(Div().Size(50)), held = Div().Size(50).OnLongPress(_ => true)));
        w.TouchDown(1, node).TouchUp(1).TouchDown(1, held).Advance(Ms(700)).TouchUp(1);
        toggle.Checked.Should().BeTrue();
        felt.Should().BeEmpty();

        Haptics.Play(Haptic.Success);
        felt.Should().Equal([Haptic.Success], "what the app plays itself stays");
    }, on: false);

    static (TestWindow Window, Slider Slider, Node Thumb) Sliding(double value, double step)
    {
        var slider = new Slider(value) { Step = step };
        Node thumb = default;
        var w = new TestWindow(() => Div().SizeFull().P(100).Child(slider.Control(Div().W(200).H(20))
            .Child(slider.Track(Div().Relative().WFull().H(4)).Child(thumb = slider.Thumb(Div().Size(12))))));
        return (w, slider, thumb);
    }

    [Fact]
    public void A_slider_is_felt_at_its_ends_once() => Feeling(felt =>
    {
        var (w, slider, thumb) = Sliding(50, 1);
        using var _ = w;
        w.TouchDown(1, thumb).TouchMove(1, By(thumb, 20, 0)).TouchMove(1, By(thumb, 20, 0));
        slider.Value.Should().BeGreaterThan(55);
        felt.Should().BeEmpty("its steps are two pixels apart");
        w.TouchMove(1, By(thumb, 300, 0)).TouchMove(1, By(thumb, 340, 0));
        slider.Value.Should().Be(100);
        felt.Should().Equal(Haptic.LightImpact);
        w.TouchMove(1, By(thumb, -400, 0)).TouchUp(1);
        slider.Value.Should().Be(0);
        felt.Should().Equal(Haptic.LightImpact, Haptic.LightImpact);

        w.Drag(thumb, By(thumb, 300, 0));
        slider.Value.Should().Be(100);
        felt.Should().HaveCount(2, "a mouse feels nothing");
    });

    [Fact]
    public void A_slider_with_few_steps_is_felt_at_each() => Feeling(felt =>
    {
        var (w, slider, thumb) = Sliding(0, 25);
        using var _ = w;
        var start = By(thumb, 0, 0);
        w.TouchDown(1, thumb);
        for (int x = 5; x <= 260; x += 5)
        {
            w.TouchMove(1, start + new Point(x, 0));
        }

        w.TouchUp(1);
        slider.Value.Should().Be(100);
        felt.Should().Equal(Haptic.Selection, Haptic.Selection, Haptic.Selection, Haptic.LightImpact);
    });

    [Fact]
    public void Scrubbing_a_number_is_felt_now_and_then() => Feeling(felt =>
    {
        var number = new NumberField(0);
        Node area = default;
        using var w = new TestWindow(() => Div().SizeFull().P(100).Child(number.Root(Div().Children(
            area = number.ScrubArea(Div().W(60).H(20)), number.Input(TextField(""))))));
        var start = By(area, 0, 0);
        w.TouchDown(1, area);
        for (int x = 2; x <= 100; x += 2)
        {
            w.TouchMove(1, start + new Point(x, 0));
        }

        w.TouchUp(1);
        number.Value.Should().BeGreaterThan(50);
        felt.Should().OnlyContain(h => h == Haptic.Selection);
        felt.Count.Should().BeInRange(6, 9, "every twelve pixels, not at each of fifty steps");
    });

    [Fact]
    public void A_long_press_that_is_taken_is_felt() => Feeling(felt =>
    {
        bool takes = true;
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().P(50).Child(node = Div().Size(50).OnLongPress(_ => takes)));
        w.TouchDown(1, node).Advance(Ms(300));
        felt.Should().BeEmpty();
        w.Advance(Ms(400));
        felt.Should().Equal(Haptic.MediumImpact);
        w.TouchUp(1);

        takes = false;
        w.TouchDown(1, node).Advance(Ms(700)).TouchUp(1);
        w.Press(node).Advance(Ms(700)).Release();
        felt.Should().ContainSingle("nobody took the second, and the third was a mouse's");
    });

    [Fact]
    public void A_long_press_that_plays_its_own_gets_no_other() => Feeling(felt =>
    {
        Node node = default;
        using var w = new TestWindow(() => Div().SizeFull().P(50).Child(node = Div().Size(50).OnLongPress(_ =>
        {
            Haptics.Play(Haptic.RigidImpact, 0.5f);
            return true;
        })));
        w.TouchDown(1, node).Advance(Ms(700)).TouchUp(1);
        felt.Should().Equal(Haptic.RigidImpact);
    });

    [Fact]
    public void What_a_finger_picks_up_from_a_list_is_felt() => Feeling(felt =>
    {
        Node row = default;
        using var w = new TestWindow(() => Div().Size(200).OverflowYScroll().FlexCol().Children(
            row = Div().H(50).FlexNone().Draggable(() => "row"), Div().H(900).FlexNone()));
        w.TouchDown(1, row).Advance(Ms(700));
        w.Window.IsDragging.Should().BeTrue();
        felt.Should().Equal(Haptic.MediumImpact);
        w.TouchUp(1);
    });

    [Fact]
    public void A_drawer_is_felt_as_it_settles_elsewhere() => Feeling(felt =>
    {
        var d = new Drawer { SnapPoints = [0.25f, 0.5f] };
        Node trigger = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(
            d.Trigger(trigger = Div().W(80).H(30)),
            d.Portal(() => Div().Child(d.Popup(Div().Fixed().Left(0).Top(400).W(1280).H(400).Child(d.Title(Text("Filters"))))))));
        w.Click(trigger).Advance(Ms(50));
        felt.Should().BeEmpty("a mouse opened it");

        void Swipe(float from, float to)
        {
            w.TouchDown(1, new Point(600, from));
            for (int i = 1; i <= 20; i++)
            {
                w.Advance(Ms(50)).TouchMove(1, new Point(600, from + (to - from) * i / 20));
            }

            w.TouchUp(1).Advance(Ms(400));
        }

        Swipe(700, 690);
        d.SnapPoint.Should().Be(0.25f);
        felt.Should().BeEmpty("it sprang back to where it was");
        Swipe(700, 510);
        d.SnapPoint.Should().Be(0.5f);
        felt.Should().Equal(Haptic.LightImpact);
        Swipe(450, 790);
        d.Open.Should().BeFalse();
        felt.Should().Equal(Haptic.LightImpact, Haptic.LightImpact);
    });

    [Fact]
    public void A_strength_is_a_share()
    {
        foreach (float wrong in (float[])[-0.1f, 1.1f, float.NaN])
        {
            FluentActions.Invoking(() => Haptics.Play(Haptic.LightImpact, wrong)).Should().ThrowExactly<ArgumentOutOfRangeException>();
        }
    }

    [Fact]
    public void Playing_before_a_window_opens_does_nothing()
    {
        foreach (var haptic in Enum.GetValues<Haptic>())
        {
            Haptics.Prepare(haptic);
            Haptics.Play(haptic);
        }

        MacHaptics.PatternOf(Haptic.Selection).Should().NotBe(MacHaptics.PatternOf(Haptic.HeavyImpact));
    }

    [Collection(AllocationBudgets.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void A_slider_felt_at_each_step_allocates_nothing() => Feeling(felt =>
        {
            felt.Capacity = 100_000;
            var (w, _, thumb) = Sliding(0, 25);
            using var __ = w;
            var start = By(thumb, 0, 0);
            w.TouchDown(1, thumb);
            Action<int> step = i => w.TouchMove(1, start + new Point(i % 21 * 10, 0)).Draw();
            int n = Allocation.WarmUp(step, 210);
            felt.Clear();
            long bytes = Allocation.Measure(step, n, 210);
            felt.Count.Should().BeGreaterThan(30);
            (bytes == 0).Should().BeTrue($"{bytes} bytes over ten sweeps");
        });
    }
}
