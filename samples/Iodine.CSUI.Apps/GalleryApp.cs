using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Apps.Signals;

/// <summary>
/// The drawing features in one window: gradients, cards that fade and turn on hover, SVG icons tinted by
/// their text colour, images (made here, so the sample needs no files) clipped round, a canvas chart, a menu
/// drawn as an overlay above a clipped panel, and a list that scrolls by wheel, by its scrollbar, or by
/// dragging and flinging.
/// </summary>
public sealed class SignalsGalleryApp : ISignalsPage
{
    const string StarSvg = """
        <svg viewBox="0 0 24 24"><path fill="currentColor" d="M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z"/></svg>
        """;
    const string BellSvg = """
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"/><path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"/></svg>
        """;

    static readonly SvgDocument Star = SvgDocument.Parse(StarSvg);
    static readonly SvgDocument Bell = SvgDocument.Parse(BellSvg);

    readonly SignalWindow _window;
    readonly Signal<bool> _menuOpen = new(false);
    readonly ImageData[] _images = new ImageData[6];
    readonly float[] _series = new float[48];
    Node _list, _menuButton;

    public SignalsGalleryApp(IRenderHost host)
    {
        for (int i = 0; i < _images.Length; i++)
        {
            _images[i] = MakeImage(i);
        }

        var rng = new Random(7);
        float v = 0.5f;
        for (int i = 0; i < _series.Length; i++)
        {
            _series[i] = v = Math.Clamp(v + (float)(rng.NextDouble() - 0.5) * 0.25f, 0.05f, 0.95f);
        }

        _window = SignalWindow.Mount(host, App);
    }

    public string Name => "gallery";
    public SignalWindow Window => _window;
    public Node List => _list;
    public Node MenuButton => _menuButton;
    public bool MenuOpen => _menuOpen.Peek();
    public FrameStats LastStats => _window.LastStats;
    public bool Dispatch(InputEvent e) => _window.Dispatch(e);
    public bool Draw() => _window.Draw();
    public void Dispose() => _window.Dispose();

    /// <summary>Sweep across the cards (they fade and turn), open and close the menu, wheel and fling the list.</summary>
    public void Poke(int g)
    {
        Dispatch(new MouseMoveEvent(new Point(40 + g * 7 % 330, 110)));
        var button = MenuButton.WindowPosition;
        if (g % 40 == 0) { var at = new Point(button.X + 10, button.Y + 10); Dispatch(new MouseDownEvent(at, MouseButton.Left)); Dispatch(new MouseUpEvent(at, MouseButton.Left)); }
        var list = List.WindowPosition;
        var mid = new Point(list.X + 120, list.Y + 110);
        if (g % 25 == 0)
        {
            Dispatch(new ScrollWheelEvent(mid, new Point(0, g % 50 == 0 ? -60 : 40)));
        }

        int k = g % 60;
        if (k == 30)
        {
            Dispatch(new MouseDownEvent(mid, MouseButton.Left));
        }
        else if (k is > 30 and < 35)
        {
            Dispatch(new MouseMoveEvent(new Point(mid.X, mid.Y - 20 * (k - 30))));
        }
        else if (k == 35)
        {
            Dispatch(new MouseUpEvent(new Point(mid.X, mid.Y - 80), MouseButton.Left));
        }
    }

    /// <summary>A 128 px swirl of colour, premultiplied.</summary>
    static ImageData MakeImage(int seed)
    {
        const int N = 128;
        var px = new byte[N * N * 4];
        for (int y = 0; y < N; y++)
        {
            for (int x = 0; x < N; x++)
            {
                float dx = x - N / 2f, dy = y - N / 2f;
                float hue = (MathF.Atan2(dy, dx) / MathF.Tau * 360 + seed * 60 + MathF.Sqrt(dx * dx + dy * dy) * 2) % 360;
                var c = Rgba.Hsl((hue < 0 ? hue + 360 : hue) / 360f, 0.6f, 0.55f);
                int i = (y * N + x) * 4;
                px[i] = (byte)(c.R * 255);
                px[i + 1] = (byte)(c.G * 255);
                px[i + 2] = (byte)(c.B * 255);
                px[i + 3] = 255;
            }
        }

        return ImageData.FromRgba(N, N, px, premultiplied: true);
    }

    static Node Heading(string text) => Div().TextColor(AppTheme.Muted).TextSm().Child(Text(text));

    static Node Panel(string title, Node body) =>
        Div().FlexCol().Gap(10).P(14).Rounded(10).Bg(AppTheme.Surface).Border(1).BorderColor(AppTheme.Border)
            .Child(Heading(title)).Child(body);

    // Fades up and turns half a turn while the pointer is over it. The fade rewrites one layer's opacity a
    // frame; the turn repaints.
    static Node Card(Gradient fill, string label)
    {
        var hovered = Signal(false);
        var fade = Tween(() => hovered.Value ? 1f : 0.55f, TimeSpan.FromMilliseconds(160));
        var turn = Spring(() => hovered.Value ? 180f : 0f, SpringOptions.Gentle);
        return Div().W(96).H(96).Rounded(16).Bg(fill).Flex().ItemsCenter().JustifyCenter()
            .Opacity(() => fade.Value).Transform(() => Transform.Rotate(turn.Value))
            .OnHover(h => hovered.Value = h)
            .Child(Div().Bold().Child(Text(label)));
    }

    Node Chart() => Canvas(c =>
    {
        var size = c.Size;
        var line = new PathBuilder();
        var area = new PathBuilder().MoveTo(0, size.Height);
        for (int i = 0; i < _series.Length; i++)
        {
            float x = i * size.Width / (_series.Length - 1), y = (1 - _series[i]) * size.Height;
            if (i == 0)
            {
                line.MoveTo(x, y);
            }
            else
            {
                line.LineTo(x, y);
            }

            area.LineTo(x, y);
        }
        area.LineTo(size.Width, size.Height).Close();
        c.Fill(area.ToPath(), AppTheme.Accent.WithAlpha(0.18f));
        c.Stroke(line.ToPath(), new StrokeStyle(2, LineCap.Round, LineJoin.Round), AppTheme.Accent);
    }).W(320).H(120);

    Node Menu()
    {
        _menuButton = Div().Flex().ItemsCenter().Gap(8).H(30).Px(12).Rounded(6).Bg(AppTheme.Button).HoverBg(AppTheme.ButtonHover)
            .Cursor(CursorStyle.Pointer).OnClick(_ => _menuOpen.Value = !_menuOpen.Peek())
            .Child(Svg(Bell).W(16).H(16)).Child(Text("Notifications"));
        var menu = Div().Absolute().Left(0).Top(36).W(240).FlexCol().P(6).Rounded(8).Bg(AppTheme.Surface)
            .Border(1).BorderColor(AppTheme.Border).ShadowLg().Overlay(priority: 1)
            .Hidden(() => !_menuOpen.Value);
        foreach (var item in (ReadOnlySpan<string>)["Mentions", "Replies", "Reactions", "Mute for an hour"])
        {
            menu.Child(Div().H(30).Px(10).Flex().ItemsCenter().Rounded(5).HoverBg(AppTheme.RowHover)
                .OnClick(_ => _menuOpen.Value = false).Child(Text(item)));
        }
        // The panel clips what it holds; the menu, an overlay, is drawn above it and everything after it.
        return Div().H(80).OverflowHidden().Child(Div().Relative().Child(_menuButton).Child(menu));
    }

    Node App()
    {
        _list = Div().W(320).H(220).OverflowYScroll().DragScroll().Rounded(8).Bg(AppTheme.Background);
        for (int i = 0; i < 60; i++)
        {
            _list.Child(Div().H(36).FlexNone().Flex().ItemsCenter().Gap(10).Px(10).BorderB(1).BorderColor(AppTheme.RowBorder)
                .Child(Image(_images[i % _images.Length], ImageFit.Cover).W(24).H(24).RoundedFull())
                .Child(Text($"Item {i + 1}")));
        }

        var gradients = Div().Flex().Gap(12)
            .Child(Card(Gradient.Linear(135, Rgba.Hex(0xFF6B6B), Rgba.Hex(0x845EF7)), "Aa"))
            .Child(Card(Gradient.Linear(90, Rgba.Hex(0x12B886), Rgba.Hex(0x4C8DFF), Rgba.Hex(0xBE4BDB)), "Bb"))
            .Child(Card(Gradient.Radial(Rgba.Hex(0xFFD43B), Rgba.Hex(0xF76707), Rgba.Hex(0x16181D)), "Cc"));

        var icons = Div().Flex().Gap(12).ItemsCenter()
            .Child(Svg(Star).W(28).H(28).TextColor(Rgba.Hex(0xFFD43B)))
            .Child(Svg(Star).W(28).H(28).TextColor(AppTheme.Accent))
            .Child(Svg(Bell).W(28).H(28).TextColor(AppTheme.Text))
            .Child(Svg(Bell).W(40).H(40).TextColor(AppTheme.Danger));

        var photos = Div().Flex().Gap(10)
            .Child(Image(_images[0], ImageFit.Cover).W(64).H(64).RoundedFull())
            .Child(Image(_images[1], ImageFit.Cover).W(96).H(64).Rounded(10))
            .Child(Image(_images[2], ImageFit.Contain).W(64).H(64).Border(1).BorderColor(AppTheme.Border));

        return Div().SizeFull().FlexCol().Gap(16).P(24).Bg(AppTheme.Background).TextColor(AppTheme.Text)
            .Child(Div().TextSize(18).Child(Text("Drawing")))
            .Child(Div().Flex().Gap(16).ItemsStart()
                .Child(Panel("Gradients · hover to fade and turn", gradients))
                .Child(Panel("SVG, tinted by text colour", icons))
                .Child(Panel("Images, clipped to their corners", photos)))
            .Child(Div().Flex().Gap(16).ItemsStart()
                .Child(Panel("Canvas", Chart()))
                .Child(Panel("Overlay menu", Menu()))
                .Child(Panel("Wheel, scrollbar, or drag and fling", _list)));
    }
}
