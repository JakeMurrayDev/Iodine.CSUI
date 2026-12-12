using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>Builds a push button with a title, as AppKit draws one.</summary>
    /// <remarks>
    /// The app gives it a click handler as it would any node: <c>Mac.Button("Save", MacButtonRole.Default).OnClick(_ => Save())</c>.
    /// A <see cref="MacButtonRole.Default"/> button is filled with the accent color and pressed by Return; a
    /// <see cref="MacButtonRole.Cancel"/> button is pressed by Escape. As in AppKit, Space presses a button that has
    /// focus and Return never does, so Return always reaches the default button.
    /// </remarks>
    /// <param name="title">The button's title.</param>
    /// <param name="role">What the button does in its window.</param>
    /// <param name="size">The button's size.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="bordered">A value indicating whether the button draws its bezel; a borderless button shows only its title.</param>
    /// <returns>The button's node.</returns>
    public static Node Button(string title, MacButtonRole role = MacButtonRole.Normal, MacControlSize size = MacControlSize.Regular,
        Func<bool>? disabled = null, bool bordered = true) =>
        Button(Text(title), role, size, disabled, bordered);

    /// <summary>Builds a push button around any content, such as an icon and a title, as AppKit draws one.</summary>
    /// <param name="content">What the button shows.</param>
    /// <param name="role">What the button does in its window.</param>
    /// <param name="size">The button's size.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="bordered">A value indicating whether the button draws its bezel; a borderless button shows only its content.</param>
    /// <returns>The button's node.</returns>
    public static Node Button(Node content, MacButtonRole role = MacButtonRole.Normal, MacControlSize size = MacControlSize.Regular,
        Func<bool>? disabled = null, bool bordered = true)
    {
        var m = Metrics.Of(size);
        var node = Div().FlexRow().ItemsCenter().JustifyCenter().Gap(4).H(m.Height).Px(m.PaddingX).Rounded(m.Radius)
            .TextSize(m.FontSize).Child(content).ActivateOnEnter(false)
            .FocusVisible(static s => s.Outline(3, 0, static t => t.Focus));
        if (role == MacButtonRole.Default && bordered)
        {
            node.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).Active(static s => s.Bg(static t => t.AccentPressed));
        }
        else if (bordered)
        {
            node.Bg(MacColors.SecondaryFill).Active(static s => s.Bg(MacColors.Pressed));
        }
        else
        {
            node.Active(static s => s.Bg(MacColors.TertiaryFill));
        }

        if (role == MacButtonRole.Destructive)
        {
            node.TextColor(static t => t.Danger);
        }

        node.When(NodeStates.Disabled, bordered
            ? static s => s.Bg(MacColors.QuaternaryFill).TextColor(MacColors.TertiaryLabel)
            : static s => s.TextColor(MacColors.TertiaryLabel));
        if (role == MacButtonRole.Default)
        {
            node.DefaultButton();
        }
        else if (role == MacButtonRole.Cancel)
        {
            node.CancelButton();
        }

        return new HL.Button { Disabled = disabled }.Root(node);
    }
}
