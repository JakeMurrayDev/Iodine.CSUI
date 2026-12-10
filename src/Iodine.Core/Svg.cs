using System.Globalization;
using System.Numerics;

namespace Iodine;

/// <summary>A fill or stroke colour from SVG: a colour, or <c>currentColor</c> (the text colour where it is drawn) at an opacity.</summary>
public readonly record struct SvgPaint(Rgba Color, bool Current = false)
{
    public Rgba Resolve(Rgba current) => Current ? current.WithAlpha(current.A * Color.A) : Color;
}

/// <summary>One shape of an SVG document, in the document's user units with its transforms applied.</summary>
public sealed record SvgShape(VectorPath Path, SvgPaint? Fill, FillRule Rule, SvgPaint? Stroke, StrokeStyle StrokeStyle);

/// <summary>
/// A static SVG drawing: the subset icons and simple illustrations use. Supported are <c>svg</c> (viewBox, width,
/// height), <c>g</c>, <c>path</c>, <c>rect</c> (rounded too), <c>circle</c>, <c>ellipse</c>, <c>line</c>,
/// <c>polyline</c> and <c>polygon</c>, with fill, stroke and their opacities, fill-rule, stroke width, caps, joins
/// and miter limit, opacity, transforms, and the same as <c>style</c> declarations. Colours are names, hex,
/// rgb()/rgba(), <c>none</c> and <c>currentColor</c>. Not supported: gradients, patterns, masks, clip paths,
/// text, images, <c>use</c>, CSS stylesheets, dashes and filters; such parts are skipped.
/// </summary>
public sealed class SvgDocument
{
    /// <summary>The user-space rectangle the drawing occupies (its viewBox, or 0,0 and its size).</summary>
    public Bounds ViewBox { get; }
    /// <summary>Its natural size: its width and height, else its viewBox's.</summary>
    public Size Size { get; }
    public IReadOnlyList<SvgShape> Shapes => _shapes;
    readonly SvgShape[] _shapes;   // painted by index: an interface's enumerator would allocate every frame

    SvgDocument(Bounds viewBox, Size size, List<SvgShape> shapes)
    {
        ViewBox = viewBox;
        Size = size;
        _shapes = shapes.ToArray();
    }

    public static SvgDocument Load(string path) => Parse(File.ReadAllText(path));

    public static SvgDocument Parse(string xml)
    {
        var reader = new SvgXmlReader(xml);
        var shapes = new List<SvgShape>();
        var stack = new Stack<State>();
        Bounds viewBox = Bounds.Empty;
        Size size = Size.Zero;
        bool root = true;
        int skipDepth = -1;
        while (reader.Read())
        {
            if (reader.NodeType == SvgXmlReader.Kind.EndElement)
            {
                if (skipDepth == reader.Depth) skipDepth = -1;
                else if (skipDepth < 0 && reader.LocalName is "svg" or "g" && stack.Count > 0) stack.Pop();
                continue;
            }
            if (reader.NodeType != SvgXmlReader.Kind.Element || skipDepth >= 0) continue;
            string name = reader.LocalName;
            var parent = stack.Count > 0 ? stack.Peek() : State.Initial;
            var st = parent.Inherit(reader);
            switch (name)
            {
                case "svg":
                    if (root)
                    {
                        root = false;
                        float w = Length(reader.GetAttribute("width")), h = Length(reader.GetAttribute("height"));
                        var vb = reader.GetAttribute("viewBox");
                        if (vb is not null)
                        {
                            var n = Numbers(vb);
                            if (n.Count == 4) viewBox = new Bounds(n[0], n[1], n[2], n[3]);
                        }
                        if (viewBox.IsEmpty) viewBox = new Bounds(0, 0, w > 0 ? w : 100, h > 0 ? h : 100);
                        size = new Size(w > 0 ? w : viewBox.Width, h > 0 ? h : viewBox.Height);
                    }
                    if (!reader.IsEmptyElement) stack.Push(st);
                    break;
                case "g":
                    if (!reader.IsEmptyElement) stack.Push(st);
                    break;
                case "path":
                case "rect":
                case "circle":
                case "ellipse":
                case "line":
                case "polyline":
                case "polygon":
                {
                    var path = Shape(name, reader);
                    if (path is null || path.IsEmpty) break;
                    if (!st.Transform.IsIdentity) path = path.Transformed(st.Transform);
                    float scale = MathF.Sqrt(MathF.Abs(st.Transform.GetDeterminant()));
                    var fill = st.Fill is { } f ? f with { Color = f.Color.WithAlpha(f.Color.A * st.FillOpacity * st.Opacity) } : (SvgPaint?)null;
                    var stroke = st.Stroke is { } s && st.StrokeWidth > 0 ? s with { Color = s.Color.WithAlpha(s.Color.A * st.StrokeOpacity * st.Opacity) } : (SvgPaint?)null;
                    shapes.Add(new SvgShape(path, fill, st.Rule, stroke, new StrokeStyle(st.StrokeWidth * scale, st.Cap, st.Join, st.MiterLimit)));
                    break;
                }
                default:
                    // defs, clipPath, mask, text and the like: skip them and what they hold.
                    if (!reader.IsEmptyElement) skipDepth = reader.Depth;
                    break;
            }
        }
        if (root) throw new FormatException("Not an SVG document.");
        return new SvgDocument(viewBox, size, shapes);
    }

    /// <summary>
    /// Draw the document into <paramref name="box"/> (logical px) at <paramref name="scale"/>, its viewBox fitted
    /// inside and centred (SVG's <c>xMidYMid meet</c>), with <paramref name="current"/> for <c>currentColor</c>.
    /// </summary>
    public void Paint(Scene scene, PathCache cache, in Bounds box, float scale, Rgba current, in Bounds mask)
    {
        if (ViewBox.Width <= 0 || ViewBox.Height <= 0) return;
        float k = MathF.Min(box.Width / ViewBox.Width, box.Height / ViewBox.Height);
        float x = box.X + (box.Width - ViewBox.Width * k) / 2, y = box.Y + (box.Height - ViewBox.Height * k) / 2;
        var m = Matrix3x2.CreateTranslation(-ViewBox.X, -ViewBox.Y) * Matrix3x2.CreateScale(k * scale)
              * Matrix3x2.CreateTranslation(x * scale, y * scale);
        foreach (var shape in _shapes)
        {
            if (shape.Fill is { } f) cache.Paint(scene, shape.Path, m, f.Resolve(current), mask, shape.Rule);
            if (shape.Stroke is { } s) cache.Paint(scene, shape.Path, m, s.Resolve(current), mask, stroke: shape.StrokeStyle);
        }
    }

    // ---------------------------------------------------------------- parsing

    readonly record struct State(
        SvgPaint? Fill, SvgPaint? Stroke, FillRule Rule, float StrokeWidth, LineCap Cap, LineJoin Join, float MiterLimit,
        float FillOpacity, float StrokeOpacity, float Opacity, Matrix3x2 Transform)
    {
        public static readonly State Initial = new(new SvgPaint(Rgba.Black), null, FillRule.NonZero, 1, LineCap.Butt, LineJoin.Miter, 4, 1, 1, 1, Matrix3x2.Identity);

        public State Inherit(SvgXmlReader r)
        {
            var s = this with { Opacity = Opacity };
            float ownOpacity = 1;
            void Apply(string name, string value)
            {
                value = value.Trim();
                switch (name)
                {
                    case "fill": s = s with { Fill = Paint(value) }; break;
                    case "stroke": s = s with { Stroke = Paint(value) }; break;
                    case "fill-rule": s = s with { Rule = value == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero }; break;
                    case "stroke-width": s = s with { StrokeWidth = Length(value) }; break;
                    case "stroke-linecap": s = s with { Cap = value switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Butt } }; break;
                    case "stroke-linejoin": s = s with { Join = value switch { "round" => LineJoin.Round, "bevel" => LineJoin.Bevel, _ => LineJoin.Miter } }; break;
                    case "stroke-miterlimit": s = s with { MiterLimit = Length(value) }; break;
                    case "fill-opacity": s = s with { FillOpacity = Opacity01(value) }; break;
                    case "stroke-opacity": s = s with { StrokeOpacity = Opacity01(value) }; break;
                    case "opacity": ownOpacity = Opacity01(value); break;
                }
            }
            for (int i = 0; i < r.AttributeCount; i++)
            {
                string name = r.AttributeName(i), value = r.AttributeValue(i);
                if (name == "transform") s = s with { Transform = ParseTransform(value) * Transform };
                else if (name == "style")
                {
                    foreach (var decl in value.Split(';'))
                    {
                        int colon = decl.IndexOf(':');
                        if (colon > 0) Apply(decl[..colon].Trim(), decl[(colon + 1)..]);
                    }
                }
                else Apply(name, value);
            }
            return s with { Opacity = Opacity * ownOpacity };
        }
    }

    static VectorPath? Shape(string name, SvgXmlReader r)
    {
        float A(string a) => Length(r.GetAttribute(a));
        var b = new PathBuilder();
        switch (name)
        {
            case "path":
                var d = r.GetAttribute("d");
                if (string.IsNullOrWhiteSpace(d)) return null;
                try { b.AppendSvg(d); }
                catch (FormatException) { }   // as browsers do, draw what parsed before the error
                break;
            case "rect":
            {
                float x = A("x"), y = A("y"), w = A("width"), h = A("height");
                if (w <= 0 || h <= 0) return null;
                string? rxs = r.GetAttribute("rx"), rys = r.GetAttribute("ry");
                float rx = rxs is null ? (rys is null ? 0 : Length(rys)) : Length(rxs);
                float ry = rys is null ? rx : Length(rys);
                rx = MathF.Min(rx, w / 2); ry = MathF.Min(ry, h / 2);
                if (rx <= 0 || ry <= 0) b.AddRect(new Bounds(x, y, w, h));
                else
                {
                    b.MoveTo(x + rx, y).LineTo(x + w - rx, y).ArcTo(rx, ry, 0, false, true, x + w, y + ry)
                     .LineTo(x + w, y + h - ry).ArcTo(rx, ry, 0, false, true, x + w - rx, y + h)
                     .LineTo(x + rx, y + h).ArcTo(rx, ry, 0, false, true, x, y + h - ry)
                     .LineTo(x, y + ry).ArcTo(rx, ry, 0, false, true, x + rx, y).Close();
                }
                break;
            }
            case "circle":
            {
                float rr = A("r");
                if (rr <= 0) return null;
                b.AddCircle(A("cx"), A("cy"), rr);
                break;
            }
            case "ellipse":
            {
                float rx = A("rx"), ry = A("ry");
                if (rx <= 0 || ry <= 0) return null;
                b.AddEllipse(A("cx"), A("cy"), rx, ry);
                break;
            }
            case "line":
                b.MoveTo(A("x1"), A("y1")).LineTo(A("x2"), A("y2"));
                break;
            default:
            {
                var n = Numbers(r.GetAttribute("points") ?? "");
                if (n.Count < 4) return null;
                b.MoveTo(n[0], n[1]);
                for (int i = 2; i + 1 < n.Count; i += 2) b.LineTo(n[i], n[i + 1]);
                if (name == "polygon") b.Close();
                break;
            }
        }
        return b.ToPath();
    }

    static float Length(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0;
        s = s.Trim();
        int end = s.Length;
        while (end > 0 && char.IsLetter(s[end - 1])) end--;   // px, pt and the like: taken as user units
        if (end > 0 && s[end - 1] == '%') return 0;
        return float.TryParse(s.AsSpan(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }

    static float Opacity01(string s) => Math.Clamp(s.EndsWith('%') ? Length(s[..^1]) / 100 : Length(s), 0, 1);

    static List<float> Numbers(string s)
    {
        var list = new List<float>();
        int i = 0;
        while (i < s.Length)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ',')) i++;
            int start = i;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || ((s[i] == '-' || s[i] == '+') && (s[i - 1] == 'e' || s[i - 1] == 'E')))) i++;
            if (i == start) { i++; continue; }
            if (float.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) list.Add(v);
        }
        return list;
    }

    static Matrix3x2 ParseTransform(string s)
    {
        var m = Matrix3x2.Identity;
        int i = 0;
        while (i < s.Length)
        {
            int open = s.IndexOf('(', i);
            if (open < 0) break;
            int close = s.IndexOf(')', open);
            if (close < 0) break;
            string fn = s[i..open].Trim().TrimStart(',').Trim();
            var a = Numbers(s[(open + 1)..close]);
            float Arg(int k, float fallback = 0) => k < a.Count ? a[k] : fallback;
            var t = fn switch
            {
                "matrix" when a.Count == 6 => new Matrix3x2(a[0], a[1], a[2], a[3], a[4], a[5]),
                "translate" => Matrix3x2.CreateTranslation(Arg(0), Arg(1)),
                "scale" => Matrix3x2.CreateScale(Arg(0, 1), Arg(1, Arg(0, 1))),
                "rotate" => Matrix3x2.CreateRotation(Arg(0) * MathF.PI / 180f, new Vector2(Arg(1), Arg(2))),
                "skewX" => Matrix3x2.CreateSkew(Arg(0) * MathF.PI / 180f, 0),
                "skewY" => Matrix3x2.CreateSkew(0, Arg(0) * MathF.PI / 180f),
                _ => Matrix3x2.Identity,
            };
            // Transforms in a list apply right to left: the last one first.
            m = t * m;
            i = close + 1;
        }
        return m;
    }

    static SvgPaint? Paint(string v)
    {
        if (v is "none" or "") return null;
        if (v == "currentColor") return new SvgPaint(Rgba.White, Current: true);
        return TryColor(v, out var c) ? new SvgPaint(c) : new SvgPaint(Rgba.Black);
    }

    static bool TryColor(string v, out Rgba c)
    {
        c = Rgba.Black;
        if (v.StartsWith('#'))
        {
            var hex = v.AsSpan(1);
            if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint n)) return false;
            switch (hex.Length)
            {
                case 3: c = Rgba.Hex(((n >> 8 & 0xF) * 0x11 << 16) | ((n >> 4 & 0xF) * 0x11 << 8) | ((n & 0xF) * 0x11)); return true;
                case 4: c = Rgba.Hex(((n >> 12 & 0xF) * 0x11 << 16) | ((n >> 8 & 0xF) * 0x11 << 8) | ((n >> 4 & 0xF) * 0x11)).WithAlpha((n & 0xF) / 15f); return true;
                case 6: c = Rgba.Hex(n); return true;
                case 8: c = Rgba.Hex(n >> 8).WithAlpha((n & 0xFF) / 255f); return true;
                default: return false;
            }
        }
        if (v.StartsWith("rgb"))
        {
            int open = v.IndexOf('('), close = v.IndexOf(')');
            if (open < 0 || close < open) return false;
            var parts = v[(open + 1)..close].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return false;
            float Channel(string p) => p.EndsWith('%') ? Length(p[..^1]) / 100 : Length(p) / 255;
            c = new Rgba(Math.Clamp(Channel(parts[0]), 0, 1), Math.Clamp(Channel(parts[1]), 0, 1), Math.Clamp(Channel(parts[2]), 0, 1),
                parts.Length > 3 ? Opacity01(parts[3]) : 1);
            return true;
        }
        uint? named = v.ToLowerInvariant() switch
        {
            "black" => 0x000000, "white" => 0xFFFFFF, "red" => 0xFF0000, "green" => 0x008000, "blue" => 0x0000FF,
            "yellow" => 0xFFFF00, "orange" => 0xFFA500, "purple" => 0x800080, "gray" or "grey" => 0x808080,
            "silver" => 0xC0C0C0, "lime" => 0x00FF00, "navy" => 0x000080, "teal" => 0x008080, "maroon" => 0x800000,
            "olive" => 0x808000, "aqua" or "cyan" => 0x00FFFF, "fuchsia" or "magenta" => 0xFF00FF,
            _ => null,
        };
        if (v == "transparent") { c = Rgba.Transparent; return true; }
        if (named is uint u) { c = Rgba.Hex(u); return true; }
        return false;
    }
}

/// <summary>
/// The part of XML an SVG file uses, read forwards: elements and their attributes (entities decoded), with
/// text, comments, CDATA, processing instructions and a DOCTYPE skipped. No DTD is read and nothing is fetched.
/// Small on purpose: the framework's own reader instead of the BCL's, which would add megabytes to an AOT app.
/// </summary>
internal sealed class SvgXmlReader(string xml)
{
    public enum Kind : byte { None, Element, EndElement }

    int _pos;
    int _open;   // elements open around the cursor
    readonly List<(string Name, string Value)> _attrs = new();

    public Kind NodeType { get; private set; }
    /// <summary>The element's name without a namespace prefix.</summary>
    public string LocalName { get; private set; } = "";
    public bool IsEmptyElement { get; private set; }
    /// <summary>How many elements hold this one (0 for the root); an end tag has its start tag's depth.</summary>
    public int Depth { get; private set; }
    public int AttributeCount => _attrs.Count;
    public string AttributeName(int i) => _attrs[i].Name;
    public string AttributeValue(int i) => _attrs[i].Value;

    public string? GetAttribute(string name)
    {
        foreach (var (n, v) in _attrs) if (n == name) return v;
        return null;
    }

    /// <summary>Move to the next start or end tag. False at the end of the text.</summary>
    public bool Read()
    {
        if (NodeType == Kind.Element && !IsEmptyElement) _open++;
        _attrs.Clear();
        IsEmptyElement = false;
        while (true)
        {
            int lt = xml.IndexOf('<', _pos);
            if (lt < 0) { NodeType = Kind.None; return false; }
            _pos = lt + 1;
            if (Starts("!--")) { Skip("-->"); continue; }
            if (Starts("![CDATA[")) { Skip("]]>"); continue; }
            if (Starts("?")) { Skip("?>"); continue; }
            if (Starts("!")) { SkipDeclaration(); continue; }
            if (Starts("/"))
            {
                _pos++;
                LocalName = Local(Name());
                Skip(">");
                _open--;
                Depth = _open;
                NodeType = Kind.EndElement;
                return true;
            }
            LocalName = Local(Name());
            Depth = _open;
            NodeType = Kind.Element;
            while (true)
            {
                SkipSpace();
                if (_pos >= xml.Length) throw new FormatException("An SVG element is not closed.");
                char c = xml[_pos];
                if (c == '>') { _pos++; break; }
                if (c == '/') { IsEmptyElement = true; Skip(">"); break; }
                string attr = Name();
                if (attr.Length == 0) throw new FormatException($"Unexpected '{c}' in an SVG element.");
                SkipSpace();
                if (_pos >= xml.Length || xml[_pos] != '=') { _attrs.Add((Local(attr), "")); continue; }
                _pos++;
                SkipSpace();
                char quote = _pos < xml.Length ? xml[_pos] : '\0';
                if (quote is not ('"' or '\'')) throw new FormatException("An SVG attribute's value is not quoted.");
                int end = xml.IndexOf(quote, _pos + 1);
                if (end < 0) throw new FormatException("An SVG attribute's value is not closed.");
                _attrs.Add((Local(attr), Decode(xml.AsSpan(_pos + 1, end - _pos - 1))));
                _pos = end + 1;
            }
            return true;
        }
    }

    bool Starts(string s) => string.CompareOrdinal(xml, _pos, s, 0, s.Length) == 0;

    void Skip(string end)
    {
        int at = xml.IndexOf(end, _pos, StringComparison.Ordinal);
        _pos = at < 0 ? xml.Length : at + end.Length;
    }

    /// <summary>A DOCTYPE or other declaration, with any bracketed internal subset in it.</summary>
    void SkipDeclaration()
    {
        int depth = 0;
        for (; _pos < xml.Length; _pos++)
        {
            char c = xml[_pos];
            if (c == '[') depth++;
            else if (c == ']') depth--;
            else if (c == '>' && depth <= 0) { _pos++; return; }
        }
    }

    void SkipSpace()
    {
        while (_pos < xml.Length && char.IsWhiteSpace(xml[_pos])) _pos++;
    }

    string Name()
    {
        int start = _pos;
        while (_pos < xml.Length && !char.IsWhiteSpace(xml[_pos]) && xml[_pos] is not ('>' or '/' or '=')) _pos++;
        return xml[start.._pos];
    }

    static string Local(string name)
    {
        int colon = name.IndexOf(':');
        return colon < 0 ? name : name[(colon + 1)..];
    }

    static string Decode(ReadOnlySpan<char> s)
    {
        if (s.IndexOf('&') < 0) return s.ToString();
        var sb = new System.Text.StringBuilder(s.Length);
        while (s.Length > 0)
        {
            int amp = s.IndexOf('&');
            if (amp < 0) { sb.Append(s); break; }
            sb.Append(s[..amp]);
            s = s[amp..];
            int semi = s.IndexOf(';');
            if (semi < 0) { sb.Append(s); break; }
            var entity = s[1..semi];
            switch (entity)
            {
                case "amp": sb.Append('&'); break;
                case "lt": sb.Append('<'); break;
                case "gt": sb.Append('>'); break;
                case "quot": sb.Append('"'); break;
                case "apos": sb.Append('\''); break;
                default:
                    if (entity.Length > 1 && entity[0] == '#'
                        && (entity[1] is 'x' or 'X'
                            ? int.TryParse(entity[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code)
                            : int.TryParse(entity[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out code))
                        && code is >= 0 and <= 0x10FFFF)
                        sb.Append(char.ConvertFromUtf32(code));
                    else sb.Append(s[..(semi + 1)]);
                    break;
            }
            s = s[(semi + 1)..];
        }
        return sb.ToString();
    }
}
