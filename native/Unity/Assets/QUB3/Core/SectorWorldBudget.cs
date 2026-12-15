using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    /// <summary>
    /// Admission counters for one atomic streamed world, not a geometry assembler.
    /// Call before retaining data; on failure discard the pending world and Reset.
    /// All voxel lengths/offsets are integer counts (four integers per cell).
    /// Not thread safe. Does not validate JSON types, coordinates or sector identity.
    /// </summary>
    public sealed class SectorWorldBudget
    {
        sealed class BodyBudget
        {
            public bool IsVoxel;
            public int Expected, Received;
        }

        readonly Dictionary<int, BodyBudget> bodies = new Dictionary<int, BodyBudget>();
        readonly int maxBodies, maxBodyIntegers, maxWorldIntegers, maxChunkIntegers;
        readonly int maxChunks, maxMetadataBytes, maxGates, maxClouds;
        int mid, expectedBodies, expectedIntegers;

        public bool IsActive { get; private set; }
        public bool IsReady { get; private set; }
        public bool IsFaulted { get; private set; }
        public int BodyCount => bodies.Count;
        public int ChunkCount { get; private set; }
        public int VoxelIntegerCount { get; private set; }
        public int CellCount => VoxelIntegerCount / 4;
        public int MetadataBytes { get; private set; }

        /// <summary>
        /// Defaults retain the existing 512-body/2M-integer body/4096-integer frame
        /// caps. World caps also cover the original Rim generator (4,108,104 integers).
        /// Metadata means encoded UTF-8 bytes, including gates/clouds/body headers;
        /// the caller must supply their actual sizes and cap transport frames too.
        /// </summary>
        public SectorWorldBudget(
            int maxBodies = 512,
            int maxVoxelIntegersPerBody = 2000000,
            int maxVoxelIntegersPerWorld = 8000000,
            int maxIntegersPerChunk = 4096,
            int maxChunks = 8192,
            int maxMetadataBytes = 262144,
            int maxGates = 16,
            int maxClouds = 32)
        {
            Positive(maxBodies, nameof(maxBodies));
            QuadLimit(maxVoxelIntegersPerBody, nameof(maxVoxelIntegersPerBody));
            QuadLimit(maxVoxelIntegersPerWorld, nameof(maxVoxelIntegersPerWorld));
            QuadLimit(maxIntegersPerChunk, nameof(maxIntegersPerChunk));
            Positive(maxChunks, nameof(maxChunks));
            Nonnegative(maxMetadataBytes, nameof(maxMetadataBytes));
            Nonnegative(maxGates, nameof(maxGates));
            Nonnegative(maxClouds, nameof(maxClouds));
            this.maxBodies = maxBodies;
            maxBodyIntegers = maxVoxelIntegersPerBody;
            maxWorldIntegers = maxVoxelIntegersPerWorld;
            maxChunkIntegers = maxIntegersPerChunk;
            this.maxChunks = maxChunks;
            this.maxMetadataBytes = maxMetadataBytes;
            this.maxGates = maxGates;
            this.maxClouds = maxClouds;
        }

        static void Positive(int value, string name)
        {
            if (value <= 0)
                throw new ArgumentOutOfRangeException(name);
        }

        static void Nonnegative(int value, string name)
        {
            if (value < 0)
                throw new ArgumentOutOfRangeException(name);
        }

        static void QuadLimit(int value, string name)
        {
            if (value <= 0 || value % 4 != 0)
                throw new ArgumentOutOfRangeException(name);
        }

        /// <summary>Reset on every match, disconnect and socket generation change.</summary>
        public void Reset()
        {
            bodies.Clear();
            IsActive = IsReady = IsFaulted = false;
            ChunkCount = VoxelIntegerCount = MetadataBytes = 0;
            mid = 0;
            expectedBodies = expectedIntegers = -1;
        }

        void Fail(string message)
        {
            Reset();
            IsFaulted = true;
            throw new InvalidOperationException(message);
        }

        void RequireActive(int matchId)
        {
            if (!IsActive || IsReady || IsFaulted)
                Fail("World data outside begin/end");
            if (matchId != mid)
                Fail("World match mismatch");
        }

        int AddBounded(int current, int amount, int limit, string message)
        {
            // Use checked even with caller-selected limits near Int32.MaxValue.
            int next;
            try
            {
                next = checked(current + amount);
            }
            catch (OverflowException)
            {
                Fail(message);
                return 0; // Fail always throws.
            }
            if (amount < 0 || next > limit)
                Fail(message);
            return next;
        }

        /// <summary>
        /// Start after an explicit Reset (or construction). Optional expected counts
        /// are -1 when the wire does not declare them. Without them a valid shortened
        /// prefix followed by end is not distinguishable from a complete legacy world.
        /// The caller separately checks matchId against the authoritative match.
        /// </summary>
        public void Begin(
            int matchId,
            int gateCount,
            int cloudCount,
            int metadataBytes,
            int expectedBodies = -1,
            int expectedVoxelIntegers = -1)
        {
            if (IsActive || IsReady || IsFaulted)
                Fail("Reset required before world begin");
            if (gateCount < 0 || gateCount > maxGates || cloudCount < 0 || cloudCount > maxClouds)
                Fail("World gate/cloud limit");
            if (expectedBodies < -1 || expectedBodies > maxBodies)
                Fail("Invalid expected world body count");
            if (expectedVoxelIntegers < -1 || expectedVoxelIntegers > maxWorldIntegers
                || (expectedVoxelIntegers >= 0 && expectedVoxelIntegers % 4 != 0))
                Fail("Invalid expected world voxel count");
            int bytes = AddBounded(0, metadataBytes, maxMetadataBytes, "World metadata limit");
            mid = matchId;
            this.expectedBodies = expectedBodies;
            expectedIntegers = expectedVoxelIntegers;
            MetadataBytes = bytes;
            IsActive = true;
        }

        /// <summary>Account additional non-voxel metadata before retaining it.</summary>
        public void AddMetadata(int matchId, int byteCount)
        {
            RequireActive(matchId);
            MetadataBytes = AddBounded(MetadataBytes, byteCount, maxMetadataBytes, "World metadata limit");
        }

        /// <summary>
        /// Admit a unique wire body id (not source hulk/asteroid id). Expected voxel
        /// count is optional for voxel bodies; non-voxel bodies may only declare 0/-1.
        /// Metadata bytes should include the encoded body frame, not voxel payloads.
        /// </summary>
        public void AddBody(
            int matchId,
            int bodyId,
            bool isVoxel,
            int expectedVoxelIntegers = -1,
            int metadataBytes = 0)
        {
            RequireActive(matchId);
            if (bodyId < 0 || bodies.ContainsKey(bodyId))
                Fail("Invalid or duplicate world body id");
            if (bodies.Count >= maxBodies || (expectedBodies >= 0 && bodies.Count >= expectedBodies))
                Fail("World body limit");
            if (expectedVoxelIntegers < -1 || expectedVoxelIntegers > maxBodyIntegers
                || (expectedVoxelIntegers >= 0 && expectedVoxelIntegers % 4 != 0)
                || (!isVoxel && expectedVoxelIntegers > 0) || (isVoxel && expectedVoxelIntegers == 0))
                Fail("Invalid expected body voxel count");
            int bytes = AddBounded(MetadataBytes, metadataBytes, maxMetadataBytes, "World metadata limit");
            bodies.Add(bodyId, new BodyBudget { IsVoxel = isVoxel, Expected = expectedVoxelIntegers });
            MetadataBytes = bytes;
        }

        /// <summary>Admit a nonempty, aligned, contiguous chunk exactly once.</summary>
        public void AddChunk(int matchId, int bodyId, int integerOffset, int integerCount)
        {
            RequireActive(matchId);
            if (!bodies.TryGetValue(bodyId, out BodyBudget body) || !body.IsVoxel)
                Fail("Unknown or non-voxel world body");
            if (integerOffset < 0 || integerOffset != body.Received || integerOffset % 4 != 0
                || integerCount <= 0 || integerCount % 4 != 0 || integerCount > maxChunkIntegers)
                Fail("Invalid or noncontiguous world chunk");
            int received = AddBounded(body.Received, integerCount, maxBodyIntegers, "World body voxel limit");
            if (body.Expected >= 0 && received > body.Expected)
                Fail("World body exceeds declared voxel count");
            int total = AddBounded(VoxelIntegerCount, integerCount, maxWorldIntegers, "World total voxel limit");
            if (expectedIntegers >= 0 && total > expectedIntegers)
                Fail("World exceeds declared voxel count");
            int chunks = AddBounded(ChunkCount, 1, maxChunks, "World chunk limit");
            body.Received = received;
            VoxelIntegerCount = total;
            ChunkCount = chunks;
        }

        /// <summary>Only publish the assembled world after this succeeds.</summary>
        public void End(int matchId)
        {
            RequireActive(matchId);
            if ((expectedBodies >= 0 && bodies.Count != expectedBodies)
                || (expectedIntegers >= 0 && VoxelIntegerCount != expectedIntegers))
                Fail("Incomplete world");
            foreach (BodyBudget body in bodies.Values)
                if ((body.IsVoxel && body.Received == 0) || (body.Expected >= 0 && body.Received != body.Expected))
                    Fail("Incomplete world body");
            IsActive = false;
            IsReady = true;
        }
    }
}
