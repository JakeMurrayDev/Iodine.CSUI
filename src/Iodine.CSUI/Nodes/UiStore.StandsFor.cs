namespace Iodine.CSUI;

/// <summary>
/// The boxes that stand for a control in them. A table holds them and no others, so a node that stands for none costs one
/// check of a field that is null, or a lookup once some node does.
/// </summary>
internal sealed partial class UiStore
{
    /// <summary>What a form tells a control, which a box passes on to the control it stands for.</summary>
    internal const NodeStates FormStates = NodeStates.ReadOnly | NodeStates.Required | NodeStates.Filled | NodeStates.Dirty | NodeStates.Touched
        | NodeStates.Valid | NodeStates.Invalid;

    Dictionary<int, Node>? _standsFor;

    internal void SetStandsFor(Node box, Node control)
    {
        int id = Check(box);
        Check(control);
        if (ControlOf(control) == box || control == box)
        {
            throw new ArgumentException("Iodine: A node can't stand for itself.", nameof(control));
        }

        (_standsFor ??= new())[id] = control;
        var named = ControlOf(control);
        if (AnyLabels && LabelledByOf(named.Id).IsAlive)
        {
            AccessRef(named).NamedByDefault = true;
        }

        if (StatesNow(id) is var states && (states & FormStates) is var held and not 0)
        {
            SetComponentStates(control, held, held);
        }

        if ((Ui[id].Flags & UiFlags.Disabled) != 0)
        {
            PassDisabled(id, true);
        }
    }

    /// <summary>The control a node stands for, through each that stands for the next, or the node itself.</summary>
    internal Node ControlOf(Node node)
    {
        if (_standsFor is not { Count: > 0 } all || !node.IsAlive)
        {
            return node;
        }

        while (all.TryGetValue(node.Id, out var next) && next.IsAlive)
        {
            node = next;
        }

        return node;
    }

    /// <summary>Whether a node stands for another, which says for it what it has to say to assistive technology.</summary>
    internal bool StandsForAnother(int id) => _standsFor is { Count: > 0 } all && all.TryGetValue(id, out var control) && control.IsAlive;

    /// <summary>A box's states changed: those a form gives are its control's too.</summary>
    void PassStates(int id, NodeStates changed, NodeStates now)
    {
        if ((changed & FormStates) is var passed and not 0 && _standsFor!.TryGetValue(id, out var control) && control.IsAlive)
        {
            SetComponentStates(control, passed, now);
        }
    }

    /// <summary>A box was disabled or enabled: what it stands for looks so too, unless it is disabled of itself.</summary>
    void PassDisabled(int id, bool disabled)
    {
        while (_standsFor!.TryGetValue(id, out var control) && control.IsAlive)
        {
            id = control.Id;
            SetState(id, NodeStates.Disabled, disabled || LooksDisabled(id));
        }
    }

    /// <summary>Whether a node is disabled of itself, or by a box that stands for it.</summary>
    bool LooksDisabled(int id)
    {
        if ((Ui[id].Flags & UiFlags.Disabled) != 0)
        {
            return true;
        }

        if (_disabled == 0 || _standsFor is not { Count: > 0 } all)
        {
            return false;
        }

        for (int around = Tree.Parent(id); around != 0; around = Tree.Parent(around))
        {
            if ((Ui[around].Flags & UiFlags.Disabled) == 0)
            {
                continue;
            }

            for (int at = around; all.TryGetValue(at, out var control) && control.IsAlive; at = control.Id)
            {
                if (control.Id == id)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
