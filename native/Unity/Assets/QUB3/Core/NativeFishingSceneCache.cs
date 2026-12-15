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
    public enum FishingSceneRefusal
    {
        None, OwnerChanged, OwnUnknownOrScope, Poisoned, WorldCapture, ShipsUnknown,
        PostCaptureCurrentnessRejected, RocksRetired
    }
    public sealed class NativeFishingSceneCache
    {
        // Passive result of the latest TryFrame, not a probe or an alternate admission.
        public FishingSceneRefusal LastRefusal { get; private set; }
        public WorldRockFailure LastWorldFailure { get; private set; }
        public FishingShipCaptureRefusal LastShipFailure { get; private set; }
        public int LastFailedShipId { get; private set; } = -1;
        FishingWorldRockCapture capture;
        Game owner;
        World world;
        RemoteShip own;
        int generation, mid, spawn;
        long epoch;
        object worldWitness, attemptWitness, editsWitness;
        bool poisoned;

        public void Retire()
        {
            capture?.Retire(); capture = null;
            owner = null; world = null; own = null;
            worldWitness = attemptWitness = editsWitness = null;
            poisoned = true;
        }

        public bool TryFrame(Game game, double frameSeconds, out FishingWorldRockCapture rocks,
            out IReadOnlyList<FishingRock> currentRocks, out IReadOnlyList<FishingShip> ships)
        {
            rocks = null; currentRocks = null; ships = null;
            LastRefusal = FishingSceneRefusal.None; LastWorldFailure = WorldRockFailure.None;
            LastShipFailure = FishingShipCaptureRefusal.None; LastFailedShipId = -1;
            if (game == null) { Retire(); LastRefusal = FishingSceneRefusal.OwnUnknownOrScope; return false; }
            var currentWorld = game.World;
            bool ownKnown = game.Ships.TryGetValue(game.You, out var currentOwn);
            // This instance is owned by ONE presentation view and ONE Game. A different
            // Game/world/epoch must be retired explicitly, not inherited by matching IDs.
            if (owner != null && (!ReferenceEquals(owner, game) || !ReferenceEquals(world, currentWorld)
                || generation != game.Generation || mid != game.MatchMid || epoch != game.WorldEpoch
                || spawn != game.Predictor.Spawn || !ownKnown || !ReferenceEquals(own, currentOwn)))
            { Retire(); LastRefusal = FishingSceneRefusal.OwnerChanged; return false; }
            if (!ownKnown || !game.FishingScopeCurrent() || currentWorld.DeclaredBodyCount < 0)
            { LastRefusal = FishingSceneRefusal.OwnUnknownOrScope; return false; }
            bool acceptedWriter = !ReferenceEquals(worldWitness, currentWorld.WriterWitness);
            bool attemptedChange = !ReferenceEquals(attemptWitness, currentWorld.ChangeWitness)
                || !ReferenceEquals(editsWitness, currentWorld.Edits.ChangeWitness);
            bool changed = acceptedWriter || attemptedChange;
            if (capture == null || changed)
            {
                if (capture != null) capture.Retire();
                capture = null;
                // All attempts retire old indexes, including rejected reads. Only an
                // accepted writer can rebuild after a failed scan or rejected attempt.
                if (attemptedChange && !acceptedWriter && owner != null) poisoned = true;
                if (poisoned && !acceptedWriter)
                { LastRefusal = FishingSceneRefusal.Poisoned; return false; }
                poisoned = false;
                if (!NativeFishingScene.TryCapture(game, frameSeconds, out capture, out ships, out var worldFailure, out var shipFailure, out var shipId))
                {
                    LastWorldFailure = worldFailure;
                    LastShipFailure = shipFailure; LastFailedShipId = shipId;
                    LastRefusal = worldFailure != WorldRockFailure.None
                        ? FishingSceneRefusal.WorldCapture
                        : shipFailure == FishingShipCaptureRefusal.PostCaptureCurrentnessRejected
                        ? FishingSceneRefusal.PostCaptureCurrentnessRejected : FishingSceneRefusal.ShipsUnknown;
                    // Unknown ship/pose can become known on a later authoritative snapshot.
                    // A failed world capture cannot be used, but is not evidence of a
                    // persistent invalidity before any successful published capture.
                    capture?.Retire(); capture = null; return false;
                }
                owner = game; world = currentWorld; own = currentOwn;
                generation = game.Generation; mid = game.MatchMid;
                epoch = game.WorldEpoch; spawn = game.Predictor.Spawn;
                worldWitness = currentWorld.WriterWitness;
                attemptWitness = currentWorld.ChangeWitness;
                editsWitness = currentWorld.Edits.ChangeWitness;
            }
            else if (!NativeFishingScene.TryShips(game, frameSeconds, world, own,
                generation, mid, epoch, spawn, out ships, out var shipFailure, out var shipId))
            {
                ships = null; LastRefusal = FishingSceneRefusal.ShipsUnknown;
                LastShipFailure = shipFailure; LastFailedShipId = shipId; return false;
            }
            if (!capture.TryGetRocks(out currentRocks, out var failure))
            {
                LastRefusal = FishingSceneRefusal.RocksRetired; LastWorldFailure = failure;
                poisoned = true; capture.Retire(); ships = null; return false;
            }
            rocks = capture;
            return true;
        }
    }
}
