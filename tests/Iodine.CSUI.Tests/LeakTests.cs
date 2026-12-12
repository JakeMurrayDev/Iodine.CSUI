using Iodine.CSUI;
using Iodine.CSUI.Apps;

namespace Iodine.CSUI.Tests;

/// <summary>
/// Graph records, UI nodes and styles are slots in arrays, not objects, so the GC cannot reclaim a
/// forgotten one: every owner, computation, link, cleanup, node and style must be released
/// explicitly. These tests check the books balance.
/// </summary>
public class LeakTests
{
    static ITableApp Mount() => Models.CreateTable(Model.Signals, new CpuHost(TextSystem.CreateDefault()));

    /// <summary>Everything that lives in a slot: graph nodes, links, cleanups, UI nodes and style entries.</summary>
    static ((int, int, int), (int, int, int, int)) Books => (Reactive.LiveCounts, UI.LiveCounts);

    [Fact]
    public void Rows_release_every_graph_record_when_removed()
    {
        using var app = Mount();
        app.Draw();
        var empty = Books;
        for (int round = 0; round < 3; round++)
        {
            app.Create(1000);
            app.Draw();
            app.Select(3);
            app.UpdateEvery10th();
            app.SwapRows();
            app.Remove(5);
            app.Append(500);
            app.Dispatch(new MouseMoveEvent(new Point(500, AppTheme.RowCenterY(4))));
            app.Draw();
            app.Create(1000);   // replace every row
            app.Draw();
            app.Clear();
            app.Draw();
            Books.Should().Be(empty);
        }
    }

    [Fact]
    public void Disposing_the_window_releases_everything()
    {
        var baseline = Books;
        var app = Mount();
        app.Create(1000);
        app.Select(2);
        app.Draw();
        Books.Should().NotBe(baseline);
        app.Dispose();
        Books.Should().Be(baseline);

        var grid = Models.CreateGrid(Model.Signals, new CpuHost(TextSystem.CreateDefault()), 50, 50);
        grid.Draw();
        grid.Recolor([0, 1, 2, 3], 0.1f);
        grid.Draw();
        grid.Dispose();
        Books.Should().Be(baseline);
    }

    [Fact]
    public void Per_row_graph_cost_is_small_and_fixed()
    {
        using var app = Mount();
        app.Draw();
        var before = Reactive.LiveCounts;
        app.Create(1000);
        app.Draw();
        var after = Reactive.LiveCounts;
        // Per row: an owner, two effects (background, label), a selector key and the label signal.
        (after.Nodes - before.Nodes).Should().Be(5 * 1000);
        // Per row: background reads the selector key; label reads the label signal.
        (after.Links - before.Links).Should().Be(2 * 1000);
    }

    [Fact]
    public void Per_row_ui_cost_is_seven_nodes_and_no_new_styles()
    {
        using var app = Mount();
        app.Create(1000);
        app.Draw();
        var thousand = UI.LiveCounts;
        app.Create(2000);
        app.Draw();
        var twoThousand = UI.LiveCounts;
        // Row, id cell, id text, label cell, label text, remove button, its text.
        (twoThousand.Nodes - thousand.Nodes).Should().Be(7 * 1000);
        // Three text runs per row: id, label and the remove button's ×.
        (twoThousand.TextRuns - thousand.TextRuns).Should().Be(3 * 1000);
        // No bound background slots: a row takes one only once its bound colour differs from its style's,
        // which here means once it is selected.
        twoThousand.Backgrounds.Should().Be(thousand.Backgrounds);
        // Every row's styles are identical to the first row's, so they are all shared.
        twoThousand.Styles.Should().Be(thousand.Styles);
    }

    [Fact]
    public void Changing_bound_colours_never_copies_a_style()
    {
        using var app = Mount();
        app.Create(1000);
        app.Draw();
        var before = UI.LiveCounts.Styles;
        for (int i = 0; i < 100; i++)
        {
            app.Select(i);   // a row's bound background lives on the node, not in its shared style
            app.Draw();
        }
        UI.LiveCounts.Styles.Should().Be(before);

        using var grid = Models.CreateGrid(Model.Signals, new CpuHost(TextSystem.CreateDefault()), 100, 100);
        grid.Draw();
        int gridStyles = UI.LiveCounts.Styles;
        int[] all = [.. Enumerable.Range(0, 10_000)];
        grid.Recolor(all, 0.1f);
        grid.Draw();
        UI.LiveCounts.Styles.Should().Be(gridStyles);
    }
}
