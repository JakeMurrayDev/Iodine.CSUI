using System.Globalization;
using System.Text;

namespace Iodine.CSUI;

/// <summary>A style property DevTools edits.</summary>
internal enum StyleField : byte
{
    Width, Height, MinWidth, MinHeight, MaxWidth, MaxHeight,
    Display, Direction, Wrap, AlignItems, Justify, RowGap, ColumnGap, Grow, Shrink, Basis,
    Padding, Margin, Position,
    Background, BorderWidths, BorderColor, Radius, Curve,
    TextColor, FontSize, Weight, LineHeight, LetterSpacing, Underline, Strikethrough,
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
    internal enum Kind : byte { Number, OptionalNumber, Length, Edges, Corners, Color, SideColors, OptionalColor, Choice }

    internal readonly record struct Info(string Name, Kind Kind, string[]? Choices = null);

    static string[] Choices<T>() where T : struct, Enum =>
        Array.ConvertAll(Enum.GetNames<T>(), static name => name.ToLowerInvariant());

    static readonly FontWeight[] WeightValues = Enum.GetValues<FontWeight>();
    static readonly string[] Displays = Choices<Display>(), Directions = Choices<FlexDirection>(), Wraps = Choices<FlexWrap>(),
        Aligns = Choices<Align>(), Justifies = Choices<Justify>(), Positions = Choices<Position>(), Cursors = Choices<CursorStyle>(),
        Booleans = ["false", "true"],
        Lines = ["inherit", .. Booleans],
        Curves = ["inherit", .. Choices<CornerCurve>()],
        Weights = ["inherit", .. Choices<FontWeight>()];

    internal static readonly Info[] Fields =
    [
        new("width", Kind.Length), new("height", Kind.Length), new("min width", Kind.Length), new("min height", Kind.Length),
        new("max width", Kind.Length), new("max height", Kind.Length),
        new("display", Kind.Choice, Displays), new("direction", Kind.Choice, Directions), new("wrap", Kind.Choice, Wraps),
        new("align items", Kind.Choice, Aligns), new("justify", Kind.Choice, Justifies),
        new("row gap", Kind.Number), new("column gap", Kind.Number), new("grow", Kind.Number), new("shrink", Kind.Number),
        new("basis", Kind.Length),
        new("padding", Kind.Edges), new("margin", Kind.Edges), new("position", Kind.Choice, Positions),
        new("background", Kind.Color), new("border", Kind.Edges), new("border colour", Kind.SideColors), new("radius", Kind.Corners),
        new("corner curve", Kind.Choice, Curves),
        new("text colour", Kind.OptionalColor), new("font size", Kind.OptionalNumber), new("weight", Kind.Choice, Weights),
        new("line height", Kind.OptionalNumber), new("letter spacing", Kind.OptionalNumber),
        new("underline", Kind.Choice, Lines), new("strikethrough", Kind.Choice, Lines),
        new("cursor", Kind.Choice, Cursors), new("hidden", Kind.Choice, Booleans),
    ];

    internal static int Count => Fields.Length;

    /// <summary>The property's value on node <paramref name="id"/>, as the pane shows it: what the node draws with, bound colours included. The padding is the node's own, without its window's insets, as an edit writes it.</summary>
    internal static string Read(UiStore store, int id, StyleField f) => f switch
    {
        StyleField.Background => Color(store.BackgroundOf(id)),
        StyleField.TextColor => store.TextColorOf(id) is { } tc ? Color(tc) : "inherit",
        StyleField.Padding => Edges(store.OwnPadding(id, store.Tree.StyleOf(id).Padding)),
        _ => Format(f, store.Tree.StyleOf(id)),
    };

    /// <summary>Whether the property is as a new node has it.</summary>
    internal static bool IsDefault(UiStore store, int id, StyleField f)
    {
        var d = Style.Default;
        return f switch
        {
            StyleField.Background => store.BackgroundOf(id).IsTransparent,
            StyleField.TextColor => store.TextColorOf(id) is null,
            _ => Read(store, id, f) == Format(f, d),
        };
    }

    static string Format(StyleField f, in Style st) => f switch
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
        StyleField.BorderWidths => Edges(st.BorderWidths),
        StyleField.BorderColor => SideColors(st),
        StyleField.Radius => Corners(st.CornerRadii),
        StyleField.Curve => Curves[st.CornerCurve is { } curve ? (int)curve + 1 : 0],
        StyleField.FontSize => st.FontSize is { } fs ? Num(fs) : "inherit",
        StyleField.Weight => st.FontWeight is { } w ? WeightName(w) : "inherit",
        StyleField.LineHeight => st.LineHeight is { } lh ? Num(lh, 3) : "inherit",
        StyleField.LetterSpacing => st.LetterSpacing is { } ls ? Num(ls, 3) : "inherit",
        StyleField.Underline => Line(st.Underline),
        StyleField.Strikethrough => Line(st.Strikethrough),
        StyleField.Cursor => (int)st.Cursor < Cursors.Length ? Cursors[(int)st.Cursor] : st.Cursor.ToString().ToLowerInvariant(),
        StyleField.Hidden => st.Hidden ? "true" : "false",
        _ => "",
    };

    static string Line(bool? on) => on switch { null => "inherit", true => "true", _ => "false" };

    static bool? LineOf(int choice) => choice == 0 ? null : choice == 2;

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
                        if (!TryNumber(text, out float n) || n <= 0 && f != StyleField.LetterSpacing)
                        {
                            return false;
                        }

                        v = n;
                    }
                    ref var st = ref node.StyleRef;
                    switch (f)
                    {
                        case StyleField.FontSize: st.FontSize = v; break;
                        case StyleField.LineHeight: st.LineHeight = v; break;
                        case StyleField.LetterSpacing: st.LetterSpacing = v; break;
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

                    store.SetBackground(node, c);
                    return true;
                }
            case Kind.SideColors:
                {
                    if (!TrySideColors(text, out var sides))
                    {
                        return false;
                    }

                    store.SetBorderColor(node, sides.Top);
                    if (!sides.AreEqual)
                    {
                        ref var st = ref node.StyleRef;
                        (st.BorderTopColor, st.BorderRightColor, st.BorderBottomColor, st.BorderLeftColor) = (sides.Top, sides.Right, sides.Bottom, sides.Left);
                    }

                    return true;
                }
            case Kind.OptionalColor:
                {
                    if (IsInherit(text))
                    {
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
                        case StyleField.Curve: st.CornerCurve = i == 0 ? null : (CornerCurve)(i - 1); break;
                        case StyleField.Weight: st.FontWeight = i == 0 ? null : WeightValues[i - 1]; break;
                        case StyleField.Underline: st.Underline = LineOf(i); break;
                        case StyleField.Strikethrough: st.Strikethrough = LineOf(i); break;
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
                    var (start, by, least) = f switch
                    {
                        StyleField.LineHeight => (1.25f, delta / 10, 0.1f),
                        StyleField.LetterSpacing => (0, delta / 100, float.NegativeInfinity),
                        _ => (14, delta, 1),
                    };
                    float from = IsInherit(text) ? start : TryNumber(text, out float n) ? n : float.NaN;
                    return float.IsNaN(from) ? null : Num(Math.Max(least, from + by), 2);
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
                        LengthKind.Fraction => Num(Math.Max(0, MathF.Round(l.Value * 100 + delta, 2))) + "%",
                        LengthKind.Text => Num(Math.Max(0, l.Value + delta)) + InText,
                        LengthKind.Characters => Num(Math.Max(0, l.Value + delta)) + InCharacters,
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

    /// <summary>The builder call that gives a node the value <paramref name="text"/>, as an app would write it: ".P(12)".</summary>
    internal static string Code(StyleField f, string text)
    {
        text = text.Trim();
        if (Fields[(int)f] is { Kind: Kind.Choice, Choices: { } choices })
        {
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
            case StyleField.Position: return $".{Title(text)}()";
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

                    return $".Mt({Float(e.Top)}).Mr({Float(e.Right)}).Mb({Float(e.Bottom)}).Ml({Float(e.Left)})";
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
            case StyleField.Curve: return IsInherit(text) ? "// corner curve: inherited" : $".CornerCurve(CornerCurve.{Title(text)})";
            case StyleField.Background: return $".Bg({ColorCode(text)})";
            case StyleField.BorderColor:
                {
                    if (!TrySideColors(text, out var sides))
                    {
                        return "";
                    }

                    return sides.AreEqual
                        ? $".BorderColor({ColorCode(sides.Top)})"
                        : $".BorderTColor({ColorCode(sides.Top)}).BorderRColor({ColorCode(sides.Right)}).BorderBColor({ColorCode(sides.Bottom)}).BorderLColor({ColorCode(sides.Left)})";
                }
            case StyleField.TextColor: return IsInherit(text) ? "// text colour: inherited" : $".TextColor({ColorCode(text)})";
            case StyleField.FontSize: return IsInherit(text) ? "// font size: inherited" : $".TextSize({Float(text)})";
            case StyleField.LineHeight: return IsInherit(text) ? "// line height: inherited" : $".Leading({Float(text)})";
            case StyleField.LetterSpacing: return IsInherit(text) ? "// letter spacing: inherited" : $".Tracking({Float(text)})";
            case StyleField.Underline: return LineCode("Underline", text);
            case StyleField.Strikethrough: return LineCode("Strikethrough", text);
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

    static string LineCode(string method, string text) =>
        IsInherit(text) ? $"// {method.ToLowerInvariant()}: inherited" : text == "true" ? $".{method}()" : $".{method}(false)";

    static string LengthCode(string method, string text, string? full)
    {
        if (!TryLength(text, out var l))
        {
            return "";
        }

        return l.Kind switch
        {
            LengthKind.Px => $".{method}({Float(l.Value)})",
            LengthKind.Fraction when full != null && l.Value == 1 => full,
            LengthKind.Fraction => $".{method}(Length.Fraction({Float(l.Value)}))",
            LengthKind.Text => $".{method}(Length.Text({Float(l.Value)}))",
            LengthKind.Characters => $".{method}(Length.Characters({Float(l.Value)}))",
            _ => $".{method}(Length.Auto)",
        };
    }

    static string ColorCode(string text) => ColorCode(TryColor(text, out var c) ? c : Rgba.Transparent);

    static string ColorCode(Rgba c)
    {
        if (c.IsTransparent)
        {
            return "Rgba.Transparent";
        }

        uint rgb = ((uint)Byte(c.R) << 16) | ((uint)Byte(c.G) << 8) | Byte(c.B);
        string hex = "0x" + rgb.ToString("X6", CultureInfo.InvariantCulture);
        return c.A >= 1 ? $"Rgba.Hex({hex})" : $"Rgba.Hex({hex}, {Float(c.A)})";
    }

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
        LengthKind.Fraction => Num(l.Value * 100) + "%",
        LengthKind.Text => Num(l.Value) + InText,
        LengthKind.Characters => Num(l.Value) + InCharacters,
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

    readonly record struct BorderSides(Rgba Top, Rgba Right, Rgba Bottom, Rgba Left)
    {
        public bool AreEqual => Top == Right && Right == Bottom && Bottom == Left;
    }

    /// <summary>One colour for a border that has one, else the top, right, bottom and left sides' colours.</summary>
    static string SideColors(in Style st)
    {
        var all = st.BorderColor;
        return st.HasSideColors()
            ? $"{Color(st.BorderTopColor ?? all)} {Color(st.BorderRightColor ?? all)} {Color(st.BorderBottomColor ?? all)} {Color(st.BorderLeftColor ?? all)}"
            : Color(all);
    }

    static string WeightName(FontWeight w)
    {
        int i = Array.IndexOf(WeightValues, w);
        return i < 0 ? ((int)w).ToString(CultureInfo.InvariantCulture) : Weights[i + 1];
    }

    static string WeightName(string text)
    {
        int i = ChoiceIndex(Weights, text);
        return i <= 0 ? "Normal" : WeightValues[i - 1].ToString();
    }

    static string Title(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    static bool IsInherit(string text) => text.Length == 0 || text.Equals("inherit", StringComparison.OrdinalIgnoreCase)
                                          || text.Equals("none", StringComparison.OrdinalIgnoreCase);

    static int ChoiceIndex(string[] choices, string text)
    {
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

    /// <summary>What follows a length that grows with the person's text, as <c>104 text</c>.</summary>
    const string InText = " text";

    /// <summary>What follows a length counted in characters of the node's font, as <c>80 ch</c>.</summary>
    const string InCharacters = " ch";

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

            l = Iodine.CSUI.Length.Fraction(pc / 100);
            return true;
        }

        bool inText = s.EndsWith(InText, StringComparison.OrdinalIgnoreCase);
        bool inCharacters = s.EndsWith(InCharacters, StringComparison.OrdinalIgnoreCase);
        if (inText || inCharacters)
        {
            s = s[..^(inText ? InText : InCharacters).Length];
        }

        if (!TryNumber(s, out float px) || px < 0)
        {
            return false;
        }

        l = inText ? Iodine.CSUI.Length.Text(px) : inCharacters ? Iodine.CSUI.Length.Characters(px) : Iodine.CSUI.Length.Px(px);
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

    static bool TrySideColors(string text, out BorderSides sides)
    {
        sides = default;
        Span<Rgba> c = stackalloc Rgba[4];
        int n = 0;
        foreach (var part in text.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            if (n == 4 || !TryColor(part, out c[n++]))
            {
                return false;
            }
        }

        sides = n switch
        {
            1 => new(c[0], c[0], c[0], c[0]),
            2 => new(c[0], c[1], c[0], c[1]),
            3 => new(c[0], c[1], c[2], c[1]),
            _ => new(c[0], c[1], c[2], c[3]),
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
