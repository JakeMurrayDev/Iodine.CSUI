using Iodine.CSUI;
using Iodine.CSUI.Playground;
using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;

namespace Iodine.CSUI.Tests;

/// <summary>The Playground's stack of toasts: folded behind the newest, fanned out under the pointer, and never leaping.</summary>
public sealed class PlaygroundToastTests
{
    static readonly TimeSpan Frame = TimeSpan.FromSeconds(1.0 / 60), Settled = TimeSpan.FromSeconds(1);

    static void With(Action<TestWindow, Toasts> body) => TestWindow.Run(() =>
    {
        PlaygroundApp app = null!;
        using var w = TestWindow.Attach(h => (app = new PlaygroundApp(h)).Window, new Size(1360, 880), 1f);
        app.Toasts.Timeout = TimeSpan.FromMinutes(5);
        w.Hover(new Point(400, 300));
        body(w, app.Toasts);
    });

    static Node Root(TestWindow w, string title) => w.Get(Role.Dialog, title).Node;

    static (float Top, float Foot, float Width) Place(TestWindow w, string title)
    {
        var box = Root(w, title).WindowBounds().Box;
        return (box.Y, box.Bottom, box.Width);
    }

    static void AddThree(TestWindow w, Toasts toasts)
    {
        foreach (var title in new[] { "One", "Two", "Three" })
        {
            toasts.Add(new ToastOptions { Title = title, Description = "Saved" });
            w.Advance(Settled);
        }
    }

    [Fact]
    public void Older_toasts_stand_smaller_behind_the_newest_each_showing_an_edge_above_it() => With((w, toasts) =>
    {
        AddThree(w, toasts);
        var (front, middle, back) = (Place(w, "Three"), Place(w, "Two"), Place(w, "One"));
        front.Width.Should().Be(340);
        middle.Width.Should().BeLessThan(front.Width);
        back.Width.Should().BeLessThan(middle.Width);
        (front.Top - middle.Top).Should().BeApproximately(12, 0.5f);
        (middle.Top - back.Top).Should().BeApproximately(12, 0.5f);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_newest_toast_is_in_front_however_they_were_added(bool together) => With((w, toasts) =>
    {
        void Add(int i) => toasts.Add(new ToastOptions { Title = $"Toast {i}", Description = "Saved" });
        if (together)
        {
            using var _ = Reactive.BatchScope();
            for (int i = 1; i <= 5; i++)
            {
                Add(i);
            }
        }
        else
        {
            for (int i = 1; i <= 5; i++)
            {
                Add(i);
                w.Advance(Settled);
            }
        }

        w.Advance(Settled);
        var newest = Root(w, "Toast 5").WindowBounds().Box;
        w.Click(new Point(newest.Right - 25, newest.Y + 25));
        toasts.List[0].Title.Should().Be("Toast 5");
        toasts.List[0].Status.Should().Be(TransitionStatus.Ending, "its own close button takes the press, not a toast behind it");
    });

    [Fact]
    public void The_pointer_over_the_stack_fans_it_out_and_keeps_it_so_between_two_toasts() => With((w, toasts) =>
    {
        AddThree(w, toasts);
        w.Hover(Root(w, "Three")).Advance(Settled);
        var (front, middle, back) = (Place(w, "Three"), Place(w, "Two"), Place(w, "One"));
        (front.Top - middle.Foot).Should().BeApproximately(10, 0.5f);
        (middle.Top - back.Foot).Should().BeApproximately(10, 0.5f);
        w.Hover(new Point(1200, (front.Top + middle.Foot) / 2)).Advance(Settled);
        toasts.Expanded.Should().BeTrue();
        Place(w, "Two").Should().Be(middle);
        w.Hover(new Point(400, 300)).Advance(Settled);
        toasts.Expanded.Should().BeFalse();
        (Place(w, "Three").Top - Place(w, "Two").Top).Should().BeApproximately(12, 0.5f);
    });

    [Fact]
    public void Toasts_added_quickly_glide_from_where_each_had_got_to() => With((w, toasts) =>
    {
        var last = new Dictionary<string, float>();
        float furthest = 0;
        for (int i = 0; i < 5; i++)
        {
            toasts.Add(new ToastOptions { Title = $"Toast {i}", Description = "Saved" });
            for (int f = 0; f < 8; f++)
            {
                w.Advance(Frame);
                foreach (var t in toasts.List)
                {
                    float y = t.Limited ? float.NaN : Place(w, t.Title!).Foot;
                    if (last.TryGetValue(t.Title!, out float before) && !float.IsNaN(y) && !float.IsNaN(before))
                    {
                        furthest = MathF.Max(furthest, MathF.Abs(y - before));
                    }

                    last[t.Title!] = y;
                }
            }
        }

        furthest.Should().BeInRange(5, 45, "a toast comes 140 px, and none of it in one frame");
    });

    [Fact]
    public void A_toast_closed_in_the_middle_lets_the_one_above_down_into_its_place() => With((w, toasts) =>
    {
        AddThree(w, toasts);
        w.Hover(Root(w, "Three")).Advance(Settled);
        var middle = Place(w, "Two");
        toasts.Close(toasts.List[1].Id);
        w.Advance(Settled);
        toasts.List.Count.Should().Be(2);
        Place(w, "One").Should().Be(middle);
    });
}
