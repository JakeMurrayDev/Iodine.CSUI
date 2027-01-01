using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Skins.iOS;

public static partial class Ios
{
    /// <summary>Builds a text field bound both ways to a signal, as a <c>UITextField</c> draws one.</summary>
    /// <remarks>
    /// As in UIKit, only the caret shows that the field has focus. The placeholder is darker than UIKit's, as in its search bar. Say what it holds with
    /// <see cref="UI.Traits(Node, TextTraits)"/>, which picks the keyboard.
    /// </remarks>
    /// <param name="value">The signal that holds the field's text.</param>
    /// <param name="placeholder">The text shown while the field is empty, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="border">Whether the field has its rounded border; one in a row of a form has none.</param>
    /// <param name="disabled">A function that says whether the field is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The field's node. It fills a column as any box does, and is 240 points wide where nothing sizes it.</returns>
    public static Node TextField(Signal<string> value, string? placeholder = null, bool border = true, Func<bool>? disabled = null) =>
        Field(Named(UI.TextField(value, placeholder), placeholder), border, disabled);

    /// <summary>Builds a field for a password, whose text shows as dots.</summary>
    /// <param name="value">The signal that holds the field's text.</param>
    /// <param name="placeholder">The text shown while the field is empty, which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="border">Whether the field has its rounded border; one in a row of a form has none.</param>
    /// <param name="disabled">A function that says whether the field is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The field's node. It fills a column as any box does, and is 240 points wide where nothing sizes it.</returns>
    public static Node SecureField(Signal<string> value, string? placeholder = null, bool border = true, Func<bool>? disabled = null) =>
        Field(Named(UI.SecureField(value, placeholder), placeholder), border, disabled);

    /// <summary>Builds a text area of several lines bound both ways to a signal, as a <c>UITextView</c> draws one: text on the screen's background, with no border.</summary>
    /// <param name="value">The signal that holds the area's text.</param>
    /// <param name="placeholder">The text shown while the area is empty, which UIKit's has none of, and which also names it to assistive technology; <see langword="null"/> for none.</param>
    /// <param name="rows">How many lines high the area is.</param>
    /// <param name="disabled">A function that says whether the area is disabled, read as a signal; <see langword="null"/> for never.</param>
    /// <returns>The area's node. It fills a column as any box does, and is 320 points wide where nothing sizes it.</returns>
    public static Node TextArea(Signal<string> value, string? placeholder = null, int rows = 4, Func<bool>? disabled = null)
    {
        var area = Bare(Font(Named(UI.TextArea(value, placeholder, rows), placeholder), IosTextStyle.Body)).Bg(static t => t.Background).Px(5).Py(8)
            .H(() => rows * TextSizes.Leading(IosTextStyle.Body, Preferences.TextScale) + 16);
        return disabled is null ? area : area.Disabled(disabled, static s => s.TextColor(IosColors.TertiaryLabel));
    }

    /// <summary>Builds a search field bound both ways to a signal, on glass, with its magnifying glass and a button that clears it.</summary>
    /// <remarks>Escape on a hardware keyboard clears the text. The button that clears it shows while there is some.</remarks>
    /// <param name="value">The signal that holds the search text.</param>
    /// <param name="placeholder">The text shown while the field is empty, which also names it to assistive technology.</param>
    /// <param name="size">
    /// <see cref="IosControlSize.Large"/> for a <c>UISearchBar</c>'s field, 44 points high, and any other for a
    /// <c>UISearchTextField</c>, 34 points high.
    /// </param>
    /// <returns>The node holding the field. It fills a column as any box does.</returns>
    public static Node SearchField(Signal<string> value, string placeholder = "Search", IosControlSize size = IosControlSize.Large)
    {
        bool large = size == IosControlSize.Large;
        float least = large ? 44 : 34;
        var field = Bare(UI.TextField(value, placeholder)).Role(Role.SearchBox).Label(placeholder).Traits(returnKey: ReturnKey.Search)
            .Px(0).Py(0).Flex1().MinW(0).Bg(Rgba.Transparent);
        field.OnKeyDown(e =>
        {
            if (e.Key != Key.Escape || e.Modifiers != Modifiers.None || value.Peek().Length == 0)
            {
                return false;
            }

            value.Value = "";
            return true;
        });
        if (large)
        {
            field.Medium();
        }

        return Capsule(Font(Div().FlexRow().ItemsCenter().Ps(12).Pe(large ? 15.6f : 8).Glass(), IosTextStyle.Body))
            .MinH(() => Math.Max(least, TextSizes.Height(IosTextStyle.Body, Preferences.TextScale) + 10))
            .Children(Glyph(Glyphs.Search, IosTextStyle.Body, 1.18f).Me(7.5f), field, ClearButton(value, field, static t => t.Text)).StandsFor(field);
    }

    /// <summary>The border and fill of UIKit's rounded field. The width and colors were read from its layer.</summary>
    static Node Field(Node field, bool border, Func<bool>? disabled)
    {
        Bare(Font(field, IosTextStyle.Body)).Py(0).Px(border ? 7 : 0);
        if (border)
        {
            Corners(field, 5).Border(1 / 3f).BorderColor(FieldBorder).Focused(static s => s.BorderColor(FieldBorder))
                .Bg(static t => IosColors.SystemBackground(t))
                .MinH(static () => Math.Max(34, TextSizes.Height(IosTextStyle.Body, Preferences.TextScale) + 10));
        }
        else
        {
            field.Bg(Rgba.Transparent).MinH(static () => TextSizes.Height(IosTextStyle.Body, Preferences.TextScale) + 1.667f).HitOutset(0, 11);
        }

        return disabled is null ? field : field.Disabled(disabled, border ? static s => s.Bg(DisabledField).BorderColor(DisabledFieldBorder) : null);
    }

    /// <summary>A phone's fields seldom have a label beside them, so what one shows while it is empty is its name.</summary>
    static Node Named(Node field, string? placeholder) => placeholder is null ? field : field.Label(placeholder);

    static Node Bare(Node field) => field.Border(0).Rounded(0).Outline(0, 0, Rgba.Transparent);

    static Rgba FieldBorder(Theme theme) => IosColors.Strong ? theme.BorderStrong : (theme.IsDark ? Rgba.White : Rgba.Black).WithAlpha(0.2f);

    static Rgba DisabledFieldBorder(Theme theme) => (theme.IsDark ? Rgba.White : Rgba.Black).WithAlpha(0.17f);

    static Rgba DisabledField(Theme theme) => IosColors.Theirs ? theme.Surface : Themed.Between(theme.Background, theme.IsDark ? Rgba.White : Rgba.Black, 0.02f);

    /// <summary>The filled circle with a cross that empties a field: it shows while there is text, and leaves the focus in the field.</summary>
    static Node ClearButton(Signal<string> value, Node field, Func<Theme, Rgba> color) =>
        Div().FlexNone().Size(17.5f).RoundedFull().FlexRow().ItemsCenter().JustifyCenter().HitOutset(12, 12).Bg(color).TextColor(static t => t.Background)
            .Role(Role.Button).Label("Clear text").Hidden(() => value.Value.Length == 0)
            .OnClick(_ =>
            {
                value.Value = "";
                field.Focus();
            })
            .Focusable(false).KeepsFocus()
            .Active(static s => s.Opacity(0.5f))
            .Child(Svg(Glyphs.Cross).Size(17.5f).AccessibilityHidden());
}
