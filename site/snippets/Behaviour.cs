using Iodine.CSUI;
using static Iodine.CSUI.UI;

namespace Docs.Behaviour;

// The framework's behaviour layer on its own: no headless package referenced.
static class Behaviour_
{
    static Node Hint()
    {
        #region popup-hint
        var hint = new Popup(Signal(false))
        {
            DefaultSide = Side.Top,
            OpensOnFocus = true,                  // keyboard focus on the trigger shows it too
            Instants = PopupInstants.Hint,        // shown by focus, closed by Escape: no transition
        };
        Node Help(Node node)
        {
            hint.AddTrigger(node).OpensOnHover = true;          // after a 600 ms rest
            return node;
        }
        return Div().Children(
            Help(Div().P(6).Label("Help").Focusable().Child(Text("?"))),
            hint.Portal(() => hint.Positioner(Div(), new PositionerOptions { SideOffset = 6 })
                .Child(hint.Surface(Div().P(6).Rounded(4).Bg(t => t.Text)
                    .Child(Text("Opens the guide").TextColor(t => t.Background)), Role.Unknown))));
        #endregion
    }

    static Node Panel(Func<Node> filters)
    {
        #region popup-panel
        var panel = new Popup(Signal(false))
        {
            TakesFocus = true,              // focus moves in as it opens, and back as it closes
            ClosesOnClickOutside = true,    // a click, down and up both outside, not a press
        };
        var trigger = Div().P(8).Child(Text("Filters"));
        var t = panel.AddTrigger(trigger);
        trigger.OnClick(e => panel.Press(t, in e));          // open, close, or move here
        return Div().Children(trigger, panel.Portal(() => panel.Positioner(Div()).Child(
            panel.Surface(Div().P(12).FlexCol().Gap(8).Children(
                panel.Title(Text("Filters")),
                filters(),
                panel.Close(Div().P(6).Child(Text("Done")))), Role.Dialog))));
        #endregion
    }

    static Node Early(Action bold) =>
        #region press-on-key-down
        Div().P(6).Label("Bold").Child(Text("B")).OnClick(_ => bold()).PressOnKeyDown()
        #endregion
        ;
}
