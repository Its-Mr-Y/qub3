using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // All facts passed into this presentation are already typed and scoped by Game's
    // accepted own-death event and the *current* remote-motion sampler. No wire writes.
    public readonly struct SpectatorScope
    {
        public readonly int Generation, Mid, OwnShip, OwnSpawn, Team;
        public readonly long WorldEpoch;
        public SpectatorScope(int generation, long epoch, int mid, int ownShip, int ownSpawn, int team)
        { Generation = generation; WorldEpoch = epoch; Mid = mid; OwnShip = ownShip; OwnSpawn = ownSpawn; Team = team; }
        public bool Valid => Generation > 0 && WorldEpoch >= 0 && Mid >= 0 && OwnShip > 0 && OwnSpawn >= 0 && Team >= 0;
        public bool Same(SpectatorScope b) => Generation == b.Generation && WorldEpoch == b.WorldEpoch
            && Mid == b.Mid && OwnShip == b.OwnShip && OwnSpawn == b.OwnSpawn && Team == b.Team;
    }

    // Emitted on accepted own k, or live-to-dead s with no killer. Hull/weapon KEYS come from
    // the current admitted killer actor, never from the callsign. Labels resolve
    // against the immutable original catalog in the display-only Unity bridge.
    public readonly struct SpectatorDeathFact
    {
        public readonly SpectatorScope Scope;
        public readonly V3 Position;
        public readonly Q4 OwnRotation;
        public readonly int KillerId, KillSlot, KillerSpawn;
        public readonly long KillerOrder;
        public readonly string KillerName, KillerHullKey, KillerWeaponKey;
        public readonly Q4? AdmittedKillerRotation;
        public SpectatorDeathFact(SpectatorScope scope, V3 position, Q4 ownRotation,
            int killerId, int killSlot, long killerOrder, int killerSpawn, string killerName, string killerHullKey,
            string killerWeaponKey, Q4? admittedKillerRotation)
        {
            Scope = scope; Position = position; OwnRotation = ownRotation;
            KillerId = killerId; KillSlot = killSlot; KillerOrder = killerOrder; KillerSpawn = killerSpawn; KillerName = killerName;
            KillerHullKey = killerHullKey; KillerWeaponKey = killerWeaponKey;
            AdmittedKillerRotation = admittedKillerRotation;
        }
    }

    // A new per-frame record, never a cached actor object or name-based lookup.
    // PoseSpawn must be the current RemoteShip.ScopeSpawn and its latest sample's
    // ScopeSpawn; PoseAdmitted requires Game.TryRemotePose on this same draw frame.
    public readonly struct SpectatorActor
    {
        public readonly int Id, Team, Generation, Mid, Spawn, PoseSpawn;
        public readonly long Epoch, Order;
        public readonly bool Alive, Hidden, PoseAdmitted;
        public readonly string Name, HullName;
        public readonly V3 Position;
        public readonly Q4 Rotation;
        public readonly double Radius;
        public SpectatorActor(int id, int team, int generation, long epoch, int mid, int spawn,
            int poseSpawn, long order, bool alive, bool hidden, bool poseAdmitted,
            string name, string hullName, V3 position, Q4 rotation, double radius)
        {
            Id = id; Team = team; Generation = generation; Epoch = epoch; Mid = mid;
            Spawn = spawn; PoseSpawn = poseSpawn; Order = order; Alive = alive; Hidden = hidden;
            PoseAdmitted = poseAdmitted; Name = name; HullName = hullName;
            Position = position; Rotation = rotation; Radius = radius;
        }
        public bool Current(SpectatorScope s) => Id > 0 && Id != s.OwnShip && Team >= 0
            && Generation == s.Generation && Epoch == s.WorldEpoch && Mid == s.Mid
            && Spawn >= 0 && PoseSpawn == Spawn && Order > 0 && Alive && !Hidden && PoseAdmitted
            && DeathSpectatorCameraPolicy.Finite(Position) && DeathSpectatorCameraPolicy.Finite(Rotation)
            && DeathSpectatorCameraPolicy.Finite(Radius) && Radius > 0;
    }

    public readonly struct SpectatorFrame
    {
        public readonly bool Active, Orbit;
        public readonly int TargetId;
        public readonly V3 Position, LookAt;
        public readonly Q4 Rotation;
        public readonly string Label;
        public SpectatorFrame(bool orbit, int targetId, V3 position, V3 lookAt, Q4 rotation, string label)
        { Active = true; Orbit = orbit; TargetId = targetId; Position = position; LookAt = lookAt; Rotation = rotation; Label = label; }
    }

    // Browser _partB.js killLocal/specTarget/camUpdate/chase and _partC.js spectator click.
    // Only authoritative scope/death/pose facts may enter; this does not control a ship.
    public sealed class DeathSpectatorCameraPolicy
    {
        SpectatorScope scope;
        V3 deathPosition;
        Q4 chaseRotation;
        int killerId, killSlot, killerSpawn, spectatorIndex;
        long killerOrder;
        string killerName, killerHull, killerWeapon;
        double deathSeconds;
        public bool Active { get; private set; }
        public double DeathSeconds => deathSeconds;
        public int SpectatorIndex => spectatorIndex;
        public int KillSlot => killSlot;
        public int KillerId => killerId;

        public static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        public static bool Finite(V3 x) => Finite(x.X) && Finite(x.Y) && Finite(x.Z);
        public static bool Finite(Q4 q)
        {
            double lengthSquared = q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W;
            return Finite(q.X) && Finite(q.Y) && Finite(q.Z) && Finite(q.W)
                && Finite(lengthSquared) && lengthSquared > 1e-18;
        }

        public void Clear()
        {
            Active = false; scope = default; deathPosition = default; chaseRotation = Q4.Identity;
            killerId = killSlot = spectatorIndex = killerSpawn = 0; killerOrder = 0;
            killerName = killerHull = killerWeapon = null;
            deathSeconds = 0;
        }

        // Must be invoked once for an accepted own kill, or an admitted dead snapshot
        // WITH its own contemporaneous authoritative position; a missing death position
        // cannot be synthesized from the current (potentially stale) predicted ship.
        public bool Begin(SpectatorScope acceptedScope, bool acceptedOwnDeath, V3 acceptedDeathPosition,
            Q4 ownRotation, int acceptedKillerId, int acceptedKillSlot,
            long acceptedKillerOrder, int acceptedKillerSpawn, string acceptedKillerName, string acceptedKillerHull, string acceptedKillerWeapon,
            Q4? admittedKillerOrientation)
        {
            Clear();
            if (!acceptedOwnDeath || !acceptedScope.Valid || !Finite(acceptedDeathPosition)
                || !Finite(ownRotation)) return false;
            scope = acceptedScope; deathPosition = acceptedDeathPosition;
            killerId = acceptedKillerId > 0 && acceptedKillerId != acceptedScope.OwnShip
                && acceptedKillerOrder > 0 && acceptedKillerSpawn >= 0 ? acceptedKillerId : 0;
            killerOrder = killerId > 0 ? acceptedKillerOrder : 0;
            killerSpawn = killerId > 0 ? acceptedKillerSpawn : -1;
            killSlot = acceptedKillSlot;
            // Browser specQ starts at own ship, then copies the known killer's q.
            chaseRotation = admittedKillerOrientation.HasValue && killerId > 0
                && Finite(admittedKillerOrientation.Value) ? admittedKillerOrientation.Value.Normalized : ownRotation.Normalized;
            killerName = killerId > 0 ? acceptedKillerName : null;
            killerHull = killerId > 0 ? acceptedKillerHull : null;
            killerWeapon = killerId > 0 ? acceptedKillerWeapon : null;
            Active = true;
            return true;
        }

        // Click/A or RT only after host verifies dead match+canvas/HUD, no menu,
        // overlay, freecam, keyboard capture, or input owner. Source increments even
        // with zero teammates and immediately ends the killer-preference window.
        public void Click(bool admitted)
        {
            if (!Active || !admitted) return;
            if (spectatorIndex == int.MaxValue) spectatorIndex = 0; // bounded lifetime
            else spectatorIndex++;
            if (deathSeconds < 4.5) deathSeconds = 4.5;
        }

        // dt comes from original frame clock (min(.05, raw)||.016). sceneSeconds is
        // original G.t, accumulated since the match began, NOT time since death.
        // CameraPosition is the last rendered camera in server/wire coordinates.
        public SpectatorFrame Frame(SpectatorScope current, bool ownAlive, bool matchActive,
            double dt, double sceneSeconds, V3 cameraPosition,
            IReadOnlyList<SpectatorActor> currentActors)
        {
            if (!Active) return default;
            if (!matchActive || ownAlive || !current.Valid || !scope.Same(current))
            { Clear(); return default; }
            if (!Finite(dt) || dt < 0 || dt > .05 + 1e-7 || !Finite(sceneSeconds)
                || !Finite(cameraPosition)) return default; // invalid frame cannot advance facts
            if (dt == 0) dt = .016; // browser Math.min(.05, raw)||.016
            deathSeconds += dt; // _partB.js advances before camUpdate
            SpectatorActor? target = Target(currentActors);
            bool killerCurrent = KillerCurrent(currentActors);
            string killedBy = killerCurrent && !string.IsNullOrEmpty(killerName) && deathSeconds < 4.5
                ? KilledBy() : "";
            if (deathSeconds < 1.2 || !target.HasValue)
            {
                double a = sceneSeconds * .3;
                return new SpectatorFrame(true, 0,
                    deathPosition + new V3(Math.Cos(a) * 45, 16, Math.Sin(a) * 45), deathPosition,
                    Q4.Identity, killedBy);
            }
            var actor = target.Value;
            chaseRotation = ThreeSlerp(chaseRotation, actor.Rotation.Normalized, 1 - Math.Exp(-dt * 6));
            var desired = actor.Position + chaseRotation.Rotate(new V3(0, actor.Radius + 1.7,
                actor.Radius * 3.1 + 7.5));
            var position = cameraPosition + (desired - cameraPosition) * (1 - Math.Exp(-dt * 8));
            return new SpectatorFrame(false, actor.Id, position, default, chaseRotation,
                killerCurrent && actor.Id == killerId && actor.Order == killerOrder
                    && actor.Spawn == killerSpawn ? KilledBy() : string.IsNullOrEmpty(actor.Name)
                    ? "" : "Spectating " + actor.Name + " · click to switch");
        }

        // Three.js r187 Quaternion.slerp, including its linear-normalize near path;
        // the generic Q4.Slerp does not match the exact browser cutoff/math.
        static Q4 ThreeSlerp(Q4 a, Q4 b, double t)
        {
            double dot = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W;
            if (dot < 0)
            {
                b = new Q4(-b.X, -b.Y, -b.Z, -b.W);
                dot = -dot;
            }
            double s = 1 - t;
            if (dot < .9995)
            {
                double theta = Math.Acos(Math.Min(1, dot)), sin = Math.Sin(theta);
                s = Math.Sin(s * theta) / sin;
                t = Math.Sin(t * theta) / sin;
                return new Q4(a.X * s + b.X * t, a.Y * s + b.Y * t,
                    a.Z * s + b.Z * t, a.W * s + b.W * t);
            }
            return new Q4(a.X * s + b.X * t, a.Y * s + b.Y * t,
                a.Z * s + b.Z * t, a.W * s + b.W * t).Normalized;
        }

        string KilledBy()
        {
            if (string.IsNullOrEmpty(killerName)) return "";
            string label = "Killed by " + killerName;
            if (!string.IsNullOrEmpty(killerHull)) label += " · " + killerHull;
            if (!string.IsNullOrEmpty(killerWeapon)) label += " · " + killerWeapon;
            return label; // Never resolve a weapon or ship from a matching callsign.
        }

        bool KillerCurrent(IReadOnlyList<SpectatorActor> actors)
        {
            if (actors == null || killerId <= 0) return false;
            for (int i = 0; i < actors.Count; i++)
                if (actors[i].Id == killerId && actors[i].Order == killerOrder
                    && actors[i].Spawn == killerSpawn && actors[i].Current(scope)) return true;
            return false;
        }

        SpectatorActor? Target(IReadOnlyList<SpectatorActor> actors)
        {
            if (actors == null) return null;
            SpectatorActor? killer = null;
            // Source G.ships insertion order, not actor ID, callsign or dictionary
            // iteration order. Sorted AdmissionOrder survives a removed teammate.
            int mateCount = 0;
            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i];
                if (!a.Current(scope)) continue;
                if (a.Id == killerId && a.Order == killerOrder && a.Spawn == killerSpawn) killer = a;
                if (a.Team == scope.Team) mateCount++;
            }
            if (deathSeconds < 4.5 && killer.HasValue) return killer;
            if (mateCount == 0) return null;
            int chosen = spectatorIndex % mateCount;
            long prior = -1;
            int priorId = -1;
            SpectatorActor? candidate = null;
            // Small actor list. Select insertion-order rank without mutating/allocating.
            for (int rank = 0; rank <= chosen; rank++)
            {
                candidate = null;
                for (int i = 0; i < actors.Count; i++)
                {
                    var a = actors[i];
                    if (!a.Current(scope) || a.Team != scope.Team
                        || a.Order < prior || (a.Order == prior && a.Id <= priorId)) continue;
                    if (!candidate.HasValue || a.Order < candidate.Value.Order
                        || (a.Order == candidate.Value.Order && a.Id < candidate.Value.Id)) candidate = a;
                }
                if (!candidate.HasValue) return null;
                prior = candidate.Value.Order; priorId = candidate.Value.Id;
            }
            return candidate;
        }
    }
}
