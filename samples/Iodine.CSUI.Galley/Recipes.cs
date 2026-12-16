using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Galley;

/// <summary>Galley's parts: each is written once, from tokens, and looks right in both treatments and at any size of text.</summary>
static class Recipes
{
    /// <summary>Sets something from the treatment's tokens, now and whenever they change.</summary>
    public static Node Set<T>(this Node node, Func<GalleyTokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Treatments.Tokens), apply);

    /// <summary>Words of one of the treatment's sizes, as large as the cook wants them.</summary>
    public static Node Sized(this Node node, Func<GalleyTokens, float> pick) => node.Bind(() => pick(Treatments.Tokens) * Preferences.TextScale, static (n, size) => n.TextSize(size));

    /// <summary>Small words that stand back.</summary>
    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Sized(static t => t.Small);

    /// <summary>A heading, and something beside it.</summary>
    public static Node Head(string words, Node beside) => Div().FlexRow().FlexWrap().ItemsCenter().JustifyBetween().Set(static t => t.Unit, static (n, unit) => n.GapX(unit * 4).GapY(unit))
        .Children(Text(words).SemiBold().Heading(2).Sized(static t => t.Title), beside);

    static Node Shape(this Node node) => node.FlexRow().ItemsCenter().JustifyCenter().FlexNone().Border(2).Cursor(CursorStyle.Pointer)
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).MinW(t.Control).Px(t.Unit * 4).Py(t.Unit).Gap(t.Unit * 2).Rounded(t.RadiusMd));

    /// <summary>Something to press.</summary>
    public static Node ButtonLook(this Node node) => node.Shape().Bg(static t => t.Surface).BorderColor(static t => t.BorderStrong)
        .Hover(static s => s.Bg(static t => t.Background))
        .Active(static s => s.Bg(static t => t.Selection))
        .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent).TextColor(static t => t.TextOnAccent))
        .When(NodeStates.Disabled, static s => s.Bg(static t => t.Background).BorderColor(static t => t.Border).TextColor(static t => t.TextMuted));

    /// <summary>A box of the page.</summary>
    public static Node Card(this Node node) => node.FlexCol().MinW(0).Bg(static t => t.Surface)
        .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit * 4).Gap(t.Unit * 3).Rounded(t.RadiusLg));

    /// <summary>On or off, and what.</summary>
    public static Node OnOff(Signal<bool> on, string name)
    {
        var flip = new Switch(on);
        return flip.Root(Div().FlexRow().ItemsCenter().FlexNone().Cursor(CursorStyle.Pointer).Set(static t => (t.Control, t.Unit), static (n, t) => n.MinH(t.Control).Gap(t.Unit * 2))).Children(
            flip.Label(Text(name)),
            Div().FlexRow().ItemsCenter().FlexNone().Px(4).W(60).H(34).Border(2).BorderColor(static t => t.BorderStrong).Bg(() => on.Value ? Themes.Current.Accent : Themes.Current.Surface)
                .Bind(static () => Themes.Current.RadiusMd, static (n, r) => n.Rounded(Math.Min(17, r)))
                .Bind(() => on.Value, static (n, isOn) => _ = isOn ? n.JustifyEnd() : n.JustifyStart())
                .Child(flip.Thumb(Div().Size(22).Bg(() => on.Value ? Themes.Current.TextOnAccent : Themes.Current.BorderStrong).Bind(static () => Themes.Current.RadiusMd, static (n, r) => n.Rounded(Math.Min(11, r))))));
    }

    /// <summary>How hot a ring is, on a rail of its own.</summary>
    public static Node Heat(Ring ring)
    {
        var heat = new Slider(ring.Heat) { Max = 9, Step = 1, LargeStep = 3 };
        return heat.Root(Div().Set(static t => t.Knob, static (n, knob) => n.Px(knob / 2))).Child(
            heat.Control(Div().FlexCol().JustifyCenter().Set(static t => t.Control, static (n, size) => n.H(size))).Child(
                heat.Track(Div().Bg(static t => t.Get<GalleyTokens>().Cold).Set(static t => t.Rail, static (n, rail) => n.H(rail).Rounded(rail / 2))).Children(
                    heat.Indicator(Div().Bg(static t => t.Get<GalleyTokens>().Hot).Set(static t => t.Rail, static (n, rail) => n.H(rail).Rounded(rail / 2))),
                    heat.Thumb(Div().Border(3).Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong).Cursor(CursorStyle.Pointer).Label(ring.Name)
                        .When(NodeStates.Dragging, static s => s.Bg(static t => t.Selection))
                        .Bind(static () => (Treatments.Tokens.Knob, Treatments.Tokens.Rail, Themes.Current.RadiusMd), static (n, t) => n.Size(t.Knob).Top((t.Rail - t.Knob) / 2).Rounded(Math.Min(t.Knob / 2, t.RadiusMd)))))));
    }

    /// <summary>
    /// A row that can be pushed aside, further than <see cref="Far"/> to have something done. What each way does is written
    /// under it. A finger that goes up or down scrolls the page instead, and everything here is also on a button in the row.
    /// </summary>
    public static Node Swipes(Node row, (string Words, Action Do) toEnd, (string Words, Action Do) toStart)
    {
        var at = Animated(0f);
        float sign = ReadingDirection.Value == TextDirection.RightToLeft ? -1 : 1;
        var slide = Memo(static () => Preferences.ReduceMotion ? 0 : Treatments.Tokens.Slide);
        Node Under(string words, Func<bool> shows) => Text(words).SemiBold().TextColor(static t => t.TextOnAccent).Sized(static t => t.Small).Hidden(() => !shows());
        return Div().Relative().OverflowHidden().Children(
            Div().Absolute().Start(0).End(0).Top(0).Bottom(0).FlexRow().ItemsCenter().JustifyBetween().AccessibilityHidden().Bg(static t => t.Accent).Set(static t => t.Unit, static (n, unit) => n.Px(unit * 4))
                .Hidden(() => at.Value == 0)
                .Children(Div().Child(Under(toEnd.Words, () => at.Value * sign > 0)), Div().Child(Under(toStart.Words, () => at.Value * sign < 0))),
            row.Bg(static t => t.Surface).Transform(() => Transform.Translate(at.Value, 0)).OnPan(pan =>
            {
                switch (pan.Phase)
                {
                    case PanPhase.Began or PanPhase.Changed:
                        at.Set(Math.Clamp(pan.Moved.X, -Far * 1.5f, Far * 1.5f));
                        break;
                    default:
                        if (pan.Phase == PanPhase.Ended && MathF.Abs(at.Peek()) >= Far)
                        {
                            (at.Peek() * sign > 0 ? toEnd : toStart).Do();
                        }

                        at.AnimateTo(0, TimeSpan.FromMilliseconds(slide.Value));
                        break;
                }

                return true;
            }, Orientation.Horizontal));
    }

    /// <summary>How far a row is pushed to have something done.</summary>
    public const float Far = 96;
}
