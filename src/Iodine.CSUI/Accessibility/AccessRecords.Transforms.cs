using System.Numerics;

namespace Iodine.CSUI;

internal sealed partial class AccessRecords
{
    int _transformsSeen;

    /// <summary>Whether a transform changed in any window since this tree last looked.</summary>
    internal bool TransformsMoved => _transformsSeen != store.TransformVersion;

    /// <summary>
    /// Works out again how each record is drawn within the one it is in, if a transform or the tree changed. Positions stay
    /// as layout and scrolling have them. A record inside a transform has the transform instead, as an adapter's node does,
    /// so while something large moves only its own record is sent.
    /// </summary>
    void FollowTransforms()
    {
        if (TransformsMoved || store.HasTransforms && LastChange == Pass)
        {
            _transformsSeen = store.TransformVersion;
            Follow(RootRecord, Matrix3x2.Identity);
        }
    }

    void Follow(int rec, in Matrix3x2 around)
    {
        ref readonly var r = ref Records[rec];
        for (int k = r.Kids, end = r.Kids + r.KidCount; k < end; k++)
        {
            int kid = KidRecord(k);
            var whole = IsApart(Kids[k].Id, r.Node.Id, around) ? store.PlaceOf(Kids[k].Id).Transform : around;
            var within = whole != around && Matrix3x2.Invert(around, out var back) ? whole * back : Matrix3x2.Identity;
            ref var inside = ref Records[kid];
            if (inside.Transformed != !within.IsIdentity || inside.Transformed && inside.Transform != within)
            {
                (inside.Transformed, inside.Transform) = (!within.IsIdentity, within);
                Change(ref inside);
            }

            Follow(kid, whole);
        }
    }

    /// <summary>Whether a node is drawn through a transform of its own within the node of the record above, or out of those around that one, as an overlay is.</summary>
    bool IsApart(int id, int above, in Matrix3x2 around)
    {
        for (int n = id; n != above; n = store.Tree.Parent(n))
        {
            if (n == 0)
            {
                return true;
            }

            if ((store.Ui[n].Flags & UiFlags.Effects) != 0)
            {
                ref readonly var fx = ref store.EffectsOf(n);
                if (fx.Transform is not null || fx.Overlay && !around.IsIdentity)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
