using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>Builds two panes side by side, or one over the other, with a divider between them that sizes one by a drag, drawn as the Windows Community Toolkit's splitter.</summary>
    /// <remarks>
    /// <para>Each pane fills its side, and the one not sized takes the room left. Where there is too little for both, it gives way
    /// down to <paramref name="leastOther"/>, then the sized one down to <paramref name="least"/>. The divider takes focus: the
    /// arrow keys move it by 8 pixels, Home and End go to the limits, and a double click goes back to <paramref name="usual"/>.</para>
    /// <para>A pane may hold another of these, which this one knows nothing of. So the least of that pane has to cover the leasts of both
    /// panes in it and the divider between them, which is 8 pixels wide: <paramref name="least"/> if it is the sized one, otherwise
    /// <paramref name="leastOther"/>, whose default doesn't. With less, what is in it runs out of it at the end and is cut off.</para>
    /// </remarks>
    /// <param name="first">The pane at the start, or at the top.</param>
    /// <param name="second">The pane at the end, or at the bottom.</param>
    /// <param name="size">The signal that holds the sized pane's width, or its height, in pixels.</param>
    /// <param name="least">The least size it may have.</param>
    /// <param name="most">The most size it may have; <see langword="null"/> for all but what <paramref name="leastOther"/> keeps for the other.</param>
    /// <param name="label">What the divider sizes, for assistive technology.</param>
    /// <param name="orientation">Which way the panes follow each other.</param>
    /// <param name="sizesSecond">Whether <paramref name="size"/> is the second pane's, not the first's.</param>
    /// <param name="usual">The size a double click goes back to; <see langword="null"/> for the one <paramref name="size"/> holds as this is built.</param>
    /// <param name="leastOther">The least size the other pane may have; <see langword="null"/> for as much as <paramref name="least"/>.</param>
    /// <returns>A node holding both panes, which fills the node it is in unless the app sizes it.</returns>
    public static Node Splitter(Node first, Node second, Signal<float> size, float least, float? most, string label,
        Orientation orientation = Orientation.Horizontal, bool sizesSecond = false, float? usual = null, float? leastOther = null)
    {
        bool across = orientation == Orientation.Horizontal;
        var splitter = new HL.Splitter(size)
        {
            Min = least, Max = most ?? float.PositiveInfinity, MinRest = leastOther ?? least, Usual = usual ?? size.Peek(), Step = 8, Grip = 0, Orientation = orientation, SizesSecond = sizesSecond,
        };
        var handle = splitter.Handle(Div().FlexRow().ItemsCenter().JustifyCenter().Label(label)
            .Hover(static s => s.Bg(WinColors.WellHover)).When(NodeStates.Dragging, static s => s.Bg(WinColors.WellPressed)))
            .Child(Div().W(across ? 4 : 24).H(across ? 24 : 4).Rounded(2).Bg(WinColors.Outlined));
        _ = across ? handle.W(8) : handle.H(8);
        Node before = Side(first), after = Side(second);
        _ = sizesSecond ? (splitter.Rest(before), splitter.Pane(after)) : (splitter.Pane(before), splitter.Rest(after));
        return splitter.Root(Div().SizeFull().MinW(0).MinH(0)).Children(before, handle, after);

        static Node Side(Node content) => Div().FlexCol().MinW(0).MinH(0).OverflowHidden().Child(content.Flex1().MinH(0));
    }
}
