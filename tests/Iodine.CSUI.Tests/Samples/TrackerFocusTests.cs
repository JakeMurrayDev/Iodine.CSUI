using Iodine.CSUI.Testing;
using Iodine.CSUI.Tracker;

namespace Iodine.CSUI.Tests;

/// <summary>Where the reference app's focus goes as a title is renamed in its row, and as an issue is made.</summary>
public class TrackerFocusTests
{
    const int Issues = 2_000;

    static void InTracker(Action<TestWindow, TrackerApp, IssueStore> test) => TestWindow.Run(() =>
    {
        using var store = IssueStore.Open(null, Issues, 3);
        TrackerApp app = null!;
        using var w = TestWindow.Attach(
            h => (app = new TrackerApp(h, store, static () => { }, static (_, _) => throw new InvalidOperationException("no second window"))).Window,
            new Size(1320, 860));
        w.Draw();
        test(w, app, store);
        app.Dispose();
    });

    [Fact]
    public void Renaming_a_row_puts_focus_in_its_field_on_the_same_frame() => InTracker((w, app, store) =>
    {
        w.Click(w.QueryAll(Role.Option)[4]);
        int id = app.Shown;
        w.Key(Key.F2);
        app.Renaming.Peek().Should().Be(id);
        w.Key("secondary-a").Type("Renamed in place").Key(Key.Enter);
        app.Drafts.Find(id)!.Title.Peek().Should().Be("Renamed in place");
        app.Renaming.Peek().Should().Be(0);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Focus_goes_to_the_row_of_an_issue_just_made_wherever_it_lands(bool last) => InTracker((w, app, store) =>
    {
        w.Click(w.QueryAll(Role.Option)[4]);
        if (last)
        {
            app.Sort.Value = SortBy.Key;
            w.Draw();
        }

        w.Key("secondary-n").Advance(TimeSpan.FromMilliseconds(300));
        w.Type("Something nobody filed").Advance(TimeSpan.FromMilliseconds(400));
        w.Key(Key.Enter).Advance(TimeSpan.FromSeconds(1));
        app.List.TryGetFocused(out int current).Should().BeTrue();
        current.Should().Be(store.LastId);
        w.Tree.Focus!.Name.Should().StartWith("TRK-" + store.LastId);
    });
}
