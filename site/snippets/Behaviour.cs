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

    static Node Results(Signal<string> query, string[] names)
    {
        #region virtual-focus
        var nav = new VirtualFocus();                  // the highlight; focus stays in the field
        Node Item(string name) => nav.Item(Div().Px(8).Py(4).Child(Text(name))
            .When(NodeStates.Highlighted, s => s.Bg(t => t.Selection)));
        var list = nav.Root(Div().FlexCol().Children(names.Select(Item).ToArray()));
        var field = nav.Control(TextField(query))      // names the highlighted item to assistive technology
            .PassKeys((in KeyDownEvent k, int a, int c, int n) => k.Key is Key.Up or Key.Down)
            .OnKeyDown(k =>
            {
                if (k.Key is Key.Up or Key.Down)
                {
                    return nav.Move(forward: k.Key == Key.Down);
                }

                if (k.Key != Key.Enter || !nav.Highlighted.IsAlive)
                {
                    return false;
                }

                nav.Highlighted.Click();                 // the item's own click handler
                return true;
            });
        #endregion
        return Div().Children(field, list);
    }

    static bool Matches(string label, string query)
    {
        #region text-filter
        var filter = new TextFilter();                 // lower cases by the current culture's rules
        bool found = filter.Contains("Café au lait", "CAFE AU");             // true
        found = filter.Contains("Straße", "strasse") && filter.Contains("ﬁle", "file");   // true
        #endregion
        return found && filter.Contains(label, query);
    }

    static Node Early(Action bold) =>
    #region press-on-key-down
        Div().P(6).Label("Bold").Child(Text("B")).OnClick(_ => bold()).PressOnKeyDown()
    #endregion
        ;

    static Node UseScreens()
    {
        #region screens
        var path = new ScreenPath<string>("Inbox");
        var stack = new ScreenStack<string>(path, screen => Div().SizeFull().P(20).Children(
            Text(screen.Value),
            Div().Role(Role.Button).Focusable().OnClick(_ => path.Push("Message")).Child(Text("Open"))))
        { Title = name => name };
        return Div().SizeFull().FlexCol().Children(
            Div().H(44).FlexRow().ItemsCenter().Children(
                stack.Back(Div().P(8)).Child(Text(() => stack.Front.Below?.Title ?? "")),
                Div().Opacity(() => stack.Cover).Child(Text(() => stack.Front.Title ?? ""))),
            stack.Host(Div().Flex1().MinH(0)));
        #endregion
    }

    static Node EditDraft(Screen screen, Signal<string> draft, Action ask)
    {
        #region screens-refuse
        screen.OnLeaving = (_, ref details) =>
        {
            if (draft.Peek().Length > 0)
            {
                details.Cancel();
                ask();
            }
        };
        #endregion
        return Div().SizeFull().Child(TextField(draft));
    }
}
