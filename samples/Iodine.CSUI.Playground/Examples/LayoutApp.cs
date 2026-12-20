using Iodine.CSUI;

using C = Iodine.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Examples;

/// <summary>A signals page Playground can open, drive and measure.</summary>
public interface ISignalsPage : IDisposable
{
    string Name { get; }
    SignalWindow Window { get; }
    FrameStats LastStats { get; }
    bool Dispatch(InputEvent e);
    bool Draw();
    /// <summary>Synthetic input for the smoke run, at frame <paramref name="tick"/> (about 60 a second).</summary>
    void Poke(int tick);
}

/// <summary>
/// The layout features in one window: tags that wrap, a grid of cards whose columns fill the width (resize the
/// window), cards kept at 16:9 by an aspect ratio, a table whose label column is as wide as its widest label,
/// and a virtual list of 20,000 messages whose rows differ in height, with buttons that jump through it.
/// </summary>
public sealed class SignalsLayoutApp : ISignalsPage
{
    static readonly string[] Names = ["Ada", "Grace", "Linus", "Margaret", "Ken", "Barbara", "Dennis", "Frances", "Edsger", "Radia"];
    static readonly string[] Words =
        "the layout engine places every box once its size is known and wraps lines where they no longer fit while grids share their width between columns".Split(' ');
    static readonly string[] Tags = ["design", "layout", "grid", "flex", "wrap", "virtual", "aspect", "gpu", "signals", "text", "scroll", "a11y", "theme", "native aot"];

    readonly SignalWindow _window;
    readonly (string Name, string Text)[] _messages = new (string, string)[20_000];
    readonly Signal<int> _selectedTags = new(0b101);
    VirtualList<(string Name, string Text)> _list = null!;
    Node _jumpEnd, _cards;

    public SignalsLayoutApp(IRenderHost host)
    {
        var rng = new Random(11);
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < _messages.Length; i++)
        {
            sb.Clear();
            int words = 3 + (int)(MathF.Pow((float)rng.NextDouble(), 2) * 45);
            for (int w = 0; w < words; w++)
            {
                sb.Append(w == 0 ? "" : " ").Append(Words[rng.Next(Words.Length)]);
            }

            _messages[i] = (Names[rng.Next(Names.Length)], $"#{i} · {sb}");
        }
        _window = SignalWindow.Mount(host, App);
    }

    public string Name => "layout";
    public SignalWindow Window => _window;
    public VirtualList<(string Name, string Text)> List => _list;
    public FrameStats LastStats => _window.LastStats;
    public bool Dispatch(InputEvent e) => _window.Dispatch(e);
    public bool Draw() => _window.Draw();
    public void Dispose() => _window.Dispose();

    static readonly Rgba Page = Rgba.Hex(0x16181D), Panel = Rgba.Hex(0x1F2228), Line = Rgba.Hex(0x2C3038),
        Muted = Rgba.Hex(0x8B93A1), Accent = Rgba.Hex(0x4C8DFF), Ink = Rgba.Hex(0xE6E8EC);

    Node App() =>
        Div().SizeFull().Bg(Page).TextColor(Ink).TextSm().Flex().P(16).Gap(16).Children(
            Div().Flex1().MinW(0).Gap(12).Children(
                Heading("Tags wrap onto new lines"),
                TagRow(),
                Heading("Cards: as many columns as fit, each card 16:9"),
                _cards = Div().Flex1().OverflowYScroll().Child(CardGrid()),
                Heading("A table grid: the label column fits its widest label"),
                Specs()),
            Div().W(400).Bg(Panel).Rounded(10).Border().BorderColor(Line).OverflowHidden().Children(
                Div().Flex().ItemsCenter().Gap(8).P(12).BorderB().BorderColor(Line).Children(
                    Div().Flex1().Child(Text($"{_messages.Length:N0} messages, each row its own height")),
                    Button("Top", () => _list.ScrollToIndex(0, ScrollAlign.Start, animate: true)),
                    Button("Middle", () => _list.ScrollToIndex(_messages.Length / 2, ScrollAlign.Center, animate: true)),
                    _jumpEnd = Button("End", () => _list.ScrollToIndex(_messages.Length - 1, ScrollAlign.End))),
                _list = C.VirtualList<(string Name, string Text)>.Root(() => _messages, 56, Message).Flex1()));

    static Node Heading(string text) => Div().Child(Text(text)).TextColor(Muted).TextXs();

    Node TagRow()
    {
        var row = Div().Flex().FlexWrap().Gap(6);
        for (int i = 0; i < Tags.Length; i++)
        {
            int bit = 1 << i;
            row.Child(Div().Px(10).Py(4).Rounded(12).Border().Cursor(CursorStyle.Pointer)
                .Bg(() => (_selectedTags.Value & bit) != 0 ? Accent : Panel)
                .BorderColor(() => (_selectedTags.Value & bit) != 0 ? Accent : Line)
                .OnClick(_ => _selectedTags.Value ^= bit)
                .Child(Text(Tags[i])));
        }
        return row;
    }

    Node CardGrid()
    {
        var grid = Div().GridColsFill(200).Gap(12).Pr(4);
        for (int i = 0; i < 24; i++)
        {
            float hue = i * 0.07f % 1;
            grid.Child(Div().Bg(Panel).Rounded(10).Border().BorderColor(Line).OverflowHidden().HoverBg(Line).Children(
                Div().AspectVideo().Bg(Gradient.Linear(135, Rgba.Hsl(hue, 0.55f, 0.45f), Rgba.Hsl((hue + 0.12f) % 1, 0.6f, 0.3f))),
                Div().P(10).Gap(2).Children(
                    Text($"Card {i + 1}").SemiBold(),
                    Text(i % 3 == 0 ? "A longer description that wraps onto a second line" : "Short note").TextColor(Muted).TextXs())));
        }
        return grid;
    }

    static Node Specs()
    {
        var grid = Div().GridCols(GridTrack.Auto, GridTrack.Fr(), GridTrack.Auto, GridTrack.Fr()).GapX(16).GapY(4).P(10).Bg(Panel).Rounded(8);
        (string, string)[] rows = [("Layout", "flex with wrap, grid"), ("Tracks", "px, %, fr, auto, min-max"), ("Lists", "virtual, measured heights"), ("Ratio", "aspect-ratio boxes")];
        foreach (var (k, v) in rows)
        {
            grid.Children(Text(k).TextColor(Muted), Text(v));
        }

        return grid;
    }

    static Node Button(string label, Action click) =>
        Div().Px(10).Py(4).Rounded(6).Bg(Line).HoverBg(Accent).Cursor(CursorStyle.Pointer).OnClick(_ => click()).Child(Text(label));

    static Node Message()
    {
        var row = C.VirtualList<(string Name, string Text)>.Required;
        return Div().Flex().Gap(10).Px(12).Py(8).BorderB().BorderColor(Line).Children(
            Div().Size(28).FlexNone().RoundedFull().Bg(() => Rgba.Hsl(row.Item.Name.Length * 0.13f % 1, 0.5f, 0.45f))
                .Flex().ItemsCenter().JustifyCenter().Child(Text(t => t.Append(row.Item.Name.AsSpan(0, 1))).SemiBold()),
            Div().Flex1().MinW(0).Gap(2).Children(
                Text(() => row.Item.Name).SemiBold(),
                Text(() => row.Item.Text).TextColor(Muted)));
    }

    /// <summary>Wheel the message list, jump through it now and then, and sweep the pointer over the cards.</summary>
    public void Poke(int tick)
    {
        var list = _list.Node.WindowPosition;
        var mid = new Point(list.X + 150, list.Y + 200);
        _window.Dispatch(new ScrollWheelEvent(mid, new Point(0, tick % 240 < 200 ? -9 : 30), Precise: true));
        if (tick % 150 == 75)
        {
            _list.ScrollToIndex(tick * 97 % _messages.Length, ScrollAlign.Start, animate: true);
        }

        if (tick % 300 == 0) { var at = _jumpEnd.WindowPosition; Click(new Point(at.X + 8, at.Y + 6)); }
        var cards = _cards.WindowPosition;
        _window.Dispatch(new MouseMoveEvent(new Point(cards.X + 40 + tick * 5 % 600, cards.Y + 60)));
    }

    void Click(Point p)
    {
        _window.Dispatch(new MouseDownEvent(p, MouseButton.Left));
        _window.Dispatch(new MouseUpEvent(p, MouseButton.Left));
    }
}
