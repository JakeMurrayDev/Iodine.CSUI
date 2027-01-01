using Iodine.CSUI;

using static Iodine.CSUI.UI;

namespace Iodine.Headless.CSUI;

static class Parts
{
    /// <summary>
    /// What every pressable part does beyond the framework's button (Enter clicks on key down, Space on key up, a
    /// disabled part takes no clicks or keys): staying focusable while disabled, and in a group the arrow keys move
    /// through, Space clicking as it goes down, as a native toolbar button does.
    /// </summary>
    internal static Node Button(Node node, Func<bool>? disabled, bool focusableWhenDisabled, bool inGroup)
    {
        if (disabled is not null)
        {
            node.Disabled(disabled);
        }

        if (focusableWhenDisabled)
        {
            node.FocusableWhenDisabled();
        }

        if (inGroup)
        {
            node.PressOnKeyDown();
        }

        return node;
    }

    /// <summary>
    /// The greatest height of a list that opens beside <paramref name="anchor"/>: <paramref name="most"/>, or the room there
    /// if that is less. Until the list has been placed, the room is the window's.
    /// </summary>
    internal static float Tallest(Popup popup, Node anchor, float most)
    {
        float room = popup.Placement.Available.Height;
        if (room <= 0 && anchor.IsAlive)
        {
            room = anchor.WindowBounds().Window.Height;
        }

        return MathF.Min(most, MathF.Max(0, room));
    }

    /// <summary>The control's states a part shows too, for its styles.</summary>
    internal const NodeStates Mirrored = NodeStates.Checked | NodeStates.Indeterminate | NodeStates.ReadOnly | NodeStates.Required;

    /// <summary>Give <paramref name="part"/> the control's states: one binding for them all, and Disabled.</summary>
    internal static Node Mirror(Node part, Func<NodeStates> states, Func<bool>? disabled)
    {
        part.State(Mirrored, states);
        if (disabled is not null)
        {
            part.Disabled(disabled);
        }

        return part;
    }

    /// <summary>
    /// Add an indicator to <paramref name="into"/>: built while <paramref name="shown"/>, with Starting as it comes and
    /// Ending until its transitions finish as it goes. Kept mounted, it is built once and only its states change.
    /// </summary>
    internal static Node Indicator(Node into, Func<bool> shown, Func<Node> build, bool keepMounted, Func<NodeStates> states,
        Func<bool>? disabled)
    {
        var presence = new Presence(shown);
        if (keepMounted)
        {
            into.Child(presence.Part(Mirror(build(), states, disabled)));
        }
        else
        {
            into.Show(() => presence.Mounted, () => presence.Part(Mirror(build(), states, disabled)));
        }

        return into;
    }

    /// <summary>
    /// Make <paramref name="label"/> the control's label: pressing it focuses the control and presses it, and its text
    /// names the control for assistive technology. The label is no Tab stop and no button of its own; a control inside
    /// it takes its own presses.
    /// </summary>
    internal static Node Label(Node label, Func<Node> control, Action<ChangeDetails> press)
    {
        label.Role(Role.Generic).Focusable(false).OnClick(e =>
        {
            var root = control();
            if (!root.IsAlive)
            {
                return;
            }

            if (root.CanFocus)
            {
                root.Focus();
            }

            press(ChangeDetails.From(e, trigger: label));
        });
        if (control() is { IsAlive: true } root)
        {
            root.LabelledBy(label);
        }

        return label;
    }

    /// <summary>The flags a control has from its read-only and required options.</summary>
    internal static NodeStates Flags(Func<bool>? readOnly, Func<bool>? required) =>
        (readOnly is { } r && r() ? NodeStates.ReadOnly : 0) | (required is { } q && q() ? NodeStates.Required : 0);

    /// <summary>
    /// Which of those flags are the control's to set: the options it was given. The others are left to whoever sets them, such as
    /// a form's field, which a control writing them again with each change of its value would undo.
    /// </summary>
    internal static NodeStates Given(Func<bool>? readOnly, Func<bool>? required) =>
        (readOnly is null ? 0 : NodeStates.ReadOnly) | (required is null ? 0 : NodeStates.Required);
}
