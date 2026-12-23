using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Flotilla;

/// <summary>How the app is doing, along the bottom of the window: its last frames as a graph, what they cost, and how much the server is made to say.</summary>
sealed class EngineView(Fleet fleet, Signal<bool> shown, Signal<int> storm)
{
    static readonly int[] s_rates = [0, 100, 1_000, 5_000];

    /// <param name="wide">Whether there is room for the graph beside the figures. Without it they take two lines.</param>
    public Node Build(Memo<bool> wide)
    {
        var meter = fleet.Meter;
        Effect(() =>
        {
            bool shows = shown.Value;
            Untrack(() => meter.Show(shows));
        });
        var rate = new RadioGroup<int>(storm) { Orientation = Orientation.Horizontal };
        Effect(() =>
        {
            int now = storm.Value;
            Untrack(() => fleet.Link.Storm(now));
        });
        return Div().MinH(104).FlexNone().Px(20).Py(10).Gap(18).FlexRow().ItemsCenter().BorderT(1).BorderColor(static t => t.Border).Bg(static t => t.Surface)
            .Role(Role.Region).Label("Engine").Hidden(() => !shown.Value).Children(
                Div().FlexCol().Gap(6).FlexNone().Hidden(() => !wide.Value).Children(
                    Graph(meter),
                    Div().FlexRow().Gap(12).Children(
                        Key("worked", static t => t.Get<Colors>().Ink), Key("waited", static t => t.Get<Colors>().Slack), Key("one refresh", static _ => Look.Red))),
                Div().Flex1().MinW(0).FlexRow().FlexWrap().GapX(18).GapY(10).Children(
                    Figure("Frame, middle", t => t.Append(meter.WorkMedian, "0.0").Append(" ms")),
                    Figure("Frame, longest", t => t.Append(meter.WorkWorst, "0.0").Append(" ms")),
                    Figure("Missed, ours", t => t.Append(meter.Missed)),
                    Figure("Missed, other", t => t.Append(meter.Late)),
                    Figure("Event to screen", t => t.Append(meter.EventToScreen, "0.0").Append(" ms")),
                    Figure("Events", t => t.Append(meter.EventsPerSecond, "N0").Append("/s")),
                    Figure("Allocated", t => t.Append(meter.BytesPerFrame, "N0").Append(" B/frame")),
                    Figure("Memory", t => t.Append(meter.Resident / 1_000_000).Append(" MB"))),
                Div().FlexCol().Gap(8).FlexNone().Children(
                    Text("Events a second").TextSize(12).TextColor(static t => t.TextMuted),
                    rate.Root(Div()).FlexRow().P(2).Rounded(8).Border(1).BorderColor(static t => t.BorderStrong).Label("Events a second").Children([.. s_rates.Select(r => rate.Radio(r).Root(Div())
                        .MinH(26).Px(11).Rounded(6).FlexRow().ItemsCenter().Cursor(CursorStyle.Pointer)
                        .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent))
                        .Label(r == 0 ? "None" : r.ToString("N0", System.Globalization.CultureInfo.CurrentCulture))
                        .Child(Text(r == 0 ? "Calm" : r.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)).TextSize(12.5f).Medium().TabularNums()))])));

        Node Figure(string name, Action<TextBuilder> value) => Div().FlexCol().Gap(3).FlexNone().MinW(64).Children(
            Text(t =>
            {
                _ = meter.Tick.Value;
                value(t);
            }).TextSize(15).SemiBold().TabularNums().NoWrap(),
            Text(name).TextSize(11.5f).TextColor(static t => t.TextMuted).NoWrap());
    }

    static Node Key(string name, Func<Theme, Rgba> color) => Div().FlexRow().ItemsCenter().Gap(5).Children(
        Div().Size(7).Rounded(2).Bg(color), Text(name).TextSize(11).TextColor(static t => t.TextMuted));

    /// <summary>The last frames, the newest at the end: what the thread worked, and over it what it waited for.</summary>
    static Node Graph(Meter meter) => Canvas(() => (Meter: meter, Tick: meter.Tick.Value, Theme: Themes.Current), static (canvas, now) =>
    {
        var (w, h) = (canvas.Size.Width, canvas.Size.Height);
        var colors = now.Theme.Get<Colors>();
        // a refresh is two thirds of the way up
        float scale = h * 0.66f / (float)now.Meter.Refresh, bar = w / Meter.Kept;
        int frames = (int)Math.Min(now.Meter.Frames, Meter.Kept);
        for (int back = 0; back < frames; back++)
        {
            var note = now.Meter[back];
            float x = w - ((back + 1) * bar), worked = Math.Clamp((float)note.Work * scale, 1, h), waited = Math.Min((float)note.Wait * scale, h - worked);
            canvas.FillRect(new Bounds(x, h - worked - waited, bar, waited), colors.Slack);
            canvas.FillRect(new Bounds(x, h - worked, bar, worked), colors.Ink);
        }

        canvas.FillRect(new Bounds(0, h * 0.34f, w, 1), Look.Red);
    }).W(200).H(50).Role(Role.Image).Label("The last frames");
}
