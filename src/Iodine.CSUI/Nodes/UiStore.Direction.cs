namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    /// <summary>Whether a reading direction was ever provided: until then, no node made looks for one.</summary>
    bool _directed;

    /// <summary>Build content that reads a way of its own. What it makes reads that way from the start, so its edges go where they belong as they are set.</summary>
    internal Node BuildDirected(Owner owner, TextDirection direction, Func<Node> content)
    {
        _directed = true;
        var node = Reactive.RunWithOwner(owner, content);
        Tree.SetDirection(Check(node), direction == TextDirection.RightToLeft);
        return node;
    }

    /// <summary>The property on the side where reading starts or ends at a node, from its left one: the right one is declared two before it.</summary>
    Declared SideOf(int id, Declared left, bool start) =>
        start != Tree.IsRightToLeft(id) ? left : (Declared)((ulong)left >> 2);

    /// <summary>Declare the padding, margin, inset or border colour, named by its left side, where reading starts or ends, as a binding.</summary>
    internal void DeclareReading<T>(Node n, Declared left, bool start, Func<T> compute, Action<Node, T> apply) =>
        Declare(n, SideOf(Check(n), left, start), compute, apply);

    /// <summary>A bound border colour where reading starts or ends has a new value.</summary>
    internal void SetReadingColor(Node n, bool start, Rgba c) =>
        SetBorderColor(n, SideOf(Check(n), Declared.BorderLeftColor, start), c, ReadingEdges.BorderColors);

    /// <summary>A bound padding, margin or inset where reading starts or ends has a new value.</summary>
    internal void SetReading(Node n, Declared left, bool start, float v) =>
        SetSpacing(n, SideOf(Check(n), left, start), v, PairsOf(left));

    /// <summary>
    /// A node was put where the tree reads the other way than where it was made. Its style has followed; so must the
    /// style under its state styles, and the bindings that set its left or right by where reading starts.
    /// </summary>
    void Turned(int id)
    {
        var reading = Tree.StyleOf(id).Reading;
        if ((Ui[id].Flags & UiFlags.StateStyled) != 0)
        {
            ref var style = ref BaseStyle(id);
            style.Turn();
            reading = style.Reading;
        }

        for (int entry = FirstDeclaration(id); entry != 0; entry = _declarations[entry].Next)
        {
            ref var properties = ref _declarations[entry].Properties;
            if ((reading & ReadingEdges.Padding) != 0)
            {
                properties = Swap(properties, Declared.PaddingLeft, Declared.PaddingRight);
            }

            if ((reading & ReadingEdges.Margin) != 0)
            {
                properties = Swap(properties, Declared.MarginLeft, Declared.MarginRight);
            }

            if ((reading & ReadingEdges.Inset) != 0)
            {
                properties = Swap(properties, Declared.InsetLeft, Declared.InsetRight);
            }

            if ((reading & ReadingEdges.BorderColors) != 0)
            {
                properties = Swap(properties, Declared.BorderLeftColor, Declared.BorderRightColor);
            }
        }

        static Declared Swap(Declared p, Declared left, Declared right) =>
            (p & ~(left | right)) | ((p & left) != 0 ? right : 0) | ((p & right) != 0 ? left : 0);
    }
}
