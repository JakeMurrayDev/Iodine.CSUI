using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Phone;

/// <summary>Colours beyond sRGB, and light above the interface's white, as far as the screen can go at the moment.</summary>
/// <remarks>
/// The argument <c>readback</c> draws the patches off screen too and writes their pixels to the console, which shows what is
/// drawn where the screen can't, then has the window ask for each range in turn. <c>photo=</c> with a file's path shows that
/// photo as one that was picked. The window asks for the colours while the page shows, and lets go of them after.
/// </remarks>
static class ColourPage
{
    static readonly Rgba s_red = Rgba.Hex(0xFF0000), s_p3Red = Rgba.P3(1, 0, 0), s_p3Green = Rgba.P3(0, 1, 0), s_p3Orange = Rgba.P3(1, 0.6f, 0);
    static readonly Signal<string> s_read = Signal("");
    static readonly Slider s_times = new(4) { Min = 1, Max = 8, Step = 0.25 };

    static readonly Signal<ImageData?> s_picked = Signal<ImageData?>(null);
    static readonly Signal<string> s_about = Signal("A photo from an iPhone has a part brighter than white, if it was taken in HDR.");

    static ImageData? s_photo, s_inSrgb;

    public static Node Build()
    {
        var window = WindowsPage.Window.Value!;
        var before = window.ColorRange;
        var range = Signal(ColorRange.High);
        Effect(() => window.ColorRange = range.Value);
        OnCleanup(() => window.ColorRange = before);
        s_photo ??= Photo(480, 300);
        s_inSrgb ??= ImageData.FromRgba(s_photo.Width, s_photo.Height, s_photo.Pixels.ToArray(), premultiplied: true);
        var args = Foundation.NSProcessInfo.ProcessInfo.Arguments;
        if (args.Contains("readback"))
        {
            Dispatcher.Current.After(TimeSpan.FromSeconds(1), () => ReadBack(window, range));
        }

        if (args.FirstOrDefault(static a => a.StartsWith("photo=", StringComparison.Ordinal))?["photo=".Length..] is { } file)
        {
            Show(Path.GetFileName(file), ImageData.LoadAsync(file, ColorRange.High));
        }

        var page = Div().SizeFull().OverflowYScroll().FlexCol().Gap(12).Px(20).Pb(24).CornerCurve(CornerCurve.Continuous);
        return page.Children(
            Text(() => Words(page.ScreenColors())).TextSize(15).SemiBold().FlexNone(),
            Div().FlexRow().Gap(8).FlexNone().Role(Role.Group).Label("The window asks for").Children(
                Choice("Standard", range, ColorRange.Standard), Choice("Wide", range, ColorRange.Wide), Choice("High", range, ColorRange.High)),
            Heading("Red in sRGB, and in Display P3"),
            Reds(),
            Heading("A gradient in Display P3, over the same in sRGB"),
            Div().FlexCol().FlexNone().Rounded(12).OverflowHidden().Children(
                Div().H(40).Bg(Gradient.Linear(90, s_p3Green, s_p3Orange, s_p3Red)).Label("Gradient in Display P3"),
                Div().H(40).Bg(Gradient.Linear(90, Held(s_p3Green), Held(s_p3Orange), Held(s_p3Red))).Label("Gradient in sRGB")),
            Heading("A photo with its own colours, and in sRGB"),
            Div().FlexRow().Gap(8).FlexNone().Children(
                Image(s_photo).Flex1().MinW(0).Rounded(12).Label("Photo with its own colours"),
                Image(s_inSrgb).Flex1().MinW(0).Rounded(12).Label("Photo in sRGB")),
            Div().FlexRow().ItemsCenter().Gap(12).FlexNone().Children(
                Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(44).Px(14).Rounded(12).Border(1).BorderColor(static t => t.Border)
                    .Bg(static t => t.Surface).Active(static s => s.Opacity(0.6f)).OnClick(static _ => Pick()).Child(Text("Pick a photo")),
                Text(static () => s_about.Value).TextSize(13).Flex1().MinW(0)),
            Image(static () => s_picked.Value).MaxH(260).Rounded(12).FlexNone().Label("The photo picked"),
            Heading("Brighter than white"),
            Bright(),
            Text(static () => $"{s_times.Value:0.##} times as bright as the white beside it, if the screen has room").TextSize(13).FlexNone(),
            s_times.Control(Div().H(44).FlexNone().FlexRow().ItemsCenter()).Child(s_times.Track(Div().Relative().Flex1().H(6).Rounded(3).Bg(static t => t.Border)).Children(
                s_times.Indicator(Div().Absolute().Top(0).H(6).Rounded(3).Bg(static t => t.Accent)),
                s_times.Thumb(Div().Label("Brightness").Top(-11).Size(28).Rounded(14).Bg(Rgba.White).Border(1).BorderColor(static t => t.Border).ShadowLg()))),
            Text(static () => s_read.Value).TextSize(13).TabularNums().FlexNone());
    }

    static string Words(ScreenColors now) =>
        $"{(now.IsWide ? "Display P3 shows" : "sRGB only")}. The brightest light is {now.Headroom:0.##} × white now, {now.MostHeadroom:0.##} × at most.";

    static Node Heading(string text) => Text(text).TextSize(17).SemiBold().Heading(2).FlexNone();

    static Node Choice(string name, Signal<ColorRange> asked, ColorRange range) =>
        Div().Role(Role.Button).Focusable().FlexRow().ItemsCenter().FlexNone().H(44).Px(14).Rounded(12).Border(1).BorderColor(static t => t.Border)
            .Bg(t => asked.Value == range ? t.Accent : t.Surface).TextColor(t => asked.Value == range ? t.TextOnAccent : t.Text)
            .OnClick(_ => asked.Value = range).Child(Text(name));

    /// <summary>A circle of Display P3's red on sRGB's: a screen that has only sRGB's colours shows one red.</summary>
    static Node Reds() => Div().H(90).FlexNone().FlexRow().ItemsCenter().JustifyCenter().Rounded(12).Bg(s_red).Label("sRGB red")
        .Child(Div().Size(60).Rounded(30).Bg(s_p3Red).Label("P3 red"));

    static Node Bright() => Div().H(90).FlexNone().FlexRow().Rounded(12).OverflowHidden().Border(1).BorderColor(static t => t.Border).Children(
        Div().Flex1().Bg(Rgba.White).Label("White"),
        Div().Flex1().Bg(static () => Rgba.White.Brighten((float)s_times.Value)).Label("Brighter white"),
        Div().Flex1().Bg(static () => s_p3Orange.Brighten((float)s_times.Value)).Label("Brighter orange"));

    static async void Pick()
    {
        if (await MediaPicker.Pick() is [var photo, ..])
        {
            Show(photo.Name, photo.LoadImage(range: ColorRange.High));
        }
    }

    static async void Show(string name, Task<ImageData> loading)
    {
        try
        {
            var image = await loading;
            s_picked.Value = image;
            s_about.Value = $"{name}, {image.Width}×{image.Height}: {(image.Range == ColorRange.Standard ? "sRGB's colours" : "colours beyond sRGB")}, {image.Brightest:0.##} × white at its brightest.";
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            s_about.Value = e.Message;
        }

        Console.WriteLine("Iodine: " + s_about.Value);
    }

    /// <summary>The colour an 8-bit sRGB screen shows for one it hasn't got.</summary>
    static Rgba Held(Rgba c) => new(Math.Clamp(c.R, 0, 1), Math.Clamp(c.G, 0, 1), Math.Clamp(c.B, 0, 1), c.A);

    /// <summary>A sunset over water as a phone might take it: Display P3's reds and oranges in the sky, and a sun six times as bright as white.</summary>
    static ImageData Photo(int width, int height)
    {
        var pixels = new Rgba[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float down = y / (float)height, across = (x - width * 0.62f) / height;
                bool water = down > 0.66f;
                float up = water ? 1.32f - down : down;
                float ripple = water ? 0.03f * MathF.Sin(y * 0.9f) * MathF.Sin(x * 0.05f + y * 0.4f) : 0;
                float sun = MathF.Sqrt(across * across + (up - 0.46f) * (up - 0.46f)) + ripple;
                float glow = MathF.Exp(-sun * 3.2f);
                var sky = Rgba.P3(MathF.Min(1, 0.35f + 0.9f * glow + 0.3f * up), 0.08f + 0.62f * glow * glow, 0.32f * (1 - up) * (1 - glow));
                float light = sun < 0.085f ? 6 : sun < 0.1f ? 6 - (sun - 0.085f) / 0.015f * 5 : 1;
                pixels[y * width + x] = (light > 1 ? Rgba.P3(1, 0.86f, 0.55f) : sky).Brighten(light * (water ? 0.45f : 1));
            }
        }

        return ImageData.FromColors(width, height, pixels);
    }

    /// <summary>Draws the patches as a screen with headroom of 4 has them, off screen, and says what their pixels are.</summary>
    static void ReadBack(PlatformWindow window, Signal<ColorRange> range)
    {
        const int Side = 40;
        using var host = new HeadlessHost(window.Gpu, TextSystem.CreateDefault(), new Size(Side * 6, Side), 1)
        {
            ColorRange = ColorRange.High,
            ScreenColors = new ScreenColors(IsWide: true, Headroom: 4, MostHeadroom: 8),
        };
        using var content = SignalWindow.Mount(host, static () => Div().SizeFull().FlexRow().Children(
            Div().Size(Side).Bg(s_red), Div().Size(Side).Bg(s_p3Red), Div().Size(Side).Bg(Rgba.White), Div().Size(Side).Bg(Rgba.White.Brighten(3)),
            Div().Size(Side).Bg(Rgba.White.Brighten(8)), Div().Size(Side).Child(Image(s_photo!, ImageFit.Cover).SizeFull())));
        content.Draw();
        var pixels = host.ReadColors();
        ReadOnlySpan<string> names = ["sRGB red", "P3 red", "White", "White x3", "White x8 at 4", "The photo's sun"];
        var lines = new System.Text.StringBuilder("Read back from the GPU:");
        for (int i = 0; i < names.Length; i++)
        {
            int at = (Side / 2 * Side * names.Length + i * Side + Side / 2) * 4;
            if (i == names.Length - 1)
            {
                at = Brightest(pixels, i * Side, Side, Side * names.Length);
            }

            lines.Append(System.Globalization.CultureInfo.InvariantCulture, $"\n{names[i]}: {(float)pixels[at]:0.000} {(float)pixels[at + 1]:0.000} {(float)pixels[at + 2]:0.000}");
        }

        s_read.Value = lines.ToString();
        Console.WriteLine("Iodine: " + s_read.Value);
        Walk(window, range, 0);
    }

    /// <summary>Has the window ask for each range in turn, half a second each, and says what it then has.</summary>
    static void Walk(PlatformWindow window, Signal<ColorRange> range, int step)
    {
        ReadOnlySpan<ColorRange> ranges = [ColorRange.High, ColorRange.Standard, ColorRange.Wide, ColorRange.High];
        if (step > 0)
        {
            Console.WriteLine($"Iodine: asked for {ranges[step - 1]}: {window.ScreenColors}, its layer tagged as drawn: {window.ColorMatched}");
        }

        if (step < ranges.Length)
        {
            range.Value = ranges[step];
            Dispatcher.Current.After(TimeSpan.FromSeconds(0.5), () => Walk(window, range, step + 1));
        }
    }

    static int Brightest(Half[] pixels, int left, int side, int stride)
    {
        int best = left * 4;
        for (int y = 0; y < side; y++)
        {
            for (int x = left; x < left + side; x++)
            {
                int at = (y * stride + x) * 4;
                best = pixels[at] > pixels[best] ? at : best;
            }
        }

        return best;
    }
}
