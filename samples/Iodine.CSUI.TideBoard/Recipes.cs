using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.TideBoard;

/// <summary>The board's parts: each is written once, from tokens, and looks right in both treatments.</summary>
static class Recipes
{
    /// <summary>Sets something from the treatment's tokens, now and whenever they change.</summary>
    public static Node Set<T>(this Node node, Func<BoardTokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Treatments.Tokens), apply);

    /// <summary>Small words that stand back.</summary>
    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Set(static t => t.Small, static (n, size) => n.TextSize(size));

    /// <summary>A box of the board.</summary>
    public static Node Card(this Node node) => node.FlexCol().MinW(0).Border().Bg(static t => t.Surface).BorderColor(static t => t.Border)
        .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit * 4).Gap(t.Unit * 2).Rounded(t.RadiusLg));

    static Node Shape(this Node node) => node.FlexRow().ItemsCenter().JustifyCenter().FlexNone().Border().Cursor(CursorStyle.Pointer)
        .Bg(static t => t.Surface).BorderColor(static t => t.BorderStrong)
        .Hover(static s => s.Bg(static t => t.Background))
        .Active(static s => s.Bg(static t => t.Selection))
        .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent).TextColor(static t => t.TextOnAccent))
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusMd), static (n, t) => n.MinH(t.Control).Px(t.Unit * 3).Rounded(t.RadiusMd));

    /// <summary>A button of the board.</summary>
    public static Node ButtonLook(this Node node) => node.Shape();

    /// <summary>A quiet line of words.</summary>
    public static Node Quiet(string words) => Text(words).Soft();

    /// <summary>One of a few, of which one is chosen.</summary>
    public static Node Choice<T>(RadioGroup<T> group, T value, string name) where T : notnull =>
        group.Radio(value).Root(Div().Shape().Child(Text(name).NoWrap()));

    /// <summary>How a gauge stands: a mark of its own shape and the words for it, so colour alone never says it.</summary>
    public static Node Stands(Gauge gauge) => Div().FlexRow().ItemsCenter().MinW(0)
        .Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 1.5f))
        .Children(
            Canvas(() => (gauge.Standing, Ink(gauge.Standing)), static (c, at) => Mark(c, at.Standing, at.Item2)).FlexNone().AccessibilityHidden()
                .Set(static t => t.Small, static (n, size) => n.Size(size)),
            Text(() => gauge.Over?.Name ?? "Within limits").Soft().LineClamp(1));

    /// <summary>A reading and its unit, with the figures of one width so that nothing moves as they change.</summary>
    public static Node Reading(Gauge gauge, Func<BoardTokens, float> size) => Div().FlexRow().FlexWrap().ItemsBaseline()
        .Set(static t => t.Unit, static (n, unit) => n.GapX(unit))
        .Children(
            Text(t => t.Append(gauge.Now, gauge.Format)).SemiBold().TabularNums().Leading(1.1f).NoWrap().Set(size, static (n, px) => n.TextSize(px)),
            Text(gauge.Unit).Soft().NoWrap().FixedTextSize(false));

    /// <summary>Where a line is now, with a ring of what is behind it, so it shows on the line too.</summary>
    public static void Dot(this Canvas c, Point at, float radius, Rgba ink, Rgba behind)
    {
        float around = radius + 2;
        c.FillRect(new Bounds(at.X - around, at.Y - around, around * 2, around * 2), behind, Corners.All(around));
        c.FillRect(new Bounds(at.X - radius, at.Y - radius, radius * 2, radius * 2), ink, Corners.All(radius));
    }

    static Rgba Ink(Standing standing) => standing switch
    {
        Standing.Act => Themes.Current.Danger,
        Standing.Watch => Themes.Current.Warning,
        _ => Themes.Current.Success,
    };

    /// <summary>A ring when calm, a disc to watch, a square to act on.</summary>
    static void Mark(Canvas c, Standing standing, Rgba ink)
    {
        float size = c.Size.Width;
        switch (standing)
        {
            case Standing.Calm:
                c.FillRect(new Bounds(size * 0.15f, size * 0.15f, size * 0.7f, size * 0.7f), default, Corners.All(size), size * 0.16f, ink);
                break;
            case Standing.Watch:
                c.FillRect(new Bounds(size * 0.15f, size * 0.15f, size * 0.7f, size * 0.7f), ink, Corners.All(size));
                break;
            default:
                c.FillRect(new Bounds(size * 0.1f, size * 0.1f, size * 0.8f, size * 0.8f), ink);
                break;
        }
    }
}
