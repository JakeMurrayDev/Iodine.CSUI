// Phone: one screen on an iPhone, to show that the framework starts, draws, takes fingers and typing, and comes back after the app
// was in the background. Build it with eng/ios/build-wgpu.sh, then dotnet build, on a Mac with the iOS workload.

using Iodine.CSUI;
using static Iodine.CSUI.UI;

static class Program
{
    static readonly Signal<string> s_typed = Signal("");
    static readonly Signal<float> s_height = Signal(120f);

    [STAThread]
    static void Main() => Platform.Launch(Run);

    static void Run()
    {
        Diagnostics.Message += static m => Console.WriteLine("Iodine: " + m);
        var taps = Signal(0);
        var seconds = Signal(0);
        using var window = new PlatformWindow("Phone", 400, 800, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, () => Screen(taps, seconds));
        Dispatcher.Current.Every(TimeSpan.FromSeconds(1), () => seconds.Value++);
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        Console.WriteLine($"Iodine: {window.LogicalSize} at {window.ScaleFactor}x on {window.Gpu.Backend}, dynamic code {System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported}");
        Platform.Run();
    }

    static bool Stretch(PinchEvent e)
    {
        s_height.Value = Math.Clamp(s_height.Peek() * e.Scale, 60, 320);
        return true;
    }

    static Node Screen(Signal<int> taps, Signal<int> seconds) =>
        Div().SizeFull().FlexCol().Gap(16).Px(20).Bg(static t => t.Background).TextColor(static t => t.Text).Children(
            Text("Iodine on iPhone").TextSize(32).SemiBold().Heading(),
            Text("English, العربية, 中文, हिन्दी, 😀").TextSize(18),
            Div().H(static () => s_height.Value).OnPinch(Stretch).Rounded(24).FlexNone().Bg(Gradient.Linear(135, Rgba.Hex(0x7C3AED), Rgba.Hex(0x06B6D4))).ShadowLg(),
            TextField(s_typed).H(44).Px(12).Rounded(10).FlexNone().Border(1).BorderColor(static t => t.Border),
            Text(t => t.Append("Running for ").Append(seconds.Value).Append(" s")).TabularNums(),
            Div().Role(Role.Button).Focusable().Label("Tap").FlexRow().ItemsCenter().JustifyCenter().H(56).Rounded(16).FlexNone()
                .Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Active(static s => s.Opacity(0.6f))
                .OnClick(_ => taps.Value++)
                .Child(Text(t => t.Append("Tapped ").Append(taps.Value)).SemiBold().TabularNums()),
            Div().Flex1().MinH(0).OverflowYScroll().FlexCol().Children(
                [.. Enumerable.Range(1, 60).Select(static i => Div().Py(12).FlexNone().BorderT(1).BorderColor(static t => t.Border).Child(Text("Row " + i)))]));
}
