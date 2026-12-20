using System.Collections.Immutable;

using Iodine.CSUI;
using Iodine.Headless.CSUI.Components;

using static Iodine.CSUI.UI;

namespace Iodine.CSUI.Playground;

static class DisclosurePage
{
    public static Node Build(PlaygroundApp app) => Kit.Page("Disclosure",
        "Collapsible, Accordion and Tabs. A panel as tall as its content slides open and shut: its height is held at " +
        "what the content measured while a transition runs, then is auto again.",
        Collapsibles(), Accordions(), TabSets());

    static Node Chevron(Func<bool> open) => Text("›").TextLg()
        .Transform(() => Transform.Rotate(open() ? 90 : 0)).Transition(StyleProps.Transform, 180, Easing.EaseOut);

    static Node Collapsibles()
    {
        var open = Signal(false);
        var duration = Signal(220.0);
        return Kit.Section("Collapsible",
            "A panel under a trigger, expanded or collapsed to assistive technology. Change the duration and open it again.",
            Kit.Split(
                Kit.Rebuild(() => (int)duration.Value, ms =>
                {
                    return Collapsible.Root(() => Div().FlexCol().W(420).Rounded(8).Border(1).BorderColor(static t => t.Border).Children(
                        Collapsible.Trigger(Div().Flex().ItemsCenter().JustifyBetween().Px(14).MinH(44).Cursor(CursorStyle.Pointer).Rounded(8)
                            .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                            .Children(Text("Advanced settings").TextSm().SemiBold(), Chevron(() => open.Value))),
                        Collapsible.Panel(Div(), () => Div().OverflowHidden().Children(
                                Div().FlexCol().Gap(8).Px(14).Pb(14).Children(
                                    Kit.Switch("Use a proxy", Signal(false)),
                                    Kit.Switch("Keep a cache", Signal(true)),
                                    Kit.Switch("Log every request", Signal(false))))
                            .When(NodeStates.Starting, static s => s.H(0))
                            .When(NodeStates.Ending, static s => s.H(0))
                            .Transition(StyleProps.Height, ms, Easing.EaseInOut))), open);
                }),
                Kit.Column(Kit.Switch("Open", open), Kit.Slider("Duration (ms)", duration, 0, 1000, 20))));
    }

    static Node Accordions()
    {
        var multiple = Signal(false);
        (string Value, string Question, string Answer)[] faq =
        [
            ("ship", "When will my order ship?", "Within two working days. You'll get an email with tracking as soon as it leaves."),
            ("return", "Can I return it?", "Within 30 days, in its box. Start a return from your orders page and we'll send a label."),
            ("warranty", "Is there a warranty?", "Two years on parts and labour. Keep your receipt; it's your proof of purchase."),
            ("gift", "Can I send it as a gift?", "Yes: tick Gift at checkout and we'll leave the price off the packing slip."),
        ];
        Node Make(bool many)
        {
            var open = Signal(ImmutableArray.Create("ship"));
            return Accordion<string>.Root(() =>
            {
                var root = Div().FlexCol().W(520).Rounded(8).Border(1).BorderColor(static t => t.Border).OverflowHidden();
                foreach (var (value, question, answer) in faq)
                {
                    root.Child(Accordion<string>.Item(value, () => Div().BorderB(1).BorderColor(static t => t.Border).Children(
                        AccordionItem<string>.Header(Div().Child(AccordionItem<string>.Trigger(Div().Flex().ItemsCenter().JustifyBetween().Px(14).MinH(44).Cursor(CursorStyle.Pointer)
                            .Hover(static s => s.Bg(static t => t.SurfaceRaised))
                            .Children(Text(question).TextSm().Medium(), Chevron(() => open.Value.Contains(value)))))),
                        AccordionItem<string>.Panel(Div(), () => Div().OverflowHidden().Child(Div().Px(14).Pb(14).Child(Text(answer).TextSm().TextColor(static t => t.TextMuted)))
                            .When(NodeStates.Starting, static s => s.H(0)).When(NodeStates.Ending, static s => s.H(0))
                            .Transition(StyleProps.Height, 220, Easing.EaseInOut)))));
                }
                return Div().FlexCol().Gap(8).Children(root,
                    Text(() => "Open: [" + string.Join(", ", open.Value) + "]").TextSm().FontMono());
            }, open, multiple: many);
        }
        return Kit.Section("Accordion",
            "Collapsibles under headings, one open at a time or several. Each trigger is its own Tab stop, as screen " +
            "reader users expect here.",
            Kit.Split(Kit.Rebuild(() => multiple.Value, Make), Kit.Column(Kit.Switch("Several open at once", multiple))));
    }

    static Node TabSets()
    {
        var activate = Signal(false);
        var vertical = Signal(false);
        var lockBilling = Signal(true);
        (string Value, string Label, string Body)[] tabs =
        [
            ("account", "Account", "Your name, email and photo."),
            ("security", "Security", "Passwords, passkeys and two-step sign-in."),
            ("billing", "Billing", "Plans, invoices and payment methods."),
            ("notifications", "Notifications", "Which emails and alerts you get, and how often."),
        ];
        Node Make((bool Activate, bool Down) k) => Tabs.Root(Signal("account"), () =>
        {
            var list = Div().Relative();
            list = k.Down ? list.FlexCol().TextW(170).BorderR(1) : list.Flex().FlexNone().FlexGrow(1).BorderB(1);
            list = list.BorderColor(static t => t.Border);
            foreach (var (value, label, _) in tabs)
            {
                list.Child(Tabs.Tab(Div().Px(14).MinH(40).Flex().ItemsCenter().TextSm().Cursor(CursorStyle.Pointer)
                    .TextColor(static t => t.TextMuted)
                    .Hover(static s => s.TextColor(static t => t.Text))
                    .When(NodeStates.Selected, static s => s.TextColor(static t => t.Text).SemiBold())
                    .When(NodeStates.Disabled, static s => s.TextColor(static t => t.TextDisabled))
                    .Child(Text(label)), value, disabled: value == "billing" ? () => lockBilling.Value : null));
            }

            list.Child(Tabs.Indicator(k.Down
                ? Div().Right(-1).W(2).Bg(static t => t.Accent).Transition(StyleProps.Transform | StyleProps.Height, 180, Easing.EaseOut)
                : Div().Bottom(-1).H(2).Bg(static t => t.Accent).Transition(StyleProps.Transform | StyleProps.Width, 180, Easing.EaseOut)));
            var root = Div().Gap(16).Children(k.Down ? Tabs.List(list) : Div().FlexRow().OverflowXScroll().Pb(1).Child(Tabs.List(list)));
            root = k.Down ? root.Flex() : root.FlexCol();
            foreach (var (value, label, body) in tabs)
            {
                Tabs.Panel(root, value, () => Div().P(4).FlexCol().Gap(6).Children(Text(label).SemiBold(), Kit.Note(body)));
            }

            return root;
        }, orientation: k.Down ? Orientation.Vertical : Orientation.Horizontal, activateOnFocus: k.Activate);
        return Kit.Section("Tabs",
            "A tab list is one Tab stop; the arrow keys move along it and select with Enter or Space, or as they move. " +
            "The indicator follows the selected tab in the frame the selection changes, moved by a translation. A " +
            "disabled tab takes focus and is never selected.",
            Kit.Split(Kit.Rebuild(() => (activate.Value, vertical.Value), Make),
                Kit.Column(
                    Kit.Switch("Select as the arrows move", activate),
                    Kit.Switch("Vertical", vertical),
                    Kit.Switch("Billing disabled", lockBilling))));
    }
}
