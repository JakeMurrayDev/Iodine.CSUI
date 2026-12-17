using Iodine.CSUI;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;

if (args is not ["control" or "fault", _, ..] || args.Length > 3)
{
    Console.Error.WriteLine("control|fault OUTPUT [REPLAY]");
    return 2;
}

Node save = default, cover = default;
int saves = 0;
TestWindow Open() => new(() => Div().SizeFull().Relative().Children(
    save = Div().W(120).H(40).Bg(Rgba.Hex(0x225588)).Label("Private label").OnClick(_ => saves++),
    cover = Div().Absolute().Left(args[0] == "fault" ? 0 : 140).Top(0).W(120).H(40)
        .Label("Private label").OnClick(_ => { })), new Size(280, 100), 1);
var scenario = new TestScenario("save") { IncludeAccessibility = true }
    .WatchNode("save", () => save)
    .WatchNode("cover", () => cover)
    .Step("press", w => w.Press(new Point(24, 16)))
    .Step("release", w => w.Release())
    .Step("verify", _ =>
    {
        if (saves != 1) { throw new InvalidOperationException("Iodine: Save was not invoked."); }
    });

void Save(string json) => File.WriteAllText(args[1], json);
try
{
    if (args.Length == 3) { scenario.Replay(Open, File.ReadAllText(args[2]), Save); }
    else { scenario.Run(Open, Save); }
    return 0;
}
catch (InvalidOperationException error) when (error.Message == "Iodine: Save was not invoked.")
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
