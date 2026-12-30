namespace Iodine.CSUI;

public sealed partial class SignalWindow
{
    /// <summary>The nodes under a place the system asks about, outermost first: kept apart from the path of the pointer's own events.</summary>
    readonly List<(int Id, int Gen)> _asked = [];

    Bounds WholeWindow => new(0, 0, _lastViewport.Width, _lastViewport.Height);

    /// <summary>What the system was last told of its pointer.</summary>
    PointerLook _look;

    PointerLook IWindowContent.PointerAt(Point at) => PointerAt(at);

    PointerLook PointerAt(Point at) => _look = LookAt(at);

    PointerLook LookAt(Point at)
    {
        if (_disposed)
        {
            return default;
        }

        if (_dndActive)
        {
            return new PointerLook(long.MaxValue, WholeWindow, CursorStyle.Grabbing, PointerEffect.None, 0, 0);
        }

        PointerLook look = default;
        if (HeldNode is { IsAlive: true } held)
        {
            var tree = _store.Tree;
            for (int id = held.Id; id != 0 && look.Node == 0; id = id == _root.Id ? 0 : tree.Parent(id))
            {
                look = LookOf(_store.NodeOf(id));
            }

            return look.Effect != PointerEffect.None || look.Node == 0 ? look : look with { Region = WholeWindow };
        }

        HitTest(at, _asked);
        for (int i = _asked.Count - 1; i >= 0 && look.Node == 0; i--)
        {
            if (At(_asked, i) is { IsAlive: true } n)
            {
                look = LookOf(n);
            }
        }

        return look;
    }

    /// <summary>What a node itself asks of the system's pointer, or the default if it asks nothing.</summary>
    PointerLook LookOf(Node n)
    {
        var effect = _store.HasPointerEffect && !_store.IsDisabled(n.Id) ? _store.PointerEffectOf(n.Id) : PointerEffect.None;
        var cursor = CursorOf(n.Id);
        if (effect == PointerEffect.None && cursor == CursorStyle.Auto)
        {
            return default;
        }

        var place = _store.PlaceOf(n.Id);
        var region = place.Drawn.Intersect(place.Clip);
        var corners = _store.Tree.StyleOf(n.Id).CornerRadii;
        float radius = MathF.Max(MathF.Max(corners.TopLeft, corners.TopRight), MathF.Max(corners.BottomLeft, corners.BottomRight));
        float line = cursor == CursorStyle.Text ? _store.ResolveTextStyle(n.Id).LineBoxHeight : 0;
        return new PointerLook(KeyOf(n), region, cursor, effect, MathF.Min(radius, MathF.Min(region.Width, region.Height) / 2), line);
    }

    /// <summary>A node as a number: its place in the store and which of the nodes that had it, one after another, it is.</summary>
    static long KeyOf(Node n) => ((long)n.Gen << 32) | (uint)n.Id;
}
