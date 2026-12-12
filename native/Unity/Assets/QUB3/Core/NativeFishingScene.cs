using System;
using System.Collections.Generic;
using Qub3.Native.ProposedFishing;
using Qub3.Native.ProposedFishingRope;

namespace Qub3.Native
{
    // Same-thread accepted current Game+World+actor capture; unknown ships are NOT clear space.
    // Ships/poses are captured at each frame clock. Rock DTO reuse is separately guarded.
    public static class NativeFishingScene
    {
        public static bool TryCapture(Game game, double frameSeconds, out FishingWorldRockCapture rocks,
            out IReadOnlyList<FishingShip> ships)
        {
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
            if (!ProposedPublishedFishingWorldBridge.TryCapture(world, Scope, out rocks, out _)) return false;
            if (!TryShips(game, frameSeconds, world, own, generation, mid, epoch, spawn, out ships)) return false;
            if (!Scope() || !rocks.IsCurrent) { ships = null; return false; }
            return true;
        }

        internal static bool TryShips(Game game, double frameSeconds, World world, RemoteShip own,
            int generation, int mid, long epoch, int spawn, out IReadOnlyList<FishingShip> ships)
        {
            ships = null;
            var captured = new List<FishingShip>();
            foreach (int id in game.Fishing.ShipIdsInOrder)
            {
                if (!game.Ships.TryGetValue(id, out var actor) || actor.Id != id
                    || actor.ScopeGeneration != generation || actor.ScopeWorldEpoch != epoch
                    || actor.ScopeMid != mid || actor.ScopeSpawn < 0
                    || !FishingMountCatalog.TrySourceRadius(actor.Hull, out double radius)) return false;
                if (id == game.You)
                {
                    if (!ReferenceEquals(actor, own) || actor.ScopeSpawn != spawn) return false;
                    captured.Add(new FishingShip(actor, game.Predictor.State.Position,
                        radius, game.LocalAlive, false, null));
                }
                else
                {
                    // A typed latest dead flag is known absent from collision. No fake origin or zero pose.
                    if (!actor.SnapshotFlags.HasValue) return false;
                    if ((actor.SnapshotFlags.Value & 1) == 0) continue;
                    // Cloaked zero coordinates and pre-snapshot actors are unavailable, not empty.
                    if (actor.Hidden || !game.TryRemotePose(id, frameSeconds, out var pose)) return false;
                    // Browser's reconstructed newShip does not receive a decoy bit in info();
                    // do not infer decoy from human/NPC/ship name.
                    captured.Add(new FishingShip(actor, pose.P, radius, true, false, null));
                }
            }
            if (!game.FishingScopeCurrent() || !ReferenceEquals(game.World, world)
                || game.Generation != generation || game.MatchMid != mid || game.WorldEpoch != epoch
                || game.Predictor.Spawn != spawn || !game.Ships.TryGetValue(game.You, out var current)
                || !ReferenceEquals(own, current)) return false;
            ships = captured.AsReadOnly();
            return true;
        }
    }
}
