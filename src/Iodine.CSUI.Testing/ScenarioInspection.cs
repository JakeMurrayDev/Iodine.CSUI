namespace Iodine.CSUI.Testing;

internal readonly record struct Live(int Nodes, int Styles, int TextRuns, int Backgrounds, int ReactiveNodes, int Links, int Cleanups)
{
    internal static Live Read()
    {
        var ui = UI.LiveCounts;
        var graph = Reactive.LiveCounts;
        return new Live(ui.Nodes, ui.Styles, ui.TextRuns, ui.Backgrounds, graph.Nodes, graph.Links, graph.Cleanups);
    }
}

internal sealed record Watch(string Name, Func<Node> Resolve, int Depth, Func<long>? ItemKey)
{
    internal Selection Read(Node root, AccessTree? tree, ref int budget)
    {
        var node = Resolve();
        if (!root.Contains(node))
        {
            budget--;
            return new Selection(Name, null, false, []);
        }
        long? key = ItemKey?.Invoke();
        List<NodeBox> path = [];
        while (node.IsAlive && path.Count <= Depth && budget > 0)
        {
            path.Add(NodeBox.Read(node, tree?.Find(node)));
            budget--;
            node = node.Parent;
        }
        return new Selection(Name, key, node.IsAlive, path);
    }
}

internal sealed record Selection(string Alias, long? ItemKey, bool MoreAncestors, List<NodeBox> Path);

internal readonly record struct Rectangle(float X, float Y, float Width, float Height)
{
    internal static Rectangle Of(Bounds box) => new(box.X, box.Y, box.Width, box.Height);
}

internal readonly record struct Dimension(string Kind, float Value)
{
    internal static Dimension Of(Length length) => new(length.Kind.ToString(), length.Value);
}

internal sealed record NodeBox(Handle? Handle, string State, Rectangle Box, Rectangle Clip, bool ClipsContent,
    float LayoutWidth, float LayoutHeight, Dimension Width, Dimension Height, Dimension MinWidth, Dimension MaxWidth,
    Dimension MinHeight, Dimension MaxHeight, string? Role, string? AccessState, Rectangle? AccessBox)
{
    internal static NodeBox Read(Node node, AccessNode? access)
    {
        var bounds = node.WindowBounds();
        ref readonly var style = ref node.Style;
        return new NodeBox(Testing.Handle.Of(node), node.States.ToString(), Rectangle.Of(bounds.Box),
            Rectangle.Of(bounds.Clip), style.ClipsContent, node.Layout.Width, node.Layout.Height,
            Dimension.Of(style.Width), Dimension.Of(style.Height), Dimension.Of(style.MinWidth), Dimension.Of(style.MaxWidth),
            Dimension.Of(style.MinHeight), Dimension.Of(style.MaxHeight), access?.Role.ToString(), access?.States.ToString(),
            access == null ? null : Rectangle.Of(access.Bounds));
    }
}
