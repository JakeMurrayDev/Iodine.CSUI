namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>Binds the colour of the border's top side to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the colour; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T BorderTColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.BorderTopColor, color, static (n, c) => n.Store.SetBorderColor(n, Declared.BorderTopColor, c));
        return node;
    }

    /// <summary>Binds the colour of the border's right side to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the colour; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T BorderRColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.BorderRightColor, color, static (n, c) => n.Store.SetBorderColor(n, Declared.BorderRightColor, c));
        return node;
    }

    /// <summary>Binds the colour of the border's bottom side to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the colour; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T BorderBColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.BorderBottomColor, color, static (n, c) => n.Store.SetBorderColor(n, Declared.BorderBottomColor, c));
        return node;
    }

    /// <summary>Binds the colour of the border's left side to <paramref name="color"/>.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the colour; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T BorderLColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.Declare(node.Node, Declared.BorderLeftColor, color, static (n, c) => n.Store.SetBorderColor(n, Declared.BorderLeftColor, c));
        return node;
    }

    /// <summary>Binds the colour of the border's side where reading starts to <paramref name="color"/>: the left, or the right where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the colour; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T BorderSColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.BorderLeftColor, start: true, color, static (n, c) => n.Store.SetReadingColor(n, start: true, c));
        return node;
    }

    /// <summary>Binds the colour of the border's side where reading ends to <paramref name="color"/>: the right, or the left where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="color">Computes the colour; what it reads is tracked.</param>
    /// <returns>The node.</returns>
    public static T BorderEColor<T>(this T node, Func<Rgba> color) where T : IStyledNode
    {
        node.Node.Store.DeclareReading(node.Node, Declared.BorderLeftColor, start: false, color, static (n, c) => n.Store.SetReadingColor(n, start: false, c));
        return node;
    }

    /// <summary>Binds the colour of the border's top side to a theme token.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T BorderTColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode => node.BorderTColor(() => token(Themes.Current));

    /// <summary>Binds the colour of the border's right side to a theme token.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T BorderRColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode => node.BorderRColor(() => token(Themes.Current));

    /// <summary>Binds the colour of the border's bottom side to a theme token.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T BorderBColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode => node.BorderBColor(() => token(Themes.Current));

    /// <summary>Binds the colour of the border's left side to a theme token.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T BorderLColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode => node.BorderLColor(() => token(Themes.Current));

    /// <summary>Binds the colour of the border's side where reading starts to a theme token: the left, or the right where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T BorderSColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode => node.BorderSColor(() => token(Themes.Current));

    /// <summary>Binds the colour of the border's side where reading ends to a theme token: the right, or the left where the tree reads from right to left.</summary>
    /// <typeparam name="T">The type of the styled node.</typeparam>
    /// <param name="node">The node to style.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// The token is read from the theme provided to the node, else the app's, and bound again when that theme changes.
    /// </remarks>
    public static T BorderEColor<T>(this T node, Func<Theme, Rgba> token) where T : IStyledNode => node.BorderEColor(() => token(Themes.Current));

    /// <summary>Sets, in a state style, the colour of the border's top side from the node's theme.</summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope BorderTColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.BorderTopColor = token(scope.Theme);
        return scope;
    }

    /// <summary>Sets, in a state style, the colour of the border's right side from the node's theme.</summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope BorderRColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.BorderRightColor = token(scope.Theme);
        return scope;
    }

    /// <summary>Sets, in a state style, the colour of the border's bottom side from the node's theme.</summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope BorderBColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.BorderBottomColor = token(scope.Theme);
        return scope;
    }

    /// <summary>Sets, in a state style, the colour of the border's left side from the node's theme.</summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope BorderLColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        scope.Value.BorderLeftColor = token(scope.Theme);
        return scope;
    }

    /// <summary>Sets, in a state style, the colour of the border's side where reading starts from the node's theme: the left, or the right where the tree reads from right to left.</summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope BorderSColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        return StyledExtensions.BorderSColor(scope, token(scope.Theme));
    }

    /// <summary>Sets, in a state style, the colour of the border's side where reading ends from the node's theme: the right, or the left where the tree reads from right to left.</summary>
    /// <param name="scope">The state style being written.</param>
    /// <param name="token">Picks the colour from the theme.</param>
    /// <returns>The scope.</returns>
    /// <remarks>A theme switch, the app's or a provided one, works it out again.</remarks>
    public static StyleScope BorderEColor(this StyleScope scope, Func<Theme, Rgba> token)
    {
        return StyledExtensions.BorderEColor(scope, token(scope.Theme));
    }
}
