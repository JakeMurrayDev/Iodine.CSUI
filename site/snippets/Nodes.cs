using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Docs.Nodes;

static class Elements
{
    static readonly Rgba Panel = Rgba.Hex(0x1F2228), Line = Rgba.Hex(0x2C3038), Muted = Rgba.Hex(0x8B93A1);

    static Node Tree()
    {
        #region tree
        return Div().P(16).Gap(8)
            .Child(Text("Settings").TextLg().SemiBold())
            .Child(Div().Flex().Gap(8).Children(
                Text("Theme"),
                Text("System").TextColor(Muted)));
        #endregion
    }

    static Node Card()
    {
        #region fluent
        return Div()
            .W(320).P(16).Gap(6)                                  // size, padding, space between children
            .Bg(Panel).Border(1).BorderColor(Line).Rounded(10)    // paint
            .ShadowMd()
            .Child(Text("Invoices").SemiBold())
            .Child(Text("Three unpaid, one overdue").TextColor(Muted).TextSm());
        #endregion
    }

    static Node Defaults()
    {
        #region column-default
        Div().Children(Text("one"), Text("two"));          // a column; each child as wide as the box
        Div().Flex().Children(Text("one"), Text("two"));   // a row
        #endregion
        return Div();
    }

    static Node Sizes()
    {
        #region sizes
        Div().W(240).H(48);            // logical pixels (a float converts to Length.Px)
        Div().WFull().HFull();         // 100% of the parent's inner size; SizeFull() does both
        Div().W(Length.Fraction(0.5f)); // half of it
        Div().W(Length.Text(104));     // 104 pixels, or 156 where text is drawn 1.5 times as large
        Div().W(Length.Characters(80)); // 80 characters of the font it has
        Div().MinW(120).MaxW(480);
        Div().Size(24);                // 24 × 24
        #endregion
        return Div();
    }

    static Node Spacing()
    {
        #region spacing
        Div().P(16);                   // padding on every side
        Div().Px(12).Py(6);            // left and right, top and bottom
        Div().Pt(4).Pb(8).Pl(2).Pr(2);
        Div().M(8).Mx(4).My(2);        // margin, the same way
        Div().Mt(4).Mb(8).Ml(2).Mr(2);
        #endregion
        return Div();
    }

    static Node Paint()
    {
        #region paint
        Div().Bg(Rgba.Hex(0x3B6FF5));                     // a colour
        Div().Bg(Rgba.Hsl(0.6f, 0.5f, 0.45f));            // hue, saturation, lightness
        Div().Border().BorderColor(Rgba.Hex(0xE3E5E8));   // 1 px on every side
        Div().BorderB(2).BorderBColor(Rgba.Hex(0x3B6FF5)); // one side, in a colour of its own
        Div().Rounded(6);                                 // every corner
        Div().RoundedFull();                              // a pill, or a circle when square
        Div().ShadowSm();                                // ShadowMd, ShadowLg, or Shadow(…) with up to four
        Div().Cursor(CursorStyle.Pointer);
        #endregion
        return Div();
    }

    static Node Bound(Signal<Rgba> accent, Signal<bool> busy)
    {
        #region bound-forms
        var on = Signal(false);

        Div().Bg(Rgba.Hex(0x3B6FF5));                                         // fixed
        Div().Bg(() => on.Value ? Rgba.Hex(0x3B6FF5) : Rgba.Hex(0x18191C));   // a function, bound
        Div().Bg(accent);                                                     // a Signal<Rgba>, bound
        Div().Bg(t => t.Surface);                                             // a theme token, bound
        Div().Hidden(() => busy.Value);                                // gone, taking no space, while busy
        #endregion
        return Div();
    }

    static Node Events(Signal<bool> hovered)
    {
        #region events
        return Div().W(120).H(40)
            .OnClick(click => Console.WriteLine($"clicked at {click.Position}, {click.ClickCount}×"))
            .OnHover(over => hovered.Value = over)
            .OnMouseDown(down => Console.WriteLine(down.Button))
            .OnMouseMove(move => Console.WriteLine(move.LocalPosition));
        #endregion
    }

    static Node Splitter(Signal<float> width, Action menu)
    {
        #region pan
        float start = 0;
        return Div().W(6).HFull().Cursor(CursorStyle.ResizeEW)
            .OnPan(pan =>
            {
                start = pan.Phase == PanPhase.Began ? width.Peek() : start;
                width.Value = Math.Clamp(start + pan.Moved.X, 160, 480);
                return true;
            }, Orientation.Horizontal)
            .OnLongPress(_ => { menu(); return true; });
        #endregion
    }

    #region component
    static Node Button(string label, Action click) =>
        Div().Px(12).Py(6).Rounded(6).Border().Cursor(CursorStyle.Pointer)
            .Bg(t => t.Surface).BorderColor(t => t.Border)
            .OnClick(_ => click())   // a button: Tab reaches it, Enter and Space click it
            .Child(Text(label));

    static Node Toolbar(Signal<int> zoom) =>
        Div().Flex().Gap(8).Children(
            Button("Zoom in", () => zoom.Value++),
            Button("Zoom out", () => zoom.Value--),
            Text(t => t.Append($"{zoom.Value * 10}%")));
    #endregion

    public static Node Use(Signal<int> zoom) => Toolbar(zoom);

    #region state-styles
    static Node StyledButton(string label, Action click, Func<bool> disabled) =>
        Button(label, click)
            .Hover(s => s.Bg(t => t.SurfaceRaised).BorderColor(t => t.BorderStrong))
            .Active(s => s.Bg(t => t.Border))
            .FocusVisible(s => s.BorderColor(t => t.Focus))
            .Disabled(disabled, s => s.TextColor(t => t.TextDisabled).Cursor(CursorStyle.Arrow));
    #endregion

    public static Node UseStyled() => StyledButton("Save", () => { }, () => false);

    static Node Disclosure(Signal<bool> open) =>
    #region component-state
        Div().P(8).Child(Text("Details")).OnClick(_ => open.Value = !open.Value)
            .Expanded(() => open.Value)            // Open while open, for styles and screen readers
            .When(NodeStates.Open, s => s.Bg(t => t.SurfaceRaised))
    #endregion
        ;

    static Node Rings()
    {
        #region focus-ring
        Div().P(8).Rounded(6).Focusable();                    // a ring when focused by keyboard
        Div().P(8).Rounded(6).Focusable().FocusRing(false);   // none: focus shows otherwise
        Div().P(8).Rounded(6).Focusable()
            .FocusVisible(s => s.Outline(3, 1, t => t.Accent));   // its own ring
        Div().P(8).Outline(1, 4, Rgba.Hex(0x3D8BFD));         // any box; takes no room
        #endregion
        return Div();
    }
}

static class States
{
    static readonly Rgba Row = Rgba.Hex(0x232731);

    static Node HoverBackground()
    {
        #region hover-bg
        return Div().H(28).HoverBg(Row);
        #endregion
    }


    static Node Combined()
    {
        #region when
        return Div().Px(12).Py(6).Focusable()
            .When(NodeStates.Hover | NodeStates.Focused, s => s.Bg(t => t.Selection));
        #endregion
    }

    static Node Follows(Signal<Rgba> accent)
    {
        #region state-signal
        return Div().Px(12).Py(6).Rounded(8)
            .Hover(s => s.Bg(accent.Value));      // follows accent while hovered
        #endregion
    }

    #region when-none
    static Node Badge(Signal<bool> busy) => Div().Px(6).Rounded(8)
        .Bind(() => busy.Value, static (n, on) => n.StyleRef.Background = on ? Rgba.Hex(0xD97706) : Rgba.Hex(0x6B7280))
        .Hover(s => s.Opacity(0.8f));

    static Node Alarm(Signal<bool> busy) => Badge(busy).When(NodeStates.None, s => s.Bg(t => t.Danger));
    #endregion

    static Node Within()
    {
        #region focus-within
        return Div().P(8).Border().Rounded(8)
            .FocusWithin(s => s.BorderColor(t => t.Focus))
            .Child(TextField(Signal(""), "Search"));
        #endregion
    }
}

static class StateEffects
{
    static Node Pressable(string label)
    {
        #region state-effects
        return Div().Px(12).Py(6).Rounded(8).Bg(t => t.Accent).OnClick(_ => { })
            .Hover(s => s.Opacity(0.85f))
            .Active(s => s.Scale(0.96f))
            .Transition(StyleProps.Opacity | StyleProps.Transform, 120)
            .Child(Text(label).TextColor(t => t.TextOnAccent));
        #endregion
    }
}
