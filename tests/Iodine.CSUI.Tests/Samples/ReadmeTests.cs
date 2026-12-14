using System.Collections.Immutable;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

public class ReadmeTests
{
    #region readme-list
    record Issue(int Id, string Title);

    static Node IssueList(Signal<ImmutableArray<Issue>> issues)
    {
        var query = Signal("");
        var shown = Memo(() => issues.Value.Where(i => i.Title.Contains(query.Value, StringComparison.OrdinalIgnoreCase)).ToArray());

        return Div().FlexCol().Gap(8).P(12).Children(
            TextField(query, "Filter issues"),
            Div().FlexCol().Role(Role.List).Label("Issues")
                .For(() => shown.Value, issue => Div().Role(Role.ListItem).Child(Text(issue.Title))));
    }
    #endregion

    #region readme-test
    [Fact]
    public void Filtering_hides_the_issues_that_do_not_match() => TestWindow.Run(() =>
    {
        var issues = Signal(ImmutableArray.Create(new Issue(1, "Crash when saving"), new Issue(2, "Slow startup")));
        using var w = new TestWindow(() => IssueList(issues));

        w.Click(w.Get(Role.TextField)).Type("crash");

        w.Get(Role.List, "Issues").QueryAll(Role.ListItem)
            .Should().ContainSingle().Which.Name.Should().Be("Crash when saving");
    });
    #endregion

    #region readme-loading
    static Node IssuePage(Func<CancellationToken, Task<Issue[]>> load)
    {
        var issues = Resource(load);

        return Div().P(12).ErrorBoundary(
            () => Div().Suspense(
                () => Div().FlexCol().For(() => issues.Value ?? [], issue => Text(issue.Title)),
                () => Text("Loading issues…")),
            (error, retry) => Div().FlexCol().Gap(8).Children(
                Text($"Could not load issues: {error.Message}"),
                Div().OnClick(_ => { issues.Refetch(); retry(); }).Child(Text("Try again"))));
    }
    #endregion

    [Fact]
    public void Issues_show_loading_then_an_error_whose_button_loads_them_again() => TestWindow.Run(() =>
    {
        var first = new TaskCompletionSource<Issue[]>();
        int calls = 0;
        using var w = new TestWindow(() => IssuePage(_ => ++calls == 1 ? first.Task : Task.FromResult(new[] { new Issue(1, "Crash when saving") })));
        w.GetByText("Loading issues…").Should().NotBeNull();

        first.SetException(new IOException("the server is offline"));
        w.Advance(TimeSpan.FromMilliseconds(20));
        w.GetByText("Could not load issues: the server is offline").Should().NotBeNull();

        w.Click(w.Get(Role.Button, "Try again"));
        w.Advance(TimeSpan.FromMilliseconds(20));
        w.GetByText("Crash when saving").Should().NotBeNull();
        calls.Should().Be(2);
    });
}
