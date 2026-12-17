using Iodine.CSUI;
using Iodine.CSUI.Testing;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>How far a notch of the wheel goes, and how long a view takes to get somewhere far or near.</summary>
public sealed class ScrollDistanceTests
{
    static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / 60);

    static Node Tall(float height, float content) =>
        Div().W(200).H(height).OverflowYScroll().Child(Div().H(content).FlexNone());

    [Theory]
    [InlineData(3, 900, 100)]
    [InlineData(1, 900, 100 / 3f)]
    [InlineData(9, 900, 300)]
    [InlineData(0, 900, 0)]
    [InlineData(uint.MaxValue, 800, 700)]
    public void A_notch_goes_as_many_lines_as_Windows_is_set_to_three_of_them_a_browsers_100_px(uint lines, float view, float far) =>
        WheelNotch.OfLines(lines, view).Should().BeApproximately(far, 0.01f);

    [Fact]
    public void A_notch_is_worth_something_on_every_system()
    {
        var notch = WheelNotch.In(new Size(1000, 800));
        if (OperatingSystem.IsMacOS())
        {
            notch.Should().Be(new Point(20, 20));
        }
        else if (OperatingSystem.IsLinux())
        {
            notch.Should().Be(new Point(53, 53));
        }
        else
        {
            notch.X.Should().BeInRange(0, 10_000);
            notch.Y.Should().BeInRange(0, 10_000);
        }
    }

    [Fact]
    public void A_notch_goes_no_further_than_a_page_of_the_view_it_scrolls() => TestWindow.Run(() =>
    {
        Node small = default, large = default;
        using var w = new TestWindow(() => Div().SizeFull().Children(small = Tall(120, 2000), large = Tall(400, 2000)));
        foreach (var (view, far) in new[] { (small, 105f), (large, 300f) })
        {
            w.Hover(view);
            w.Window.Dispatch(new ScrollWheelEvent(((Target)view).Point, new Point(0, -300)));
            w.Advance(TimeSpan.FromMilliseconds(300));
            view.ScrollOffset.Y.Should().BeApproximately(far, 0.01f);
        }
    });

    /// <summary>The offset after each frame of a jump to the foot of a view, until it gets there.</summary>
    static List<float> Jump(float far, Action<TestWindow>? late = null)
    {
        var places = new List<float>();
        TestWindow.Run(() =>
        {
            Node view = default, foot = default;
            using var w = new TestWindow(() => Div().SizeFull().Child(
                view = Div().W(200).H(100).OverflowYScroll().Children(Div().H(far + 80).FlexNone(), foot = Div().H(20).FlexNone())));
            w.Draw();
            foot.ScrollIntoView(animate: true);
            w.Draw();
            late?.Invoke(w);
            for (int i = 0; i < 100 && view.ScrollOffset.Y < far; i++)
            {
                w.Advance(Frame);
                places.Add(view.ScrollOffset.Y);
            }
        });
        return places;
    }

    [Theory]
    [InlineData(50, 0.15)]
    [InlineData(400, 0.333)]
    [InlineData(1500, 0.645)]
    [InlineData(40_000, 0.7)]
    public void A_jump_takes_longer_the_further_it_goes(float far, double seconds) =>
        (Jump(far).Count / 60.0).Should().BeApproximately(seconds, 0.02);

    [Fact]
    public void A_jump_starts_and_ends_gently_and_moves_most_halfway()
    {
        var places = Jump(1500);
        var steps = places.Zip(places.Prepend(0), static (at, before) => at - before).ToArray();
        steps.Should().OnlyContain(static s => s > 0);
        int fastest = Array.IndexOf(steps, steps.Max());
        ((float)fastest / steps.Length).Should().BeInRange(0.4f, 0.6f);
        steps[0].Should().BeLessThan(steps[fastest] / 4);
        steps[^1].Should().BeLessThan(steps[fastest] / 4);
    }

    [Fact]
    public void A_late_frame_delays_a_jump_and_skips_none_of_its_way()
    {
        var places = Jump(1500, late: static w => { w.Window.Draw(); w.Dispatcher.AdvanceTime(TimeSpan.FromMilliseconds(400)); });
        places[0].Should().BeLessThan(1500 * 0.05f);
        places.Count.Should().BeGreaterThan(30);
    }

    [Fact]
    public void A_view_on_its_way_goes_on_to_a_new_place_without_stopping() => TestWindow.Run(() =>
    {
        Node view = default, near = default, far = default;
        using var w = new TestWindow(() => Div().SizeFull().Child(view = Div().W(200).H(100).OverflowYScroll().Children(
            Div().H(800).FlexNone(), near = Div().H(20).FlexNone(), Div().H(800).FlexNone(), far = Div().H(20).FlexNone())));
        w.Draw();
        near.ScrollIntoView(animate: true);
        w.Advance(TimeSpan.FromMilliseconds(200));
        float before = view.ScrollOffset.Y;
        w.Advance(Frame);
        float step = view.ScrollOffset.Y - before;
        far.ScrollIntoView(animate: true);
        w.Advance(Frame * 2);
        (view.ScrollOffset.Y - before - step).Should().BeGreaterThan(step);
        w.Advance(TimeSpan.FromSeconds(1));
        view.ScrollOffset.Y.Should().Be(1540);
    });
}
