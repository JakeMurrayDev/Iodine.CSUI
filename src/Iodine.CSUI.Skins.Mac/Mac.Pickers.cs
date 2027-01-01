using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Mac;

public static partial class Mac
{
    /// <summary>The height of an item in a menu or a combo box's list.</summary>
    const float OptionHeight = 24;

    /// <summary>The space around an item's title in a pop-up button's menu, its check mark's included, from edge to edge.</summary>
    const float AroundTitle = 50;

    /// <summary>Builds a pop-up button: a button showing the item chosen from a menu it opens over itself, as AppKit draws one.</summary>
    /// <remarks>
    /// <para>The menu opens over the button with the chosen item's title over the button's, and a check mark beside it,
    /// as AppKit's does; where there is no room it opens below. Held, the pointer can be let go over an item to choose
    /// it; the arrow keys, typing, Return and Space work as in a menu, and typing on the closed button chooses by title.</para>
    /// <para>The button is as wide as its widest item, so it keeps its width as the choice changes.</para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="items">The items, with their titles and which are disabled.</param>
    /// <param name="selection">The chosen item's key.</param>
    /// <param name="size">The button's size.</param>
    /// <param name="bordered">Whether the button draws its bezel; a borderless one shows only its title and arrows.</param>
    /// <param name="disabled">A function that says whether the button is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <param name="placeholder">The title shown while nothing is chosen; <see langword="null"/> for none.</param>
    /// <returns>A node holding the button and its menu, to place where the button goes.</returns>
    public static Node PopUpButton<TKey>(IKeyedCollection<TKey> items, SelectionModel<TKey> selection, MacControlSize size = MacControlSize.Regular,
        bool bordered = true, Func<bool>? disabled = null, string? placeholder = null)
        where TKey : notnull
    {
        var select = new HL.Select<TKey>(items, selection) { Disabled = disabled };
        var value = Div().FlexCol().Children(select.ValueText(Div(), placeholder), select.ValueWidth(Div()));
        var trigger = Bezel(value, Glyphs.UpDown, size, bordered);
        return Div().FlexRow().Children(
            select.Trigger(trigger),
            select.Popover(() =>
            {
                var keys = Memo(() => KeysOf(items));
                var rows = VirtualList(() => keys.Value, OptionHeight, row => select.Item(
                    MenuRow(select.ItemText(TitleOf(items, row)), select.ItemIndicator(Div(), () => row.Item, CheckMark), default), row, static key => key));
                select.Layout = rows;
                return MenuSurface(rows.Node, trigger).MinW(() => MathF.Max(120, MathF.Max(trigger.BoundsIn().Width, select.WidestText + AroundTitle)));
            }, new PositionerOptions { SideOffset = 4 })).StandsFor(trigger);
    }

    /// <summary>
    /// Builds a combo box: a text field bound to a signal, with a button that opens a list of suggestions under it, as
    /// AppKit draws one.
    /// </summary>
    /// <remarks>
    /// Its value is the text, whatever is typed; choosing a suggestion with the pointer, or the arrows and Return, writes
    /// its title into the field. The button, Up and Down open the list, and typing opens it too.
    /// </remarks>
    /// <typeparam name="TKey">The type of the suggestions' keys.</typeparam>
    /// <param name="items">The suggestions, with their titles.</param>
    /// <param name="text">The signal that holds the field's text.</param>
    /// <param name="placeholder">The text shown while the field is empty, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="completes">Whether typing completes the text with the first suggestion that starts with it, the part that was added selected, as AppKit's <c>completes</c> does.</param>
    /// <param name="size">The combo box's size.</param>
    /// <param name="disabled">A function that says whether the combo box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The node holding the combo box and its list, 200 points wide unless the app sizes it.</returns>
    public static Node ComboBox<TKey>(IKeyedCollection<TKey> items, Signal<string> text, string? placeholder = null, bool completes = false,
        MacControlSize size = MacControlSize.Regular, Func<bool>? disabled = null)
        where TKey : notnull
    {
        var m = Metrics.Of(size);
        var combo = new HL.Autocomplete<TKey>(items, text)
        {
            Mode = completes ? HL.AutocompleteMode.Inline : HL.AutocompleteMode.None,
            Disabled = disabled,
        };
        var field = UI.TextField(placeholder: placeholder).Bg(Rgba.Transparent).Border(0).Px(0).Py(0).Flex1().H(m.Height - 2);
        if (placeholder is not null)
        {
            field.Label(placeholder);
        }

        var group = Div().FlexRow().ItemsCenter().Gap(4).WFull().H(m.Height).Ps(size == MacControlSize.Mini ? 4 : 7).Pe(3)
            .Rounded(size == MacControlSize.Large ? 7 : m.Radius).FixedTextSize().TextSize(m.FontSize)
            .Bg(MacColors.FieldBackground).Border(1).BorderColor(MacColors.FieldBorder)
            .When(NodeStates.FocusWithin, static s => s.Outline(3, 0, static t => t.Focus))
            .When(NodeStates.Disabled, static s => s.TextColor(MacColors.TertiaryLabel));
        group.Children(
            combo.Input(field),
            combo.Trigger(Div().FlexRow().ItemsCenter().JustifyCenter().W(m.Height - 4).H(m.Height - 6).Rounded(m.Radius - 1)
                .Bg(MacColors.SecondaryFill).Active(static s => s.Bg(MacColors.Pressed))
                .Child(Svg(Glyphs.Down).Size(m.FontSize + 1).AccessibilityHidden()))).StandsFor(field);
        return Div().FlexCol().W(200).Children(
            combo.InputGroup(group),
            combo.Popover(() =>
            {
                var rows = VirtualList(() => combo.Filtered.Keys, OptionHeight, row => combo.Item(
                    MenuRow(TitleOf(items, row), default, default, lead: 2), row, static key => key));
                combo.Layout = rows;
                return MenuSurface(rows.Node, default).W(() => group.BoundsIn().Width);
            }, new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 })).StandsFor(group);
    }

    static Node TitleOf<TKey>(IKeyedCollection<TKey> items, VirtualRow<TKey> row)
        where TKey : notnull =>
        Text(() =>
        {
            int i = items.IndexOf(row.Item);
            return i < 0 ? "" : items.TextAt(i) ?? "";
        });

    static TKey[] KeysOf<TKey>(IKeyedCollection<TKey> items)
        where TKey : notnull
    {
        var keys = new TKey[items.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = items.KeyAt(i);
        }

        return keys;
    }
}
