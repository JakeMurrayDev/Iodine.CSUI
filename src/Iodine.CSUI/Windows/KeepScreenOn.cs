namespace Iodine.CSUI;

public static partial class NodeExtensions
{
    /// <summary>
    /// Keeps the screen on while the node shows: it doesn't dim, turn off or lock by itself, as for a recipe or a presentation,
    /// which people look at for long without touching anything.
    /// </summary>
    /// <param name="node">The node: what is looked at, or a window's root for as long as the window is open.</param>
    /// <returns>The node.</returns>
    /// <remarks>
    /// <para>
    /// Without it the system's own setting holds, as for any app. It holds again by itself once the node is gone or hidden or on
    /// a screen under another, and while its window is closed, minimized or wholly covered or the app is in the background. A node
    /// that is only scrolled out of view goes on keeping the screen on.
    /// </para>
    /// <para>The person can always turn the screen off or lock it. It costs battery, so ask for it only while it is needed.</para>
    /// </remarks>
    public static Node KeepScreenOn(this Node node)
    {
        node.Store.Declare(node, Declared.KeepScreenOn);
        node.Store.SetKeepsScreenOn(node, true);
        return node;
    }

    /// <summary>
    /// Keeps the screen on while the node shows and <paramref name="on"/> says so, as <see cref="KeepScreenOn(Node)"/> does.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="on">Computes whether the screen stays on: whether a video plays, say, and isn't paused.</param>
    /// <returns>The node.</returns>
    public static Node KeepScreenOn(this Node node, Func<bool> on) =>
        node.Declare(Declared.KeepScreenOn, on, static (n, v) => n.Store.SetKeepsScreenOn(n, v));
}

internal sealed partial class UiStore
{
    /// <summary>The nodes that need the screen to stay on while they show.</summary>
    internal readonly List<Node> ScreenKeepers = [];

    internal void SetKeepsScreenOn(Node node, bool on)
    {
        Check(node);
        ScreenKeepers.Remove(node);
        if (on)
        {
            ScreenKeepers.Add(node);
        }
    }

    /// <summary>Whether a node that shows in the window rooted at <paramref name="root"/> needs the screen to stay on. The freed ones are dropped.</summary>
    internal bool KeepsScreenOn(int root)
    {
        ScreenKeepers.RemoveAll(static n => !n.IsAlive);
        foreach (var node in ScreenKeepers)
        {
            if (ShownRoot(node.Id) == root)
            {
                return true;
            }
        }

        return false;
    }
}

public sealed partial class SignalWindow
{
    bool _keepsScreenOn;

    /// <summary>Tells the host whether something the window shows needs the screen to stay on, if that changed.</summary>
    void KeepScreenOn(bool on)
    {
        if (on != _keepsScreenOn)
        {
            _keepsScreenOn = on;
            _windowHost?.KeepScreenOn(on);
        }
    }
}
