using System.Collections.Immutable;
using Iodine.CSUI;
using Iodine.Headless.CSUI;
using static Iodine.CSUI.UI;

namespace Docs.Components;

static class Primitives_
{
    static void Save() { }

    static Node UseToggle()
    {
        #region toggle
        var bold = new Toggle();
        var button = bold.Root(Div().P(6).Rounded(4).Label("Bold").Child(Text("B"))
            .When(NodeStates.Checked, s => s.Bg(t => t.Accent).TextColor(t => t.TextOnAccent)));
        // bold.Pressed reads as a signal: Text(() => bold.Pressed ? "Bold on" : "Bold off")
        #endregion
        return button;
    }

    static Node UseOwnSignal()
    {
        #region toggle-signal
        var isBold = Signal(false);                         // yours: read and set it anywhere
        var bold = new Toggle(isBold)
        {
            Disabled = () => !editing.Value,
            OnChange = (pressed, ref details) =>
            {
                if (pressed && details.Pointer == PointerKind.Touch) Haptics();
            },
        };
        #endregion
        return bold.Root(Div());
    }

    static readonly Signal<bool> editing = Signal(true);
    static void Haptics() { }

    #region toggle-group
    enum Align { Left, Center, Right }

    static Node AlignButtons()
    {
        var align = new ToggleGroup<Align>(Align.Left)
        {
            // Keep one pressed.
            OnChange = (value, ref details) => { if (value.IsEmpty) details.Cancel(); },
        };
        Node Item(Align value, string label) => align.Toggle(value).Root(
            Div().P(6).Rounded(4).Label(label).Child(Text(label[..1]))
                .When(NodeStates.Checked, s => s.Bg(t => t.Accent).TextColor(t => t.TextOnAccent)));

        return align.Root(Div().FlexRow().Gap(2).Children(
            Item(Align.Left, "Left"), Item(Align.Center, "Center"), Item(Align.Right, "Right")));
    }
    #endregion

    static Node UseButton(Signal<bool> saving) =>
        #region button
        new Button { Disabled = () => saving.Value, FocusableWhenDisabled = true }
            .Root(Div().P(8).Rounded(6).Child(Text("Save")).OnClick(_ => Save())
                .Disabled(() => saving.Value, s => s.TextColor(t => t.TextMuted)))
        #endregion
        ;

    static Node UseComposite(string[] tools)
    {
        #region composite
        var group = new Composite { Orientation = Orientation.Horizontal, HomeAndEnd = true };
        return group.Root(Div().FlexRow().Gap(4).Role(Role.Toolbar).Children(
            tools.Select(name => group.Item(
                Div().P(6).Label(name).Child(Text(name)).OnClick(_ => { }))).ToArray()));
        #endregion
    }

    static Node UseDirection(Func<Node> editor) =>
        #region direction
        Provide(Primitives.Direction, TextDirection.RightToLeft, editor)
        #endregion
        ;

    static Node UsePresence(Signal<bool> open)
    {
        #region presence
        var presence = new Presence(() => open.Value);
        return Div().Show(() => presence.Mounted, () => presence.Part(
            Div().P(12).Rounded(8).Bg(t => t.SurfaceRaised).Child(Text("Saved"))
                .When(NodeStates.Starting, s => s.Opacity(0))
                .When(NodeStates.Ending, s => s.Opacity(0))
                .Transition(StyleProps.Opacity, 150)));
        #endregion
    }

    static void UseTypeahead(string[] fruit, Signal<int> highlighted)
    {
        #region typeahead
        var typeahead = new Typeahead(() => fruit.Length, i => fruit[i])
        {
            Current = () => highlighted.Peek(),
            Matched = i => highlighted.Value = i,
        };
        var list = Div().Focusable()
            .OnKeyDown(k => typeahead.Key(k))                // Space while typing continues the prefix
            .OnTextInput(t => typeahead.Text(t))
            .OnFocus(focused => { if (!focused) typeahead.Clear(); });
        #endregion
    }

    static void Details()
    {
        #region details
        ChangeHandler<bool> onOpenChange = (open, ref details) =>
        {
            // Only Escape or Close shut it.
            if (!open && details.Reason == ChangeReason.OutsidePress) details.Cancel();
        };
        #endregion
    }
}
