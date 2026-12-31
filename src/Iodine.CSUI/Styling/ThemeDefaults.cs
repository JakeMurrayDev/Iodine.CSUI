namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    /// <summary>The theme provided for each node that <see cref="UI.ProvideTheme"/> returned, while it provides it.</summary>
    readonly Dictionary<int, Memo<Theme>> _startsTheme = new();

    /// <summary>
    /// <paramref name="content"/> is where a provided theme starts. Where one theme starts inside another at the same
    /// node, the inner one is its theme.
    /// </summary>
    internal void StartTheme(Node content, Memo<Theme> provided)
    {
        int id = Check(content);
        if (_startsTheme.TryAdd(id, provided))
        {
            Reactive.OnCleanup(() => _startsTheme.Remove(id));
        }

        StartTextColor(content);
        if (CurveOf(id) is null)
        {
            Declare(content, Declared.CornerCurve, static () => Themes.Current.CornerCurve, static (n, c) => n.Store.SetCornerCurve(n, c));
        }
    }

    /// <summary>The theme a node starts, or a disposed one where the theme around it goes on.</summary>
    internal Memo<Theme> ThemeStartedAt(Node node) => _startsTheme.GetValueOrDefault(node.Id);

    /// <summary>
    /// Text under <paramref name="node"/>, the root of a window or of a provided theme, is in its theme's text colour
    /// unless something on the way sets one. The node is given that colour as if it had declared it, so paint looks
    /// nothing up, and a colour it did declare, or declares later, wins.
    /// </summary>
    internal void StartTextColor(Node node)
    {
        int id = Check(node);
        var set = (Ui[id].Flags & UiFlags.StateStyled) != 0 ? _states[id].Base.TextColor : TextColorOf(id);
        if (set is null)
        {
            Declare(node, Declared.TextColor, static () => Themes.Current.DefaultText, static (n, c) => n.SetTextColor(c));
        }
    }

    /// <summary>
    /// Corners under <paramref name="node"/>, the root of a window or of what a drag shows, turn as its theme says unless
    /// something on the way says otherwise. Nothing is around it, so circular ones need no word.
    /// </summary>
    internal void StartCurve(Node node)
    {
        if (CurveOf(Check(node)) is null)
        {
            Declare(node, Declared.CornerCurve, static () => Themes.Current.CornerCurve, static (n, c) => n.Store.SetCornerCurve(n, c == CornerCurve.Circular ? null : c));
        }
    }

    /// <summary>What a node says of how corners turn, whatever state it is in.</summary>
    internal CornerCurve? CurveOf(int id) => (Ui[id].Flags & UiFlags.StateStyled) != 0 ? _states[id].Base.CornerCurve : Tree.StyleOf(id).CornerCurve;

    void SetCornerCurve(Node n, CornerCurve? curve)
    {
        int id = Check(n);
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0)
        {
            BaseStyle(id).CornerCurve = curve;
            return;
        }

        if (Tree.StyleOf(id).CornerCurve != curve)
        {
            Tree.MutableStyle(id).CornerCurve = curve;
            Tree.ReshareStyle(id);
            InvalidatePaint(id);
        }
    }
}
