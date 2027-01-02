using Iodine.CSUI.Testing;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Tests;

/// <summary>A table's empty part shows only while the table has no rows, as a list box's does.</summary>
public sealed class TableEmptyTests
{
    [Fact]
    public void It_shows_only_while_there_are_no_rows() => TestWindow.Run(() =>
    {
        var names = Signal<IReadOnlyList<string>>([]);
        var table = new Table<string>(new ListCollection<string, string>(() => names.Value, static n => n));
        Node nothing = default;
        using var w = new TestWindow(() => table.Root(Div().FlexCol()
            .For(() => names.Value, n => table.Row(Div().H(20).Child(table.Cell(Div().Child(Text(n)))), n))
            .Child(nothing = table.Empty(Div().H(40).Child(Text("No files"))))));
        w.Draw();
        w.GetByText("No files").Should().NotBeNull();
        nothing.WindowBounds().Box.Height.Should().Be(40);

        names.Value = ["readme"];
        w.Draw();
        w.Snapshot().Should().NotContain("No files");

        names.Value = [];
        w.Draw();
        w.GetByText("No files").Should().NotBeNull();
    });
}
