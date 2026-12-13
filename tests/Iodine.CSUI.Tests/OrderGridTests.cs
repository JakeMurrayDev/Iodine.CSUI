namespace Iodine.CSUI.Tests;

/// <summary>
/// The scene's draw order: each primitive draws above every earlier one it overlaps, found through a grid that stops
/// looking in a cell once it has reached the cell's highest order.
/// </summary>
public class OrderGridTests
{
    static uint Reference(List<(Bounds B, uint O)> earlier, in Bounds b, uint floor)
    {
        uint max = 0;
        foreach (var (o, order) in earlier)
        {
            if (o.X < b.Right && b.X < o.Right && o.Y < b.Bottom && b.Y < o.Bottom && order > max)
            {
                max = order;
            }
        }

        return Math.Max(max + 1, floor);
    }

    [Fact]
    public void Orders_match_a_search_of_every_earlier_primitive()
    {
        var random = new Random(7);
        var grid = new Scene.OrderGrid();
        grid.Reset(new Size(600, 400));
        var earlier = new List<(Bounds, uint)>();
        uint floor = 0, top = 0;
        for (int i = 0; i < 3000; i++)
        {
            if (i % 500 == 499)
            {
                grid.RaiseFloor();
                floor = top + 1;
            }

            var b = new Bounds(random.Next(-50, 600), random.Next(-50, 400), random.Next(1, 300), random.Next(1, 200));
            uint expected = Reference(earlier, b, floor);

            uint order = grid.Insert(b);

            order.Should().Be(expected, "primitive {0} at {1}", i, b);
            earlier.Add((b, order));
            top = Math.Max(top, order);
        }
    }

    [Fact]
    public void Primitives_stacked_on_one_spot_each_draw_above_the_last()
    {
        var grid = new Scene.OrderGrid();
        grid.Reset(new Size(64, 64));
        var spot = new Bounds(0, 0, 8, 8);
        var clock = System.Diagnostics.Stopwatch.StartNew();

        for (uint i = 1; i <= 200_000; i++)
        {
            grid.Insert(spot).Should().Be(i);
        }

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5), "each insert stops at the newest overlap, not the whole stack under it");
    }
}
