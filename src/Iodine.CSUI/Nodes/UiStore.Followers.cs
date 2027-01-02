namespace Iodine.CSUI;

internal sealed partial class UiStore
{
    /// <summary>
    /// The node that goes just after another wherever that one is put, by the node it follows: a popup's portal after its
    /// trigger. A table of its own, since few nodes have one. A node with two follows one with the other.
    /// </summary>
    Dictionary<int, (int Id, int Gen)>? _followers;

    /// <summary>Whether any node has a follower: until then, linking and freeing nodes look for none.</summary>
    bool HasFollowers => _followers is { Count: > 0 };

    /// <summary>Gets how many nodes have a follower, for tests that an entry goes with its node.</summary>
    internal int FollowerCount => _followers?.Count ?? 0;

    internal void Follow(Node node, Node follower)
    {
        int id = Check(node), after = Check(follower);
        if (Tree.Parent(after) != 0)
        {
            throw new InvalidOperationException("Iodine: This node already has a parent.");
        }

        if (Tree.StyleOf(after).Position == Position.Relative)
        {
            throw new ArgumentException("Iodine: Only a node that takes no room can follow another: a popup's portal, or one made Fixed or Absolute.", nameof(follower));
        }

        var followers = _followers ??= [];
        int last = id;
        while (Follower(last) is var next and not 0)
        {
            last = next;
        }

        followers[last] = (after, Tree.Generation(after));
        int at = Outermost(id);
        if (Tree.Parent(at) != 0)
        {
            LinkFollowers(at);
        }
    }

    /// <summary>Takes a follower from the node it follows, and out of the tree. It is the caller's to free.</summary>
    internal void Unfollow(Node node, Node follower)
    {
        for (int at = node.Id; _followers!.TryGetValue(at, out var next); at = next.Id)
        {
            if (next.Id != follower.Id)
            {
                continue;
            }

            if (_followers.Remove(next.Id, out var after))
            {
                _followers[at] = after;
            }
            else
            {
                _followers.Remove(at);
            }

            break;
        }

        int parent = Tree.Parent(follower.Id);
        if (parent != 0)
        {
            Tree.RemoveChild(follower.Id);
            Tree.MarkDirty(parent);
        }
    }

    int Follower(int id)
    {
        if (!_followers!.TryGetValue(id, out var next))
        {
            return 0;
        }

        if (Tree.IsLive(next.Id, next.Gen))
        {
            return next.Id;
        }

        _followers.Remove(id);
        return 0;
    }

    /// <summary>Whether a node goes after another once that one is put somewhere.</summary>
    bool Follows(int id, int follower)
    {
        if (!HasFollowers)
        {
            return false;
        }

        int next = Follower(id);
        while (next != 0 && next != follower)
        {
            next = Follower(next);
        }

        return next != 0;
    }

    /// <summary>The text a node is a part of, however deep, or the node itself: text holds only what it lays out as text.</summary>
    int Outermost(int id)
    {
        while (Tree.Parent(id) is var parent and not 0 && (Ui[parent].Flags & UiFlags.Text) != 0)
        {
            id = parent;
        }

        return id;
    }

    /// <summary>A node was linked to a parent: put what follows it, and what follows the parts of a text, just after it.</summary>
    void LinkFollowers(int id)
    {
        int at = Outermost(id);
        int parent = Tree.Parent(at);
        if (parent == 0)
        {
            return;
        }

        int last = at;
        if (LinkAfter(id, ref last))
        {
            Tree.MarkDirty(parent);
        }
    }

    bool LinkAfter(int id, ref int last)
    {
        bool linked = false;
        for (int next = Follower(id); next != 0; next = Follower(next))
        {
            if (Tree.Parent(next) == 0)
            {
                Tree.ShareStyle(next);
                Tree.InsertAfter(last, next);
                Tree.MarkLinked(next, joined: true);
                linked = true;
            }

            last = next;
        }

        if ((Ui[id].Flags & UiFlags.Text) != 0)
        {
            for (int c = Tree.FirstChild(id); c != 0; c = Tree.NextSibling(c))
            {
                linked |= LinkAfter(c, ref last);
            }
        }

        return linked;
    }

    /// <summary>
    /// A node is freed: what follows it goes too. Under a parent freed with it, the follower is on its way out already; one
    /// whose parent stays, as a part of a text's does, is taken out of it first.
    /// </summary>
    void FreeFollower(int id, List<int> freeing)
    {
        if (!_followers!.Remove(id, out var follower) || !Tree.IsLive(follower.Id, follower.Gen))
        {
            return;
        }

        int parent = Tree.Parent(follower.Id);
        if (parent != 0)
        {
            if (!Tree.IsLive(parent, Tree.Generation(parent)))
            {
                return;
            }

            Tree.RemoveChild(follower.Id);
            Tree.MarkDirty(parent);
        }

        freeing.Add(follower.Id);
    }

    /// <summary>
    /// The node a window shows for what its root function made: that node, or, where something follows it or its tooltip may,
    /// a node around both that it fills.
    /// </summary>
    internal Node RootFor(Node made)
    {
        int id = Check(made);
        if ((!HasFollowers || Follower(id) == 0) && TipOf(id) is null)
        {
            return made;
        }

        return UI.Div().FlexCol().Child(made.SizeFull());
    }
}
