using System;
using System.Collections.Generic;
using Qub3.Native.ProposedFishing;
using Qub3.Native.ProposedFishingRope;

namespace Qub3.Native
{
    // The failure describes the first missing member in the actual all-ship scan;
    // it does not declare unknown ships clear space.
    public enum FishingShipCaptureRefusal
    {
        None, MissingOrOutOfScopeActor, UnknownHullRadius, OwnActorChanged,
        MissingRemoteSnapshot, HiddenRemoteActor, RemotePoseUnavailable, ScopeChanged,
        PostCaptureCurrentnessRejected
    }
    // Same-thread accepted current Game+World+actor capture; unknown ships are NOT clear space.
    // Ships/poses are captured at each frame clock. Rock DTO reuse is separately guarded.
    public static class NativeFishingScene
    {
        public static bool TryCapture(Game game, double frameSeconds, out FishingWorldRockCapture rocks,
            out IReadOnlyList<FishingShip> ships)
            => TryCapture(game, frameSeconds, out rocks, out ships, out _);

        // Returns the reason from the SAME capture attempt, never a second probe.
        public static bool TryCapture(Game game, double frameSeconds, out FishingWorldRockCapture rocks,
            out IReadOnlyList<FishingShip> ships, out WorldRockFailure worldFailure)
            => TryCapture(game, frameSeconds, out rocks, out ships, out worldFailure, out _, out _);

        public static bool TryCapture(Game game, double frameSeconds, out FishingWorldRockCapture rocks,
            out IReadOnlyList<FishingShip> ships, out WorldRockFailure worldFailure,
            out FishingShipCaptureRefusal shipFailure, out int shipId)
        {
            worldFailure = WorldRockFailure.None;
            shipFailure = FishingShipCaptureRefusal.None; shipId = -1;
            rocks = null; ships = null;
            if (game == null || !game.FishingScopeCurrent() || game.World.DeclaredBodyCount < 0
                || !game.Ships.TryGetValue(game.You, out var own)) return false;
            var world = game.World;
            int generation = game.Generation, mid = game.MatchMid, spawn = game.Predictor.Spawn;
            long epoch = game.WorldEpoch;
            bool Scope() => game.FishingScopeCurrent() && ReferenceEquals(game.World, world)
                && game.Generation == generation && game.MatchMid == mid && game.WorldEpoch == epoch
                && game.Predictor.Spawn == spawn && game.Ships.TryGetValue(game.You, out var current)
                && ReferenceEquals(own, current);
            if (!ProposedPublishedFishingWorldBridge.TryCapture(world, Scope, out rocks, out worldFailure)) return false;
            if (!TryShips(game, frameSeconds, world, own, generation, mid, epoch, spawn,
                out ships, out shipFailure, out shipId)) return false;
            if (!Scope() || !rocks.IsCurrent)
            {
                ships = null; shipFailure = FishingShipCaptureRefusal.PostCaptureCurrentnessRejected;
                return false;
            }
            return true;
        }

        static bool Refuse(out FishingShipCaptureRefusal failure, out int failedId,
            FishingShipCaptureRefusal reason, int id)
        { failure = reason; failedId = id; return false; }

        internal static bool TryShips(Game game, double frameSeconds, World world, RemoteShip own,
            int generation, int mid, long epoch, int spawn, out IReadOnlyList<FishingShip> ships)
            => TryShips(game, frameSeconds, world, own, generation, mid, epoch, spawn,
                out ships, out _, out _);

        internal static bool TryShips(Game game, double frameSeconds, World world, RemoteShip own,
            int generation, int mid, long epoch, int spawn, out IReadOnlyList<FishingShip> ships,
            out FishingShipCaptureRefusal failure, out int failedId)
        {
            ships = null; failure = FishingShipCaptureRefusal.None; failedId = -1;
            var captured = new List<FishingShip>();
            foreach (int id in game.Fishing.ShipIdsInOrder)
            {
                if (!game.Ships.TryGetValue(id, out var actor) || actor.Id != id
                    || actor.ScopeGeneration != generation || actor.ScopeWorldEpoch != epoch
                    || actor.ScopeMid != mid || actor.ScopeSpawn < 0)
                    return Refuse(out failure, out failedId, FishingShipCaptureRefusal.MissingOrOutOfScopeActor, id);
                if (!FishingMountCatalog.TrySourceRadius(actor.Hull, out double radius))
                    return Refuse(out failure, out failedId, FishingShipCaptureRefusal.UnknownHullRadius, id);
                if (id == game.You)
                {
                    if (!ReferenceEquals(actor, own) || actor.ScopeSpawn != spawn)
                        return Refuse(out failure, out failedId, FishingShipCaptureRefusal.OwnActorChanged, id);
                    captured.Add(new FishingShip(actor, game.Predictor.State.Position,
                        radius, game.LocalAlive, false, null));
                }
                else
                {
                    // A typed latest dead flag is known absent from collision. No fake origin or zero pose.
                    if (!actor.SnapshotFlags.HasValue)
                        return Refuse(out failure, out failedId, FishingShipCaptureRefusal.MissingRemoteSnapshot, id);
                    if ((actor.SnapshotFlags.Value & 1) == 0) continue;
                    // Cloaked zero coordinates and pre-snapshot actors are unavailable, not empty.
                    if (actor.Hidden) return Refuse(out failure, out failedId, FishingShipCaptureRefusal.HiddenRemoteActor, id);
                    if (!game.TryRemotePose(id, frameSeconds, out var pose))
                        return Refuse(out failure, out failedId, FishingShipCaptureRefusal.RemotePoseUnavailable, id);
                    // Browser's reconstructed newShip does not receive a decoy bit in info();
                    // do not infer decoy from human/NPC/ship name.
                    captured.Add(new FishingShip(actor, pose.P, radius, true, false, null));
                }
            }
            if (!game.FishingScopeCurrent() || !ReferenceEquals(game.World, world)
                || game.Generation != generation || game.MatchMid != mid || game.WorldEpoch != epoch
                || game.Predictor.Spawn != spawn || !game.Ships.TryGetValue(game.You, out var current)
                || !ReferenceEquals(own, current))
                return Refuse(out failure, out failedId, FishingShipCaptureRefusal.ScopeChanged, game.You);
            ships = captured.AsReadOnly();
            return true;
        }
    }
}
