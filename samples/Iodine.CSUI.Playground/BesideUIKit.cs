using System.Diagnostics;
using System.Globalization;

using Iodine.CSUI;
using Iodine.CSUI.Rendering;
using Iodine.CSUI.Skins.iOS;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

/// <summary>
/// Draws the iPhone skin's specimens where <c>eng/ios/uikit/measure.sh</c> found UIKit's, and compares the two pixel by
/// pixel: <c>--beside-uikit DIR</c>. For each picture in the folder it writes <c>NAME-ours.png</c>, the whole screen, and
/// <c>NAME-beside.png</c>, with UIKit's, ours and the difference side by side.
/// </summary>
static class BesideUIKit
{
    const float Scale = 3;
    const int Margin = 10;

    /// <summary>What an iPhone 18 Pro covers of a screen, for the specimens that are one.</summary>
    static readonly WindowInsets s_iPhone = new(new Edges(62, 0, 34, 0), 0) { CornerRadius = 62 };

    /// <summary>How long what a press opened is given to fade in before its picture is taken.</summary>
    static readonly TimeSpan Opened = TimeSpan.FromSeconds(1);

    sealed record Found(string Name, Bounds Box, float Width);

    sealed record Pair(string Name, Bounds Theirs, Bounds Ours, double Mean, int Worst, ImageData[] Pictures);

    public static int Run(GpuContext gpu, TextSystem text, string dir, string? only)
    {
        foreach (string numbers in Directory.EnumerateFiles(dir, "*.txt").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(numbers), picture = Path.ChangeExtension(numbers, ".png");
            if (File.Exists(picture) && (only is null || name.Contains(only, StringComparison.Ordinal)))
            {
                Compare(gpu, text, dir, name, ImageData.Load(picture), Read(numbers));
            }
        }

        return 0;
    }

    static List<Found> Read(string numbers)
    {
        var found = new List<Found>();
        foreach (string line in File.ReadLines(numbers))
        {
            if (line.StartsWith("= ", StringComparison.Ordinal))
            {
                string[] p = line.Split(' ');
                float At(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
                found.Add(new(p[1], new Bounds(At(2), At(3), At(4), At(5)), At(6)));
            }
        }

        return found;
    }

    /// <summary>iOS's body size over 17 for each of its text sizes, by the letters the measuring app takes.</summary>
    static float ScaleOf(string size) => (size switch
    {
        "XS" => 14, "S" => 15, "M" => 16, "XL" => 19, "XXL" => 21, "XXXL" => 23, "AX1" => 28, "AX2" => 33, "AX3" => 40, "AX4" => 47, "AX5" => 53, _ => 17,
    }) / 17f;

    static void Compare(GpuContext gpu, TextSystem text, string dir, string name, ImageData theirs, List<Found> found)
    {
        string[] words = name.Split('-');
        bool Has(string word) => words.Contains(word, StringComparer.Ordinal);
        Preferences.IncreaseContrast = Has("contrast");
        Preferences.ReduceMotion = true;
        Preferences.TextScale = ScaleOf(words.First(w => w is "L" || ScaleOf(w) != 1));
        Ios.UseThemes();
        Themes.Mode = Has("dark") ? ThemeMode.Dark : ThemeMode.Light;
        var size = new Size(theirs.Width / Scale, theirs.Height / Scale);
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        using var host = new HeadlessHost(gpu, text, size, Scale) { Insets = Specimens.IsScreen(words[0]) ? s_iPhone : default };
        using var window = SignalWindow.Mount(host, () => ProvideTheme(() => Has("elevated") ? Ios.Elevated(Themes.App) : Themes.App, () =>
            Provide(ReadingDirection, Has("rtl") ? TextDirection.RightToLeft : TextDirection.LeftToRight, () =>
            {
                var screen = Ios.Root(Div().SizeFull().Relative().SafeArea(SafeAreaEdges.None));
                if (Has("grouped"))
                {
                    screen.Bg(IosColors.SystemGroupedBackground);
                }

                if (Has("picture"))
                {
                    Rgba[] bands = [Rgba.Hex(0xFDE68A), Rgba.Hex(0xFB7185), Rgba.Hex(0x0EA5E9), Rgba.Hex(0x16A34A), Rgba.Hex(0xFFFFFF), Rgba.Hex(0x111827)];
                    for (int i = 0; i * 24 < size.Height; i++)
                    {
                        screen.Child(Div().Absolute().Left(0).Right(0).Top(i * 24).H(24).Bg(bands[i % bands.Length]));
                    }
                }

                foreach (var f in found)
                {
                    if (Specimens.Find(f.Name) is { } build)
                    {
                        var node = build();
                        nodes[f.Name] = node;
                        screen.Child((f.Width > 0 ? node.W(f.Width) : node).Absolute().Left(f.Box.X).Top(f.Box.Y));
                    }
                }

                return screen;
            })));
        bool opens = found.Any(static f => Specimens.OpensByPress(f.Name));
        var fading = Stopwatch.StartNew();
        for (int i = 0; i < 40 || (opens && fading.Elapsed < Opened); i++)
        {
            if (i == 2 && opens)
            {
                window.Dispatch(new MouseDownEvent(Specimens.Opener, MouseButton.Left));
                window.Dispatch(new MouseUpEvent(Specimens.Opener, MouseButton.Left));
            }

            if (i == 2 && found.Any(static f => f.Name == "refresh"))
            {
                window.Dispatch(new KeyDownEvent(Key.R, ModifierKeys.Primary));
            }

            Dispatcher.Current.RunDue();
            window.Draw();
        }

        byte[] ours = host.ReadPixels();
        host.SavePng(Path.Combine(dir, name + "-ours.png"));
        var pairs = new List<Pair>();
        foreach (var f in found)
        {
            if (nodes.TryGetValue(f.Name, out var node))
            {
                var box = Untrack(() => node.BoundsIn());
                pairs.Add(Pictures(f, new Bounds(f.Box.X, f.Box.Y, box.Width, box.Height), theirs, ours));
            }
        }

        foreach (var p in pairs)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name,-28} {p.Name,-34} UIKit {p.Theirs.Width,7:0.00} x {p.Theirs.Height,6:0.00}   ours {p.Ours.Width,7:0.00} x {p.Ours.Height,6:0.00}   mean {p.Mean,6:0.00}  worst {p.Worst,3}"));
        }

        Sheet(gpu, text, Path.Combine(dir, name + "-beside.png"), pairs);
    }

    static Pair Pictures(Found f, Bounds box, ImageData theirs, byte[] ours)
    {
        int x = Math.Max(0, (int)MathF.Round(f.Box.X * Scale) - Margin), y = Math.Max(0, (int)MathF.Round(f.Box.Y * Scale) - Margin);
        int w = Math.Min(theirs.Width - x, (int)MathF.Ceiling(MathF.Max(f.Box.Width, box.Width) * Scale) + 2 * Margin);
        int h = Math.Min(theirs.Height - y, (int)MathF.Ceiling(MathF.Max(f.Box.Height, box.Height) * Scale) + 2 * Margin);
        var a = new byte[w * h * 4];
        var b = new byte[w * h * 4];
        var d = new byte[w * h * 4];
        long sum = 0;
        int worst = 0;
        for (int row = 0; row < h; row++)
        {
            int from = ((y + row) * theirs.Width + x) * 4;
            theirs.Pixels.Span.Slice(from, w * 4).CopyTo(a.AsSpan(row * w * 4));
            ours.AsSpan(from, w * 4).CopyTo(b.AsSpan(row * w * 4));
        }

        for (int i = 0; i < a.Length; i++)
        {
            if ((i & 3) == 3)
            {
                (a[i], b[i], d[i]) = (255, 255, 255);
                continue;
            }

            int off = Math.Abs(a[i] - b[i]);
            sum += off;
            worst = Math.Max(worst, off);
            d[i] = (byte)Math.Min(255, off * 3);
        }

        return new(f.Name, f.Box, box, sum / (w * h * 3.0), worst,
            [ImageData.FromRgba(w, h, a, false), ImageData.FromRgba(w, h, b, false), ImageData.FromRgba(w, h, d, false)]);
    }

    static void Sheet(GpuContext gpu, TextSystem text, string path, List<Pair> pairs)
    {
        const float Across = 2000;
        Preferences.TextScale = 1;
        Preferences.IncreaseContrast = false;
        Themes.Mode = ThemeMode.Light;
        Node content = default;
        Node Build() => Div().W(Across).Bg(Rgba.Hex(0x7A7F87)).Child(content = Div().FlexRow().FlexWrap().Gap(28).P(24).TextColor(Rgba.White).Children(
            [.. pairs.Select(static p => Div().FlexCol().Gap(6).Children(
                Text(string.Create(CultureInfo.InvariantCulture, $"{p.Name}   UIKit {p.Theirs.Width:0.#} x {p.Theirs.Height:0.#}, ours {p.Ours.Width:0.#} x {p.Ours.Height:0.#}   mean {p.Mean:0.0}")).TextSize(18),
                (p.Pictures[0].Width > 600 ? Div().FlexCol() : Div().FlexRow()).Gap(6).Children(
                    [.. p.Pictures.Select(static i => Image(i, ImageFit.Fill).W(i.Width).H(i.Height))])))]));
        float height;
        using (var probe = new HeadlessHost(gpu, text, new Size(Across, 100), 1))
        using (var window = SignalWindow.Mount(probe, Build))
        {
            window.Draw();
            height = Math.Clamp(Untrack(() => content.BoundsIn().Height), 100, 8192);
        }

        using var host = new HeadlessHost(gpu, text, new Size(Across, height), 1);
        using var sheet = SignalWindow.Mount(host, Build);
        sheet.Draw();
        sheet.Draw();
        host.SavePng(path);
    }
}
