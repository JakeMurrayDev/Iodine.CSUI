using Iodine.CSUI;

using C = Iodine.CSUI.Components;
using Parts = Iodine.Headless.CSUI.Components;
using static Iodine.CSUI.UI;

namespace Audit;

sealed class Dispatch
{
    sealed record Paper(float Radius, float Unit);

    static readonly Theme Day = (Theme.Light with
    {
        Name = "Day", Background = Rgba.Hex(0xF1EFE7), Surface = Rgba.Hex(0xFFFDF8),
        Text = Rgba.Hex(0x183833), TextMuted = Rgba.Hex(0x495F5A), Border = Rgba.Hex(0xC8D1CA),
        Accent = Rgba.Hex(0x006553), AccentHover = Rgba.Hex(0x004D42), TextOnAccent = Rgba.Hex(0xFFFFFF),
        Selection = Rgba.Hex(0xD5EBDF), Focus = Rgba.Hex(0x006553),
    }).With(new Paper(5, 6));

    static readonly Theme Night = (Theme.Dark with
    {
        Name = "Night", Background = Rgba.Hex(0x101B2B), Surface = Rgba.Hex(0x19283D),
        Text = Rgba.Hex(0xF5F2E8), TextMuted = Rgba.Hex(0xB5C6D8), Border = Rgba.Hex(0x53657B),
        Accent = Rgba.Hex(0xFFC375), AccentHover = Rgba.Hex(0xFFDAA6), TextOnAccent = Rgba.Hex(0x182338),
        Selection = Rgba.Hex(0x3B4B62), Focus = Rgba.Hex(0xFFC375),
    }).With(new Paper(14, 8));

    static readonly string[] Berths = [.. Enumerable.Range(1, 1000).Select(i => $"Pier {i:000}")];
    readonly Signal<bool> _night = Signal(false);
    readonly Signal<string> _officer = Signal("");
    readonly SelectionModel<string> _destination = new();
    readonly Signal<string> _receipt = Signal("Awaiting assignment");
    string Selected => _destination.TryGetFirst(out var key) ? key : "";

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0) return DispatchChecks.Run(args);
        using var window = new PlatformWindow("Dispatch", 850, 580, TextSystem.CreateDefault());
        using var content = SignalWindow.Mount(window, () => new Dispatch().Build());
        window.Input += e => content.Dispatch(e);
        window.Frame += () => content.Draw();
        window.Run();
        return 0;
    }

    public Node Build() => ProvideTheme(() => _night.Value ? Night : Day, () =>
    {
        var page = Div().SizeFull().FlexCol().OverflowYScroll().P(20).Gap(20)
            .Bg(t => t.Background).TextColor(t => t.Text);
        return page.Children(
            Div().FlexRow().ItemsCenter().FlexWrap().FlexNone().Gap(10).Children(
                Text("PORT 07").FontMono().SemiBold().Flex1().MinW(120).TextColor(t => t.Accent),
                Parts.Toggle.Root(Action("Night watch").When(NodeStates.Checked,
                    s => s.Bg(t => t.Selection)), _night)),
            Div().FlexCol().FlexNone().Gap(5).Children(
                Text("Berth assignment").Heading(1).TextSize(30).Bold(),
                Text("Assign a berth to the next arrival.").TextColor(t => t.TextMuted)),
            Div().FlexNone().Gap(16).ItemsStart()
                .Bind(() => page.BoundsIn().Width >= 680 * Preferences.TextScale ? 2 : 1, static (n, count) => n.GridCols(count))
                .Children(Manifest(), C.Form.Root(Panel(), Fields, onSubmit: Save, onReset: Clear)));
    });

    Node Manifest() => Panel().Children(
        Text("INBOUND / 06:40").FontMono().TextSm().TextColor(t => t.Accent),
        Text("Silver Petrel").Heading(2).TextSize(24).SemiBold(),
        Detail("Origin", "Cebu"), Detail("Length", "62 m"), Detail("Call sign", "DYP7"),
        Div().BorderT().BorderColor(t => t.Border).Pt(12).Child(
            Text(() => _receipt.Value).Role(Role.Status).SemiBold().TextColor(t => t.Accent)));

    static Node Detail(string name, string value) => Div().FlexRow().FlexWrap().Gap(8)
        .Children(Text(name).Flex1().MinW(100).TextColor(t => t.TextMuted), Text(value).SemiBold());

    Node Fields()
    {
        var form = C.Form.Current!;
        return Div().FlexCol().Gap(16).Children(
            Field("officer", "Duty officer", () => _officer.Value, "Enter your name",
                () => Surface(TextField(_officer, "Full name"))),
            Picker.Root(Berths, _destination, () =>
                Field("berth", "Destination", () => Selected, "Choose a berth",
                    () => Picker.Trigger(Surface(Div().FlexRow().ItemsCenter().Gap(6).Cursor(CursorStyle.Pointer)),
                        Div().Flex1().MinW(0), Text("▾").AccessibilityHidden(), "Choose a berth"), Parts.Select<string>.Label)
                .Child(Picker.VirtualPopup(Berths, static () => Surface(Div().W(220).ShadowLg()),
                    static () => Div().MinH(36).Px(8).FlexRow().ItemsCenter()
                        .When(NodeStates.Highlighted, s => s.Bg(t => t.Selection)), 36))),
            Div().FlexRow().FlexWrap().Gap(10).Children(
                C.Form.SubmitButton(Action("Assign berth").Bg(t => t.Accent).TextColor(t => t.TextOnAccent)
                    .Hover(s => s.Bg(t => t.AccentHover))),
                Parts.Button.Root(Action("Reset")).OnClick(_ => form.Reset())));
    }

    static Node Field(string name, string label, Func<string> value, string error, Func<Node> control, Func<Node, Node>? labelPart = null) =>
        C.FormField.Root(name, () => Div().FlexCol().MinW(0).Gap(6).Children(
            C.FormField.Label(labelPart is null ? Text(label).SemiBold() : labelPart(Text(label).SemiBold())),
            C.FormField.Control(control(), value),
            C.FormField.ErrorText(Div().TextSm().TextColor(t => t.Danger))),
            required: true, validate: () => string.IsNullOrWhiteSpace(value()) ? error : null);

    static Node Surface(Node node) => node.MinW(0).MinH(40).Px(10).Py(6).Border()
        .Bg(t => t.Surface).BorderColor(t => t.BorderStrong)
        .When(NodeStates.Invalid, s => s.BorderColor(t => t.Danger))
        .Bind(static () => Themes.Current.Get<Paper>().Radius, static (n, r) => n.Rounded(r));

    static Node Panel() => Div().FlexCol().FlexNone().MinW(0).Border().BorderColor(t => t.Border)
        .Bg(t => t.Surface).Bind(static () => Themes.Current.Get<Paper>(),
            static (n, style) => n.P(style.Unit * 3).Gap(style.Unit * 2).Rounded(style.Radius * 1.5f));

    static Node Action(string label) => Surface(Div().FlexRow().ItemsCenter().JustifyCenter())
        .Cursor(CursorStyle.Pointer).Hover(s => s.Bg(t => t.Selection)).Child(Text(label).SemiBold());

    ValueTask Save(CancellationToken _)
    {
        _receipt.Value = $"{Selected}  /  {_officer.Value}";
        return ValueTask.CompletedTask;
    }

    void Clear()
    {
        _officer.Value = "";
        var change = new ChangeDetails(ChangeReason.None);
        _destination.Clear(ref change);
    }
}
