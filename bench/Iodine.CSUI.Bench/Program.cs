using Iodine.CSUI;
using Iodine.CSUI.Apps;
using Iodine.CSUI.Bench;
using Iodine.CSUI.Rendering;

var cmd = args.Length > 0 ? args[0] : "run";
Iodine.CSUI.Testing.TestWindow.Conventions = PlatformConventions.Linux with
{
    KeyboardReach = KeyboardReach.AllControls,
    TooltipDelay = TimeSpan.FromMilliseconds(600),
    SubmenuDelay = TimeSpan.FromMilliseconds(100),
};
PlatformConventions.Default = Iodine.CSUI.Testing.TestWindow.Conventions;
var opts = Options.Parse(args.Skip(1).ToArray());
Cpu.UseInteractiveQos();
if (cmd == "shell")
{
    return ShellCheck.Run(TextSystem.CreateDefault()) ? 0 : 1;   // a real window: before any headless GPU
}

using var gpu = GpuContext.CreateHeadless();
var text = TextSystem.CreateDefault();
Console.WriteLine($"GPU: {gpu.AdapterName} ({gpu.Backend} via wgpu, {gpu.AdapterType}) · font {Path.GetFileName(text.PrimaryFontPath)} · .NET {Environment.Version}");

switch (cmd)
{
    case "gpu":
        return 0;   // the line above says which adapter wgpu chose

    case "screenshot":
        Screens.Capture(gpu, text, opts);
        break;
    case "verify":
        return Verify.Run(gpu, text, opts) ? 0 : 1;
    case "run":
        Runner.Run(gpu, text, opts);
        break;
    case "text":
        TextBench.Run(text, opts);
        break;
    case "timing":
        TimingBench.Run(text, opts);
        break;
    case "drawing":
        DrawingBench.Run(gpu, text, opts);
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
    case "components":
        return ComponentsBench.Run(opts) ? 0 : 1;
    default:
        Console.WriteLine("usage: Iodine.CSUI.Bench [run|verify|screenshot|text|timing|drawing|layout|services|tools|components|shell] [--iterations N] [--warmup N] [--filter text] [--models gpui,gpui-cached,signals] [--out dir] [--alloc-check]");
        return 2;
}
return 0;
