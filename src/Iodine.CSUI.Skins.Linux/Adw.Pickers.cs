using Iodine.CSUI;
using static Iodine.CSUI.UI;
using HL = Iodine.Headless.CSUI;

namespace Iodine.CSUI.Skins.Linux;

public static partial class Adw
{
    /// <summary>The greatest height of a list, which GTK gives the one of its <c>GtkDropDown</c>.</summary>
    const float ListHeight = 400;

    /// <summary>About the height of an option: just so at the usual text size.</summary>
    static float OptionHeight => 18 + MathF.Floor(Preferences.TextSizeOf(TextSize) * 1.3f);

    /// <summary>The space around an option's title, its check mark's included, from edge to edge of the list.</summary>
    const float AroundTitle = 58;

    /// <summary>Builds a drop-down: a button showing the item chosen from a list it opens under itself, as libadwaita draws one.</summary>
    /// <remarks>
    /// <para>The chosen item has a check mark in the list. The arrow keys, typing, Enter and Space work as in a menu, and
    /// typing on the closed button chooses by title.</para>
    /// <para>The button is as wide as its widest item, so it keeps its width as the choice changes.</para>
    /// </remarks>
    /// <typeparam name="TKey">The type of the items' keys.</typeparam>
    /// <param name="items">The items, with their titles and which are disabled.</param>
    /// <param name="selection">The chosen item's key.</param>
    /// <param name="placeholder">The text shown while nothing is chosen; <see langword="null"/> for none.</param>
    /// <param name="label">What the drop-down is called, for assistive technology; <see langword="null"/> for nothing.</param>
    /// <param name="disabled">A function that says whether the drop-down is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>A node holding the button and its list, to place where the button goes.</returns>
    public static Node DropDown<TKey>(IKeyedCollection<TKey> items, SelectionModel<TKey> selection, string? placeholder = null, string? label = null,
        Func<bool>? disabled = null)
        where TKey : notnull
    {
        var select = new HL.Select<TKey>(items, selection) { Disabled = disabled, AlignItemWithTrigger = false, MaxHeight = ListHeight };
        var value = Div().FlexCol().FlexGrow().MinW(0).Children(select.ValueText(Div(), placeholder), select.ValueWidth(Div()));
        var trigger = Named(Filled(Box().Gap(6).Px(9).Children(value, Glyph(Glyphs.Down)), AdwButtonStyle.Standard)
            .When(NodeStates.Open, static s => s.Bg(AdwColors.Share30)), label);
        return Div().FlexCol().ItemsStart().MaxW(Length.Fraction(1)).Children(
            select.Trigger(trigger.MaxW(Length.Fraction(1))),
            select.Popover(() =>
            {
                var keys = Memo(() => KeysOf(items));
                var rows = VirtualList(() => keys.Value, OptionHeight, row => select.Item(
                    Option(select.ItemText(TitleOf(items, row))).Child(
                        select.ItemIndicator(Div().Size(16).FlexNone(), () => row.Item, static () => Glyph(Glyphs.Check))), row, static key => key));
                select.Layout = rows;
                return PopupSurface(rows.Node).Py(6).MinW(() => MathF.Max(trigger.BoundsIn().Width, select.WidestText + AroundTitle));
            }, new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 })).StandsFor(trigger);
    }

    /// <summary>Builds an entry that suggests what to put in it as the person types, in a list under it, drawn as libadwaita draws its entries and lists.</summary>
    /// <remarks>
    /// Its value is the text, whatever is typed. Choosing an item with the pointer, or the arrows and Enter, writes its
    /// title into the entry.
    /// </remarks>
    /// <typeparam name="TKey">The type of the suggestions' keys.</typeparam>
    /// <param name="items">The suggestions, with their titles.</param>
    /// <param name="text">The signal that holds the entry's text.</param>
    /// <param name="placeholder">The text shown while the entry is empty, which also names it to assistive technology where it has no label; <see langword="null"/> for none.</param>
    /// <param name="label">What the entry is called, for assistive technology; <see langword="null"/> for its placeholder.</param>
    /// <param name="arrow">Whether the entry has a button at its end that opens the whole list, which then isn't narrowed by what is typed.</param>
    /// <param name="disabled">A function that says whether the entry is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The node holding the entry and its suggestions, 240 pixels wide unless the app sizes it.</returns>
    public static Node SuggestionEntry<TKey>(IKeyedCollection<TKey> items, Signal<string> text, string? placeholder = null, string? label = null,
        bool arrow = false, Func<bool>? disabled = null)
        where TKey : notnull
    {
        var combo = new HL.Autocomplete<TKey>(items, text)
        {
            Mode = arrow ? HL.AutocompleteMode.None : HL.AutocompleteMode.List,
            Disabled = disabled,
            MaxHeight = ListHeight,
        };
        var field = combo.Input(Named(Bare(UI.TextField(placeholder: placeholder)), label ?? placeholder));
        var frame = Dims(Frame().Ps(9).Child(field)).StandsFor(field);
        if (arrow)
        {
            frame.Child(combo.Trigger(Div().W(33).SelfStretch().FlexNone().Rounded(9).FlexRow().ItemsCenter().JustifyCenter()
                .Hover(static s => s.Bg(AdwColors.Share7))
                .Active(static s => s.Bg(AdwColors.Share16))
                .Child(Glyph(Glyphs.Down))));
        }

        return Div().W(240).FlexCol().Children(
            combo.InputGroup(frame),
            combo.Popover(() =>
            {
                var rows = VirtualList(() => combo.Filtered.Keys, OptionHeight, row => combo.Item(
                    Option(TitleOf(items, row)), row, static key => key));
                combo.Layout = rows;
                return PopupSurface(rows.Node).Py(6).PartHidden(() => combo.Matches == 0).W(() => frame.BoundsIn().Width);
            }, new PositionerOptions { Side = Side.Bottom, Align = Alignment.Start, SideOffset = 4 })).StandsFor(frame);
    }

    static Node Option(Node title) =>
        Highlights(Div().FlexRow().ItemsCenter().Gap(6).Mx(6).Px(12).Py(9).Rounded(9).HitOutset(6, 0)).Child(title.FlexGrow().NoWrap());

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
