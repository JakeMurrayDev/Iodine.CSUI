using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Charter;

/// <summary>Charter's parts: each is written once, from tokens, and looks right in both treatments.</summary>
static class Recipes
{
    /// <summary>How far in from its border a control's words start: less where they are large, which need the room.</summary>
    static float Inset => Treatments.Tokens.Unit * (Preferences.TextScale > 1.5f ? 1.5f : 2.5f);

    /// <summary>Sets something from the treatment's tokens, now and whenever they change.</summary>
    public static Node Set<T>(this Node node, Func<CharterTokens, T> pick, Action<Node, T> apply) => node.Bind(() => pick(Treatments.Tokens), apply);

    public static Node Stack(float units, params Node[] children) => Div().FlexCol().FlexNone().MinW(0).Set(static t => t.Unit, (n, unit) => n.Gap(unit * units)).Children(children);

    public static Node Soft(this Node text) => text.TextColor(static t => t.TextMuted).Set(static t => t.Small, static (n, size) => n.TextSize(size));

    static Node ControlShape(this Node node) => node.Border().FlexNone()
        .Bind(static () => (Treatments.Tokens.Control, Inset, Treatments.Tokens.Body, Themes.Current.RadiusMd),
            static (n, t) => n.MinH(t.Control).Px(t.Inset).TextSize(t.Body).Rounded(t.RadiusMd))
        .BorderColor(static t => t.BorderStrong)
        .When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger));

    public static Node FieldLook(this Node field) => field.ControlShape().Bg(static t => t.Get<CharterTokens>().Raised);

    /// <summary>What opens a list: it looks like a field, and is pressed like a button.</summary>
    public static Node PickerLook(this Node node) => node.FieldLook().FlexRow().ItemsCenter().Cursor(CursorStyle.Pointer)
        .Set(static t => t.Unit, static (n, unit) => n.Gap(unit * 2));

    public static Node ButtonLook(this Node node) => node.ControlShape().FlexRow().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
        .Bg(static t => t.Surface)
        .Hover(static s => s.Bg(static t => t.Selection))
        .Active(static s => s.BorderColor(static t => t.Accent));

    public static Node MainButtonLook(this Node node) => node.ControlShape().FlexRow().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer).SemiBold()
        .Bg(static t => t.Accent).BorderColor(static t => t.Accent).TextColor(static t => t.TextOnAccent)
        .Hover(static s => s.Bg(static t => t.AccentHover).BorderColor(static t => t.AccentHover))
        .Active(static s => s.Bg(static t => t.AccentPressed).BorderColor(static t => t.AccentPressed));

    public static Node PopupLook(this Node node) => node.FlexCol().Border().ShadowLg()
        .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.BorderStrong)
        .Bind(static () => (Treatments.Tokens.Unit, Themes.Current.RadiusLg), static (n, t) => n.P(t.Unit).Gap(t.Unit).Rounded(t.RadiusLg));

    /// <summary>A line of a list: lit while it is the one the keys are on.</summary>
    public static Node LineLook(this Node node) => node.FlexRow().ItemsCenter().FlexNone()
        .When(NodeStates.Highlighted, static s => s.Bg(static t => t.Selection))
        .Bind(static () => (Treatments.Tokens.Control, Treatments.Tokens.Unit, Themes.Current.RadiusSm),
            static (n, t) => n.MinH(t.Control - 4).Px(t.Unit * 2).Gap(t.Unit * 2).Rounded(t.RadiusSm));

    /// <summary>A field: its name, a hint, what is wrong with it, and what is filled in, with a bar beside it while something is wrong.</summary>
    public static Node Line(FormField field, string label, Node control, string? hint = null) => Div().FlexCol().FlexNone().MinW(0).BorderS(3)
        .BorderColor(t => field.IsInvalid ? t.Danger : Rgba.Transparent)
        .Set(static t => t.Unit, static (n, unit) => n.Gap(unit).Ps(unit * 2.5f))
        .Children([
            field.Label(Text(label).SemiBold()),
            .. hint is null ? [] : new[] { field.Description(Text(hint).Soft()) },
            field.ErrorText(Wrong()),
            control]);

    /// <summary>A field that is one box to check: the words beside the box are its name.</summary>
    public static Node Line(FormField field, Checkbox box, string label, Func<bool> value) => Div().FlexCol().FlexNone().MinW(0).BorderS(3)
        .BorderColor(t => field.IsInvalid ? t.Danger : Rgba.Transparent)
        .Set(static t => t.Unit, static (n, unit) => n.Gap(unit).Ps(unit * 2.5f))
        .Children(field.ErrorText(Wrong()), Check(box, label, field, value));

    /// <summary>A line of the list of what is left to put right.</summary>
    public static Node Problem(string what) => Text(what).FlexNone().TextColor(static t => t.Danger);

    /// <summary>What is wrong, marked with more than a colour: in red light every colour is red.</summary>
    static Node Wrong() => Div().GridCols(GridTrack.Auto, GridTrack.Fr()).ItemsCenter().SemiBold().TextColor(static t => t.Danger)
        .Set(static t => (t.Unit, t.Small), static (n, t) => n.Gap(t.Unit * 1.5f).TextSize(t.Small))
        .Child(Mark("!"));

    /// <summary>A small round mark, such as how much a section has left to put right.</summary>
    public static Node Mark(string sign) => Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().RoundedFull().AccessibilityHidden()
        .Bg(static t => t.Danger)
        .Set(static t => t.Small, static (n, size) => n.Size(size * 1.35f))
        .Child(Text(sign).FixedTextSize().Bold().TextColor(static t => t.TextOnAccent).Set(static t => t.Small, static (n, size) => n.TextSize(size * 0.85f)));

    /// <summary>A box to check, with its words beside it. Pressing either flips it.</summary>
    public static Node Check(Checkbox box, string label, FormField? field = null, Func<bool>? value = null)
    {
        var root = box.Root(Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().Border().Cursor(CursorStyle.Pointer)
            .BorderColor(static t => t.BorderStrong)
            .Bg(static t => t.Get<CharterTokens>().Raised)
            .When(NodeStates.Invalid, static s => s.BorderColor(static t => t.Danger))
            .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).BorderColor(static t => t.Accent))
            .Bind(static () => (Treatments.Tokens.Body, Themes.Current.RadiusSm), static (n, t) => n.Size(t.Body * 1.4f).Rounded(t.RadiusSm)));
        return Div().FlexRow().ItemsCenter().FlexNone().MinW(0)
            .Set(static t => (t.Control, t.Unit), static (n, t) => n.MinH(t.Control - 4).Gap(t.Unit * 2))
            .Children(
                box.Indicator(
                    field is null ? root : field.Control(root, value!),
                    static () => Text("✓").FixedTextSize().Bold().TextColor(static t => t.TextOnAccent).Set(static t => t.Small, static (n, size) => n.TextSize(size)).AccessibilityHidden()),
                box.Label(field is null ? Text(label).Flex1() : field.Label(Text(label).Flex1())));
    }

    /// <summary>One of a few choices, with what it means under it.</summary>
    public static Node Choice<T>(RadioGroup<T> group, T value, string name, string meaning) where T : notnull
    {
        var radio = group.Radio(value);
        return radio.Root(Div().FlexRow().ItemsCenter().Flex1().MinW(static () => 150 * MathF.Min(Preferences.TextScale, 1.6f)).Border().Cursor(CursorStyle.Pointer).Label(name)
            .BorderColor(static t => t.BorderStrong).Bg(static t => t.Get<CharterTokens>().Raised)
            .When(NodeStates.Checked, static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Selection))
            .Bind(static () => (Inset, Themes.Current.RadiusMd), static (n, t) => n.P(t.Inset).Gap(t.Inset).Rounded(t.RadiusMd))
            .Children(
                radio.Indicator(
                    Div().FlexRow().ItemsCenter().JustifyCenter().FlexNone().RoundedFull().Border().BorderColor(static t => t.BorderStrong)
                        .Set(static t => t.Body, static (n, size) => n.Size(size * 1.2f)),
                    static () => Div().RoundedFull().Bg(static t => t.Accent).Set(static t => t.Body, static (n, size) => n.Size(size * 0.6f))),
                Div().FlexCol().Flex1().MinW(0).Children(Text(name).SemiBold(), Text(meaning).Soft())));
    }

    /// <summary>What shows the line picked from a list, and opens it.</summary>
    public static Node Pick(this Select<string> list, string placeholder) => list.Trigger(Div().PickerLook().MaxW(320)
        .Children(list.ValueText(Div().Flex1().MinW(0), placeholder).TextColor(t => list.Selection.IsEmpty ? t.TextMuted : t.Text), list.Icon(Text("▾").FixedTextSize().AccessibilityHidden())));

    /// <summary>The lines of such a list, no taller than the room there is.</summary>
    public static Node Lines(this Select<string> list, IReadOnlyList<string> lines, Func<string, string>? aside = null) => list.Popover(
        () => Div().W(280).PopupLook().Child(list.List(Div().FlexCol().OverflowYScroll()).MaxH(() => Room(list.Placement)).Children(
            [.. lines.Select(line => list.Item(Div().LineLook().Children(
                [list.ItemText(Text(line).Flex1()), .. aside is null ? [] : new[] { Text(aside(line)).Soft() }]), line))])),
        new PositionerOptions { Align = Alignment.Start, SideOffset = 4 });

    /// <summary>How tall a popup's list may be: as tall as a few lines, or as what is left beside what opened it.</summary>
    public static Length Room(AnchorPlacement placement) =>
        Length.Px(placement.Available.Height is var room && room > 0 ? Math.Clamp(room - Treatments.Tokens.Unit * 4, 80, 320) : 320);
}
