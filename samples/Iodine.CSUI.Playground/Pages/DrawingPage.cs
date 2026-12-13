using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class DrawingPage
{
    enum Fill { Linear, Radial, Solid }
    enum ShadowSize { None, Small, Medium, Large }

    static ImageData? s_plasma;

    /// <summary>A picture made here from numbers, so the page needs no image files.</summary>
    internal static ImageData Plasma => s_plasma ??= MakePlasma(256);

    static ImageData MakePlasma(int n)
    {
        var rgba = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float u = x / (float)n, v = y / (float)n;
                float k = MathF.Sin(u * 9) + MathF.Sin(v * 7 + u * 3) + MathF.Sin(MathF.Sqrt((u - .5f) * (u - .5f) + (v - .5f) * (v - .5f)) * 18);
                var c = Rgba.Hsl((k / 6 + 0.55f) % 1, 0.65f, 0.55f);
                int i = (y * n + x) * 4;
                rgba[i] = (byte)(c.R * 255); rgba[i + 1] = (byte)(c.G * 255); rgba[i + 2] = (byte)(c.B * 255); rgba[i + 3] = 255;
            }
        }

        return ImageData.FromRgba(n, n, rgba, premultiplied: false);
    }

    static readonly SvgDocument Bell = SvgDocument.Parse("""
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"/><path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"/>
        </svg>
        """);
    static readonly SvgDocument Star = SvgDocument.Parse("""
        <svg viewBox="0 0 24 24" fill="currentColor"><path d="M12 2l3.1 6.3 6.9 1-5 4.9 1.2 6.8L12 17.8 5.8 21l1.2-6.8-5-4.9 6.9-1z"/></svg>
        """);
    static readonly SvgDocument Heart = SvgDocument.Parse("""
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round">
          <path d="M19 14c1.5-1.5 3-3.2 3-5.5A5.5 5.5 0 0 0 16.5 3c-1.8 0-3 .5-4.5 2-1.5-1.5-2.7-2-4.5-2A5.5 5.5 0 0 0 2 8.5c0 2.3 1.5 4 3 5.5l7 7Z"/>
        </svg>
        """);
    static readonly SvgDocument Gear = SvgDocument.Parse("""
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
          <circle cx="12" cy="12" r="3"/>
          <path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06A1.65 1.65 0 0 0 4.68 15a1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06A1.65 1.65 0 0 0 9 4.68a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06A1.65 1.65 0 0 0 19.4 9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/>
        </svg>
        """);
    static readonly SvgDocument Badge = SvgDocument.Parse("""
        <svg viewBox="0 0 120 120">
          <defs>
            <linearGradient id="g" x1="0" y1="0" x2="1" y2="1">
              <stop offset="0" stop-color="#F97316"/><stop offset="0.5" stop-color="#EC4899"/><stop offset="1" stop-color="#8B5CF6"/>
            </linearGradient>
            <radialGradient id="r" cx="0.35" cy="0.3" r="0.7">
              <stop offset="0" stop-color="#fff" stop-opacity="0.6"/><stop offset="1" stop-color="#fff" stop-opacity="0"/>
            </radialGradient>
            <clipPath id="c"><circle cx="60" cy="60" r="54"/></clipPath>
          </defs>
          <circle cx="60" cy="60" r="56" fill="url(#g)"/>
          <rect x="0" y="0" width="120" height="120" fill="url(#r)" clip-path="url(#c)"/>
          <text x="60" y="72" text-anchor="middle" font-size="34" font-weight="700" fill="#fff">SVG</text>
        </svg>
        """);

    public static Node Build(PlaygroundApp app) => Kit.Page("Drawing",
        "Everything is drawn through one WebGPU renderer as quads, shadows, glyphs and images, in as few draw calls as " +
        "the overlaps allow. Fades and turns rewrite one entry in a table the GPU reads: nothing is laid out again.",
        Gradients(), Transforms(), Backdrops(), Boxes(), Images(), Vectors(), Paint(), Overlays());

    static Node Gradients()
    {
        var kind = Signal(Fill.Linear);
        var angle = Signal(135.0);
        var from = Signal(Kit.Palette[4]);
        var to = Signal(Kit.Palette[1]);
        var middle = Signal(false);

        var box = Div().H(220).Rounded(12).Bind(() =>
        {
            var a = from.Value; var b = to.Value; bool m = middle.Value;
            var c = Rgba.Hex(0xFFFFFF);
            return kind.Value switch
            {
                Fill.Linear => m ? Gradient.Linear((float)angle.Value, a, c, b) : Gradient.Linear((float)angle.Value, a, b),
                Fill.Radial => m ? Gradient.Radial(a, c, b) : Gradient.Radial(a, b),
                _ => Gradient.Linear(0, a, a),
            };
        }, static (n, g) => n.StyleRef.BackgroundGradient = g);

        return Kit.Section("Gradients",
            "Two to four stops, blended in premultiplied alpha with a little noise so slow gradients don't band. A " +
            "gradient is a plain 48-byte value: changing one restyles its quad in place.",
            Kit.Split(box,
                Kit.Column(
                    Kit.Segmented(kind, (Fill.Linear, "Linear"), (Fill.Radial, "Radial"), (Fill.Solid, "Solid")),
                    Kit.Slider("Angle", angle, 0, 360),
                    Kit.Labelled("From", Kit.Swatches(from)),
                    Kit.Labelled("To", Kit.Swatches(to)),
                    Kit.Switch("White stop in the middle", middle))));
    }

    static Node Transforms()
    {
        var rotate = Signal(0.0);
        var scale = Signal(1.0);
        var skew = Signal(0.0);
        var shift = Signal(0.0);
        var opacity = Signal(1.0);

        Node Card()
        {
            var hovered = Signal(false);
            var fade = Tween(() => hovered.Value ? 1f : 0.6f, TimeSpan.FromMilliseconds(180));
            var turn = Spring(() => hovered.Value ? 180f : 0f, SpringOptions.Wobbly);
            return Div().Size(84).Rounded(16).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .Bg(Gradient.Linear(135, Kit.Palette[2], Kit.Palette[1]))
                .Opacity(() => fade.Value).Transform(() => Transform.Rotate(turn.Value))
                .OnHover(h => hovered.Value = h)
                .Child(Text("hover").TextSm().SemiBold().TextColor(Rgba.White));
        }

        var target = Div().Size(140).Rounded(18).FlexCol().ItemsCenter().JustifyCenter().Gap(4).ShadowMd()
            .Bg(Gradient.Linear(135, Kit.Palette[0], Kit.Palette[7]))
            .Transform(() => Transform.Translate((float)shift.Value, 0)
                .Then(Transform.Rotate((float)rotate.Value))
                .Then(Transform.Scale((float)scale.Value))
                .Then(Transform.Skew((float)skew.Value, 0)))
            .Opacity(() => (float)opacity.Value)
            .Children(
                Text("Iodine").TextXl().Bold().TextColor(Rgba.White),
                Kit.Button("Press me", () => { }).Label("A button that moves with its card"));

        return Kit.Section("Transforms and opacity",
            "Transforms change where a box is drawn and hit, not its layout: the button still takes clicks where it " +
            "is drawn. After the first change the card gets a live layer, and each later change rewrites that layer's " +
            "matrix in place. The small cards fade and turn on hover with a tween and a spring.",
            Kit.Split(
                Div().H(300).Flex().ItemsCenter().JustifyCenter().Gap(60).Rounded(8).Bg(static t => t.Background)
                    .Children(target, Div().FlexCol().Gap(16).Children(Card(), Card())),
                Kit.Column(
                    Kit.Slider("Turn (°)", rotate, -180, 180),
                    Kit.Slider("Scale", scale, 0.3, 2, 0.05, "0.00"),
                    Kit.Slider("Skew (°)", skew, -40, 40),
                    Kit.Slider("Move (px)", shift, -120, 120),
                    Kit.Slider("Opacity", opacity, 0, 1, 0.05, "0.00"),
                    Kit.Button("Reset", () =>
                    {
                        using var _ = BatchScope();
                        rotate.Value = 0; scale.Value = 1; skew.Value = 0; shift.Value = 0; opacity.Value = 1;
                    }))));
    }

    static Node Backdrops()
    {
        var radius = Signal(16.0);
        var tint = Signal(0.25);
        var shift = Signal(0.0);
        var dark = Signal(false);

        var panel = Div().Absolute().Left(60).Top(70).W(280).H(160).Rounded(20).P(18).FlexCol().Gap(6)
            .BackdropBlur(() => (float)radius.Value)
            .Bg(() => (dark.Value ? Rgba.Hex(0x101014) : Rgba.White).WithAlpha((float)tint.Value))
            .Border(1).BorderColor(Rgba.White.WithAlpha(0.35f))
            .Transform(() => Transform.Translate((float)shift.Value, 0))
            .Children(
                Text("Frosted").TextXl().Bold().TextColor(() => dark.Value ? Rgba.White : Rgba.Black),
                Text("What lies under the panel is blurred; its own text is drawn after, sharp.").TextSm()
                    .TextColor(() => dark.Value ? Rgba.White : Rgba.Black));

        var scenery = Div().H(300).Rounded(8).OverflowHidden().Relative().Bg(static t => t.Background).Children(
            Div().Absolute().Left(40).Top(40).Size(140).RoundedFull().Bg(Kit.Palette[0]),
            Div().Absolute().Left(220).Top(120).Size(160).RoundedFull().Bg(Kit.Palette[2]),
            Div().Absolute().Left(420).Top(30).Size(120).RoundedFull().Bg(Kit.Palette[4]),
            Div().Absolute().Left(500).Top(170).Size(100).Rounded(16).Bg(Kit.Palette[6]),
            Div().Absolute().Left(30).Top(150).Child(Text("Iodine.CSUI · Iodine.CSUI · Iodine.CSUI").TextSize(30).Bold()),
            panel);

        return Kit.Section("Backdrop blur",
            "A frosted panel: what is drawn under it is blurred inside its rounded box, and its own background, " +
            "translucent here, tints the blur. The renderer pauses at the panel's place in draw order, blurs that part " +
            "of what it has drawn on the GPU, and goes on.",
            Kit.Split(scenery,
                Kit.Column(
                    Kit.Slider("Blur (px)", radius, 0, 60),
                    Kit.Slider("Tint", tint, 0, 1, 0.05, "0.00"),
                    Kit.Slider("Move (px)", shift, -40, 300),
                    Kit.Switch("Dark tint", dark))));
    }

    static Node Boxes()
    {
        var radius = Signal(16.0);
        var border = Signal(2.0);
        var shadow = Signal(ShadowSize.Medium);
        var clip = Signal(true);

        var box = Div().Size(200).Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Accent)
            .Bind(() => (float)radius.Value, static (n, r) => n.StyleRef.CornerRadii = Corners.All(r))
            .Bind(() => (float)border.Value, static (n, w) => n.StyleRef.BorderWidths = Edges.All(w))
            .Bind(() => shadow.Value, static (n, s) => n.StyleRef.Shadow = s switch
            {
                ShadowSize.Small => new BoxShadow(Rgba.Black.WithAlpha(0.25f), new Point(0, 1), 3, 0),
                ShadowSize.Medium => new BoxShadow(Rgba.Black.WithAlpha(0.35f), new Point(0, 4), 12, 0),
                ShadowSize.Large => new BoxShadow(Rgba.Black.WithAlpha(0.45f), new Point(0, 14), 40, 0),
                _ => null,
            })
            .Bind(() => clip.Value, static (n, c) => n.StyleRef.OverflowX = n.StyleRef.OverflowY = c ? Overflow.Hidden : Overflow.Visible)
            .Child(Image(Plasma, ImageFit.Cover).W(260).H(140));

        return Kit.Section("Corners, borders, shadows and clips",
            "A box with rounded corners that clips pushes a clip the GPU tests every pixel against, antialiased under " +
            "any transform. The picture inside is wider than the box: turn clipping off to see all of it.",
            Kit.Split(Div().H(260).Flex().ItemsCenter().JustifyCenter().Child(box),
                Kit.Column(
                    Kit.Slider("Corner radius", radius, 0, 100),
                    Kit.Slider("Border width", border, 0, 12),
                    Kit.Labelled("Shadow", Kit.Segmented(shadow,
                        (ShadowSize.None, "None"), (ShadowSize.Small, "S"), (ShadowSize.Medium, "M"), (ShadowSize.Large, "L"))),
                    Kit.Switch("Clip what it holds", clip))));
    }

    static Node Images()
    {
        static Node Fit(ImageFit fit, string name) => Div().FlexCol().Gap(6).Children(
            Div().W(150).H(100).Rounded(8).Border(1).BorderColor(static t => t.Border).OverflowHidden()
                .Bg(static t => t.Background).Child(Image(Plasma, fit).SizeFull()),
            Text(name).TextXs().TextColor(static t => t.TextMuted));
        return Kit.Section("Images",
            "Images are decoded once, colour-managed to sRGB, packed into texture pages and drawn with mipmaps. The " +
            "same 256 px picture, placed five ways in a 150 × 100 box, and clipped round as an avatar.",
            Kit.Row(
                Fit(ImageFit.Contain, "Contain"), Fit(ImageFit.Cover, "Cover"), Fit(ImageFit.Fill, "Fill"),
                Fit(ImageFit.None, "None"), Fit(ImageFit.ScaleDown, "ScaleDown"),
                Div().FlexCol().Gap(6).Children(Image(Plasma, ImageFit.Cover).Size(100).RoundedFull(),
                    Text("RoundedFull").TextXs().TextColor(static t => t.TextMuted))));
    }

    static Node Vectors()
    {
        var size = Signal(40.0);
        var tint = Signal(Kit.Palette[0]);
        Node Icon(SvgDocument doc) => Svg(doc).TextColor(() => tint.Value)
            .Bind(() => (float)size.Value, static (n, s) => { ref var st = ref n.StyleRef; st.Width = s; st.Height = s; });
        return Kit.Section("SVG",
            "SVG documents parse into vector paths, rasterized once per size into the glyph atlas. currentColor is " +
            "the node's text colour, so an icon follows .TextColor. The badge uses linear and radial gradients, a clip " +
            "path and text, all drawn from the document.",
            Kit.Split(
                Div().H(160).Flex().ItemsCenter().Gap(24).Children(Icon(Bell), Icon(Star), Icon(Heart), Icon(Gear),
                    Svg(Badge).Size(120)),
                Kit.Column(Kit.Slider("Icon size", size, 12, 96), Kit.Labelled("Colour", Kit.Swatches(tint)))));
    }

    static Node Paint()
    {
        var strokes = new List<(List<Point> Points, Rgba Color, float Width)>();
        var version = Signal(0);
        var width = Signal(6.0);
        var color = Signal(Kit.Palette[0]);
        bool drawing = false;
        Node pad = default;

        Point Local(Point p)
        {
            var o = pad.WindowPosition;
            return new Point(p.X - o.X, p.Y - o.Y);
        }

        pad = Canvas(() => version.Value, (c, _) =>
            {
                c.FillRect(new Bounds(0, 0, c.Size.Width, c.Size.Height), Themes.Current.Background, Corners.All(8));
                foreach (var (points, ink, w) in strokes)
                {
                    if (points.Count == 0)
                    {
                        continue;
                    }

                    var b = new PathBuilder().MoveTo(points[0].X, points[0].Y);
                    if (points.Count == 1)
                    {
                        b.LineTo(points[0].X + 0.1f, points[0].Y);
                    }

                    for (int i = 1; i < points.Count; i++)
                    {
                        b.LineTo(points[i].X, points[i].Y);
                    }

                    c.Stroke(b.ToPath(), new StrokeStyle(w, LineCap.Round, LineJoin.Round), ink);
                }
            })
            .H(280).Rounded(8).Border(1).BorderColor(static t => t.Border).Cursor(CursorStyle.Crosshair)
            .OnMouseDown(e =>
            {
                drawing = true;
                strokes.Add(([Local(e.Position)], color.Peek(), (float)width.Peek()));
                version.Value++;
            })
            .OnMouseMove(e =>
            {
                if (!drawing)
                {
                    return;
                }

                strokes[^1].Points.Add(Local(e.Position));
                version.Value++;
            })
            .OnMouseUp(_ => drawing = false);

        var wave = Signal(0f);
        var running = Signal(false);
        var chart = Canvas(() => wave.Value, (c, phase) =>
        {
            var size = c.Size;
            var line = new PathBuilder();
            var area = new PathBuilder().MoveTo(0, size.Height);
            for (int i = 0; i <= 64; i++)
            {
                float x = i * size.Width / 64, t = i / 64f;
                float y = size.Height * (0.5f - 0.35f * MathF.Sin(t * 12 + phase) * MathF.Cos(t * 3 - phase * 0.5f));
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
            var accent = Themes.Current.Accent;
            c.Fill(area.ToPath(), accent.WithAlpha(0.18f));
            c.Stroke(line.ToPath(), new StrokeStyle(2, LineCap.Round, LineJoin.Round), accent);
        }).H(140).WFull();
        var frames = EveryFrame(dt => wave.Value = wave.Peek() + (float)dt.TotalSeconds * 2);
        Effect(() =>
        {
            if (running.Value)
            {
                frames.Resume();
            }
            else
            {
                frames.Pause();
            }
        });

        return Kit.Section("Canvas",
            "A canvas draws paths, rectangles and images in its box whenever what it reads changes. Draw on the pad " +
            "with the pointer; the chart below is redrawn every frame from a phase signal.",
            Kit.Split(Div().FlexCol().Gap(12).Children(pad, chart),
                Kit.Column(
                    Kit.Slider("Pen width", width, 1, 30),
                    Kit.Labelled("Ink", Kit.Swatches(color)),
                    Kit.Row(
                        Kit.Button("Undo stroke", () => { if (strokes.Count > 0) { strokes.RemoveAt(strokes.Count - 1); version.Value++; } }),
                        Kit.Button("Clear", () => { strokes.Clear(); version.Value++; })),
                    Kit.Switch("Animate the chart", running))));
    }

    static Node Overlays()
    {
        var open = Signal(false);
        var menu = Kit.Surface(Div()).Absolute().Left(0).Top(40).W(240)
            .Overlay(priority: 1)
            .Hidden(() => !open.Value);
        foreach (var item in new[] { "Drawn above everything", "Outside the clip around it", "Hit before what's under it" })
        {
            menu.Child(Kit.Item(Div()).Hover(static s => s.Bg(static t => t.Border)).OnClick(_ => open.Value = false).Child(Text(item)));
        }

        return Kit.Section("Overlays",
            "The grey box below clips what it holds to 70 px. The menu is an overlay: drawn after everything else, " +
            "outside its ancestors' clips, and hit first. Popups and menus are made of the same thing.",
            Div().H(70).OverflowHidden().Rounded(8).Bg(static t => t.Background).P(12)
                .Child(Div().Relative().Children(Kit.Button("Open the overlay", () => open.Value = !open.Peek()), menu)));
    }
}
