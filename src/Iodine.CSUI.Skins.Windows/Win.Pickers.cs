using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Windows;

public static partial class Win
{
    /// <summary>WinUI's <c>MaxDropDownHeight</c> for a combo box, and its <c>AutoSuggestListMaxHeight</c>.</summary>
    const float ListHeight = 504, SuggestionsHeight = 374;

    /// <summary>About the height of an option and the space around it: just so at the usual text size.</summary>
    static float OptionHeight => MathF.Max(36, 16 + MathF.Ceiling(Preferences.TextSizeOf(14) * 1.3f));

    /// <summary>The space around an option's title, from edge to edge of the list.</summary>
    const float AroundTitle = 34;

    /// <summary>Builds a combo box: a box showing the item chosen from a list it opens over itself, as WinUI draws one.</summary>
    /// <remarks>
    /// <para>The list opens over the box with the chosen item over the box's own text and a line in the accent color beside
    /// it; where there is no room it opens below. The arrow keys, typing, Enter and Space work as in a menu, and typing on
    /// the closed box chooses by title.</para>
    /// <para>The box is as wide as its widest item, so it keeps its width as the choice changes.</para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="items">The items, with their titles and which are disabled.</param>
    /// <param name="selection">The chosen item's key.</param>
    /// <param name="placeholder">The text shown while nothing is chosen; <see langword="null"/> for none.</param>
    /// <param name="header">The title over the box, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the box, its header and its list, to place where the box goes.</returns>
    public static Node ComboBox<TKey>(IKeyedCollection<TKey> items, SelectionModel<TKey> selection, string? placeholder = null, string? header = null,
        Func<bool>? disabled = null)
        where TKey : notnull
    {
        var select = new HL.Select<TKey>(items, selection) { Disabled = disabled, MaxHeight = ListHeight };
        var titles = select.ValueWidth(Div());
        var value = Div().FlexCol().FlexGrow().Children(select.ValueText(Div(), placeholder), titles);
        var trigger = Filled(Div().FlexRow().ItemsCenter().Gap(8).MinH(32).MinW(64).Ps(11).Pe(12).Pt(5).Pb(6).Rounded(4), WinButtonStyle.Standard)
            .Children(value, Glyph(Glyphs.Down).TextColor(static t => t.TextMuted));
        var box = Div().FlexCol().Children(
            select.Trigger(trigger),
            select.Popover(() =>
            {
                var keys = Memo(() => KeysOf(items));
                var rows = VirtualList(() => keys.Value, OptionHeight, row => select.Item(
                    Option(select.ItemText(TitleOf(items, row)), select.ItemIndicator(Div(), () => row.Item, Pill)), row, static key => key));
                select.Layout = rows;
                return PopupSurface(rows.Node).Py(2).MinW(() => MathF.Max(trigger.BoundsIn().Width + 10, titles.ScrollState().Content.Width + AroundTitle));
            }, new PositionerOptions { SideOffset = 4 }));
        return header is null ? box : Div().FlexCol().Gap(8).Children(select.Label(Text(header)), box);
    }

    /// <summary>Builds a combo box whose text can be typed: a box bound to a signal, with a button that opens a list of suggestions under it, as WinUI draws an editable one.</summary>
    /// <remarks>
    /// <para>Its value is the text, whatever is typed; choosing an item with the pointer, or the arrows and Enter, writes its
    /// title into the box. The button, Up and Down open the list, and typing opens it too.</para>
    /// <para>As it <paramref name="completes"/>, what is typed at the end of the text becomes the title of the first item that starts
    /// with it, in the title's own spelling, with the part that was added selected: typing on replaces it, and Backspace takes it off.</para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="items">The items, with their titles.</param>
    /// <param name="text">The signal that holds the box's text.</param>
    /// <param name="placeholder">The text shown while the box is empty, which also names it to assistive technology where it has no header; <see langword="null"/> for none.</param>
    /// <param name="header">The title over the box, which also names it; <see langword="null"/> for none.</param>
    /// <param name="completes">Whether typing completes the text, as WinUI's does.</param>
    /// <param name="disabled">A function that says whether the box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The node holding the box and its list, 200 pixels wide unless the app sizes it.</returns>
    public static Node EditableComboBox<TKey>(IKeyedCollection<TKey> items, Signal<string> text, string? placeholder = null, string? header = null, bool completes = true,
        Func<bool>? disabled = null)
        where TKey : notnull
    {
        var combo = new HL.Autocomplete<TKey>(items, text)
        {
            Mode = completes ? HL.AutocompleteMode.Inline : HL.AutocompleteMode.None,
            Disabled = disabled,
            MaxHeight = ListHeight,
        };
        return Suggesting(combo, items, Frame(), combo.Trigger(Inside(Glyphs.Down, 28)), placeholder, header).W(200);
    }

    /// <summary>Builds a text box that suggests what to put in it as the person types, with a magnifying glass, as WinUI draws an auto-suggest box.</summary>
    /// <remarks>
    /// Its value is the text, whatever is typed. The suggestions that hold the text show under the box; choosing one with
    /// the pointer, or the arrows and Enter, writes its title into the box.
    /// </remarks>
    /// <typeparam name="TKey">The type of the suggestions' keys.</typeparam>
    /// <param name="items">The suggestions, with their titles.</param>
    /// <param name="text">The signal that holds the box's text.</param>
    /// <param name="placeholder">The text shown while the box is empty, which also names it to assistive technology where it has no header.</param>
    /// <param name="header">The title over the box, which also names it; <see langword="null"/> for none.</param>
    /// <param name="disabled">A function that says whether the box is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The node holding the box and its suggestions, 240 pixels wide unless the app sizes it.</returns>
    public static Node AutoSuggestBox<TKey>(IKeyedCollection<TKey> items, Signal<string> text, string placeholder = "Search", string? header = null,
        Func<bool>? disabled = null)
        where TKey : notnull
    {
        var combo = new HL.Autocomplete<TKey>(items, text) { Mode = HL.AutocompleteMode.List, Disabled = disabled, MaxHeight = SuggestionsHeight };
        return Suggesting(combo, items, Frame(), SearchMark(), placeholder, header).W(240);
    }

    static Node Suggesting<TKey>(HL.Autocomplete<TKey> combo, IKeyedCollection<TKey> items, Node frame, Node end, string? placeholder, string? header)
        where TKey : notnull
    {
        var field = Look(Bare(UI.TextField(placeholder: placeholder)), placeholder, header);
        frame.Children(combo.Input(field), end);
        var box = Div().FlexCol().Children(
            combo.InputGroup(frame),
            combo.Popover(() =>
            {
                var rows = VirtualList(() => combo.Filtered.Keys, OptionHeight, row => combo.Item(
                    Option(TitleOf(items, row), default), row, static key => key));
                combo.Layout = rows;
                return PopupSurface(rows.Node).Py(2).PartHidden(() => combo.Matches == 0).W(() => frame.BoundsIn().Width);
            }, new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 }));
        return header is null ? box : Div().FlexCol().Gap(8).Children(combo.Label(Text(header)), box);
    }

    static Node Option(Node title, Node mark)
    {
        var row = Lit(Div().FlexRow().ItemsCenter().MinH(32).Mx(5).My(2).Px(11).Pt(5).Pb(7).Rounded(3).HitOutset(5, 2))
            .When(NodeStates.Selected, static s => s.Bg(WinColors.Selected).TextColor(WinColors.SelectedText));
        if (mark.IsAlive)
        {
            row.Child(mark.Absolute().Start(0).Top(0).Bottom(0).FlexRow().ItemsCenter());
        }

        return row.Child(title.FlexGrow().NoWrap());
    }

    static Node TitleOf<TKey>(IKeyedCollection<TKey> items, VirtualRow<TKey> row)
        where TKey : notnull =>
        Text(() =>
        {
            int i = items.IndexOf(row.Item);
            return i < 0 ? "" : items.TextAt(i) ?? "";
        });

    static Node Pill() => Div().W(3).H(16).Rounded(1.5f).Bg(static t => t.Accent);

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
