using AwesomeAssertions;

using Iodine.CSUI.Testing;

namespace Iodine.CSUI.Tests;

/// <summary>What every example app is held to, whatever it shows.</summary>
static class SampleChecks
{
    /// <summary>Every box a window shows, with its node's description, in the order of the tree.</summary>
    public static List<(string Node, Bounds Box)> Boxes(this TestWindow w, Func<Node, bool>? skip = null)
    {
        var all = new List<(string, Bounds)>();
        Add(w.Window.Root);
        all.Count.Should().BeGreaterThan(20);
        return all;

        void Add(Node node)
        {
            if (node.Style.Hidden || skip?.Invoke(node) == true)
            {
                return;
            }

            var box = node.WindowBounds().Box;
            if (box.Width > 0 && box.Height > 0)
            {
                all.Add(($"{node}", box));
            }

            for (var child = node.FirstChild; child.IsAlive; child = child.NextSibling)
            {
                Add(child);
            }
        }
    }

    /// <summary>
    /// Something done thousands of times leaves nothing behind. A table given one more entry each time doubles on the
    /// way, which the check for steady use lets pass, since that happens ever more seldom.
    /// </summary>
    public static void ShouldKeepNothing(this TestWindow w, Action<int> step)
    {
        const int Before = 104, Steps = 4096;
        for (int i = 0; i < Before; i++)
        {
            step(i);
            w.Window.Draw();
        }

        long from = GC.GetAllocatedBytesForCurrentThread();
        for (int i = Before; i < Before + Steps; i++)
        {
            step(i);
            w.Window.Draw();
        }

        (GC.GetAllocatedBytesForCurrentThread() - from).Should().BeLessThan(Steps * 8, $"{Steps} steps that kept a word each would allocate more");
    }

    /// <summary>Two windows' boxes lie in the same places.</summary>
    public static void ShouldStandAs(this List<(string Node, Bounds Box)> now, List<(string Node, Bounds Box)> then, string because, float within = 0.01f)
    {
        now.Count.Should().Be(then.Count, because);
        for (int i = 0; i < now.Count; i++)
        {
            var (a, b) = (now[i].Box, then[i].Box);
            float off = MathF.Max(MathF.Max(MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y)), MathF.Max(MathF.Abs(a.Width - b.Width), MathF.Abs(a.Height - b.Height)));
            if (off > within)
            {
                a.Should().Be(b, $"{because}: box {i}, {now[i].Node}");
            }
        }
    }

    /// <summary>A right-to-left window's boxes are a left-to-right one's, mirrored.</summary>
    public static void ShouldMirror(this List<(string Node, Bounds Box)> rightToLeft, List<(string Node, Bounds Box)> leftToRight, float width, string because)
    {
        var mirrored = rightToLeft.ConvertAll(x => (x.Node, new Bounds(width - x.Box.Right, x.Box.Y, x.Box.Width, x.Box.Height)));
        ShouldStandAs(mirrored.GetRange(1, mirrored.Count - 1), leftToRight.GetRange(1, leftToRight.Count - 1), because, within: 0.6f);
    }

    /// <summary>The nodes under one in the tree assistive technology reads.</summary>
    public static IEnumerable<AccessNode> Below(this AccessNode node) => node.Children.SelectMany(static c => c.Below().Prepend(c));

    /// <summary>What shows of a node in the window, with what the views around it have scrolled away cut off.</summary>
    static Bounds Showing(Node node)
    {
        var (left, top, right, bottom) = Sides(node);
        for (var at = node.Parent; at.IsAlive; at = at.Parent)
        {
            if (!at.Parent.IsAlive || at.Style.OverflowY != Overflow.Visible)
            {
                var view = Sides(at);
                (left, top) = (MathF.Max(left, view.Left), MathF.Max(top, view.Top));
                (right, bottom) = (MathF.Max(left, MathF.Min(right, view.Right)), MathF.Max(top, MathF.Min(bottom, view.Bottom)));
            }
        }

        return new Bounds(left, top, right - left, bottom - top);

        static (float Left, float Top, float Right, float Bottom) Sides(Node n) => n.WindowBounds().Box is var b ? (b.X, b.Y, b.Right, b.Bottom) : default;
    }

    /// <summary>The controls a window shows. Every one says what it is.</summary>
    public static List<AccessNode> Controls(this TestWindow w, int atLeast)
    {
        var all = w.Tree.Root.Below().Where(static n => (n.States & AccessStates.Focusable) != 0 && Showing(n.Node) is { Width: > 0, Height: > 0 }).ToList();
        all.Should().HaveCountGreaterThanOrEqualTo(atLeast);
        all.Where(static n => string.IsNullOrWhiteSpace(n.Name) && !n.Children.Any(static c => c.Role == Role.RowHeader)).Should().BeEmpty("a control says what it is, or its row header does");
        return all;
    }

    /// <summary>A small control has room around it to be pressed (WCAG 2.5.8). Nothing may lie over the window.</summary>
    public static void ShouldHaveRoom(this List<AccessNode> all)
    {
        foreach (var small in all.Where(static n => n.Bounds.Width < 24 || n.Bounds.Height < 24).Where(static n => Showing(n.Node) == n.Bounds))
        {
            var (x, y) = (small.Bounds.X + small.Bounds.Width / 2, small.Bounds.Y + small.Bounds.Height / 2);
            all.Where(n => n != small && !n.Below().Contains(small) && !small.Below().Contains(n) && Away(Showing(n.Node), x, y) < 12)
                .Should().BeEmpty($"{small} is {small.Bounds.Width}×{small.Bounds.Height}, so nothing else may be within 12 px of its middle");
        }

        static float Away(Bounds box, float x, float y) =>
            MathF.Sqrt(MathF.Pow(MathF.Max(MathF.Max(box.X - x, x - box.Right), 0), 2) + MathF.Pow(MathF.Max(MathF.Max(box.Y - y, y - box.Bottom), 0), 2));
    }

    /// <summary>A node lies inside the window, and no view around it has scrolled it away.</summary>
    public static void ShouldShow(this TestWindow w, Node node, string because)
    {
        var box = node.WindowBounds().Box;
        for (var at = node.Parent; at.IsAlive; at = at.Parent)
        {
            var view = at.WindowBounds().Box;
            if (at.Parent.IsAlive && at.Style.OverflowY != Overflow.Scroll)
            {
                continue;
            }

            box.Y.Should().BeGreaterThanOrEqualTo(view.Y - 0.5f, because);
            box.Bottom.Should().BeLessThanOrEqualTo(view.Bottom + 0.5f, because);
            box.X.Should().BeGreaterThanOrEqualTo(view.X - 0.5f, because);
            box.Right.Should().BeLessThanOrEqualTo(view.Right + 0.5f, because);
        }
    }
}
