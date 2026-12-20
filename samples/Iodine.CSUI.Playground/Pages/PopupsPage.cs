using Iodine.CSUI;
using Iodine.Headless.CSUI.Components;

using SwipeDirection = Iodine.Headless.CSUI.SwipeDirection;
using ToastOptions = Iodine.Headless.CSUI.ToastOptions;
using TooltipGroup = Iodine.Headless.CSUI.TooltipGroup;
using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class PopupsPage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Popups",
        "Tooltip, Popover, Preview Card, Dialog, Alert Dialog and Drawer. A popup lives in the tree just after its " +
        "trigger, drawn above everything as an overlay, placed beside its trigger in the same frame the trigger moves. " +
        "Escape closes the innermost one.",
        Tooltips(), Popovers(), SharedPopover(), Previews(), Dialogs(), Alerts(), Drawers());

    static Node Fade(Node node, Func<TransitionStatus> status) =>
        node.Opacity(() => status() is TransitionStatus.None ? 1 : 0)
            .Transform(() => status() is TransitionStatus.None ? Transform.Identity : Transform.Scale(0.96f))
            .Transition(StyleProps.Opacity | StyleProps.Transform, 140, Easing.EaseOut);

    static Node Tooltips()
    {
        var side = Signal(Side.Top);
        var arrow = Signal(true);
        var follow = Signal(CursorAxis.None);
        return Kit.Section("Tooltip",
            "Rest the pointer on a button for 600 ms, or Tab to it. After one shows, the next in its group opens at " +
            "once. The pointer can cross to the tooltip without closing it. Touch never opens one. Following the " +
            "pointer, it shows where the pointer rests and moves with it.",
            Kit.Split(
                Kit.Rebuild(() => (side.Value, arrow.Value, follow.Value), k =>
                {
                    var group = new TooltipGroup();
                    Node Tip(string glyph, string label, string keys)
                    {
                        return Tooltip.Root(() => Div().Children(
                            Tooltip.Trigger(Kit.ButtonBox(Div()).W(40).Px(0).Label(label).Child(Text(glyph))),
                            Tooltip.Portal(() => Tooltip.Positioner(Div(), new() { Side = k.Item1, SideOffset = 8 }).Child(
                                Fade(Tooltip.Popup(Div().Px(10).Py(6).Rounded(6).Bg(static t => t.Text).TextColor(static t => t.Background)
                                    .Flex().ItemsCenter().Gap(8).Children(
                                        Text(label).TextSm(), Text(keys).TextXs().Opacity(0.7f),
                                        k.Item2 ? Tooltip.Arrow(Div().Size(8).Bg(static t => t.Text).Transform(Transform.Rotate(45))) : Div().Hidden(true))),
                                    static () => Tooltip.Current!.Status)))), group: group, trackCursorAxis: k.Item3);
                    }
                    return Div().Py(30).Flex().Gap(8).JustifyCenter().Children(
                        Tip("✂", "Cut", Kit.Keys("secondary-x")), Tip("⧉", "Copy", Kit.Keys("secondary-c")), Tip("📋", "Paste", Kit.Keys("secondary-v")), Tip("↶", "Undo", Kit.Keys("secondary-z")));
                }),
                Kit.Column(
                    Kit.Labelled("Side", Kit.Segmented(side, (Side.Top, "Top"), (Side.Bottom, "Bottom"), (Side.Left, "Left"), (Side.Right, "Right"))),
                    Kit.Switch("Arrow", arrow),
                    Kit.Labelled("Follow the pointer", Kit.Segmented(follow, (CursorAxis.None, "No"), (CursorAxis.X, "Across"), (CursorAxis.Both, "At it"))))));
    }

    static Node Popovers()
    {
        var toasts = Toast.Manager!;
        var modal = Signal(false);
        var hover = Signal(false);
        static Node More() => Popover.Root(static () => Div().FlexCol().Children(
            Popover.Trigger(Kit.ButtonBox(Div()).Child(Text("More…"))),
            Popover.Portal(() => Popover.Positioner(Div(), new() { Side = Side.Right, SideOffset = 8 }).Child(
                Fade(Popover.Popup(Kit.Surface(Div()).W(200).P(12).Gap(8).Children(
                    Popover.Title(Text("A popover inside").SemiBold().TextSm()),
                    Kit.Note("Escape closes me first, then the one I'm in."),
                    Popover.Close(Kit.ButtonBox(Div()).Child(Text("Close"))))), static () => Popover.Current!.Status)))));

        return Kit.Section("Popover",
            "A dialog beside the button that opens it. Opened by a press it takes focus and gives it back as it closes, " +
            "on Escape, a click outside, focus leaving, or Done. Popovers nest: open the one inside. Modal keeps the " +
            "pointer from the rest of the window.",
            Kit.Split(
                Kit.Rebuild(() => (modal.Value, hover.Value), k =>
                {
                    return Popover.Root(() => Div().Py(20).Flex().JustifyCenter().Children(
                        Popover.Trigger(Kit.ButtonBox(Div()).Child(Text("Share…")), openOnHover: k.Item2),
                        Popover.Portal(() => Popover.Positioner(Div(), new() { SideOffset = 8 }).Child(
                            Fade(Popover.Popup(Div().W(300).P(16).FlexCol().Gap(10).Rounded(10).Border(1).ShadowLg()
                                .BorderColor(static t => t.Border).Bg(static t => t.SurfaceRaised).Children(
                                    Popover.Title(Text("Share this page").SemiBold()),
                                    Popover.Description(Kit.Note("Anyone with the link can view it.")),
                                    Kit.Field(TextField("https://iodine.example/p/42")).WFull().FontMono(),
                                    Div().Flex().Gap(8).Children(
                                        Kit.Primary("Copy link", () => toasts.Add(new ToastOptions { Title = "Link copied", Type = "success" })),
                                        More(),
                                        Div().Flex1(),
                                        Popover.Close(Kit.ButtonBox(Div()).Child(Text("Done")))))), static () => Popover.Current!.Status)))), modal: k.Item1 ? PopupModal.Modal : PopupModal.None);
                }),
                Kit.Column(Kit.Switch("Modal", modal), Kit.Switch("Open on hover", hover))));
    }

    static Node SharedPopover()
    {
        var triggers = new Node[3];
        Node Button(int i, string label) => triggers[i] = Popover.Trigger(Kit.ButtonBox(Div()).Child(Text(label)), openOnHover: true);
        Node Content(Node trigger)
        {
            var box = trigger == triggers[0]
                ? Div().W(240).Children(
                    Text("Ada Lovelace").SemiBold(), Kit.Note("ada@iodine.example"),
                    Kit.ButtonBox(Div()).SelfStart().Child(Text("Sign out")))
                : trigger == triggers[1]
                    ? Div().W(320).Children(
                        Text("Recent projects").SemiBold(), Kit.Note("Notes on the Analytical Engine"),
                        Kit.Note("Bernoulli numbers, step by step"), Kit.Note("A table of the engine's moves"))
                    : Div().W(200).Children(Text("Help").SemiBold(), Kit.Note("Keyboard shortcuts"), Kit.Note("What's new"));
            return box.P(14).FlexCol().Gap(6)
                .Transition(StyleProps.Opacity, 160, Easing.EaseOut)
                .When(NodeStates.Starting, static s => s.Opacity(0))
                .When(NodeStates.Ending, static s => s.Opacity(0));
        }

        return Kit.Section("Popover across triggers",
            "One popover shared by three buttons, opened by resting the pointer on one. Move to the next while it shows: " +
            "its content fades in over the last one's, and the popup's size moves to fit it.",
            Popover.Root(() => Div().Py(20).Flex().Gap(8).JustifyCenter().Children(
                Button(0, "Account"), Button(1, "Projects"), Button(2, "Help"),
                Popover.Portal(() => Popover.Positioner(Div(), new() { SideOffset = 8 }).Child(
                    Fade(Popover.Popup(Div().Rounded(10).Border(1).ShadowLg().OverflowHidden()
                        .BorderColor(static t => t.Border).Bg(static t => t.SurfaceRaised)
                        .Transition(StyleProps.Width | StyleProps.Height, 200, Easing.EaseOut)
                        .Child(Popover.Viewport(Div(), Content))), static () => Popover.Current!.Status))))));
    }

    static Node Previews()
    {
        Node Card(string handle, string name, string bio)
        {
            return PreviewCard.Root(() => Div().Children(
                PreviewCard.Trigger(Div().Role(Role.Link).Label(handle).Cursor(CursorStyle.Pointer).TextColor(static t => t.Accent)
                    .Hover(static s => s.TextColor(static t => t.AccentHover)).Child(Text(handle).TextSm().Medium())),
                PreviewCard.Portal(() => PreviewCard.Positioner(Div(), new() { SideOffset = 8 }).Child(
                    Fade(PreviewCard.Popup(Kit.Surface(Div()).W(280).P(14).Gap(6).Children(
                        Div().Flex().ItemsCenter().Gap(10).Children(
                            Div().Size(40).Rounded(20).Bg(Gradient.Linear(135, Kit.Palette[1], Kit.Palette[2])),
                            Div().FlexCol().Children(Text(name).SemiBold(), Text(handle).TextXs().TextColor(static t => t.TextMuted))),
                        Kit.Note(bio))), static () => PreviewCard.Current!.Status)))));
        }
        return Kit.Section("Preview Card",
            "What a link leads to, after the pointer rests on it or it takes focus from the keyboard. On a link broken " +
            "over lines, the card sits beside the line the pointer rested on.",
            PreviewCard.Root(() => Div().FlexCol().Gap(16).Children(
                Div().Flex().ItemsCenter().Gap(6).Children(
                    Text("Written by").TextSm(), Card("@ada", "Ada Lovelace", "Wrote the first program, for an engine that wasn't built."),
                    Text("and").TextSm(),
                    Div().Flex().ItemsCenter().Children(   // no gap before the full stop
                        Card("@grace", "Grace Hopper", "Wrote the first compiler and found the first bug."), Text(".").TextSm())),
                Text("Ada Lovelace is best known for ",
                    PreviewCard.Trigger(Text("her notes on Menabrea's sketch of the Analytical Engine").Role(Role.Link).Focusable()
                        .TextColor(static t => t.Accent).Underline()),
                    ", three times the length of the paper they annotate.").TextSm().W(260),
                PreviewCard.Portal(() => PreviewCard.Positioner(Div(), new() { SideOffset = 8 }).Child(
                    Fade(PreviewCard.Popup(Kit.Surface(Div()).W(260).P(14).Gap(6).Children(
                        Text("Sketch of the Analytical Engine").SemiBold(),
                        Kit.Note("Translated from the French by Ada Lovelace in 1843, with seven notes of her own, A to G."))),
                        static () => PreviewCard.Current!.Status))))));
    }

    static Node DialogBox(Node popup) =>
        popup.W(420).P(20).FlexCol().Gap(12).Rounded(12).Border(1).ShadowLg()
            .Bg(static t => t.SurfaceRaised).BorderColor(static t => t.Border);

    static Node Dialogs()
    {
        var toasts = Toast.Manager!;
        var mode = Signal(PopupModal.Modal);
        var dismiss = Signal(true);
        var name = Signal("Ada Lovelace");
        static Node ConfirmDiscard() => Dialog.Root(static () => Div().FlexCol().Children(
            Dialog.Trigger(Kit.ButtonBox(Div()).Child(Text("Discard…"))),
            Dialog.Portal(() => Div().Children(
                Dialog.Backdrop(Div().Bg(static t => t.Overlay)),
                Dialog.Viewport(Div().Flex().ItemsCenter().JustifyCenter().Child(
                    Fade(Dialog.Popup(DialogBox(Div()).W(320).Children(
                        Dialog.Title(Text("Discard your changes?").SemiBold()),
                        Kit.Note("I'm a dialog inside a dialog: Escape closes only me."),
                        Div().Flex().Gap(8).JustifyEnd().Children(
                            Dialog.Close(Kit.ButtonBox(Div()).Child(Text("Keep editing"))),
                            Dialog.Close(Kit.ButtonBox(Div()).Child(Text("Discard")))))), static () => Dialog.Current!.Status)))))));

        return Kit.Section("Dialog",
            "A window over the window. Modal: focus stays in it, the rest of the window is hidden from screen readers " +
            "and takes no pointer. It closes on Escape and a click on its backdrop, and gives focus back to its " +
            "trigger. Open the nested dialog from inside it. A toast stays within reach above it: Keep a draft makes one.",
            Kit.Split(
                Kit.Rebuild(() => (mode.Value, dismiss.Value), k =>
                {
                    return Dialog.Root(() => Div().Py(10).Children(
                        Dialog.Trigger(Kit.ButtonBox(Div()).SelfStart().Child(Text("Edit profile…"))),
                        Dialog.Portal(() => Div().Children(
                            Dialog.Backdrop(Div().Bg(static t => t.Overlay)
                                .Opacity(static () => Dialog.Current!.Status is TransitionStatus.None ? 1 : 0).Transition(StyleProps.Opacity, 160)),
                            Dialog.Viewport(Div().Flex().ItemsCenter().JustifyCenter().Child(
                                Fade(Dialog.Popup(DialogBox(Div()).Children(
                                    Dialog.Title(Text("Edit profile").TextLg().SemiBold()),
                                    Dialog.Description(Kit.Note("Changes are kept when you press Save.")),
                                    Kit.Labelled("Name", Kit.Field(TextField(name)).WFull()),
                                    Kit.Labelled("Bio", Kit.Field(TextArea("Mathematician.", rows: 3)).WFull().H(80).Py(6)),
                                    Div().Flex().Gap(8).JustifyEnd().Children(
                                        Kit.Button("Keep a draft", () => toasts.Add(new ToastOptions { Title = "Draft kept", Description = name.Peek() })),
                                        Div().Flex1(),
                                        ConfirmDiscard(),
                                        Dialog.Close(Kit.ButtonBox(Div()).Bg(static t => t.Accent).TextColor(static t => t.TextOnAccent)
                                            .OnClick(_ => toasts.Add(new ToastOptions { Title = "Saved", Description = name.Peek(), Type = "success" }))
                                            .Child(Text("Save")))))), static () => Dialog.Current!.Status)))))), modal: k.Item1, disablePointerDismissal: !k.Item2);
                }),
                Kit.Column(
                    Kit.Labelled("Modality", Kit.Segmented(mode, (PopupModal.Modal, "Modal"), (PopupModal.TrapFocus, "Trap focus"), (PopupModal.None, "None"))),
                    Kit.Switch("Close on a click outside", dismiss))));
    }

    static Node Alerts()
    {
        var toasts = Toast.Manager!;
        return Kit.Section("Alert Dialog",
            "Asks for an answer: always modal, and closed only by its buttons, Escape or code, never by a click outside.",
            AlertDialog.Root(() => Div().Children(
                AlertDialog.Trigger(Kit.ButtonBox(Div()).SelfStart().TextColor(static t => t.Danger).Child(Text("Delete project…"))),
                AlertDialog.Portal(() => Div().Children(
                    AlertDialog.Backdrop(Div().Bg(static t => t.Overlay)),
                    AlertDialog.Viewport(Div().Flex().ItemsCenter().JustifyCenter().Child(
                        Fade(AlertDialog.Popup(DialogBox(Div()).W(360).Children(
                            AlertDialog.Title(Text("Delete this project?").TextLg().SemiBold()),
                            AlertDialog.Description(Kit.Note("Its 12 pages and their history go too. You can't undo this.")),
                            Div().Flex().Gap(8).JustifyEnd().Children(
                                AlertDialog.Close(Kit.ButtonBox(Div()).Child(Text("Cancel"))),
                                AlertDialog.Close(Kit.ButtonBox(Div()).Bg(static t => t.Danger).TextColor(static t => t.Background)
                                    .OnClick(_ => toasts.Add(new ToastOptions { Title = "Deleted (not really)", Type = "error" }))
                                    .Child(Text("Delete")))))), static () => AlertDialog.Current!.Status))))))));
    }

    static Node Drawers()
    {
        var direction = Signal(SwipeDirection.Down);
        var snaps = Signal(false);
        return Kit.Section("Drawer",
            "A dialog that slides in from an edge and is swiped back out: drag it toward its edge, or flick it. With " +
            "snap points a sheet rests part open. A press-and-drag from what takes no presses of its own swipes it.",
            Kit.Split(
                Kit.Rebuild(() => (direction.Value, snaps.Value), k =>
                {
                    bool vertical = k.Item1 is SwipeDirection.Down or SwipeDirection.Up;
                    var panel = Div().Fixed().P(20).FlexCol().Gap(12).Bg(static t => t.SurfaceRaised).ShadowLg()
                        .Transition(StyleProps.Transform, 320, Easing.EaseOut);
                    panel = k.Item1 switch
                    {
                        SwipeDirection.Down => panel.Left(0).Right(0).Bottom(0).H(420).Rounded(16),
                        SwipeDirection.Up => panel.Left(0).Right(0).Top(0).H(420).Rounded(16),
                        SwipeDirection.Right => panel.Top(0).Bottom(0).Right(0).W(360),
                        _ => panel.Top(0).Bottom(0).Left(0).W(360),
                    };
                    return Drawer.Root(() => Div().Children(
                        Drawer.Trigger(Kit.ButtonBox(Div()).SelfStart().Child(Text("Open the drawer"))),
                        Drawer.Portal(() => Div().Children(
                            Drawer.Backdrop(Div().Bg(static t => t.Overlay).Opacity(static () => Drawer.Current!.Progress)),
                            Drawer.Popup(panel.Children(
                                vertical ? Div().W(40).H(5).Rounded(3).SelfCenter().Bg(static t => t.BorderStrong) : Div().Hidden(true),
                                Drawer.Title(Text("Filters").TextLg().SemiBold()),
                                Drawer.Description(Kit.Note("Swipe me away, or press Done.")),
                                Drawer.Content(Div().FlexCol().Gap(10).Children(
                                    Kit.Switch("In stock only", Signal(true)),
                                    Kit.Switch("Free delivery", Signal(false)),
                                    Kit.Field(TextField(placeholder: "Brand")).W(240))),
                                Drawer.Close(Kit.ButtonBox(Div()).SelfStart().Child(Text("Done")))))))),
                        swipeDirection: k.Item1, snapPoints: k.Item2 && vertical ? [0.35f, 0.7f, 1f] : null);
                }),
                Kit.Column(
                    Kit.Labelled("From the", Kit.Segmented(direction,
                        (SwipeDirection.Down, "Bottom"), (SwipeDirection.Up, "Top"), (SwipeDirection.Right, "Right"), (SwipeDirection.Left, "Left"))),
                    Kit.Switch("Snap points (35%, 70%, full)", snaps))));
    }
}
