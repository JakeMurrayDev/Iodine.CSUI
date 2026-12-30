using Iodine.CSUI;
using Iodine.CSUI.Examples;
using Iodine.CSUI.Bench;
using Iodine.CSUI.Rendering;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        var cmd = args.Length > 0 ? args[0] : "run";
        Iodine.CSUI.Testing.TestWindow.Conventions = PlatformConventions.Linux with
        {
            KeyboardReach = KeyboardReach.AllControls,
            TooltipDelay = TimeSpan.FromMilliseconds(600),
            SubmenuDelay = TimeSpan.FromMilliseconds(100),
        };
        PlatformConventions.Default = Iodine.CSUI.Testing.TestWindow.Conventions;
        Iodine.CSUI.Testing.TestWindow.ChecksInvariants = false;
        var opts = Options.Parse(args.Skip(1).ToArray());
        Cpu.UseInteractiveQos();
        if (cmd == "shell")
        {
            return ShellCheck.Run(TextSystem.CreateDefault(), args.Length > 1 ? args[1] : null) ? 0 : 1;
        }

        if (cmd == "app-child")
        {
            return AppBench.Child(TextSystem.CreateDefault());
        }

        if (cmd == "app")
        {
            return AppBench.Run(TextSystem.CreateDefault(), args.Skip(1).ToArray());
        }

        switch (cmd)
        {
            case "components":
                return ComponentsBench.Run(opts) ? 0 : 1;
            case "skins":
                return SkinsBench.Run(opts) ? 0 : 1;
            case "text":
                {
                    var cpuText = TextSystem.CreateDefault();
                    Console.WriteLine($"CPU headless · font {Path.GetFileName(cpuText.PrimaryFontPath)} · .NET {Environment.Version}");
                    TextBench.Run(cpuText, opts);
                    return 0;
                }
            case "timing":
                {
                    var cpuText = TextSystem.CreateDefault();
                    Console.WriteLine($"CPU headless · font {Path.GetFileName(cpuText.PrimaryFontPath)} · .NET {Environment.Version}");
                    TimingBench.Run(cpuText, opts);
                    return 0;
                }
            case "gpu":
            case "screenshot":
            case "verify":
            case "run":
            case "drawing":
            case "color":
            case "layout":
            case "services":
            case "tools":
                break;
            default:
                Console.WriteLine("usage: Iodine.CSUI.Bench [run|verify|screenshot|text|timing|drawing|color|layout|services|tools|components|skins|app|shell] [--iterations N] [--warmup N] [--filter text] [--out dir] [--alloc-check]");
                return 2;
        }

        using var gpu = GpuContext.CreateHeadless();
        var text = TextSystem.CreateDefault();
        Console.WriteLine($"GPU: {gpu.AdapterName} ({gpu.Backend} via wgpu, {gpu.AdapterType}) · font {Path.GetFileName(text.PrimaryFontPath)} · .NET {Environment.Version}");

        switch (cmd)
        {
            case "gpu":
                return 0;

            case "screenshot":
                Screens.Capture(gpu, text, opts);
                break;
            case "verify":
                try
                {
                    TableVerification.Run(gpu, text, opts.Viewport, opts.Scale, opts.OutDir);
                    GlassVerification.Run(gpu, text, opts.Scale, opts.OutDir);
                    return 0;
                }
                catch (InvalidOperationException e)
                {
                    Console.Error.WriteLine(e.Message);
                    return 1;
                }
            case "run":
                Runner.Run(gpu, text, opts);
                break;
            case "drawing":
                DrawingBench.Run(gpu, text, opts);
                break;
            case "color":
                ColorBench.Run(gpu, text, opts);
                break;
            case "layout":
                LayoutBench.Run(gpu, text, opts);
                break;
            case "services":
                ServicesBench.Run(gpu, text, opts);
                break;
            case "tools":
                ToolsBench.Run(gpu, text, opts);
                break;
        }
        return 0;
    }
}
