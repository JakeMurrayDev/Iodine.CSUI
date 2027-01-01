namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>Binds the node's width to <paramref name="width"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="width">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T W<T>(this T node, Func<Length> width) where T : IStyledNode
    {
        node.Node.Declare(Declared.Width, width, static (n, v) => n.Store.SetLengths(n, Declared.Width, v));
        return node;
    }

    /// <summary>Binds the node's height to <paramref name="height"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="height">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T H<T>(this T node, Func<Length> height) where T : IStyledNode
    {
        node.Node.Declare(Declared.Height, height, static (n, v) => n.Store.SetLengths(n, Declared.Height, v));
        return node;
    }

    /// <summary>Binds the node's width and height to <paramref name="size"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="size">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Size<T>(this T node, Func<Length> size) where T : IStyledNode
    {
        node.Node.Declare(Declared.Size, size, static (n, v) => n.Store.SetLengths(n, Declared.Size, v));
        return node;
    }

    /// <summary>Binds the node's least width to <paramref name="width"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="width">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T MinW<T>(this T node, Func<Length> width) where T : IStyledNode
    {
        node.Node.Declare(Declared.MinWidth, width, static (n, v) => n.Store.SetLengths(n, Declared.MinWidth, v));
        return node;
    }

    /// <summary>Binds the node's least height to <paramref name="height"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="height">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T MinH<T>(this T node, Func<Length> height) where T : IStyledNode
    {
        node.Node.Declare(Declared.MinHeight, height, static (n, v) => n.Store.SetLengths(n, Declared.MinHeight, v));
        return node;
    }

    /// <summary>Binds the node's greatest width to <paramref name="width"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="width">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T MaxW<T>(this T node, Func<Length> width) where T : IStyledNode
    {
        node.Node.Declare(Declared.MaxWidth, width, static (n, v) => n.Store.SetLengths(n, Declared.MaxWidth, v));
        return node;
    }

    /// <summary>Binds the node's greatest height to <paramref name="height"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="height">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T MaxH<T>(this T node, Func<Length> height) where T : IStyledNode
    {
        node.Node.Declare(Declared.MaxHeight, height, static (n, v) => n.Store.SetLengths(n, Declared.MaxHeight, v));
        return node;
    }

    /// <summary>Binds the size the node has along its flex container before growing and shrinking to <paramref name="basis"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="basis">Computes the size; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T FlexBasis<T>(this T node, Func<Length> basis) where T : IStyledNode
    {
        node.Node.Declare(Declared.FlexBasis, basis, static (n, v) => n.Store.SetLengths(n, Declared.FlexBasis, v));
        return node;
    }

    /// <summary>Binds the padding on every side to <paramref name="padding"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// A later declaration takes only the sides it sets: <c>.P(() => pad.Value).Px(4)</c> keeps the top and bottom bound.
    /// </remarks>
    public static T P<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Declare(Declared.Padding, padding, static (n, v) => n.Store.SetSpacing(n, Declared.Padding, v));
        return node;
    }

    /// <summary>Binds the left and right padding to <paramref name="padding"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Px<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Declare(Declared.PaddingX, padding, static (n, v) => n.Store.SetSpacing(n, Declared.PaddingX, v));
        return node;
    }

    /// <summary>Binds the top and bottom padding to <paramref name="padding"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Py<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Declare(Declared.PaddingY, padding, static (n, v) => n.Store.SetSpacing(n, Declared.PaddingY, v));
        return node;
    }

    /// <summary>Binds the top padding to <paramref name="padding"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Pt<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Declare(Declared.PaddingTop, padding, static (n, v) => n.Store.SetSpacing(n, Declared.PaddingTop, v));
        return node;
    }

    /// <summary>Binds the right padding to <paramref name="padding"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Pr<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Declare(Declared.PaddingRight, padding, static (n, v) => n.Store.SetSpacing(n, Declared.PaddingRight, v));
        return node;
    }

    /// <summary>Binds the bottom padding to <paramref name="padding"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Pb<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Declare(Declared.PaddingBottom, padding, static (n, v) => n.Store.SetSpacing(n, Declared.PaddingBottom, v));
        return node;
    }

    /// <summary>Binds the left padding to <paramref name="padding"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Pl<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Declare(Declared.PaddingLeft, padding, static (n, v) => n.Store.SetSpacing(n, Declared.PaddingLeft, v));
        return node;
    }

    /// <summary>Binds the padding where reading starts to <paramref name="padding"/>: the left, or the right where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Ps<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.PaddingLeft, start: true, padding, static (n, v) => n.Store.SetReading(n, Declared.PaddingLeft, start: true, v));
        return node;
    }

    /// <summary>Binds the padding where reading ends to <paramref name="padding"/>: the right, or the left where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="padding">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Pe<T>(this T node, Func<float> padding) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.PaddingLeft, start: false, padding, static (n, v) => n.Store.SetReading(n, Declared.PaddingLeft, start: false, v));
        return node;
    }

    /// <summary>Binds the margin on every side to <paramref name="margin"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T M<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Declare(Declared.Margin, margin, static (n, v) => n.Store.SetSpacing(n, Declared.Margin, v));
        return node;
    }

    /// <summary>Binds the left and right margins to <paramref name="margin"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Mx<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Declare(Declared.MarginX, margin, static (n, v) => n.Store.SetSpacing(n, Declared.MarginX, v));
        return node;
    }

    /// <summary>Binds the top and bottom margins to <paramref name="margin"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T My<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Declare(Declared.MarginY, margin, static (n, v) => n.Store.SetSpacing(n, Declared.MarginY, v));
        return node;
    }

    /// <summary>Binds the top margin to <paramref name="margin"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Mt<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Declare(Declared.MarginTop, margin, static (n, v) => n.Store.SetSpacing(n, Declared.MarginTop, v));
        return node;
    }

    /// <summary>Binds the right margin to <paramref name="margin"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Mr<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Declare(Declared.MarginRight, margin, static (n, v) => n.Store.SetSpacing(n, Declared.MarginRight, v));
        return node;
    }

    /// <summary>Binds the bottom margin to <paramref name="margin"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Mb<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Declare(Declared.MarginBottom, margin, static (n, v) => n.Store.SetSpacing(n, Declared.MarginBottom, v));
        return node;
    }

    /// <summary>Binds the left margin to <paramref name="margin"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Ml<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Declare(Declared.MarginLeft, margin, static (n, v) => n.Store.SetSpacing(n, Declared.MarginLeft, v));
        return node;
    }

    /// <summary>Binds the margin where reading starts to <paramref name="margin"/>: the left, or the right where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Ms<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.MarginLeft, start: true, margin, static (n, v) => n.Store.SetReading(n, Declared.MarginLeft, start: true, v));
        return node;
    }

    /// <summary>Binds the margin where reading ends to <paramref name="margin"/>: the right, or the left where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="margin">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Me<T>(this T node, Func<float> margin) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.MarginLeft, start: false, margin, static (n, v) => n.Store.SetReading(n, Declared.MarginLeft, start: false, v));
        return node;
    }

    /// <summary>Binds the node's distance from the top edge of what it is placed against to <paramref name="inset"/>.</summary>
    /// <remarks>
    /// It is for a node that is <c>Absolute</c> or <c>Fixed</c>. Each change repaints the window: what moves every frame, as
    /// under a drag, costs far less moved by a <c>Transform</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="inset">Computes the distance in logical pixels, NaN for none; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Top<T>(this T node, Func<float> inset) where T : IStyledNode
    {
        node.Node.Declare(Declared.InsetTop, inset, static (n, v) => n.Store.SetSpacing(n, Declared.InsetTop, v));
        return node;
    }

    /// <summary>Binds the node's distance from the right edge of what it is placed against to <paramref name="inset"/>.</summary>
    /// <remarks>
    /// It is for a node that is <c>Absolute</c> or <c>Fixed</c>. Each change repaints the window: what moves every frame, as
    /// under a drag, costs far less moved by a <c>Transform</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="inset">Computes the distance in logical pixels, NaN for none; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Right<T>(this T node, Func<float> inset) where T : IStyledNode
    {
        node.Node.Declare(Declared.InsetRight, inset, static (n, v) => n.Store.SetSpacing(n, Declared.InsetRight, v));
        return node;
    }

    /// <summary>Binds the node's distance from the bottom edge of what it is placed against to <paramref name="inset"/>.</summary>
    /// <remarks>
    /// It is for a node that is <c>Absolute</c> or <c>Fixed</c>. Each change repaints the window: what moves every frame, as
    /// under a drag, costs far less moved by a <c>Transform</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="inset">Computes the distance in logical pixels, NaN for none; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Bottom<T>(this T node, Func<float> inset) where T : IStyledNode
    {
        node.Node.Declare(Declared.InsetBottom, inset, static (n, v) => n.Store.SetSpacing(n, Declared.InsetBottom, v));
        return node;
    }

    /// <summary>Binds the node's distance from the left edge of what it is placed against to <paramref name="inset"/>.</summary>
    /// <remarks>
    /// It is for a node that is <c>Absolute</c> or <c>Fixed</c>. Each change repaints the window: what moves every frame, as
    /// under a drag, costs far less moved by a <c>Transform</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="inset">Computes the distance in logical pixels, NaN for none; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Left<T>(this T node, Func<float> inset) where T : IStyledNode
    {
        node.Node.Declare(Declared.InsetLeft, inset, static (n, v) => n.Store.SetSpacing(n, Declared.InsetLeft, v));
        return node;
    }

    /// <summary>Binds the node's distance from the edge where reading starts, of what it is placed against, to <paramref name="inset"/>: the left, or the right where the tree reads from right to left.</summary>
    /// <remarks>
    /// It is for a node that is <c>Absolute</c> or <c>Fixed</c>. Each change repaints the window: what moves every frame, as
    /// under a drag, costs far less moved by a <c>Transform</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="inset">Computes the distance in logical pixels, NaN for none; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Start<T>(this T node, Func<float> inset) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.InsetLeft, start: true, inset, static (n, v) => n.Store.SetReading(n, Declared.InsetLeft, start: true, v));
        return node;
    }

    /// <summary>Binds the node's distance from the edge where reading ends, of what it is placed against, to <paramref name="inset"/>: the right, or the left where the tree reads from right to left.</summary>
    /// <remarks>
    /// It is for a node that is <c>Absolute</c> or <c>Fixed</c>. Each change repaints the window: what moves every frame, as
    /// under a drag, costs far less moved by a <c>Transform</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="inset">Computes the distance in logical pixels, NaN for none; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T End<T>(this T node, Func<float> inset) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.InsetLeft, start: false, inset, static (n, v) => n.Store.SetReading(n, Declared.InsetLeft, start: false, v));
        return node;
    }

    /// <summary>Binds the gap between the node's children, across and down to <paramref name="gap"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="gap">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T Gap<T>(this T node, Func<float> gap) where T : IStyledNode
    {
        node.Node.Declare(Declared.Gap, gap, static (n, v) => n.Store.SetSpacing(n, Declared.Gap, v));
        return node;
    }

    /// <summary>Binds the gap between the node's columns to <paramref name="gap"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="gap">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T GapX<T>(this T node, Func<float> gap) where T : IStyledNode
    {
        node.Node.Declare(Declared.ColumnGap, gap, static (n, v) => n.Store.SetSpacing(n, Declared.ColumnGap, v));
        return node;
    }

    /// <summary>Binds the gap between the node's rows to <paramref name="gap"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="gap">Computes the size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T GapY<T>(this T node, Func<float> gap) where T : IStyledNode
    {
        node.Node.Declare(Declared.RowGap, gap, static (n, v) => n.Store.SetSpacing(n, Declared.RowGap, v));
        return node;
    }

    /// <summary>Binds the font size of text in the node to <paramref name="px"/>.</summary>
    /// <remarks>Text inside the node inherits it unless it sets its own.</remarks>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="px">Computes the font size in logical pixels; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T TextSize<T>(this T node, Func<float> px) where T : IStyledNode
    {
        node.Node.Declare(Declared.FontSize, px, static (n, v) => n.Store.SetSpacing(n, Declared.FontSize, v));
        return node;
    }
}
