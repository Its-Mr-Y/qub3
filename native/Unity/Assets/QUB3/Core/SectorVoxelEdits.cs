using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Qub3.Native
{
    /// <summary>
    /// Bounded, source-indexed occupancy for authoritative asteroid vx/vr messages.
    /// This does not grant mining input, ore, XP, damage, or other client authority.
    /// Single-threaded: call on the same thread as world assembly and prediction.
    /// </summary>
    public sealed class SectorVoxelEdits
    {
        public enum EditResult
        {
            Stale,
            Pending,
            Unchanged,
            Changed,
        }

        public sealed class Field
        {
            readonly SectorVoxelEdits owner;
            readonly long epoch;
            readonly int[] packed;
            readonly HashSet<int> mined = new HashSet<int>();
            readonly HashSet<(int, int, int)> solid;
            double centeredRadius;
            V3 localMin, localMax;
            int liveCount;
            internal double CenteredRadius => centeredRadius;
            internal V3 LocalMin => localMin;
            internal V3 LocalMax => localMax;
            internal int LiveCount => liveCount;
            // Same source astRadius arithmetic, recalculated only at accepted publication
            // and changed vx/vr; never once per ray or per presentation frame.
            internal void RefreshBounds()
            {
                int live = 0;
                double maxSquared = 0;
                V3 min = new V3(), max = new V3();
                for (int vi = 0; vi < CellCount; vi++)
                {
                    if (mined.Contains(vi)) continue;
                    int k = vi * 4;
                    var p = new V3(packed[k], packed[k + 1], packed[k + 2]);
                    if (live++ == 0) min = max = p;
                    else
                    {
                        min = new V3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                        max = new V3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
                    }
                    maxSquared = Math.Max(maxSquared, p.Dot(p));
                }
                liveCount = live;
                localMin = min; localMax = max;
                centeredRadius = live > 0 ? (Math.Sqrt(maxSquared) + .6) * 1.5 : 0;
            }

            internal VoxelGravity.MassProperties GravityMass { get; }
            public int FieldId { get; }
            public int WireBodyId { get; }
            public int CellCount => packed.Length / 4;
            public IReadOnlyList<int> Packed { get; }
            public IReadOnlyCollection<int> Mined { get; }
            /// <summary>Read-only ISet adapter for existing render APIs; mutators throw.</summary>
            public ISet<int> Removed { get; }
            public IReadOnlyDictionary<(int, int, int), int> IndexByCell { get; }
            public bool IsCurrent => owner.IsValid && owner.WorldEpoch == epoch
                && owner.fields.TryGetValue(FieldId, out Field field) && ReferenceEquals(this, field);

            internal Field(SectorVoxelEdits owner, int fieldId, int wireBodyId, int[] packed,
                Dictionary<(int, int, int), int> index, HashSet<(int, int, int)> solid, string sector)
            {
                this.owner = owner;
                epoch = owner.WorldEpoch;
                FieldId = fieldId;
                WireBodyId = wireBodyId;
                this.packed = packed;
                this.solid = solid;
                GravityMass = new VoxelGravity.MassProperties(packed, sector, fieldId);
                Packed = Array.AsReadOnly(packed);
                var view = new ReadOnlyMined(mined);
                Mined = view;
                Removed = view;
                IndexByCell = new ReadOnlyDictionary<(int, int, int), int>(index);
            }

            /// <summary>Source ordinal, never the offset into the packed integer array.</summary>
            public bool IsRemoved(int cellIndex)
            {
                RequireCurrent();
                if (cellIndex < 0 || cellIndex >= CellCount)
                    throw new ArgumentOutOfRangeException(nameof(cellIndex));
                return mined.Contains(cellIndex);
            }

            public bool ContainsSolid(int x, int y, int z)
            {
                RequireCurrent();
                return solid.Contains((x, y, z));
            }

            void RequireCurrent()
            {
                if (!IsCurrent)
                    throw new InvalidOperationException("Voxel field belongs to an invalid or retired world");
            }

            internal bool SetRemoved(int cellIndex, bool removed)
            {
                bool wasRemoved = mined.Contains(cellIndex);
                int offset = cellIndex * 4;
                var cell = (packed[offset], packed[offset + 1], packed[offset + 2]);
                // The caller must not independently mutate Body.Solid after registration.
                if (solid.Contains(cell) == wasRemoved)
                    throw owner.Fail("Voxel occupancy was mutated outside authoritative edit helper");
                if (wasRemoved == removed)
                    return false;
                owner.ChangeWitness = new object();
                if (removed)
                {
                    solid.Remove(cell);
                    mined.Add(cellIndex);
                }
                else
                {
                    solid.Add(cell);
                    mined.Remove(cellIndex);
                }
                GravityMass.SetRemoved(cellIndex, removed);
                if (owner.Ready) RefreshBounds();
                return true;
            }

            internal bool UsesSolid(HashSet<(int, int, int)> other) => ReferenceEquals(solid, other);

            internal void Retire()
            {
                mined.Clear();
                solid.Clear();
            }

            // Do not expose a writable HashSet through an IReadOnlyCollection cast.
            sealed class ReadOnlyMined : IReadOnlyCollection<int>, ISet<int>
            {
                readonly HashSet<int> values;
                internal ReadOnlyMined(HashSet<int> values) { this.values = values; }
                public int Count => values.Count;
                public bool IsReadOnly => true;
                public bool Contains(int item) => values.Contains(item);
                public bool IsProperSubsetOf(IEnumerable<int> other) => values.IsProperSubsetOf(other);
                public bool IsProperSupersetOf(IEnumerable<int> other) => values.IsProperSupersetOf(other);
                public bool IsSubsetOf(IEnumerable<int> other) => values.IsSubsetOf(other);
                public bool IsSupersetOf(IEnumerable<int> other) => values.IsSupersetOf(other);
                public bool Overlaps(IEnumerable<int> other) => values.Overlaps(other);
                public bool SetEquals(IEnumerable<int> other) => values.SetEquals(other);
                public void CopyTo(int[] array, int arrayIndex) => values.CopyTo(array, arrayIndex);
                public bool Add(int item) => throw new NotSupportedException("Authoritative mined view is read-only");
                void ICollection<int>.Add(int item) => throw new NotSupportedException("Authoritative mined view is read-only");
                public bool Remove(int item) => throw new NotSupportedException("Authoritative mined view is read-only");
                public void Clear() => throw new NotSupportedException("Authoritative mined view is read-only");
                public void ExceptWith(IEnumerable<int> other) => throw new NotSupportedException("Authoritative mined view is read-only");
                public void IntersectWith(IEnumerable<int> other) => throw new NotSupportedException("Authoritative mined view is read-only");
                public void SymmetricExceptWith(IEnumerable<int> other) => throw new NotSupportedException("Authoritative mined view is read-only");
                public void UnionWith(IEnumerable<int> other) => throw new NotSupportedException("Authoritative mined view is read-only");
                public IEnumerator<int> GetEnumerator() => values.GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }
        }

        readonly int maxFields;
        readonly int maxCellsPerField;
        readonly int maxTotalCells;
        readonly int maxPendingEdits;
        readonly Dictionary<int, Field> fields = new Dictionary<int, Field>();
        readonly HashSet<int> wireBodies = new HashSet<int>();
        readonly Dictionary<(int fieldId, int cellIndex), bool> pending =
            new Dictionary<(int, int), bool>();
        int totalCells;
        long lastEpoch;
        bool active;

        // Same-thread identity for authoritative transitions, including direct Apply.
        public object ChangeWitness { get; private set; } = new object();
        public long WorldEpoch { get; private set; }
        public int MatchId { get; private set; }
        public bool Ready { get; private set; }
        public bool IsValid { get; private set; }
        public int PendingCount => pending.Count;
        public int FieldCount => fields.Count;
        public int TotalCells => totalCells;
        public string LastError { get; private set; }

        public SectorVoxelEdits(int maxFields = 512, int maxCellsPerField = 500000,
            int maxTotalCells = 2000000, int maxPendingEdits = 65536)
        {
            if (maxFields <= 0 || maxFields > 512)
                throw new ArgumentOutOfRangeException(nameof(maxFields));
            if (maxCellsPerField <= 0 || maxCellsPerField > 500000)
                throw new ArgumentOutOfRangeException(nameof(maxCellsPerField));
            if (maxTotalCells <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxTotalCells));
            if (maxPendingEdits <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxPendingEdits));
            this.maxFields = maxFields;
            this.maxCellsPerField = maxCellsPerField;
            this.maxTotalCells = maxTotalCells;
            this.maxPendingEdits = maxPendingEdits;
        }

        /// <summary>
        /// Advance a caller-owned epoch on EVERY match or socket-generation change,
        /// even if the server reuses a MID. Epochs must increase for this helper's lifetime.
        /// </summary>
        public void Begin(long worldEpoch, int matchId)
        {
            if (worldEpoch <= lastEpoch)
                throw new ArgumentOutOfRangeException(nameof(worldEpoch), "World epoch must increase");
            if (matchId < 0)
                throw new ArgumentOutOfRangeException(nameof(matchId));
            Clear();
            WorldEpoch = lastEpoch = worldEpoch;
            MatchId = matchId;
            active = IsValid = true;
        }

        /// <summary>Invalidate the current world, discard pending edits and clear attached collision sets.</summary>
        public void Clear()
        {
            ChangeWitness = new object();
            Ready = IsValid = active = false;
            foreach (var field in fields.Values)
                field.Retire();
            fields.Clear();
            wireBodies.Clear();
            pending.Clear();
            totalCells = 0;
            LastError = null;
        }

        bool Matches(long epoch, int mid) => active && epoch == WorldEpoch && mid == MatchId;

        void RequireValid()
        {
            if (!IsValid)
                throw new InvalidOperationException(LastError ?? "No valid voxel world");
        }

        InvalidOperationException Fail(string message)
        {
            ChangeWitness = new object();
            IsValid = Ready = false;
            pending.Clear();
            LastError = message;
            return new InvalidOperationException(message);
        }

        /// <summary>
        /// Register only an asteroid, once its complete authored cell stream is present.
        /// The existing collision set must contain exactly those (unmined) coordinates.
        /// Returns null for a stale epoch/MID. No incoming collection is retained except solid.
        /// </summary>
        public Field RegisterField(long epoch, int mid, int fieldId, int wireBodyId,
            IReadOnlyList<int> packed, HashSet<(int, int, int)> solid, string sector = null)
        {
            if (!Matches(epoch, mid))
                return null;
            RequireValid();
            if (Ready)
                throw Fail("Voxel field registration after world completion");
            if (fieldId < 0 || fieldId >= maxFields || wireBodyId < 0 || wireBodyId >= 512)
                throw Fail("Voxel field/body ID outside limits");
            if (fields.Count >= maxFields || fields.ContainsKey(fieldId) || wireBodies.Contains(wireBodyId))
                throw Fail("Duplicate or excess voxel field/body ID");
            if (packed == null || solid == null || packed.Count == 0 || packed.Count % 4 != 0)
                throw Fail("Invalid authored voxel stream");
            int cells = packed.Count / 4;
            if (cells > maxCellsPerField || cells > maxTotalCells - totalCells)
                throw Fail("Authored voxel cell budget exceeded");
            if (solid.Count != cells)
                throw Fail("Collision cells do not match authored voxel count");
            foreach (var existing in fields.Values)
                if (existing.UsesSolid(solid))
                    throw Fail("Collision occupancy set shared between fields");

            var copy = new int[packed.Count];
            var index = new Dictionary<(int, int, int), int>(cells);
            for (int vi = 0; vi < cells; vi++)
            {
                int offset = vi * 4;
                int x = packed[offset], y = packed[offset + 1], z = packed[offset + 2], ore = packed[offset + 3];
                // shared.js packVox stores signed Int8 coordinates, ore types 0..3.
                if (x < -128 || x > 127 || y < -128 || y > 127 || z < -128 || z > 127 || ore < 0 || ore > 3)
                    throw Fail("Voxel coordinate/material outside source format");
                var cell = (x, y, z);
                if (index.ContainsKey(cell) || !solid.Contains(cell))
                    throw Fail("Duplicate or mismatched authored voxel coordinate");
                index.Add(cell, vi);
                copy[offset] = x;
                copy[offset + 1] = y;
                copy[offset + 2] = z;
                copy[offset + 3] = ore;
            }
            foreach (var edit in pending)
                if (edit.Key.fieldId == fieldId && edit.Key.cellIndex >= cells)
                    throw Fail("Pending voxel index outside authored field");

            var field = new Field(this, fieldId, wireBodyId, copy, index, solid, sector);
            ChangeWitness = new object();
            fields.Add(fieldId, field);
            wireBodies.Add(wireBodyId);
            totalCells += cells;
            return field;
        }

        /// <summary>
        /// Feed match.mined first as removed=true, then vx/vr in received order.
        /// Before Complete, unique pending keys are coalesced to their last authoritative state.
        /// After Complete, Changed means renderer and collision must observe the same source index.
        /// Stale identities never alter or invalidate the active world.
        /// </summary>
        public EditResult Apply(long epoch, int mid, int fieldId, int cellIndex, bool removed)
        {
            if (!Matches(epoch, mid))
                return EditResult.Stale;
            RequireValid();
            if (fieldId < 0 || fieldId >= maxFields || cellIndex < 0 || cellIndex >= maxCellsPerField)
                throw Fail("Voxel edit field/index outside limits");
            bool known = fields.TryGetValue(fieldId, out Field field);
            if (known && cellIndex >= field.CellCount)
                throw Fail("Voxel edit index outside authored field");
            if (Ready)
            {
                if (!known)
                    throw Fail("Voxel edit references unknown asteroid field");
                return field.SetRemoved(cellIndex, removed) ? EditResult.Changed : EditResult.Unchanged;
            }
            var key = (fieldId, cellIndex);
            if (!pending.ContainsKey(key) && pending.Count >= maxPendingEdits)
                throw Fail("Unique pending voxel edit budget exceeded");
            if (!pending.TryGetValue(key, out bool previous) || previous != removed)
                ChangeWitness = new object();
            pending[key] = removed;
            return EditResult.Pending;
        }

        /// <summary>
        /// Validate every pending reference before changing any collision occupancy.
        /// A false return means stale identity. Malformed current data throws and latches invalid.
        /// The owning World must freeze prediction/rendering whenever this helper is not Ready.
        /// </summary>
        public bool Complete(long epoch, int mid)
        {
            if (!Matches(epoch, mid))
                return false;
            RequireValid();
            if (Ready)
                throw Fail("Duplicate voxel world completion");
            foreach (var edit in pending)
                if (!fields.TryGetValue(edit.Key.fieldId, out Field field) || edit.Key.cellIndex >= field.CellCount)
                    throw Fail("Initial mined state references unknown field/index");
            ChangeWitness = new object();
            foreach (var edit in pending)
                fields[edit.Key.fieldId].SetRemoved(edit.Key.cellIndex, edit.Value);
            pending.Clear();
            foreach (var field in fields.Values) field.RefreshBounds();
            Ready = true;
            return true;
        }

        public bool TryGetField(int fieldId, out Field field)
        {
            field = null;
            return IsValid && fields.TryGetValue(fieldId, out field);
        }
    }
}
