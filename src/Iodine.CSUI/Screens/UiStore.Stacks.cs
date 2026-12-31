namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    /// <summary>The stacks of screens shown by this store's nodes, the newest last.</summary>
    readonly List<ScreenStack> _stacks = [];

    internal bool HasStacks => _stacks.Count > 0;

    internal void AddStack(ScreenStack stack) => _stacks.Add(stack);

    internal void RemoveStack(ScreenStack stack) => _stacks.Remove(stack);

    /// <summary>Have the node that shows a stack take a sideways swipe back for it.</summary>
    internal void SetBackSwipe(Node n, ScreenStack stack, Func<PanEvent, bool> handler)
    {
        int id = Check(n);
        SetPan(n, handler, Orientation.Horizontal);
        _pan![id] = _pan[id] with { Stack = stack };
    }

    internal ScreenStack? StackOf(int id)
    {
        foreach (var stack in _stacks)
        {
            if (stack.HostNode is { IsAlive: true } host && host.Id == id)
            {
                return stack;
            }
        }

        return null;
    }

    /// <summary>Whether a node is on a screen that comes, goes or follows a finger.</summary>
    internal bool IsTraveling(int id)
    {
        if (HasStacks)
        {
            for (int n = id; n != 0; n = Tree.Parent(n))
            {
                if ((Ui[n].Flags & UiFlags.Effects) != 0 && EffectsOf(n).Travels)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The screen on its way out that a node is on, or null.</summary>
    internal Screen? LeavingAround(int id)
    {
        foreach (var stack in _stacks)
        {
            if (stack.LeavingNow is { Node.IsAlive: true } leaving && Within(id, leaving.Node.Id))
            {
                return leaving;
            }
        }

        return null;
    }

    /// <summary>
    /// The stack a key goes back in: the innermost around the focus that can go back, or else the innermost of those the person
    /// can reach, the newest first. <paramref name="scope"/> is the dialog on top, or the window's root.
    /// </summary>
    internal ScreenStack? StackToGoBack(Node focused, int scope)
    {
        for (int id = focused.IsAlive ? focused.Id : 0; id != 0; id = Tree.Parent(id))
        {
            if (StackOf(id) is { CanGoBackNow: true } around && InReach(id, scope))
            {
                return around;
            }
        }

        ScreenStack? found = null;
        for (int i = _stacks.Count - 1; i >= 0; i--)
        {
            var stack = _stacks[i];
            if (stack.HostNode is { IsAlive: true } host && stack.CanGoBackNow && InReach(host.Id, scope)
                && (found == null || Within(host.Id, found.HostNode.Id)))
            {
                found = stack;
            }
        }

        return found;
    }

    /// <summary>Whether a node is inside <paramref name="scope"/>, and nothing between the two is hidden, inert or disabled.</summary>
    internal bool InReach(int id, int scope)
    {
        if (IsDisabled(id))
        {
            return false;
        }

        bool front = false;
        for (int n = id; n != 0; n = Tree.Parent(n))
        {
            if (Tree.StyleOf(n).Hidden || CutsOff(n, ref front))
            {
                return false;
            }

            if (n == scope)
            {
                return true;
            }
        }

        return false;
    }
}
