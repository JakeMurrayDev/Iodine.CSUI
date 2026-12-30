using Iodine.CSUI.Rendering;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Bench;

/// <summary>
/// The same for glass: what a window that keeps its scene shows is compared, step by step, with what one repainted whole
/// does, while things scroll and move under glass, tints change, pieces of a group come together, and a button is pressed
/// and let go. One goes through every step before the other starts, since they share a clock.
/// </summary>
internal static class GlassVerification
{
    sealed class App : IDisposable
    {
        public readonly SignalWindow Window;
        public readonly HeadlessHost Host;
        public readonly Signal<float> Gap = Signal(60f), Moved = Signal(0f), Seen = Signal(1f), Scrolled = Signal(0f);
        public readonly Signal<bool> Tinted = Signal(false), Dark = Signal(false);
        public Node Button;

        public App(GpuContext gpu, TextSystem text, Size size, float scale)
        {
            Host = new HeadlessHost(gpu, text, size, scale);
            Window = SignalWindow.Mount(Host, () => ProvideTheme(() => Dark.Value ? Theme.Dark : Theme.Light, Build));
            Dispatcher.Current.UseManualTime();
            Window.Scrollbars = false;
        }

        Node Build()
        {
            var under = Div().Absolute().Left(0).Top(0).W(400).FlexCol().Transform(() => Transform.Translate(0, -Scrolled.Value));
            for (int i = 0; i < 40; i++)
            {
                under.Child(Div().H(30).Px(12).Bg(Rgba.Hsl(i * 0.13f % 1, 0.7f, 0.5f)).TextColor(Rgba.White).Child(Text("Row " + i)));
            }

            Button = Div().Absolute().Left(20).Top(300).W(90).H(44).Rounded(22).Glass(Glass.Regular with { Interactive = true }).Child(Text("Press"));
            return Div().SizeFull().Bg(Rgba.White).Children(
                under,
                Div().Absolute().Left(20).Top(20).W(300).H(64).Rounded(32).Glass(() => new Glass { Tint = Tinted.Value ? Rgba.Hex(0x0088FF) : null }).Child(Text("Bar")),
                Div().Absolute().Left(0).Top(110).W(400).H(80).GlassGroup(40).Children(
                    Div().Absolute().Left(60).Top(10).Size(60).Rounded(30).Glass(),
                    Div().Absolute().Left(120).Top(10).Size(60).Rounded(30).Glass(Glass.Regular).Transform(() => Transform.Translate(Gap.Value, 0))),
                Div().Absolute().Left(140).Top(200).W(200).H(180).Rounded(24).OverflowHidden().Opacity(() => Seen.Value).Child(
                    Div().Absolute().Left(-20).Top(20).W(200).H(140).Rounded(30).Glass(Glass.Clear).Transform(() => Transform.Translate(Moved.Value, 0))),
                Button);
        }

        public void Dispose()
        {
            Window.Dispose();
            Host.Dispose();
            Dispatcher.Current.UseRealTime();
        }
    }

    static readonly Point s_on = new(60, 320);

    static readonly (string Name, Action<App> Act)[] s_steps =
    [
        ("initial", static _ => { }),
        ("scroll under it", static a => a.Scrolled.Value = 45),
        ("tint", static a => a.Tinted.Value = true),
        ("come near", static a => a.Gap.Value = 24),
        ("flow together", static a => a.Gap.Value = 6),
        ("move, clipped", static a => a.Moved.Value = 35),
        ("fade", static a => a.Seen.Value = 0.6f),
        ("press", static a => { a.Window.Dispatch(new MouseDownEvent(s_on, MouseButton.Left)); Later(60); }),
        ("press, further", static _ => Later(80)),
        ("drag away", static a => { a.Window.Dispatch(new MouseMoveEvent(new Point(160, 340))); Later(100); }),
        ("let go", static a => { a.Window.Dispatch(new MouseUpEvent(s_on, MouseButton.Left)); Later(60); }),
        ("settle", static a =>
        {
            for (int i = 0; i < 90; i++)
            {
                Later(16);
                a.Window.Draw();
            }
        }),
        ("dark", static a => a.Dark.Value = true),
    ];

    static void Later(int ms) => Dispatcher.Current.AdvanceTime(TimeSpan.FromMilliseconds(ms));

    static byte[][] Play(GpuContext gpu, TextSystem text, float scale, bool repaint, string? output)
    {
        using var app = new App(gpu, text, new Size(400, 400), scale);
        var frames = new byte[s_steps.Length][];
        for (int i = 0; i < frames.Length; i++)
        {
            s_steps[i].Act(app);
            if (repaint)
            {
                app.Window.InvalidatePaint();
            }

            app.Window.Draw();
            frames[i] = app.Host.ReadPixels();
            if (output != null)
            {
                app.Host.SavePng(Path.Combine(output, $"verify-glass-{(repaint ? "repaint" : "retained")}-{i:00}.png"));
            }
        }

        return frames;
    }

    internal static void Run(GpuContext gpu, TextSystem text, float scale, string? output = null)
    {
        var kept = Play(gpu, text, scale, repaint: false, output);
        var fresh = Play(gpu, text, scale, repaint: true, output);
        for (int i = 0; i < kept.Length; i++)
        {
            bool changed = i == 0 || !kept[i].AsSpan().SequenceEqual(kept[i - 1]);
            bool matches = kept[i].AsSpan().SequenceEqual(fresh[i]);
            if (!changed || !matches)
            {
                throw new InvalidOperationException($"Iodine: glass, {s_steps[i].Name}, failed. Pixels changed {changed}, matches repaint {matches}.");
            }

            if (output != null)
            {
                Console.WriteLine($"glass, {s_steps[i].Name,-20} identical to a full repaint");
            }
        }
    }
}
