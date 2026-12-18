using AwesomeAssertions;

using Iodine.CSUI.Testing;
using Iodine.CSUI.Typography;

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

    /// <summary>Two of the contrast themes that come with Windows 11, one dark and one light.</summary>
    static readonly ContrastColors s_nightSky = new()
    {
        Background = Rgba.Black,
        Text = Rgba.White,
        Link = Rgba.Hex(0x8080FF),
        Disabled = Rgba.Hex(0xA6A6A6),
        Highlight = Rgba.Hex(0xD6B4FD),
        HighlightText = Rgba.Hex(0x2B2B2B),
        Button = Rgba.Black,
        ButtonText = Rgba.Hex(0xFFEE32),
    }, s_desert = new()
    {
        Background = Rgba.Hex(0xFFFAEF),
        Text = Rgba.Hex(0x3D3D3D),
        Link = Rgba.Hex(0x1C5E75),
        Disabled = Rgba.Hex(0x676767),
        Highlight = Rgba.Hex(0x903909),
        HighlightText = Rgba.Hex(0xFFF5E3),
        Button = Rgba.Hex(0xFFFAEF),
        ButtonText = Rgba.Hex(0x202020),
    };

    /// <summary>Text stands out as it is, for a person who asks for more contrast, and in a contrast theme of Windows.</summary>
    public static void ShouldStandOut(this TestWindow w, GpuFixture gpu)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        w.CheckContrast();
        w.ShouldStandOutWhenAsked(gpu);
    }

    /// <summary>Text stands out for a person who asks for more contrast, and in a contrast theme of Windows.</summary>
    public static void ShouldStandOutWhenAsked(this TestWindow w, GpuFixture gpu)
    {
        if (gpu.Gpu is null)
        {
            throw gpu.Missing();
        }

        try
        {
            Preferences.IncreaseContrast = true;
            foreach (var colors in new[] { null, s_nightSky, s_desert })
            {
                Preferences.ContrastColors = colors;
                w.Advance(TimeSpan.FromSeconds(1)).CheckContrast();
            }
        }
        finally
        {
            Preferences.ContrastColors = null;
            Preferences.IncreaseContrast = false;
            w.Advance(TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>How many characters without a space are still a word: past it they are a file's path or the like, which has to break.</summary>
    const int LongestWord = 24;

    /// <summary>As large as Windows lets a person ask text to be.</summary>
    const float LargestText = 2.25f;

    static readonly string[] s_fonts = ["", "Arial", "Verdana"];

    /// <summary>
    /// All text fits where it is, however large the person asks it to be. What runs out of its box at the usual size too
    /// is meant to, such as a line that fades out.
    /// </summary>
    /// <remarks>
    /// Letters are wider in one system's font than in another's, so it is asked in fonts like theirs too: Arial is about as
    /// wide as Windows's own, and Verdana as DejaVu Sans, which many Linux desktops have. One the machine lacks is its usual one.
    /// </remarks>
    public static void ShouldFitLargeText(this TestWindow w, string where)
    {
        float asked = Preferences.TextScale;
        var own = w.Window.Root.Style.FontFamily;
        try
        {
            foreach (string font in s_fonts)
            {
                if (font.Length > 0)
                {
                    w.Window.Root.Font(FontFamily.Named(font));
                }

                var usual = Cramped(w.Advance(TimeSpan.FromSeconds(1)));
                Preferences.TextScale = LargestText;
                Cramped(w.Advance(TimeSpan.FromSeconds(1))).Where(t => !usual.ContainsKey(t.Key)).Select(static t => t.Value)
                    .Should().BeEmpty($"of {where} at {LargestText:P0} in {(font.Length > 0 ? font : "its own font")}");
                Preferences.TextScale = asked;
            }
        }
        finally
        {
            Preferences.TextScale = asked;
            w.Window.Root.StyleRef.FontFamily = own;
            w.Advance(TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>
    /// The texts that run out of a box they are in, are cut off by one, or are so narrow that a word of theirs breaks in two,
    /// by what they say: what large text does to a box of a fixed size.
    /// </summary>
    static Dictionary<string, string> Cramped(TestWindow w)
    {
        var store = w.Window.Root.Store;
        var tree = store.Tree;
        Dictionary<string, string> found = [];
        Look(w.Window.Root.Id);
        return found;

        void Look(int id)
        {
            if (tree.StyleOf(id).Hidden)
            {
                return;
            }

            if ((store.Ui[id].Flags & UiFlags.Text) != 0 && store.InlineOf(tree.Parent(id)) is null
                && store.GetText(store.NodeOf(id)) is { Length: > 0 } text)
            {
                Fit(id, text);
                Break(id, text);
            }

            for (int c = tree.FirstChild(id); c != 0; c = tree.NextSibling(c))
            {
                Look(c);
            }
        }

        static string Shown(string text) => (text.Length > 40 ? text[..40] + "…" : text).ReplaceLineEndings(" ");

        static int Around(string text, int at)
        {
            int start = text.AsSpan(0, at).LastIndexOfAny(' ', '\n') + 1, length = text.AsSpan(at).IndexOfAny(' ', '\n');
            return (length < 0 ? text.Length : at + length) - start;
        }

        void Break(int id, string text)
        {
            TextLine single = default;
            var lines = store.Paragraph(ref store.Runs[tree.Payload(id)], ref single).Lines;
            for (int i = 0; i + 1 < lines.Length; i++)
            {
                if (lines[i].TextEnd is > 0 and var end && end < text.Length && char.IsAsciiLetter(text[end - 1]) && char.IsAsciiLetter(text[end]) && Around(text, end) <= LongestWord)
                {
                    found.TryAdd(text, $"\"{Shown(text)}\" breaks a word, after \"{text[lines[i].TextStart..end]}\"");
                    return;
                }
            }
        }

        void Fit(int id, string text)
        {
            const float Slack = 1.5f;
            ref readonly var box = ref tree.Box(id);
            float left = box.X, top = box.Y, width = box.Width, height = box.Height;
            var position = tree.StyleOf(id).Position;
            bool wide = position == Position.Relative, tall = wide, floats = position == Position.Absolute;
            for (int p = tree.Parent(id); p != 0 && (wide || tall || floats); p = tree.Parent(p))
            {
                ref readonly var style = ref tree.StyleOf(p);
                ref readonly var around = ref tree.Box(p);
                bool cut = floats && style.OverflowX != Overflow.Visible && (left < -Slack || left + width > around.Width + Slack);
                wide &= style.OverflowX == Overflow.Visible;
                tall &= style.OverflowY != Overflow.Scroll && !((store.Ui[p].Flags & UiFlags.Editor) != 0 && store.EditorRef(p).Multiline);
                if (cut || (wide && (left < -Slack || left + width > around.Width + Slack)) || (tall && (top < -Slack || top + height > around.Height + Slack)))
                {
                    found.TryAdd(text, $"\"{Shown(text)}\" is {width:0} × {height:0} in a box of {around.Width:0} × {around.Height:0}");
                    return;
                }

                if (style.Position == Position.Fixed)
                {
                    return;
                }

                if (style.Position == Position.Absolute)
                {
                    (wide, tall, floats) = (false, false, true);
                }

                left += around.X;
                top += around.Y;
            }
        }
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
