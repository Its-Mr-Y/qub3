// PROPOSED NOT INSTALLED. Shared known-scene numerical boundary, not current Host/Game/wire API.
using System;
namespace Qub3.Native.ProposedFishingRope
{
    public interface IFishingRopeScene
    {
        // Source moving-ship sweep predicate: exclude exact owner/dead/decoy, require pp and squared displacement >1e-8.
        bool HasMovingShip { get; }
        bool LineBlocked(V3 from, V3 to, double radius);
        V3 Move(V3 from, V3 to, bool moving, double radius, Action<V3,V3> onTravel = null);
        // Exact source ellipsoid cull: rocks sum-distance <= budget+2*(r+AST_V+.42);
        // ships owner/dead/decoy excluded, sum-distance <=budget+2*(r+.42).
        // Does NOT zero unknown data or change collider order/identity. Return a fresh scene/view.
        IFishingRopeScene CullForDetour(V3 from, V3 to, double budget);
    }
}
