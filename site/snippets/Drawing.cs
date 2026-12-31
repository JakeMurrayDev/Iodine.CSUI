using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Drawing;

static class Fills
{
    static Node Gradients()
    {
        #region gradients
        // 135 degrees: towards the bottom right.
        Div().Bg(Gradient.Linear(135, Rgba.Hex(0xFF6B6B), Rgba.Hex(0x845EF7)));

        // Up to four colours, spread evenly.
        Div().Bg(Gradient.Linear(90, Rgba.Hex(0x12B886), Rgba.Hex(0x4C8DFF), Rgba.Hex(0xBE4BDB)));

        // Out from the centre to the farthest corner.
        Div().Bg(Gradient.Radial(Rgba.Hex(0xFFD43B), Rgba.Hex(0xF76707), Rgba.Hex(0x16181D)));

        // Stops placed by hand: a shade over the top 40%.
        Div().Bg(Gradient.Linear(180,
            new ColorStop(Rgba.Hex(0x000000, 0.6f), 0),
            new ColorStop(Rgba.Transparent, 0.4f)));
        #endregion
        return Div();
    }
}

static class Edges
{
    static Node Borders()
    {
        #region borders
        // A quiet box with a coloured edge where reading starts.
        Div().Border().BorderColor(Rgba.Hex(0xE3E5E8)).BorderL(3).BorderLColor(Rgba.Hex(0x3B6FF5));

        // A tab: the line under it takes the accent while it is selected.
        Div().BorderB(2).BorderBColor(Rgba.Transparent).When(NodeStates.Selected, s => s.BorderBColor(Rgba.Hex(0x3B6FF5)));
        #endregion
        return Div();
    }

    static Node CornerCurves()
    {
        #region corner-curve
        // One card, and what is in it.
        Div().Rounded(20).CornerCurve(CornerCurve.Continuous).Bg(Rgba.White);

        // The whole app.
        Themes.LightTheme = Theme.Light with { CornerCurve = CornerCurve.Continuous };
        #endregion
        return Div();
    }

    static Node Shadows()
    {
        #region shadows
        // Close and dark, then wide and soft.
        Div().Bg(Rgba.White).Rounded(8).Shadow(
            new BoxShadow(Rgba.Black.WithAlpha(0.2f), new Point(0, 1), 2, 0),
            new BoxShadow(Rgba.Black.WithAlpha(0.12f), new Point(0, 8), 24, 0));

        // A well, pressed into the page.
        Div().Bg(Rgba.Hex(0xEEF0F2)).Rounded(8).Shadow(
            new BoxShadow(Rgba.Black.WithAlpha(0.2f), new Point(0, 1), 3, 0, Inset: true));
        #endregion
        return Div();
    }
}

static class Pictures
{
    static readonly ImageData[] Photos = new ImageData[3];

    static Node Images(Signal<ImageData?> current)
    {
        #region images
        return Div().Flex().Gap(10).Children(
            // From a file: read and decoded on the thread pool.
            Image("avatars/ada.png", ImageFit.Cover).Size(64).RoundedFull(),
            // Already decoded.
            Image(Photos[1], ImageFit.Cover).W(96).H(64).Rounded(10),
            // Contain, the default: the whole image, centred.
            Image(Photos[2]).Size(64).Border().BorderColor(Rgba.Hex(0x2C3038)),
            // Bound: shows nothing while null.
            Image(() => current.Value, ImageFit.Contain).Size(64));
        #endregion
    }

    static ImageData Decode(byte[] png, int width, int height, byte[] rgba)
    {
        #region image-data
        var fromFile = ImageData.Decode(png);   // PNG, JPEG, BMP, GIF, TGA, PSD, HDR
        var fromPixels = ImageData.FromRgba(width, height, rgba, premultiplied: false);
        #endregion
        return width > 0 ? fromFile : fromPixels;
    }

    static Node Retina(ImageData logo)
    {
        #region pixel-scale
        return Image(logo, pixelScale: 2);    // made for 2× displays: a 256 px image takes 128 logical px
        #endregion
    }

    static Node Wide(PlatformWindow window)
    {
        #region wide-colour
        window.ColorRange = ColorRange.High;              // or Wide, for Display P3 without the light

        var node = Div().Flex().Gap(10);
        return node.Children(
            Div().Size(64).Bg(Rgba.P3(1, 0.2f, 0.1f)),        // a red sRGB doesn't have
            Div().Size(64).Bg(Rgba.White.Brighten(3)),        // three times the light of white
            Image("photos/beach.heic", ColorRange.High).H(64),   // with all its colours and its light
            Text(() => $"The screen can go {node.ScreenColors().Headroom:0.0} times as bright as white"));
        #endregion
    }
}

static class Vectors
{
    #region svg
    static readonly SvgDocument Bell = SvgDocument.Parse("""
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor"
             stroke-width="2" stroke-linecap="round">
          <path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"/>
          <path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"/>
        </svg>
        """);

    static Node Icons() =>
        Div().Flex().Gap(12).ItemsCenter().Children(
            Svg(Bell).Size(20).TextColor(Rgba.Hex(0xECEDEF)),    // currentColor is the text colour
            Svg(Bell).Size(32).TextColor(t => t.Danger));
    #endregion

    public static Node Use() => Icons();

    static readonly float[] Series = new float[48];

    #region canvas
    static Node Chart(float[] series) => Canvas(c =>
    {
        var size = c.Size;
        var line = new PathBuilder();
        var area = new PathBuilder().MoveTo(0, size.Height);
        for (int i = 0; i < series.Length; i++)
        {
            float x = i * size.Width / (series.Length - 1), y = (1 - series[i]) * size.Height;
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

        var accent = Rgba.Hex(0x4C8DFF);
        c.Fill(area.ToPath(), accent.WithAlpha(0.18f));
        c.Stroke(line.ToPath(), new StrokeStyle(2, LineCap.Round, LineJoin.Round), accent);
    }).W(320).H(120);
    #endregion

    public static Node UseChart() => Chart(Series);

    #region canvas-bound
    static Node Meter(Signal<float> level) => Canvas(() => level.Value, (c, value) =>
    {
        var track = new Bounds(0, 0, c.Size.Width, c.Size.Height);
        c.FillRect(track, Rgba.Hex(0x2C3038), Corners.All(4));
        c.FillRect(track with { Width = c.Size.Width * value }, Rgba.Hex(0x3DD68C), Corners.All(4));
    }).W(160).H(8);
    #endregion

    public static Node UseMeter(Signal<float> level) => Meter(level);

    static Node Live(Signal<int> read, float[] readings)
    {
        #region canvas-live
        var points = new Point[readings.Length];      // kept, so that drawing makes nothing
        return Canvas(() => read.Value, (c, _) =>
        {
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new Point(i * c.Size.Width / (points.Length - 1), c.Size.Height * (1 - readings[i]));
            }

            c.FillArea(points, level: c.Size.Height, Rgba.Hex(0x3D8BFD, 0.1f));
            c.StrokeLine(points, width: 2, Rgba.Hex(0x3D8BFD));
        }).W(320).H(120);
        #endregion
    }

    static void Paths()
    {
        #region paths
        var star = VectorPath.Parse(
            "M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z");
        var badge = new PathBuilder()
            .AddRoundedRect(new Bounds(0, 0, 40, 24), Corners.All(12))
            .AddCircle(52, 12, 6)
            .ToPath();
        var arc = new PathBuilder().MoveTo(0, 20).ArcTo(20, 20, 0, false, true, 40, 20).ToPath();
        #endregion
        Console.WriteLine($"{star.Bounds} {badge.Bounds} {arc.Bounds}");
    }
}

static class Effects
{
    static Node Fixed()
    {
        #region opacity
        Div().Opacity(0.5f);                                  // the box and everything in it, at half
        #endregion
        return Div();
    }

    #region fade-turn
    static Node Card(Gradient fill, string label)
    {
        var hovered = Signal(false);
        var fade = Tween(() => hovered.Value ? 1f : 0.55f, TimeSpan.FromMilliseconds(160));
        var turn = Spring(() => hovered.Value ? 180f : 0f, SpringOptions.Gentle);

        return Div().Size(96).Rounded(16).Bg(fill).Flex().ItemsCenter().JustifyCenter()
            .Opacity(() => fade.Value)                       // a change rewrites one layer entry
            .Transform(() => Transform.Rotate(turn.Value))   // a change repaints
            .OnHover(h => hovered.Value = h)
            .Child(Text(label).Bold());
    }
    #endregion

    public static Node Use() => Card(Gradient.Linear(135, Rgba.Hex(0xFF6B6B), Rgba.Hex(0x845EF7)), "Aa");

    static Node Transforms()
    {
        #region transforms
        Div().Transform(Transform.Rotate(15));                               // about its centre
        Div().Transform(Transform.Scale(1.1f).Then(Transform.Rotate(15)));   // scale, then turn
        Div().Transform(Transform.Rotate(-8).About(0, 0));                   // about its top-left corner
        Div().Transform(Transform.Translate(0, -4));                         // drawn and hit 4 px higher
        Div().Transform(Transform.Skew(10, 0));
        #endregion
        return Div();
    }

    static Node Clip(ImageData photo)
    {
        #region clip
        // Clips what it holds to its rounded corners.
        return Div().Size(160).Rounded(20).OverflowHidden()
            .Child(Image(photo, ImageFit.Cover).SizeFull());
        #endregion
    }
}

static class Layers
{
    static readonly Rgba Surface = Rgba.Hex(0x1E2128), Line = Rgba.Hex(0x2A2E37), Hover = Rgba.Hex(0x232731);

    #region overlay
    static Node Menu(Signal<bool> open)
    {
        var button = Div().Px(12).H(30).Flex().ItemsCenter().Rounded(6)
            .Bg(Line).Cursor(CursorStyle.Pointer)
            .OnClick(_ => open.Value = !open.Peek())
            .Child(Text("Notifications"));

        var menu = Div().Absolute().Left(0).Top(36).W(240).P(6)
            .Rounded(8).Bg(Surface).Border().BorderColor(Line).ShadowLg()
            .Overlay(priority: 1)                  // above everything, outside the clips around it
            .Hidden(() => !open.Value);
        foreach (var item in new[] { "Mentions", "Replies", "Mute for an hour" })
        {
            menu.Child(Div().H(30).Px(10).Flex().ItemsCenter().Rounded(5).HoverBg(Hover)
                .OnClick(_ => open.Value = false)
                .Child(Text(item)));
        }

        return Div().H(80).OverflowHidden()        // clips: the menu still draws in full
            .Child(Div().Relative().Child(button).Child(menu));
    }
    #endregion

    public static Node Use(Signal<bool> open) => Menu(open);
}

static class Scrolling
{
    static Node List(Node[] rows)
    {
        #region drag-scroll
        return Div().W(320).H(220).OverflowYScroll()
            .DragScroll()               // by a mouse too; a finger always can
            .Children(rows);
        #endregion
    }

    static void Reveal(Node row)
    {
        #region scroll-into-view
        row.ScrollIntoView();                                    // the least scroll that shows it
        row.ScrollIntoView(ScrollAlign.Center, animate: true);   // centred, eased
        #endregion
    }

    static void Watch(Node list, Node shade)
    {
        #region scroll-state
        shade.Opacity(() => list.ScrollState().Offset.Y > 0 ? 1 : 0);   // rows have gone under the top
        list.Scrollbars(false);                                          // it draws bars of its own
        #endregion
    }

    static void Bars(SignalWindow window)
    {
        #region scrollbars
        window.Scrollbars = true;                                  // thumbs drawn over each scroll view
        window.ScrollbarLinger = TimeSpan.FromMilliseconds(900);   // shown this long after scrolling
        window.ScrollbarColor = Rgba.Hex(0x9BA1A9, 0.55f);
        #endregion
    }
}

static class SeeThrough
{
    static Node Frosted(Node page)
    {
        #region backdrop
        var panel = Div().Absolute().Top(24).Left(24).W(320).Rounded(16).P(16)
            .BackdropBlur(20)                                  // what lies under it, blurred
            .Bg(Rgba.White.WithAlpha(0.25f))                   // a translucent tint over the blur
            .Child(Text("Frosted").SemiBold());               // drawn sharp over both
        return Div().Relative().SizeFull().Children(page, panel);
        #endregion
    }

    static Node Bar(Node back, Node title, Node share, Node more)
    {
        #region glass
        return Div().Absolute().Top(12).Left(16).Right(16).FlexRow().ItemsCenter().JustifyBetween().Children(
            Div().Size(44).Rounded(22).Glass(Glass.Regular with { Interactive = true }).Child(back),
            title,
            Div().FlexRow().Gap(8).GlassGroup().Children(                                               // flow into each other
                Div().Size(44).Rounded(22).Glass(Glass.Regular with { Interactive = true }).Child(share),
                Div().Size(44).Rounded(22).Glass(t => Glass.Regular with { Tint = t.Accent }).Child(more)));
        #endregion
    }

    static Node Hosted(nint map, Node bar)
    {
        #region native-view
        return Div().Relative().SizeFull().Children(
            NativeViews.Supported
                ? NativeView(map).SizeFull()                       // a UIView, or an NSView on a Mac
                : Div().SizeFull().Child(Text("No map here")),
            bar);                                                  // drawn over the map; its glass is the system's there
        #endregion
    }

    static Node Zoomable(Node map)
    {
        #region pinch
        var zoom = Signal(1f);
        return Div().SizeFull().OverflowHidden().Child(map.Transform(() => Transform.Scale(zoom.Value)))
            .OnPinch(p =>
            {
                zoom.Value = Math.Clamp(zoom.Value * p.Scale, 0.25f, 4f);   // the factor since the last
                return true;                                               // hear the rest of it
            });
        #endregion
    }
}
