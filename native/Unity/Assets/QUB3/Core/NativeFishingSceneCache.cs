using System;
using System.Collections.Generic;
using Qub3.Native.ProposedFishingRope;

namespace Qub3.Native
{
    /// <summary>
    /// Per-presentation-owner, same-thread cache. Only immutable world DTOs/voxel indexes
    /// survive a draw. Every draw revalidates the FULL packed/occupancy/public metadata
    /// scan; current ship identities, poses and predictor position are captured anew.
    /// An accepted world/edit writer changes its non-ABA witness and rebuilds the DTO.
    /// A failed full scan with unchanged witnesses is terminal, even if a public field
    /// is restored: a direct public edit is NOT an approved writer revision.
    /// The Unity owner must Retire on world/generation/MID/epoch/spawn/owner change.
    /// </summary>
    public sealed class NativeFishingSceneCache
    {
        FishingWorldRockCapture capture;
        Game owner;
        World world;
        RemoteShip own;
        int generation, mid, spawn;
        long epoch;
        object worldWitness, editsWitness;
        bool poisoned;

        public void Retire()
        {
            capture?.Retire(); capture = null;
            owner = null; world = null; own = null;
            worldWitness = editsWitness = null;
            poisoned = true;
        }

        public bool TryFrame(Game game, double frameSeconds, out FishingWorldRockCapture rocks,
            out IReadOnlyList<FishingRock> currentRocks, out IReadOnlyList<FishingShip> ships)
        {
            rocks = null; currentRocks = null; ships = null;
            if (game == null) { Retire(); return false; }
            var currentWorld = game.World;
            bool ownKnown = game.Ships.TryGetValue(game.You, out var currentOwn);
            // This instance is owned by ONE presentation view and ONE Game. A different
            // Game/world/epoch must be retired explicitly, not inherited by matching IDs.
            if (owner != null && (!ReferenceEquals(owner, game) || !ReferenceEquals(world, currentWorld)
                || generation != game.Generation || mid != game.MatchMid || epoch != game.WorldEpoch
                || spawn != game.Predictor.Spawn || !ownKnown || !ReferenceEquals(own, currentOwn)))
            { Retire(); return false; }
            if (!ownKnown || !game.FishingScopeCurrent() || currentWorld.DeclaredBodyCount < 0) return false;
            bool changed = !ReferenceEquals(worldWitness, currentWorld.ChangeWitness)
                || !ReferenceEquals(editsWitness, currentWorld.Edits.ChangeWitness);
            if (capture == null || changed)
            {
                if (capture != null) capture.Retire();
                capture = null;
                // An accepted writer retires the old index, including edit+undo ABA.
                // On an unchanged witness, never revive a failed public metadata guard.
                if (poisoned && !changed) return false;
                poisoned = false;
                if (!NativeFishingScene.TryCapture(game, frameSeconds, out capture, out ships))
                {
                    // Unknown ship/pose can become known on a later authoritative snapshot.
                    // A failed world capture cannot be used, but is not evidence of a
                    // persistent invalidity before any successful published capture.
                    capture?.Retire(); capture = null; return false;
                }
                owner = game; world = currentWorld; own = currentOwn;
                generation = game.Generation; mid = game.MatchMid;
                epoch = game.WorldEpoch; spawn = game.Predictor.Spawn;
                worldWitness = currentWorld.ChangeWitness;
                editsWitness = currentWorld.Edits.ChangeWitness;
            }
            else if (!NativeFishingScene.TryShips(game, frameSeconds, world, own,
                generation, mid, epoch, spawn, out ships))
            { ships = null; return false; }
            if (!capture.TryGetRocks(out currentRocks, out _))
            { poisoned = true; capture.Retire(); ships = null; return false; }
            rocks = capture;
            return true;
        }
    }
}
