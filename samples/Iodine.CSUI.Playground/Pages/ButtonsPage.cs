using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class ButtonsPage
{
    enum Align { Left, Center, Right, Justify }

    public static Node Build(PlaygroundApp app) => Kit.Page("Buttons and toggles",
        "Button, Toggle, Toggle Group and Toolbar: behaviour with no look, given one here. Enter presses on key down " +
        "and Space on key up, as native buttons do; groups are one Tab stop that the arrow keys move through.",
        Buttons(app), Toggles(), Groups(), Toolbars(app));

    static Node Buttons(PlaygroundApp app)
    {
        var busy = Signal(false);
        var focusable = Signal(true);
        var presses = Signal(0);
        Node Make(bool keepFocus) => new Button { Disabled = () => busy.Value, FocusableWhenDisabled = keepFocus }
            .Root(Kit.ButtonBox(Div()).OnClick(_ =>
            {
                presses.Value++;
                busy.Value = true;
                After(TimeSpan.FromSeconds(1.5), () => busy.Value = false);
            })
            .Disabled(() => busy.Value, static s => s.TextColor(static t => t.TextDisabled).Bg(static t => t.Background))
            .Child(Text(() => busy.Value ? "Saving…" : "Save")));

        return Kit.Section("Button",
            "Press Save: it is busy for 1.5 s. A button that is focusable while disabled keeps focus and its place in " +
            "the Tab order while busy, so a keyboard user isn't thrown elsewhere; it takes no press meanwhile.",
            Kit.Split(
                Kit.Rebuild(() => focusable.Value, keep => Kit.Row(Make(keep), Text(t => t.Append($"pressed {presses.Value}×")).TextSm())),
                Kit.Column(Kit.Switch("Focusable while disabled", focusable))));
    }

    static Node ToggleLook(Node node) => node.MinW(36).MinH(36).Flex().ItemsCenter().JustifyCenter().Rounded(6).Cursor(CursorStyle.Pointer)
        .Border(1).BorderColor(static t => t.Border).Bg(static t => t.SurfaceRaised)
        .Hover(static s => s.BorderColor(static t => t.BorderStrong))
        .When(NodeStates.Checked, static s => s.Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent).BorderColor(static t => t.Accent))
        .Transition(StyleProps.Colors, 100);

    static Node Toggles()
    {
        var bold = Signal(false);
        var italic = Signal(true);
        var locked = Signal(false);
        Node Toggle(Signal<bool> value, string label, string glyph, Func<Node, Node> style) =>
            new Toggle(value) { Disabled = () => locked.Value }
                .Root(ToggleLook(Div()).Label(label).Child(style(Text(glyph))));
        return Kit.Section("Toggle",
            "A button that is pressed or not, read by a screen reader as pressed. Its value is a signal you can set " +
            "from anywhere: the switches below share them.",
            Kit.Split(
                Div().FlexCol().Gap(12).Children(
                    Kit.Row(Toggle(bold, "Bold", "B", static n => n.Bold()), Toggle(italic, "Italic", "I", static n => n.Italic())),
                    Text("The quick brown fox").TextXl()
                        .Bind(() => bold.Value, static (n, b) => n.StyleRef.FontWeight = b ? FontWeight.Bold : FontWeight.Normal)
                        .Bind(() => italic.Value, static (n, i) => n.StyleRef.Italic = i)),
                Kit.Column(Kit.Switch("Bold", bold), Kit.Switch("Italic", italic), Kit.Switch("Disabled", locked))));
    }

    static Node Groups()
    {
        var multiple = Signal(false);
        var keepOne = Signal(true);
        var vertical = Signal(false);
        var single = Signal(ImmutableArray.Create(Align.Left));

        Node Group(bool many, bool one, bool down)
        {
            var group = new ToggleGroup<Align>(single)
            {
                Multiple = many,
                Orientation = down ? Orientation.Vertical : Orientation.Horizontal,
                OnChange = (value, ref details) => { if (one && value.IsEmpty) { details.Cancel(); } },
            };
            Node Item(Align a, string glyph) => group.Toggle(a).Root(ToggleLook(Div()).Label(a.ToString()).Child(Text(glyph)));
            var row = Div().Gap(2);
            row = down ? row.FlexCol() : row.Flex();
            return group.Root(row.Children(Item(Align.Left, "⇤"), Item(Align.Center, "↔"), Item(Align.Right, "⇥"), Item(Align.Justify, "☰")));
        }

        return Kit.Section("Toggle Group",
            "One Tab stop: Tab into it and use the arrow keys. One value at a time, or several. Refusing a change in " +
            "OnChange keeps one pressed.",
            Kit.Split(
                Div().FlexCol().Gap(12).Children(
                    Kit.Rebuild(() => (multiple.Value, keepOne.Value, vertical.Value), k => Group(k.Item1, k.Item2, k.Item3)),
                    Text(() => "Value: [" + string.Join(", ", single.Value) + "]").TextSm().FontMono()),
                Kit.Column(Kit.Switch("Several at once", multiple), Kit.Switch("Keep one pressed", keepOne), Kit.Switch("Vertical", vertical))));
    }

    static Node Toolbars(PlaygroundApp app)
    {
        var zoom = Signal("100%");
        var formats = Signal(ImmutableArray<string>.Empty);
        var bar = new Toolbar();
        var format = new ToggleGroup<string>(formats) { Toolbar = bar, Multiple = true };
        Node Tool(string label) => bar.Button(Kit.ButtonBox(Div()).Child(Text(label)).OnClick(_ =>
            app.Toasts.Add(new ToastOptions { Title = label, Description = "Pressed in the toolbar." })));
        return Kit.Section("Toolbar",
            "Buttons, a toggle group, a link and a field under one Tab stop. The arrow keys pass from the field only " +
            "at the end of its text the arrow points past, so they still move the caret inside it.",
            bar.Root(Div().Flex().ItemsCenter().Gap(4).P(6).Rounded(8).Bg(static t => t.Background).Children(
                format.Root(Div().Flex().Gap(2).Children(
                    format.Toggle("bold").Root(ToggleLook(Div()).Label("Bold").Child(Text("B").Bold())),
                    format.Toggle("italic").Root(ToggleLook(Div()).Label("Italic").Child(Text("I").Italic())),
                    format.Toggle("underline").Root(ToggleLook(Div()).Label("Underline").Child(Text("U"))))),
                bar.Separator(Div().W(1).H(24).Mx(4).Bg(static t => t.Border)),
                Tool("Share"), Tool("Export"),
                bar.Separator(Div().W(1).H(24).Mx(4).Bg(static t => t.Border)),
                bar.Link(Div().Px(8).Role(Role.Link).Cursor(CursorStyle.Pointer).TextSm().TextColor(static t => t.Accent)
                    .OnClick(_ => app.Toasts.Add(new ToastOptions { Title = "Help", Description = "A link: Enter follows it, Space doesn't." }))
                    .Child(Text("Help"))),
                bar.Input(Kit.Field(TextField(zoom)).TextW(80).Label("Zoom")))),
            Text(() => "Formats: [" + string.Join(", ", formats.Value) + "]").TextSm().FontMono());
    }
}
