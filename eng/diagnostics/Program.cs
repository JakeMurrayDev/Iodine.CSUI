using Iodine.CSUI;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

if (args is ["alloc-check"])
{
    return TestWindow.Run(() =>
    {
        var active = Signal(false);
        using var window = new TestWindow(() => Div().SizeFull().Child(
            Div().W(120).H(40).OnHover(over => active.Value = over)
                .Bg(() => active.Value ? Rgba.White : Rgba.Black)), new Size(280, 100), 1);
        void Move(int i) => window.Hover((i & 1) == 0 ? new Point(24, 16) : new Point(200, 90));
        window.CheckAllocations(Move);
        using var profile = window.Window.StartFrameProfile(8);
        window.CheckAllocations(Move);
        return profile.DroppedFrames > 0 && profile[6].Outcome == FrameOutcome.Restyled &&
            profile[7].Outcome == FrameOutcome.Skipped ? 0 : 1;
    });
}

if (args is not ["control" or "fault" or "restyle" or "repaint", _, ..] || args.Length > 3)
{
    Console.Error.WriteLine("control|fault|restyle|repaint OUTPUT [REPLAY] | alloc-check");
    return 2;
}

void Run(TestScenario scenario, Func<TestWindow> open)
{
    void Save(string json) => File.WriteAllText(args[1], json);
    if (args.Length == 3) { scenario.Replay(open, File.ReadAllText(args[2]), Save); }
    else { scenario.Run(open, Save); }
}

if (args[0] is "restyle" or "repaint")
{
    Node target = default;
    TestWindow OpenHover()
    {
        var active = Signal(false);
        return new TestWindow(() => Div().SizeFull().Child(
            target = Div().W(120).H(40).OnHover(over =>
            {
                active.Value = over;
                if (args[0] == "repaint") { target.InvalidatePaint(); }
            }).Bg(() => active.Value ? Rgba.White : Rgba.Black)), new Size(280, 100), 1);
    }
    Run(new TestScenario("hover") { IncludeFrames = true }
        .WatchNode("target", () => target)
        .Step("enter", w => w.Hover(new Point(24, 16)))
        .Step("idle", w => w.Draw()), OpenHover);
    return 0;
}

Node save = default, cover = default;
int saves = 0;
TestWindow Open() => new(() => Div().SizeFull().Relative().Children(
    save = Div().W(120).H(40).Bg(Rgba.Hex(0x225588)).Label("Private label").OnClick(_ => saves++),
    cover = Div().Absolute().Left(args[0] == "fault" ? 0 : 140).Top(0).W(120).H(40)
        .Label("Private label").OnClick(_ => { })), new Size(280, 100), 1);
var click = new TestScenario("save") { IncludeAccessibility = true, IncludeFrames = true }
    .WatchNode("save", () => save)
    .WatchNode("cover", () => cover)
    .Step("press", w => w.Press(new Point(24, 16)))
    .Step("release", w => w.Release())
    .Step("verify", _ =>
    {
        if (saves != 1) { throw new InvalidOperationException("Iodine: Save was not invoked."); }
    });

try
{
    Run(click, Open);
    return 0;
}
catch (InvalidOperationException error) when (error.Message == "Iodine: Save was not invoked.")
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
