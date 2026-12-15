using Iodine.CSUI;
using Iodine.CSUI.Testing;
using static Iodine.CSUI.UI;
namespace Harbor.Probes;
public static class Scratch
{
    static readonly GridTracks One = GridTracks.Repeat(1, GridTrack.Fr(1)), Two = GridTracks.Repeat(2, GridTrack.Fr(1));
    public static int Run()
    {
        (string, Action<Node, bool>)[] all =
        [
            ("W", static (n, b) => n.W(b ? 50 : 60)), ("H", static (n, b) => n.H(b ? 50 : 60)), ("P", static (n, b) => n.P(b ? 5 : 6)), ("Gap", static (n, b) => n.Gap(b ? 5 : 6)),
            ("Bg(colour)", static (n, b) => n.Bg(b ? Rgba.White : Rgba.Black)), ("SetBackground", static (n, b) => n.SetBackground(b ? Rgba.White : Rgba.Black)), ("BorderColor(colour)", static (n, b) => n.BorderColor(b ? Rgba.White : Rgba.Black)),
            ("Border", static (n, b) => n.Border(b ? 1 : 2)), ("Rounded", static (n, b) => n.Rounded(b ? 1 : 2)), ("TextSize", static (n, b) => n.TextSize(b ? 11 : 12)), ("Opacity", static (n, b) => n.Opacity(b ? 0.5f : 0.6f)),
            ("GridCols(int)", static (n, b) => n.GridCols(b ? 1 : 2)), ("GridCols(cached tracks)", static (n, b) => n.GridCols(b ? One : Two)), ("StyleRef.Direction", static (n, b) => n.StyleRef.Direction = b ? FlexDirection.Row : FlexDirection.Column),
        ];
        foreach (bool siblings in new[] { false, true })
        {
            foreach (var (name, set) in all)
            {
                Kit.Bare(() => Div(), w => { return default; });
                var on = Signal(false);
                Node n = default;
                Kit.Bare(() => Div().Children([n = Div().Size(60).Bind(() => on.Value, set), .. siblings ? Enumerable.Range(0, 5).Select(_ => Div().Size(60)) : []]), w =>
                {
                    void Pass(int k) { for (int i = 0; i < k; i++) { on.Value = !on.Peek(); w.Window.Draw(); } }
                    Pass(300);
                    long a = GC.GetAllocatedBytesForCurrentThread();
                    Pass(200);
                    Console.WriteLine($"{(siblings ? "style shared" : "alone"),-14}{name,-26}{(GC.GetAllocatedBytesForCurrentThread() - a) / 200.0,8} B a change, drawn each time");
                    return default;
                });
            }
        }
        return 0;
    }
}
