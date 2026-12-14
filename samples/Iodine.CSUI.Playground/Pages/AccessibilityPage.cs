using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class AccessibilityPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Accessibility",
        "The window keeps a tree a screen reader reads, made mostly from what nodes already are: a text field is a " +
        "textbox, a node with a click handler a button named by its text. It reaches the screen reader through AccessKit: " +
        (OperatingSystem.IsMacOS() ? "turn VoiceOver on with ⌘F5" : OperatingSystem.IsWindows() ? "turn Narrator on with Ctrl+Win+Enter, or run NVDA," : "turn Orca on") +
        " to hear this page.",
        Said(app), Tree(app));

    static Node Said(PlaygroundApp app)
    {
        var remember = Signal(true);
        var volume = Signal(4);
        var status = Signal("Nothing saved yet.");
        var message = Signal("Hello from the playground");
        var heard = Signal<IReadOnlyList<string>>([]);
        int saves = 0;
        Node save = default;

        Action<string, LiveRegion> announced = (text, priority) => heard.Value = [$"{priority}: {text}", .. heard.Peek().Take(4)];
        app.Window.Announced += announced;
        OnCleanup(() => app.Window.Announced -= announced);

        save = Kit.Primary("Save", () => status.Value = $"Saved {++saves} time{(saves == 1 ? "" : "s")}.");

        var slider = Div().W(200).H(20).Focusable().Rounded(10).Role(Role.Slider).Label("Volume").Cursor(CursorStyle.Pointer)
            .Bg(static t => t.Background).Border(1).BorderColor(static t => t.Border)
            .Range(() => volume.Value, 0, 10)
            .OnAccessAction(AccessAction.Increment, _ => volume.Value = Math.Min(10, volume.Peek() + 1))
            .OnAccessAction(AccessAction.Decrement, _ => volume.Value = Math.Max(0, volume.Peek() - 1))
            .OnKeyDown(k =>
            {
                if (k.Key == Key.Right || k.Key == Key.Up) { volume.Value = Math.Min(10, volume.Peek() + 1); return true; }
                if (k.Key == Key.Left || k.Key == Key.Down) { volume.Value = Math.Max(0, volume.Peek() - 1); return true; }
                return false;
            })
            .Child(Div().H(18).Rounded(9).Bg(static t => t.Accent).Bind(() => volume.Value * 19.8f, static (n, w) => n.StyleRef.Width = w));

        return Kit.Section("What an app says",
            "Roles, names, values and states an app adds where nodes can't say them: a heading, a check box, a slider " +
            "with a range that takes increments, an icon button with a label, decoration hidden, and a status read " +
            "out when it changes.",
            Kit.Split(
                Div().FlexCol().Gap(12).Children(
                    Text("Preferences").TextLg().SemiBold().Heading(2),
                    Div().Flex().ItemsCenter().Gap(10).Role(Role.CheckBox).Label("Remember me").Cursor(CursorStyle.Pointer)
                        .Checked(() => remember.Value)
                        .OnClick(_ => remember.Value = !remember.Peek())
                        .Children(
                            Div().Size(18).Rounded(4).Border(1).Flex().ItemsCenter().JustifyCenter().BorderColor(static t => t.BorderStrong)
                                .Bg(() => remember.Value ? Themes.Current.Accent : Rgba.Transparent)
                                .Child(Text("✓").TextXs().Bold().TextColor(static t => t.TextOnAccent).Hidden(() => !remember.Value)),
                            Text("Remember me").TextSm()),
                    Div().Flex().ItemsCenter().Gap(10).Children(slider, Text(t => t.Append($"Volume {volume.Value}")).TextSm()),
                    Div().Flex().ItemsCenter().Gap(10).Children(
                        Div().Size(30).Rounded(6).Flex().ItemsCenter().JustifyCenter().Label("Close").Cursor(CursorStyle.Pointer)
                            .Hover(static s => s.Bg(static t => t.SurfaceRaised)).OnClick(_ => status.Value = "Close pressed.")
                            .Child(Text("×").TextLg()),
                        Div().Size(10).RoundedFull().Bg(static t => t.Success).AccessibilityHidden(),
                        save),
                    Div().Role(Role.Status).Live().Child(Text(status).TextSm())),
                Kit.Column(
                    Kit.Button("Press Save as a screen reader would", () => app.Window.DoAccessAction(save, AccessAction.Click)),
                    Kit.Field(TextField(message)).WFull().Label("Message to announce"),
                    Kit.Row(
                        Kit.Button("Announce", () => app.Window.Announce(message.Peek())),
                        Kit.Button("Announce assertively", () => app.Window.Announce(message.Peek(), LiveRegion.Assertive))),
                    Kit.Heading("ANNOUNCED"),
                    Div().FlexCol().Gap(2).For(heard, h => Text(h).TextXs().FontMono()))));
    }

    static Node Tree(PlaygroundApp app)
    {
        var dump = Signal("");
        var follow = Signal(false);
        var focus = Signal("");
        void Read()
        {
            var tree = app.Window.Accessibility();
            dump.Value = tree.Dump();
            focus.Value = tree.Focus is { } f ? $"{f.Role} \"{f.Name}\"" : "nothing";
        }
        Every(TimeSpan.FromSeconds(1), () => { if (follow.Peek()) { Read(); } });
        Dispatcher.Current.Post(Read);

        return Kit.Section("The tree, as a screen reader reads it",
            "The whole window, one line a node: role, name, value and states. Plain layout boxes are left out and their " +
            "children joined to their parent, so a card's dozens of boxes read as its text.",
            Kit.Row(
                Kit.Button("Read it again", Read),
                Kit.Switch("Follow every second", follow),
                Text(t => t.Append($"focus: {focus.Value}")).TextSm().FontMono()),
            Div().H(420).OverflowYScroll().P(10).Rounded(8).Bg(static t => t.Background).Border(1).BorderColor(static t => t.Border)
                .Child(Text(dump).FontMono().TextXs().Leading(1.45f).Selectable()));
    }
}
