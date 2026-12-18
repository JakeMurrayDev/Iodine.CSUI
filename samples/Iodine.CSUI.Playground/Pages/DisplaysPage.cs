using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class DisplaysPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Displays",
        "Progress, Meter, Separator and Avatar: they show something and say it to assistive technology. A moving " +
        "progress bar writes its text from a table of the culture's percentages, so it allocates nothing.",
        Progresses(), Meters(), Avatars());

    static Node Progresses()
    {
        var value = Signal(35.0);
        var indeterminate = Signal(false);
        var running = Signal(false);
        var frames = EveryFrame(dt =>
        {
            double v = value.Peek() + dt.TotalSeconds * 18;
            value.Value = v > 100 ? 0 : v;
        });
        Effect(() =>
        {
            if (running.Value)
            {
                frames.Resume();
            }
            else
            {
                frames.Pause();
            }
        });

        var bar = new Progress(() => indeterminate.Value ? null : value.Value);
        var slide = Signal(0f);
        var slider = EveryFrame(dt => slide.Value = (slide.Peek() + (float)dt.TotalSeconds * 0.8f) % 1);
        Effect(() =>
        {
            if (indeterminate.Value)
            {
                slider.Resume();
            }
            else
            {
                slider.Pause();
            }
        });

        return Kit.Section("Progress",
            "A null value makes it indeterminate: its parts hold Indeterminate, and the indicator here slides. At its " +
            "maximum the parts hold Complete.",
            Kit.Split(
                bar.Root(Div().FlexCol().Gap(8).W(380).Children(
                    Div().Flex().JustifyBetween().Children(bar.Label(Text("Uploading photos").TextSm()), bar.Value().TextSm().FontMono()),
                    bar.Track(Div().H(8).Rounded(4).Bg(static t => t.Border).OverflowHidden().Child(
                        bar.Indicator(Div().HFull().Rounded(4).Bg(static t => t.Accent)
                            .When(NodeStates.Complete, static s => s.Bg(static t => t.Success))
                            .When(NodeStates.Indeterminate, static s => s.W(110))
                            .Transform(() => indeterminate.Value ? Transform.Translate(-110 + slide.Value * 490, 0) : Transform.Identity)))))),
                Kit.Column(
                    Kit.Slider("Value", value, 0, 100),
                    Kit.Switch("Run", running),
                    Kit.Switch("Indeterminate", indeterminate))));
    }

    static Node Meters()
    {
        var storage = Signal(62.0);
        var meter = new Meter(() => storage.Value) { Format = static v => $"{v:0} GB", ValueText = static (text, v) => $"{v:0} of 100 GB used" };
        static Rgba Level(double v) => v > 90 ? Themes.Current.Danger : v > 75 ? Themes.Current.Warning : Themes.Current.Success;
        return Kit.Section("Meter and Separator",
            "A meter is a value within a known range: storage used, a password's strength. A separator says which " +
            "way it runs.",
            Kit.Split(
                Div().FlexCol().Gap(14).W(380).Children(
                    meter.Root(Div().FlexCol().Gap(8).Children(
                        Div().Flex().JustifyBetween().Children(meter.Label(Text("Storage").TextSm()), meter.Value().TextSm().FontMono()),
                        meter.Track(Div().H(8).Rounded(4).Bg(static t => t.Border).OverflowHidden().Child(
                            meter.Indicator(Div().HFull().Rounded(4).Bg(() => Level(storage.Value))))))),
                    Separator.Root(Div().H(1).Bg(static t => t.Border)),
                    Div().Flex().ItemsCenter().Gap(12).MinH(24).Children(
                        Text("Home").TextSm(), Separator.Root(Div().W(1).SelfStretch().Bg(static t => t.Border), Orientation.Vertical),
                        Text("Docs").TextSm(), Separator.Root(Div().W(1).SelfStretch().Bg(static t => t.Border), Orientation.Vertical),
                        Text("Blog").TextSm())),
                Kit.Column(Kit.Slider("Used (GB)", storage, 0, 100))));
    }

    static string? s_picture;

    /// <summary>The plasma picture written once as a BMP in the temp folder, for an avatar to load from a path.</summary>
    static string Picture()
    {
        if (s_picture != null && File.Exists(s_picture))
        {
            return s_picture;
        }

        const int N = 96;
        var bmp = new byte[54 + N * N * 3];
        void Int(int at, int v) { bmp[at] = (byte)v; bmp[at + 1] = (byte)(v >> 8); bmp[at + 2] = (byte)(v >> 16); bmp[at + 3] = (byte)(v >> 24); }
        bmp[0] = (byte)'B'; bmp[1] = (byte)'M'; Int(2, bmp.Length); Int(10, 54); Int(14, 40); Int(18, N); Int(22, N);
        bmp[26] = 1; bmp[28] = 24; Int(34, N * N * 3);
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float u = x / (float)N, v = 1 - y / (float)N;
                var c = Rgba.Hsl((u * 0.3f + v * 0.4f + 0.5f) % 1, 0.6f, 0.5f + 0.2f * MathF.Sin(u * 6));
                int i = 54 + (y * N + x) * 3;
                bmp[i] = (byte)(c.B * 255); bmp[i + 1] = (byte)(c.G * 255); bmp[i + 2] = (byte)(c.R * 255);
            }
        }

        var path = Path.Combine(Path.GetTempPath(), "iodine-playground-avatar.bmp");
        File.WriteAllBytes(path, bmp);
        return s_picture = path;
    }

    static Node Avatars()
    {
        var source = Signal<string?>(null);
        var delay = Signal(600.0);
        Node Make(int ms, float size)
        {
            var avatar = new Avatar();
            return avatar.Root(Div().Size(size).Rounded(size / 2).OverflowHidden().Flex().ItemsCenter().JustifyCenter()
                .Bg(static t => t.SurfaceRaised).Border(2).BorderColor(static t => t.Border).Children(
                    avatar.Image(Div().SizeFull(), () => source.Value, alt: static () => "A colourful picture"),
                    avatar.Fallback(Div(), () => Text("AL").FixedTextSize().TextSize(size * 0.36f).SemiBold(), delay: TimeSpan.FromMilliseconds(ms))));
        }
        return Kit.Section("Avatar",
            "It loads its picture off the UI thread and shows the fallback until it has, after a delay so a quick load " +
            "doesn't flash it, or if the load fails. A newer path overtakes a load still under way.",
            Kit.Split(
                Kit.Rebuild(() => (int)delay.Value, ms => Kit.Row(Make(ms, 72), Make(ms, 48), Make(ms, 32))),
                Kit.Column(
                    Kit.Row(
                        Kit.Button("Load the picture", () => source.Value = Picture()),
                        Kit.Button("A missing file", () => source.Value = "/nowhere/missing.png"),
                        Kit.Button("None", () => source.Value = null)),
                    Kit.Slider("Fallback delay (ms)", delay, 0, 2000, 100))));
    }
}
