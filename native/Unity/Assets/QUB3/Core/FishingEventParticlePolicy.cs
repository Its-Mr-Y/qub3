using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Input is an ALREADY ADMITTED event from Game, not a packet parser or a grant.
    // Host must capture the fb hook BEFORE any line-clear; fc coordinates come only from the packet.
    public sealed class FishingEventParticlePolicy
    {
        public const int Capacity = 1600; // original _partA.js PMAX; quality cap is host-owned
        public const int SplashColor = 0xbff6ff;
        public readonly struct Scope : IEquatable<Scope>
        {
            public readonly int Generation, Mid, Spawn;
            public readonly long Epoch;
            public Scope(int generation, long epoch, int mid, int spawn)
            { Generation = generation; Epoch = epoch; Mid = mid; Spawn = spawn; }
            public bool Equals(Scope other) => Generation == other.Generation && Epoch == other.Epoch
                && Mid == other.Mid && Spawn == other.Spawn;
        }
        public readonly struct Burst
        {
            public readonly V3 Origin;
            public readonly int[] Colors;
            public readonly int Count;
            public readonly double SpeedMin, SpeedMax, LifeMin, LifeMax, SizeMin, SizeMax, Drag;
            public readonly bool NormalizeDirection;
            internal Burst(V3 origin, int[] colors, int count, double speedMin, double speedMax,
                double lifeMin, double lifeMax, double sizeMin, double sizeMax, double drag, bool normalize)
            {
                Origin = origin; Colors = colors; Count = count; SpeedMin = speedMin; SpeedMax = speedMax;
                LifeMin = lifeMin; LifeMax = lifeMax; SizeMin = sizeMin; SizeMax = sizeMax;
                Drag = drag; NormalizeDirection = normalize;
            }
        }
        // Source shared.js FISH[id].c, including junk; no invented fallback color.
        static readonly IReadOnlyDictionary<string, int[]> Palette = new Dictionary<string, int[]>(StringComparer.Ordinal)
        {
            { "haven_crumbpod", new[] { 0xc5a679, 0x615447 } },
            { "haven_pillowfin", new[] { 0xe2cfac, 0xa88870 } },
            { "haven_buttonwhorl", new[] { 0xd9c88b, 0x666d79, 0xfff1bb } },
            { "haven_peachskip", new[] { 0xdca18a, 0x796856 } },
            { "haven_lintbell", new[] { 0xc8c2ba, 0x807888 } },
            { "haven_teacrest", new[] { 0xc9b17b, 0xf1ddae } },
            { "haven_mittenray", new[] { 0xa7b19a, 0x596451 } },
            { "haven_nubbock", new[] { 0xb9a190, 0x6f5c50 } },
            { "haven_lanternloaf", new[] { 0xd9bd73, 0xfff0b4, 0x86794f } },
            { "haven_apronwing", new[] { 0xc2b4cc, 0xf0d6b7 } },
            { "haven_velvetknuckle", new[] { 0x9c829c, 0xdcc9bd } },
            { "haven_porchback", new[] { 0xbda17a, 0x736b58, 0xead59b } },
            { "drift_rivetgill", new[] { 0x8c7566, 0xb8a598 } },
            { "drift_crookmantle", new[] { 0x73644f, 0xb28b45 } },
            { "drift_sootspindle", new[] { 0x494b50, 0xa8a18b } },
            { "drift_latchling", new[] { 0x927c55, 0x484d4c } },
            { "drift_tarnishsail", new[] { 0xaaa18a, 0x605956 } },
            { "drift_shimgrazer", new[] { 0x9e826d, 0x535b64 } },
            { "drift_gasketcoil", new[] { 0x67716b, 0xb0a889 } },
            { "drift_offsetdrum", new[] { 0x80624c, 0xc09850, 0x4c4f57 } },
            { "drift_chimneyfrond", new[] { 0x6e776b, 0xa3a38a } },
            { "drift_mottlefork", new[] { 0x8f8b70, 0x555261 } },
            { "drift_pleatstalker", new[] { 0x8d786b, 0xbeb49c } },
            { "drift_keelwander", new[] { 0x5b6265, 0x94775b, 0xb39663 } },
            { "rim_hushkite", new[] { 0x30323e, 0x8a5cff } },
            { "rim_rednotch", new[] { 0x8a1f2b, 0x4e4550 } },
            { "rim_veilcomb", new[] { 0x8a5cff, 0x4b415e } },
            { "rim_siltprism", new[] { 0x71434b, 0xa13344, 0x3d3a48 } },
            { "rim_palesocket", new[] { 0xb5abbf, 0x8a5cff, 0x484253 } },
            { "rim_foldmorrow", new[] { 0x5b4654, 0x8a1f2b } },
            { "rim_needlechoir", new[] { 0x8a5cff, 0x797187, 0x34343f } },
            { "rim_umberscreen", new[] { 0x58434a, 0x8a1f2b, 0xb997a3 } },
            { "rim_hollowbead", new[] { 0x8a5cff, 0x474254 } },
            { "rim_stillcairn", new[] { 0x746776, 0x8a1f2b, 0x383644 } },
            { "rim_vesperglass", new[] { 0xa99cbe, 0x8a5cff, 0x51485e } },
            { "rim_farwake", new[] { 0x8a1f2b, 0x8a5cff, 0x292a36 } },
            { "junk_cargo_tab", new[] { 0xd7c9a5, 0x68635a } },
            { "junk_bent_clip", new[] { 0x96918b, 0x655e56 } },
            { "junk_packing_block", new[] { 0xd6c9b0, 0x8d7967 } },
            { "junk_blind_gauge", new[] { 0x726a5d, 0x282e32 } },
            { "junk_frayed_sleeve", new[] { 0x8b7767, 0x49484d } },
            { "junk_loose_spacer", new[] { 0x9e7458, 0x626166 } },
            { "junk_blank_marker", new[] { 0x383541, 0x8a5cff } },
            { "junk_split_shroud", new[] { 0x8a1f2b, 0x4b4751 } },
            { "junk_empty_mount", new[] { 0x34323c, 0x8a5cff } },
        };
        Scope scope;
        bool bound;
        long lastOrdinal;
        public void Retire() { bound = false; lastOrdinal = -1; }
        public void Bind(Scope current)
        {
            if (bound && scope.Equals(current)) return; // repeated frame bind must not replay an event
            scope = current; lastOrdinal = -1; bound = true;
        }
        public bool IsBoundTo(Scope received) => bound && scope.Equals(received);
        bool Admit(Scope received, long ordinal, bool currentScope)
            => bound && currentScope && scope.Equals(received) && ordinal >= 0 && ordinal > lastOrdinal;
        static bool Finite(V3 p) => !double.IsNaN(p.X) && !double.IsNaN(p.Y) && !double.IsNaN(p.Z)
            && !double.IsInfinity(p.X) && !double.IsInfinity(p.Y) && !double.IsInfinity(p.Z)
            && Math.Abs(p.X) <= 10000000 && Math.Abs(p.Y) <= 10000000 && Math.Abs(p.Z) <= 10000000;
        // actor/line endpoint must still be the same admitted identity in this event scope.
        public bool TrySplash(Scope received, long ordinal, bool currentScope, bool admittedActor,
            bool sameLineOwner, V3? preClearHook, bool strong, out Burst burst)
        {
            burst = default;
            if (!Admit(received, ordinal, currentScope) || !admittedActor || !sameLineOwner
                || !preClearHook.HasValue || !Finite(preClearHook.Value)) return false;
            lastOrdinal = ordinal;
            burst = new Burst(preClearHook.Value, new[] { SplashColor }, strong ? 12 : 6,
                strong ? 12 : 5, strong ? 12 : 5, .3, .7, .3, .6, 1.5, false);
            return true;
        }
        // Browser fc emits even when actor was removed; never infer catch/keep/tag from effects.
        public bool TryCatch(Scope received, long ordinal, bool currentScope, string species,
            V3 receivedPoint, out Burst burst)
        {
            burst = default;
            if (!Admit(received, ordinal, currentScope) || !Finite(receivedPoint)
                || species == null || !Palette.TryGetValue(species, out var colors)) return false;
            lastOrdinal = ordinal;
            burst = new Burst(receivedPoint, (int[])colors.Clone(), 18, 6, 20, .4, 1, .4, 1, 1.2, true);
            return true;
        }
    }
}
