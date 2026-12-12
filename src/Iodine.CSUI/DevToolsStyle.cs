using System.Globalization;
using System.Text;

namespace Iodine.CSUI;

/// <summary>A style property DevTools edits.</summary>
internal enum StyleField : byte
{
    Width, Height, MinWidth, MinHeight, MaxWidth, MaxHeight,
    Display, Direction, Wrap, AlignItems, Justify, RowGap, ColumnGap, Grow, Shrink, Basis,
    Padding, Margin, Position,
    Background, BorderWidths, BorderColor, Radius,
    TextColor, FontSize, Weight, LineHeight,
    Cursor, Hidden,
}

/// <summary>
/// What DevTools' style pane reads, writes and writes out, per property: a value as text ("auto", "120", "50%",
/// "8 12", "#1E1F23", "row"), the same text parsed back and written to the live node, a step for the arrow keys
/// and for dragging, and the builder call that sets it in code. Hand-written for each property, so nothing is
/// looked up by reflection.
/// </summary>
internal static class StyleEdit
{
    internal enum Kind : byte { Number, OptionalNumber, Length, Edges, Corners, Color, OptionalColor, Choice }

    internal readonly record struct Info(string Name, Kind Kind, string[]? Choices = null);

    static readonly string[] Displays = ["flex", "grid"], Directions = ["column", "row"], Wraps = ["nowrap", "wrap", "wrapreverse"],
        Aligns = ["stretch", "start", "center", "end"], Justifies = ["start", "center", "end", "spacebetween", "spacearound"],
        Positions = ["relative", "absolute"], Booleans = ["false", "true"],
        Weights = ["inherit", "thin", "extralight", "light", "normal", "medium", "semibold", "bold", "extrabold", "black"],
        Cursors = ["auto", "arrow", "text", "pointer", "crosshair", "move", "notallowed", "wait", "progress",
                   "resizeew", "resizens", "resizenwse", "resizenesw", "grab", "grabbing"];

    internal static readonly Info[] Fields =
    [
        new("width", Kind.Length), new("height", Kind.Length), new("min width", Kind.Length), new("min height", Kind.Length),
        new("max width", Kind.Length), new("max height", Kind.Length),
        new("display", Kind.Choice, Displays), new("direction", Kind.Choice, Directions), new("wrap", Kind.Choice, Wraps),
        new("align items", Kind.Choice, Aligns), new("justify", Kind.Choice, Justifies),
        new("row gap", Kind.Number), new("column gap", Kind.Number), new("grow", Kind.Number), new("shrink", Kind.Number),
        new("basis", Kind.Length),
        new("padding", Kind.Edges), new("margin", Kind.Edges), new("position", Kind.Choice, Positions),
        new("background", Kind.Color), new("border", Kind.Edges), new("border colour", Kind.Color), new("radius", Kind.Corners),
        new("text colour", Kind.OptionalColor), new("font size", Kind.OptionalNumber), new("weight", Kind.Choice, Weights),
        new("line height", Kind.OptionalNumber),
        new("cursor", Kind.Choice, Cursors), new("hidden", Kind.Choice, Booleans),
    ];

    internal static int Count => Fields.Length;

    // ---------------------------------------------------------------- reading

    /// <summary>The property's value on node <paramref name="id"/>, as the pane shows it: what the node draws with, bound colours included.</summary>
    internal static string Read(UiStore store, int id, StyleField f)
    {
        ref readonly var st = ref store.Tree.StyleOf(id);
        return f switch
        {
            StyleField.Width => Length(st.Width),
            StyleField.Height => Length(st.Height),
            StyleField.MinWidth => Length(st.MinWidth),
            StyleField.MinHeight => Length(st.MinHeight),
            StyleField.MaxWidth => Length(st.MaxWidth),
            StyleField.MaxHeight => Length(st.MaxHeight),
            StyleField.Display => Displays[(int)st.Display],
            StyleField.Direction => Directions[(int)st.Direction],
            StyleField.Wrap => Wraps[(int)st.Wrap],
            StyleField.AlignItems => Aligns[(int)st.AlignItems],
            StyleField.Justify => Justifies[(int)st.JustifyContent],
            StyleField.RowGap => Num(st.RowGap),
            StyleField.ColumnGap => Num(st.ColumnGap),
            StyleField.Grow => Num(st.FlexGrow),
            StyleField.Shrink => Num(st.FlexShrink),
            StyleField.Basis => Length(st.FlexBasis),
            StyleField.Padding => Edges(st.Padding),
            StyleField.Margin => Edges(st.Margin),
            StyleField.Position => Positions[(int)st.Position],
            StyleField.Background => Color(store.BackgroundOf(id)),
            StyleField.BorderWidths => Edges(st.BorderWidths),
            StyleField.BorderColor => Color(st.BorderColor),
            StyleField.Radius => Corners(st.CornerRadii),
            StyleField.TextColor => store.TextColorOf(id) is { } tc ? Color(tc) : "inherit",
            StyleField.FontSize => st.FontSize is { } fs ? Num(fs) : "inherit",
            StyleField.Weight => st.FontWeight is { } w ? WeightName(w) : "inherit",
            StyleField.LineHeight => st.LineHeight is { } lh ? Num(lh) : "inherit",
            StyleField.Cursor => (int)st.Cursor < Cursors.Length ? Cursors[(int)st.Cursor] : st.Cursor.ToString().ToLowerInvariant(),
            StyleField.Hidden => st.Hidden ? "true" : "false",
            _ => "",
        };
    }

    /// <summary>Whether the property is as a new node has it.</summary>
    internal static bool IsDefault(UiStore store, int id, StyleField f)
    {
        // A fresh node's style, read the same way: equal text is equal value.
        var d = Style.Default;
        return f switch
        {
            StyleField.Background => store.BackgroundOf(id).IsTransparent,
            StyleField.TextColor => store.TextColorOf(id) is null,
            _ => Read(store, id, f) == ReadDefault(f, d),
        };
    }

    static string ReadDefault(StyleField f, in Style d) => f switch
    {
        StyleField.Width => Length(d.Width),
        StyleField.Height => Length(d.Height),
        StyleField.MinWidth => Length(d.MinWidth),
        StyleField.MinHeight => Length(d.MinHeight),
        StyleField.MaxWidth => Length(d.MaxWidth),
        StyleField.MaxHeight => Length(d.MaxHeight),
        StyleField.Display => Displays[(int)d.Display],
        StyleField.Direction => Directions[(int)d.Direction],
        StyleField.Wrap => Wraps[(int)d.Wrap],
        StyleField.AlignItems => Aligns[(int)d.AlignItems],
        StyleField.Justify => Justifies[(int)d.JustifyContent],
        StyleField.RowGap => Num(d.RowGap),
        StyleField.ColumnGap => Num(d.ColumnGap),
        StyleField.Grow => Num(d.FlexGrow),
        StyleField.Shrink => Num(d.FlexShrink),
        StyleField.Basis => Length(d.FlexBasis),
        StyleField.Padding => Edges(d.Padding),
        StyleField.Margin => Edges(d.Margin),
        StyleField.Position => Positions[(int)d.Position],
        StyleField.BorderWidths => Edges(d.BorderWidths),
        StyleField.BorderColor => Color(d.BorderColor),
        StyleField.Radius => Corners(d.CornerRadii),
        StyleField.FontSize => "inherit",
        StyleField.Weight => "inherit",
        StyleField.LineHeight => "inherit",
        StyleField.Cursor => Cursors[(int)d.Cursor],
        StyleField.Hidden => "false",
        _ => "",
    };

    // ---------------------------------------------------------------- writing

    /// <summary>Parse <paramref name="text"/> as the property's value and write it to the live node. False, and nothing written, if it doesn't parse.</summary>
    internal static bool Write(Node node, StyleField f, string text)
    {
        var store = node.Store;
        text = text.Trim();
        var info = Fields[(int)f];
        switch (info.Kind)
        {
            case Kind.Length:
                {
                    if (!TryLength(text, out var l))
                    {
                        return false;
                    }

                    ref var st = ref node.StyleRef;
                    switch (f)
                    {
                        case StyleField.Width: st.Width = l; break;
                        case StyleField.Height: st.Height = l; break;
                        case StyleField.MinWidth: st.MinWidth = l; break;
                        case StyleField.MinHeight: st.MinHeight = l; break;
                        case StyleField.MaxWidth: st.MaxWidth = l; break;
                        case StyleField.MaxHeight: st.MaxHeight = l; break;
                        case StyleField.Basis: st.FlexBasis = l; break;
                    }
                    return true;
                }
            case Kind.Number:
                {
                    if (!TryNumber(text, out float v))
                    {
                        return false;
                    }

                    ref var st = ref node.StyleRef;
                    switch (f)
                    {
                        case StyleField.RowGap: st.RowGap = Math.Max(0, v); break;
                        case StyleField.ColumnGap: st.ColumnGap = Math.Max(0, v); break;
                        case StyleField.Grow: st.FlexGrow = Math.Max(0, v); break;
                        case StyleField.Shrink: st.FlexShrink = Math.Max(0, v); break;
                    }
                    return true;
                }
            case Kind.OptionalNumber:
                {
                    float? v = null;
                    if (!IsInherit(text))
                    {
                        if (!TryNumber(text, out float n) || n <= 0)
                        {
                            return false;
                        }

                        v = n;
                    }
                    ref var st = ref node.StyleRef;
                    if (f == StyleField.FontSize)
                    {
                        st.FontSize = v;
                    }
                    else
                    {
                        st.LineHeight = v;
                    }

                    return true;
                }
            case Kind.Edges:
                {
                    if (!TryEdges(text, out var e))
                    {
                        return false;
                    }

                    ref var st = ref node.StyleRef;
                    if (f == StyleField.Padding)
                    {
                        st.Padding = e;
                    }
                    else if (f == StyleField.Margin)
                    {
                        st.Margin = e;
                    }
                    else
                    {
                        st.BorderWidths = e;
                    }

                    return true;
                }
            case Kind.Corners:
                {
                    if (!TryEdges(text, out var e))
                    {
                        return false;
                    }

                    node.StyleRef.CornerRadii = new Corners(e.Top, e.Right, e.Bottom, e.Left);
                    return true;
                }
            case Kind.Color:
                {
                    if (!TryColor(text, out var c))
                    {
                        return false;
                    }

                    if (f == StyleField.Background)
                    {
                        store.SetBackground(node, c);
                    }
                    else
                    {
                        store.SetBorderColor(node, c);
                    }

                    return true;
                }
            case Kind.OptionalColor:
                {
                    if (IsInherit(text))
                    {
                        // Back to the inherited colour: only a style can say so, so a bound one stays bound.
                        node.StyleRef.TextColor = null;
                        return true;
                    }
                    if (!TryColor(text, out var c))
                    {
                        return false;
                    }

                    store.SetTextColor(node, c);
                    return true;
                }
            case Kind.Choice:
                {
                    int i = ChoiceIndex(info.Choices!, text);
                    if (i < 0)
                    {
                        return false;
                    }

                    ref var st = ref node.StyleRef;
                    switch (f)
                    {
                        case StyleField.Display: st.Display = (Display)i; break;
                        case StyleField.Direction: st.Direction = (FlexDirection)i; break;
                        case StyleField.Wrap: st.Wrap = (FlexWrap)i; break;
                        case StyleField.AlignItems: st.AlignItems = (Align)i; break;
                        case StyleField.Justify: st.JustifyContent = (Justify)i; break;
                        case StyleField.Position: st.Position = (Position)i; break;
                        case StyleField.Weight: st.FontWeight = i == 0 ? null : (FontWeight)(i * 100); break;
                        case StyleField.Cursor: st.Cursor = (CursorStyle)i; break;
                        case StyleField.Hidden: st.Hidden = i == 1; break;
                    }
                    return true;
                }
        }
        return false;
    }

    /// <summary>
    /// The value <paramref name="delta"/> steps from <paramref name="text"/>: numbers and lengths by that many px (a
    /// percentage by that many percent), every side of a set of edges at once, a choice to the next or previous one.
    /// <paramref name="auto"/> is where an automatic length starts from (the node's laid-out size). Null when the
    /// property doesn't step (colours) or the text doesn't parse.
    /// </summary>
    internal static string? Step(StyleField f, string text, float delta, float auto = 0)
    {
        var info = Fields[(int)f];
        text = text.Trim();
        switch (info.Kind)
        {
            case Kind.Number:
                return TryNumber(text, out float v) ? Num(Math.Max(0, v + delta)) : null;
            case Kind.OptionalNumber:
                {
                    float from = IsInherit(text) ? (f == StyleField.FontSize ? 14 : 1.25f) : TryNumber(text, out float n) ? n : float.NaN;
                    if (float.IsNaN(from))
                    {
                        return null;
                    }
                    // A line height is a multiple of the size: step it by tenths.
                    float step = f == StyleField.LineHeight ? delta / 10 : delta;
                    return Num(Math.Max(f == StyleField.LineHeight ? 0.1f : 1, from + step), 2);
                }
            case Kind.Length:
                {
                    if (!TryLength(text, out var l))
                    {
                        return null;
                    }

                    return l.Kind switch
                    {
                        LengthKind.Px => Num(Math.Max(0, l.Value + delta)),
                        LengthKind.Percent => Num(Math.Max(0, MathF.Round(l.Value * 100 + delta, 2))) + "%",
                        _ => Num(Math.Max(0, MathF.Round(auto) + delta)),
                    };
                }
            case Kind.Edges or Kind.Corners:
                {
                    if (!TryEdges(text, out var e))
                    {
                        return null;
                    }

                    static float S(float v, float d) => Math.Max(0, v + d);
                    return Edges(new Edges(S(e.Top, delta), S(e.Right, delta), S(e.Bottom, delta), S(e.Left, delta)));
                }
            case Kind.Choice:
                {
                    var choices = info.Choices!;
                    int i = ChoiceIndex(choices, text);
                    if (i < 0)
                    {
                        return null;
                    }

                    int n = choices.Length, by = Math.Sign(delta);
                    return choices[((i + by) % n + n) % n];
                }
        }
        return null;
    }

    // ---------------------------------------------------------------- writing out

    /// <summary>The builder call that gives a node the value <paramref name="text"/>, as an app would write it: ".P(12)".</summary>
    internal static string Code(StyleField f, string text)
    {
        text = text.Trim();
        if (Fields[(int)f] is { Kind: Kind.Choice, Choices: { } choices })
        {
            // "Space Between" and "space-between" write out as "spacebetween" does.
            int i = ChoiceIndex(choices, text);
            if (i < 0)
            {
                return "";
            }

            text = choices[i];
        }
        switch (f)
        {
            case StyleField.Width: return LengthCode("W", text, ".WFull()");
            case StyleField.Height: return LengthCode("H", text, ".HFull()");
            case StyleField.MinWidth: return LengthCode("MinW", text, null);
            case StyleField.MinHeight: return LengthCode("MinH", text, null);
            case StyleField.MaxWidth: return LengthCode("MaxW", text, null);
            case StyleField.MaxHeight: return LengthCode("MaxH", text, null);
            case StyleField.Basis: return LengthCode("FlexBasis", text, null);
            case StyleField.Display: return text == "grid" ? ".Grid()" : ".Flex()";
            case StyleField.Direction: return text == "row" ? ".FlexRow()" : ".FlexCol()";
            case StyleField.Wrap: return text switch { "wrap" => ".FlexWrap()", "wrapreverse" => ".FlexWrapReverse()", _ => ".FlexNoWrap()" };
            case StyleField.AlignItems: return $".Items{Title(text)}()";
            case StyleField.Justify: return text switch { "spacebetween" => ".JustifyBetween()", "spacearound" => ".JustifyAround()", _ => $".Justify{Title(text)}()" };
            case StyleField.RowGap: return $".GapY({Float(text)})";
            case StyleField.ColumnGap: return $".GapX({Float(text)})";
            case StyleField.Grow: return $".FlexGrow({Float(text)})";
            case StyleField.Shrink: return $".FlexShrink({Float(text)})";
            case StyleField.Position: return text == "absolute" ? ".Absolute()" : ".Relative()";
            case StyleField.Padding:
                {
                    if (!TryEdges(text, out var e))
                    {
                        return "";
                    }

                    if (e.Top == e.Right && e.Right == e.Bottom && e.Bottom == e.Left)
                    {
                        return $".P({Float(e.Top)})";
                    }

                    if (e.Top == e.Bottom && e.Left == e.Right)
                    {
                        return $".Px({Float(e.Left)}).Py({Float(e.Top)})";
                    }

                    return $".Pt({Float(e.Top)}).Pr({Float(e.Right)}).Pb({Float(e.Bottom)}).Pl({Float(e.Left)})";
                }
            case StyleField.Margin:
                {
                    if (!TryEdges(text, out var e))
                    {
                        return "";
                    }

                    if (e.Top == e.Right && e.Right == e.Bottom && e.Bottom == e.Left)
                    {
                        return $".M({Float(e.Top)})";
                    }

                    if (e.Top == e.Bottom && e.Left == e.Right)
                    {
                        return $".Mx({Float(e.Left)}).My({Float(e.Top)})";
                    }

                    return $"// margin: new Edges({Float(e.Top)}, {Float(e.Right)}, {Float(e.Bottom)}, {Float(e.Left)})";
                }
            case StyleField.BorderWidths:
                {
                    if (!TryEdges(text, out var e))
                    {
                        return "";
                    }

                    if (e.Top == e.Right && e.Right == e.Bottom && e.Bottom == e.Left)
                    {
                        return $".Border({Float(e.Top)})";
                    }

                    return $".BorderT({Float(e.Top)}).BorderR({Float(e.Right)}).BorderB({Float(e.Bottom)}).BorderL({Float(e.Left)})";
                }
            case StyleField.Radius:
                {
                    if (!TryEdges(text, out var e))
                    {
                        return "";
                    }

                    if (e.Top == e.Right && e.Right == e.Bottom && e.Bottom == e.Left)
                    {
                        return $".Rounded({Float(e.Top)})";
                    }

                    return $"// radius: new Corners({Float(e.Top)}, {Float(e.Right)}, {Float(e.Bottom)}, {Float(e.Left)})";
                }
            case StyleField.Background: return $".Bg({ColorCode(text)})";
            case StyleField.BorderColor: return $".BorderColor({ColorCode(text)})";
            case StyleField.TextColor: return IsInherit(text) ? "// text colour: inherited" : $".TextColor({ColorCode(text)})";
            case StyleField.FontSize: return IsInherit(text) ? "// font size: inherited" : $".TextSize({Float(text)})";
            case StyleField.LineHeight: return IsInherit(text) ? "// line height: inherited" : $".Leading({Float(text)})";
            case StyleField.Weight:
                return IsInherit(text) ? "// weight: inherited" : $".Weight(FontWeight.{WeightName(text)})";
            case StyleField.Cursor:
                {
                    int i = ChoiceIndex(Cursors, text);
                    return i < 0 ? "" : $".Cursor(CursorStyle.{(CursorStyle)i})";
                }
            case StyleField.Hidden: return text == "true" ? ".Hidden()" : ".Hidden(false)";
        }
        return "";
    }

    static string LengthCode(string method, string text, string? full)
    {
        if (!TryLength(text, out var l))
        {
            return "";
        }

        return l.Kind switch
        {
            LengthKind.Px => $".{method}({Float(l.Value)})",
            LengthKind.Percent when full != null && l.Value == 1 => full,
            LengthKind.Percent => $".{method}(Length.Percent({Float(l.Value)}))",
            _ => $".{method}(Length.Auto)",
        };
    }

    static string ColorCode(string text)
    {
        if (!TryColor(text, out var c))
        {
            return "Rgba.Transparent";
        }

        if (c.IsTransparent)
        {
            return "Rgba.Transparent";
        }

        uint rgb = ((uint)Byte(c.R) << 16) | ((uint)Byte(c.G) << 8) | Byte(c.B);
        string hex = "0x" + rgb.ToString("X6", CultureInfo.InvariantCulture);
        return c.A >= 1 ? $"Rgba.Hex({hex})" : $"Rgba.Hex({hex}, {Float(c.A)})";
    }

    // ---------------------------------------------------------------- text forms

    internal static string Num(float v, int digits = 1) => SignalWindow.Num(v, digits);

    static string Float(float v)
    {
        string s = Num(v, 3);
        return s.Contains('.') ? s + "f" : s;
    }

    static string Float(string text) => TryNumber(text, out float v) ? Float(v) : "0";

    static string Length(Length l) => l.Kind switch
    {
        LengthKind.Px => Num(l.Value),
        LengthKind.Percent => Num(l.Value * 100) + "%",
        _ => "auto",
    };

    static string Edges(Edges e)
    {
        if (e.Top == e.Right && e.Right == e.Bottom && e.Bottom == e.Left)
        {
            return Num(e.Top);
        }

        if (e.Top == e.Bottom && e.Left == e.Right)
        {
            return $"{Num(e.Top)} {Num(e.Right)}";
        }

        return $"{Num(e.Top)} {Num(e.Right)} {Num(e.Bottom)} {Num(e.Left)}";
    }

    static string Corners(Corners c) => Edges(new Edges(c.TopLeft, c.TopRight, c.BottomRight, c.BottomLeft));

    static byte Byte(float v) => (byte)MathF.Round(Math.Clamp(v, 0, 1) * 255);

    static string Color(Rgba c)
    {
        if (c.IsTransparent)
        {
            return "transparent";
        }

        var sb = new StringBuilder(9).Append('#');
        sb.Append(Byte(c.R).ToString("X2", CultureInfo.InvariantCulture))
          .Append(Byte(c.G).ToString("X2", CultureInfo.InvariantCulture))
          .Append(Byte(c.B).ToString("X2", CultureInfo.InvariantCulture));
        if (c.A < 1)
        {
            sb.Append(Byte(c.A).ToString("X2", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    static string WeightName(FontWeight w) => w switch
    {
        FontWeight.Thin => "thin",
        FontWeight.ExtraLight => "extralight",
        FontWeight.Light => "light",
        FontWeight.Normal => "normal",
        FontWeight.Medium => "medium",
        FontWeight.SemiBold => "semibold",
        FontWeight.Bold => "bold",
        FontWeight.ExtraBold => "extrabold",
        FontWeight.Black => "black",
        _ => ((int)w).ToString(CultureInfo.InvariantCulture),
    };

    static string WeightName(string text)
    {
        int i = ChoiceIndex(Weights, text);
        return i <= 0 ? "Normal" : ((FontWeight)(i * 100)).ToString();
    }

    static string Title(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    static bool IsInherit(string text) => text.Length == 0 || text.Equals("inherit", StringComparison.OrdinalIgnoreCase)
                                          || text.Equals("none", StringComparison.OrdinalIgnoreCase);

    static int ChoiceIndex(string[] choices, string text)
    {
        // "space-between", "Space Between" and "spacebetween" are all the same choice.
        Span<char> key = stackalloc char[Math.Min(text.Length, 64)];
        int n = 0;
        foreach (char ch in text)
        {
            if (char.IsLetterOrDigit(ch) && n < key.Length)
            {
                key[n++] = char.ToLowerInvariant(ch);
            }
        }

        for (int i = 0; i < choices.Length; i++)
        {
            if (choices[i].AsSpan().SequenceEqual(key[..n]))
            {
                return i;
            }
        }

        return -1;
    }

    internal static bool TryNumber(string text, out float v)
    {
        var s = text.AsSpan().Trim();
        if (s.EndsWith("px", StringComparison.OrdinalIgnoreCase))
        {
            s = s[..^2].TrimEnd();
        }

        return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && float.IsFinite(v);
    }

    static bool TryLength(string text, out Length l)
    {
        l = Iodine.CSUI.Length.Auto;
        var s = text.Trim();
        if (s.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (s.EndsWith('%'))
        {
            if (!float.TryParse(s.AsSpan(0, s.Length - 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float pc) || pc < 0)
            {
                return false;
            }

            l = Iodine.CSUI.Length.Percent(pc / 100);
            return true;
        }
        if (!TryNumber(s, out float px) || px < 0)
        {
            return false;
        }

        l = Iodine.CSUI.Length.Px(px);
        return true;
    }

    static bool TryEdges(string text, out Edges e)
    {
        e = default;
        Span<float> v = stackalloc float[4];
        int n = 0;
        foreach (var part in text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            if (n == 4 || !TryNumber(part, out float x) || x < 0)
            {
                return false;
            }

            v[n++] = x;
        }
        // As in CSS: one value for all, two for top-bottom and left-right, three for top, left-right, bottom, four clockwise from top.
        e = n switch
        {
            1 => Iodine.CSUI.Edges.All(v[0]),
            2 => new Edges(v[0], v[1], v[0], v[1]),
            3 => new Edges(v[0], v[1], v[2], v[1]),
            4 => new Edges(v[0], v[1], v[2], v[3]),
            _ => default,
        };
        return n > 0;
    }

    static bool TryColor(string text, out Rgba c)
    {
        c = default;
        var s = text.Trim();
        if (s.Equals("transparent", StringComparison.OrdinalIgnoreCase)) { c = Rgba.Transparent; return true; }
        if (s.StartsWith('#'))
        {
            s = s[1..];
        }
        else if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            s = s[2..];
        }

        if (s.Length == 3)
        {
            Span<char> six = [s[0], s[0], s[1], s[1], s[2], s[2]];
            s = new string(six);
        }
        if (s.Length is not (6 or 8) || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
        {
            return false;
        }

        c = s.Length == 6 ? Rgba.Hex(v) : Rgba.Hex(v >> 8, (v & 0xFF) / 255f);
        return true;
    }
}
