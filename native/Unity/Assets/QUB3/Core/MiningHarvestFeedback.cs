using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // No authority: these inputs are supplied by the Game owner around an actual
    // accepted World.Mine(vx) call, never by raycast/HUD or client commands.
    public readonly struct MiningHarvestScope : IEquatable<MiningHarvestScope>
    {
        public readonly int Generation, MatchMid, Spawn;
        public readonly long WorldEpoch;
        public MiningHarvestScope(int generation, long worldEpoch, int matchMid, int spawn)
        { Generation = generation; WorldEpoch = worldEpoch; MatchMid = matchMid; Spawn = spawn; }
        public bool Valid => Generation > 0 && WorldEpoch >= 0 && MatchMid >= 0 && Spawn >= 0;
        public bool Equals(MiningHarvestScope other) => Generation == other.Generation
            && WorldEpoch == other.WorldEpoch && MatchMid == other.MatchMid && Spawn == other.Spawn;
        public override bool Equals(object other) => other is MiningHarvestScope x && Equals(x);
        public override int GetHashCode() => (Generation * 397) ^ WorldEpoch.GetHashCode()
            ^ (MatchMid * 31) ^ Spawn;
    }

    public readonly struct MiningHarvestBefore
    {
        public readonly MiningHarvestScope Scope;
        public readonly int FieldId, VoxelIndex, MinerId, Material;
        public readonly bool OwnMiner;
        public readonly V3 WorldPoint; // frozen BEFORE World.Mine removes the voxel
        public readonly object WorldIdentity, FieldIdentity, BeforeWriter;
        internal MiningHarvestBefore(MiningHarvestScope scope, int fieldId, int voxelIndex,
            int minerId, bool ownMiner, int material, V3 point,
            object world, object field, object writer)
        {
            Scope = scope; FieldId = fieldId; VoxelIndex = voxelIndex; MinerId = minerId;
            OwnMiner = ownMiner; Material = material; WorldPoint = point;
            WorldIdentity = world; FieldIdentity = field; BeforeWriter = writer;
        }
    }

    public readonly struct MiningHarvestCut
    {
        public readonly MiningHarvestScope Scope;
        public readonly int FieldId, VoxelIndex, MinerId, Material;
        public readonly bool OwnMiner;
        public readonly V3 WorldPoint;
        public readonly object WorldIdentity, FieldIdentity, WriterWitness;
        internal MiningHarvestCut(MiningHarvestBefore before, object writer)
        {
            Scope = before.Scope; FieldId = before.FieldId; VoxelIndex = before.VoxelIndex;
            MinerId = before.MinerId; Material = before.Material; OwnMiner = before.OwnMiner;
            WorldPoint = before.WorldPoint; WorldIdentity = before.WorldIdentity;
            FieldIdentity = before.FieldIdentity; WriterWitness = writer;
        }
    }

    public readonly struct MiningHarvestParticle
    {
        public readonly V3 Position, Velocity;
        public readonly double Life, Size, Drag;
        public readonly int ColorHex;
        public MiningHarvestParticle(V3 position, V3 velocity, double life, double size, int colorHex)
        { Position = position; Velocity = velocity; Life = life; Size = size; Drag = 1.5; ColorHex = colorHex; }
    }

    public static class MiningHarvestFeedback
    {
        // Source: shared.js AST_V and public/_partA.js ORE_HEX. Unmapped valid hulk
        // material4 is fallback teal, never a fabricated ore reward.
        public const double AsteroidVoxelSize = 1.5;
        public const int FallbackColor = 0x5ff7e6;
        public const int ParticleCapacity = 128;
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
        public static int Color(int material)
        {
            switch (material)
            {
                case 0: return 0x9a8f84;
                case 1: return 0x5ff7e6;
                case 2: return 0xff8c33;
                case 3: return 0xb45cff;
                default: return FallbackColor; // source ORE_HEX[lum] || 0x5ff7e6
            }
        }
        public static int Count(bool lowQuality) => lowQuality ? 3 : 7;

        // Caller must first get the *current real* SectorVoxelEdits.Field and its
        // matching Body.Position, no fieldID→rock-center fallback. IReadOnlyList is
        // used solely to snapshot packed bytes before the authoritative mutation.
        public static bool TryBefore(MiningHarvestScope scope, int fieldId, int voxelIndex,
            int minerId, int ownId, V3 fieldCenter, IReadOnlyList<int> packed,
            bool fieldCurrent, bool alreadyRemoved, object worldIdentity,
            object fieldIdentity, object beforeWriter, out MiningHarvestBefore before)
        {
            before = default;
            if (!scope.Valid || fieldId < 0 || voxelIndex < 0 || minerId < 0 || ownId < 0
                || packed == null || packed.Count == 0 || (packed.Count & 3) != 0
                || voxelIndex >= packed.Count / 4 || !fieldCurrent || alreadyRemoved
                || worldIdentity == null || fieldIdentity == null || beforeWriter == null
                || !Finite(fieldCenter)) return false;
            int i = voxelIndex * 4;
            int x = packed[i], y = packed[i + 1], z = packed[i + 2], material = packed[i + 3];
            // Strict parser allows asteroid materials0..3 and hulk fallback4.
            if (x < -128 || x > 127 || y < -128 || y > 127 || z < -128 || z > 127
                || material < 0 || material > 4) return false;
            V3 point = new V3(fieldCenter.X + x * AsteroidVoxelSize,
                fieldCenter.Y + y * AsteroidVoxelSize, fieldCenter.Z + z * AsteroidVoxelSize);
            if (!Finite(point)) return false;
            before = new MiningHarvestBefore(scope, fieldId, voxelIndex, minerId,
                minerId == ownId, material, point, worldIdentity, fieldIdentity, beforeWriter);
            return true;
        }

        public static bool TryAfter(MiningHarvestBefore before, MiningHarvestScope current,
            object currentWorld, object currentField, object afterWriter,
            bool changed, bool nowRemoved, out MiningHarvestCut cut)
        {
            cut = default;
            if (!before.Scope.Valid || !current.Valid || !before.Scope.Equals(current)
                || !changed || !nowRemoved || before.WorldIdentity == null
                || before.FieldIdentity == null || afterWriter == null
                || !ReferenceEquals(before.WorldIdentity, currentWorld)
                || !ReferenceEquals(before.FieldIdentity, currentField)
                || ReferenceEquals(before.BeforeWriter, afterWriter)) return false;
            cut = new MiningHarvestCut(before, afterWriter);
            return true;
        }

        // Source spawnP: independent uniform components [-1,1]×9; life .5..1,
        // size .5..9, drag1.5. Random values come from host's visual RNG only.
        public static bool TryParticle(MiningHarvestCut cut, double dx, double dy, double dz,
            double life, double size, out MiningHarvestParticle particle)
        {
            particle = default;
            if (cut.WorldIdentity == null || cut.WriterWitness == null || !Finite(cut.WorldPoint)
                || !Finite(dx) || !Finite(dy) || !Finite(dz) || !Finite(life) || !Finite(size)
                || dx < 0 || dx > 1 || dy < 0 || dy > 1 || dz < 0 || dz > 1
                || life < 0 || life > 1 || size < 0 || size > 1) return false;
            particle = new MiningHarvestParticle(cut.WorldPoint,
                new V3((dx * 2 - 1) * 9, (dy * 2 - 1) * 9, (dz * 2 - 1) * 9),
                .5 + life * .5, .5 + size * .4, Color(cut.Material));
            return true;
        }
    }
}
