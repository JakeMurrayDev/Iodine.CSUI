using Iodine.CSUI;
using Iodine.Headless.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class InputsPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Inputs",
        "Input, Number Field, Slider, OTP Field and Scroll Area. A change is asked of OnChange before it is made, and " +
        "a refused change never happens: the field never shows a value the control doesn't hold.",
        Inputs(), Numbers(app), Sliders(), Codes(app), Scrolling());

    static Node Inputs()
    {
        var name = Signal("");
        var max = Signal(12.0);
        var refused = Signal(0);
        return Kit.Section("Input",
            "A field whose text is a signal. Its OnChange refuses any edit past the length chosen: type past it, or " +
            "paste something long.",
            Kit.Split(
                Kit.Rebuild(() => (int)max.Value, m => new Input(name)
                {
                    OnChange = (text, ref details) => { if (text.Length > m) { details.Cancel(); refused.Value++; } },
                }.Root(Kit.Field(TextField(placeholder: $"At most {m} characters")).W(300).Label("Name"))),
                Kit.Column(
                    Kit.Slider("Longest", max, 1, 40),
                    Text(t => t.Append($"{name.Value.Length} characters · {refused.Value} edits refused")).TextSm())));
    }

    static Node Stepper(NumberField field, string label) => Div().FlexCol().Gap(6).Children(
        field.ScrubArea(Div().Cursor(CursorStyle.ResizeEW).Child(Text(label).TextSm().TextColor(static t => t.TextMuted))),
        field.Group(Div().Flex().Rounded(6).Border(1).BorderColor(static t => t.Border).OverflowHidden().Children(
            field.Decrement(Div().W(32).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .Hover(static s => s.Bg(static t => t.SurfaceRaised)).Child(Text("−"))),
            field.Input(TextField().W(() => Preferences.TextSizeOf(14) / 14 * 110).MinH(32).Px(8).TextCenter().FontMono().BorderL(1).BorderR(1).BorderColor(static t => t.Border).Label(label)),
            field.Increment(Div().W(32).Flex().ItemsCenter().JustifyCenter().Cursor(CursorStyle.Pointer)
                .Hover(static s => s.Bg(static t => t.SurfaceRaised)).Child(Text("+"))))));

    static Node Numbers(PlaygroundApp app)
    {
        var quantity = Signal<double?>(3);
        var price = Signal<double?>(1250);
        var share = Signal<double?>(0.25);
        var snap = Signal(false);
        var committed = Signal("Nothing committed yet.");
        return Kit.Section("Number Field",
            "Up and Down step (Shift by ten, Alt by a tenth), Home and End go to the ends. Hold − or + to repeat. Drag " +
            "sideways across a label to scrub. Typed text stays as typed while the field has focus, and is rounded and " +
            "clamped as you leave it. The wheel steps the price while it has focus.",
            Kit.Split(
                Kit.Rebuild(() => snap.Value, s => Div().Flex().FlexWrap().Gap(20).Children(
                    Stepper(new NumberField(quantity)
                    {
                        Min = 1,
                        Max = 99,
                        SnapOnStep = s,
                        OnCommit = (v, in d) => committed.Value = $"Quantity committed: {v}",
                    }, "Quantity (1–99)"),
                    Stepper(new NumberField(price)
                    {
                        Min = 0,
                        Step = 50,
                        LargeStep = 500,
                        AllowWheelScrub = true,
                        SnapOnStep = s,
                        Format = new NumberFormat { Style = NumberStyle.Currency, Currency = "€" },
                        OnCommit = (v, in d) => committed.Value = $"Price committed: {v}",
                    }, "Price"),
                    Stepper(new NumberField(share)
                    {
                        Min = 0,
                        Max = 1,
                        Step = 0.05,
                        SmallStep = 0.01,
                        LargeStep = 0.25,
                        SnapOnStep = s,
                        Format = new NumberFormat { Style = NumberStyle.Percent, MaximumFractionDigits = 1 },
                        OnCommit = (v, in d) => committed.Value = $"Share committed: {v}",
                    }, "Share"))),
                Kit.Column(
                    Kit.Switch("Snap steps to multiples", snap),
                    Text(committed).TextSm(),
                    Text(() => $"quantity = {quantity.Value?.ToString() ?? "empty"}\nprice = {price.Value}\nshare = {share.Value}").TextSm().FontMono())));
    }

    static Node SliderLook(Slider slider, bool vertical, params string[] thumbs)
    {
        var track = vertical
            ? Div().W(4).HFull().Rounded(2).Bg(static t => t.BorderStrong)
            : Div().WFull().H(4).Rounded(2).Bg(static t => t.BorderStrong);
        track = slider.Track(track.Child(slider.Indicator(vertical ? Div().W(4).Rounded(2).Bg(static t => t.Accent) : Div().H(4).Rounded(2).Bg(static t => t.Accent))));
        foreach (var label in thumbs)
        {
            track.Child(slider.Thumb((vertical ? Div().Left(-6) : Div().Top(-6)).Size(16).Rounded(8).Bg(Kit.Knob).Border(1)
                .BorderColor(static t => t.BorderStrong).ShadowSm().Label(label)
                .When(NodeStates.Dragging, static s => s.BorderColor(static t => t.Accent).Bg(static t => t.Accent))));
        }

        var control = vertical
            ? Div().W(20).H(180).Flex().JustifyCenter().Cursor(CursorStyle.Pointer)
            : Div().H(20).Flex().ItemsCenter().Cursor(CursorStyle.Pointer);
        return slider.Root((vertical ? Div() : Div().W(320)).Child(slider.Control(control.Child(track))));
    }

    static Node Sliders()
    {
        var volume = Signal(40.0);
        var low = Signal(20.0);
        var high = Signal(70.0);
        var collision = Signal(ThumbCollision.Push);
        var gap = Signal(5.0);
        var level = Signal(60.0);
        return Kit.Section("Slider",
            "Pressing the track moves the nearest thumb there and drags it. A range keeps its thumbs some steps " +
            "apart; one dragged into the other pushes it, swaps with it, or stops. Each thumb is a Tab stop; Page Up " +
            "and Page Down move by ten.",
            Kit.Split(
                Div().Flex().Gap(40).ItemsCenter().Children(
                    Div().FlexCol().Gap(20).Children(
                        Div().FlexCol().Gap(6).Children(Text(t => t.Append($"Volume {volume.Value:0}")).TextSm(),
                            SliderLook(new Slider(volume) { Step = 5 }, false, "Volume")),
                        Kit.Rebuild(() => (collision.Value, (int)gap.Value), k => Div().FlexCol().Gap(6).Children(
                            Text(t => t.Append($"Price €{low.Value:0} – €{high.Value:0}")).TextSm(),
                            SliderLook(new Slider(low, high) { Collision = k.Item1, MinStepsBetweenValues = k.Item2 }, false,
                                "Minimum price", "Maximum price")))),
                    Div().FlexCol().ItemsCenter().Gap(6).Children(
                        SliderLook(new Slider(level) { Orientation = Orientation.Vertical }, true, "Level"),
                        Text(t => t.Append(level.Value, "0")).TextSm())),
                Kit.Column(
                    Kit.Labelled("When thumbs meet", Kit.Segmented(collision,
                        (ThumbCollision.Push, "Push"), (ThumbCollision.Swap, "Swap"), (ThumbCollision.None, "Stop"))),
                    Kit.Slider("Steps kept apart", gap, 0, 30))));
    }

    static Node Codes(PlaygroundApp app)
    {
        var validation = Signal(OtpValidation.Numeric);
        var length = Signal(6.0);
        var code = Signal("");
        return Kit.Section("OTP Field",
            "Single-character slots that hold one code, one Tab stop. Typing moves on, Backspace steps back, a pasted " +
            "code fills the slots from the one pasted into. Characters the validation refuses never land.",
            Kit.Split(
                Kit.Rebuild(() => (validation.Value, (int)length.Value), k =>
                {
                    var otp = new OtpField(k.Item2)
                    {
                        Validation = k.Item1,
                        Normalize = static s => s.ToUpperInvariant(),
                        OnChange = (value, ref d) => code.Value = value,
                        OnComplete = (value, in d) => app.Toasts.Add(new ToastOptions { Title = "Code complete", Description = value, Type = "success" }),
                    };
                    var row = Div().Flex().ItemsCenter().Gap(8);
                    for (int i = 0; i < k.Item2; i++)
                    {
                        if (i > 0 && i == k.Item2 / 2)
                        {
                            row.Child(Separator.Root(Div().W(10).H(2).Bg(static t => t.BorderStrong)));
                        }

                        row.Child(otp.Input(TextField().Label($"Digit {i + 1} of {k.Item2}").W(40).H(48).TextCenter().TextXl().FontMono().Rounded(8).Border(1)
                            .BorderColor(static t => t.Border)
                            .When(NodeStates.Filled, static s => s.BorderColor(static t => t.BorderStrong))
                            .When(NodeStates.Focused, static s => s.BorderColor(static t => t.Accent))));
                    }
                    return otp.Root(row);
                }),
                Kit.Column(
                    Kit.Labelled("Takes", Kit.Segmented(validation,
                        (OtpValidation.Numeric, "Digits"), (OtpValidation.Alpha, "Letters"), (OtpValidation.Alphanumeric, "Both"))),
                    Kit.Slider("Slots", length, 4, 8),
                    Text(t => t.Append($"code = \"{code.Value}\"")).TextSm().FontMono())));
    }

    static Node Scrolling()
    {
        var area = new ScrollArea();
        var content = Div().FlexCol().Gap(2).W(900);
        for (int i = 0; i < 60; i++)
        {
            content.Child(Div().MinH(30).Px(10).Flex().ItemsCenter().Rounded(4).TextSm()
                .Bg(i % 2 == 0 ? (Func<Theme, Rgba>)(static t => t.Background) : static t => t.Surface)
                .Child(Text($"Row {i + 1}: wider than the area, so it scrolls both ways — keep reading to the right edge →")));
        }

        Node Bar(Orientation o) => area.Scrollbar(
                (o == Orientation.Vertical ? Div().Absolute().Top(0).Right(0).Bottom(10).W(10) : Div().Absolute().Left(0).Right(10).Bottom(0).H(10))
                    .P(2).Opacity(() => area.IsScrolling || area.IsHovering ? 1 : 0).Transition(StyleProps.Opacity, 200), o)
            .Child(area.Thumb((o == Orientation.Vertical ? Div().W(6) : Div().H(6)).Rounded(3).Bg(static t => t.BorderStrong)
                .When(NodeStates.Dragging, static s => s.Bg(static t => t.Accent)), o));
        return Kit.Section("Scroll Area",
            "A scroll view with scrollbars of its own, shown while you scroll or hover. Its view scrolls by wheel, " +
            "trackpad, keys and dragging its thumbs; shades fade in at the edges content has gone under.",
            area.Root(Div().H(260).Relative().Rounded(8).Border(1).BorderColor(static t => t.Border).OverflowHidden().Children(
                area.Viewport(Div().SizeFull().OverflowScroll().Child(area.Content(content.P(8)))),
                Div().Absolute().Top(0).Left(0).Right(0).H(10).Bg(Gradient.Linear(180, Rgba.Black.WithAlpha(0.25f), Rgba.Transparent))
                    .Opacity(() => area.IsAwayFrom(ScrollEdge.YStart) ? 1 : 0).Transition(StyleProps.Opacity, 150),
                Div().Absolute().Top(0).Bottom(0).Left(0).W(10).Bg(Gradient.Linear(90, Rgba.Black.WithAlpha(0.25f), Rgba.Transparent))
                    .Opacity(() => area.IsAwayFrom(ScrollEdge.XStart) ? 1 : 0).Transition(StyleProps.Opacity, 150),
                Bar(Orientation.Vertical), Bar(Orientation.Horizontal),
                area.Corner(Div().Absolute().Right(0).Bottom(0).Bg(static t => t.Surface)))));
    }
}
