// PROPOSED leaf model, NOT INSTALLED. No Game/Host/input/wire/World mutation.
// Source: immutable 4411870deb114503e5ee3e1858657646dbfc76df, sourcepins.json.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Qub3.Native;

namespace Qub3.Native.Proposed
{
    // Supply only a catalog reconstructed by the pinned original shared.js oracle.
    // No built-in guessed catalog or formula-derived skill curve.
    public sealed class MiningPresentationCatalog
    {
        public readonly string SharedSha256;
        public readonly double MineRange;
        readonly string[] ores;
        readonly int[] levels;
        readonly double[] xpAt;
        readonly IReadOnlyDictionary<string, double?> craftFishRanges;
        public MiningPresentationCatalog(string sharedSha256, double mineRange,
            string[] oreNames, int[] oreLevels, double[] sourceXpAt,
            IDictionary<string, double?> sourceCraftFishRanges)
        {
            if (string.IsNullOrEmpty(sharedSha256) || sharedSha256.Length != 64
                || !Valid(mineRange) || mineRange <= 0 || oreNames == null
                || oreLevels == null || oreNames.Length != 4 || oreLevels.Length != 4
                || sourceXpAt == null || sourceXpAt.Length < 3 || sourceCraftFishRanges == null)
                throw new ArgumentException("Incomplete pinned source catalog");
            ores = (string[])oreNames.Clone(); levels = (int[])oreLevels.Clone();
            xpAt = (double[])sourceXpAt.Clone();
            for (int i = 0; i < ores.Length; i++)
                if (string.IsNullOrEmpty(ores[i]) || levels[i] < 1 || levels[i] >= xpAt.Length)
                    throw new ArgumentException("Invalid ore catalog");
            for (int i = 0; i < xpAt.Length; i++)
                if (!Valid(xpAt[i]) || xpAt[i] < 0 || i > 0 && xpAt[i] < xpAt[i-1])
                    throw new ArgumentException("Invalid original XP table");
            var ranges = new Dictionary<string, double?>(StringComparer.Ordinal);
            foreach (var pair in sourceCraftFishRanges)
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Value.HasValue
                    && (!Valid(pair.Value.Value) || pair.Value.Value <= 0))
                    throw new ArgumentException("Unknown fitted rig range");
                ranges.Add(pair.Key, pair.Value);
            }
            craftFishRanges = new ReadOnlyDictionary<string, double?>(ranges);
            SharedSha256 = sharedSha256; MineRange = mineRange;
        }
        internal static bool Valid(double d) => !double.IsNaN(d) && !double.IsInfinity(d);
        internal bool Ore(int id) => id >= 0 && id < ores.Length;
        internal int Level(double xp)
        {
            int level = 1;
            while (level < xpAt.Length - 1 && xp >= xpAt[level + 1]) level++;
            return level;
        }
        internal int Need(int ore) => levels[ore];
        internal string Name(int ore) => char.ToUpperInvariant(ores[ore][0]) + ores[ore].Substring(1);
        // Known empty fit is no rig; missing fit knowledge and unrecognized ids are NOT empty fit.
        internal bool Fit(bool known, string id, out double? rigRange)
        {
            rigRange = null;
            return known && (id == null || craftFishRanges.TryGetValue(id, out rigRange));
        }
    }

    public sealed class MiningTargetHit
    {
        public readonly int Ore;
        public readonly double Metres;
        public MiningTargetHit(int ore, double metres)
        {
            if (ore < 0 || ore > 3 || !MiningPresentationCatalog.Valid(metres) || metres < 0)
                throw new ArgumentOutOfRangeException(nameof(metres), "Known source hit required");
            Ore = ore; Metres = metres;
        }
    }
    public sealed class MiningBeamPresentation
    {
        public readonly bool Visible;
        public readonly V3 Start, End, Midpoint;
        public readonly double Length, Opacity;
        public readonly Q4 RotationFromUp;
        internal MiningBeamPresentation(bool visible, V3 start, V3 end, double opacity)
        {
            Visible = visible; Start = start; End = end; Midpoint = (start + end) * .5;
            V3 delta = end - start;
            Length = delta.Length;
            // Three Vector3.normalize divides by length || 1, not MathD.Unit's epsilon.
            V3 unit = Length == 0 ? delta : delta / Length;
            double r = unit.Y + 1;
            RotationFromUp = r < 1e-8 ? new Q4(0,0,1,0) : new Q4(unit.Z,0,-unit.X,r).Normalized;
            Opacity = opacity;
        }
        public static MiningBeamPresentation Hidden => new MiningBeamPresentation(false,new V3(),new V3(),0);
        internal MiningBeamPresentation Hide() => new MiningBeamPresentation(false,Start,End,Opacity);
    }
    // Plain inputs, NOT a proposed Game, renderer, input or cross-worker API.
    public sealed class MiningPresentationInput
    {
        public bool HasSector, HasField, HasLocal, LocalAlive;
        // Admission to the target-HUD leaf, supplied by the caller, not a universal action gate.
        // Source drawHUD entry guard AND its later !P.alive return must already have passed.
        public bool HudAdmitted;
        public bool Tool, Released, Fire1, Fire2, FishActive, WhalePacket;
        public bool FitKnown;
        public string FittedId; // null + FitKnown means known empty fit.
        public double? MiningXP; // missing is unavailable, not zero/level1.
        public V3 PredictedPosition, VisualPosition;
        public Q4 Rotation = Q4.Identity;
        public V3? AimDirection;
        // Prior browser state matters: skipped update leaves mineHit/beam untouched.
        public MiningTargetHit PreviousHit;
        public MiningBeamPresentation PreviousBeam = MiningBeamPresentation.Hidden;
        // Actual query observation, not a speculative hit. null + true means confirmed miss.
        public bool QueryResultKnown;
        public MiningTargetHit QueryHit;
        // Must come from source-equivalent whale surface intersection, or the requested endpoint
        // distance when there is no view/intersection. null is unavailable, NOT "no whale".
        public double? ResolvedWhaleDistance;
        public double OpacityRandom;
    }
    public sealed class MiningPresentationResult
    {
        public bool QueryRequested { get; internal set; }
        public V3 QueryOrigin { get; internal set; }
        public V3 QueryDirection { get; internal set; }
        public double? QueryRange { get; internal set; }
        public bool HitKnown { get; internal set; }
        public MiningTargetHit Hit { get; internal set; }
        public MiningBeamPresentation Beam { get; internal set; }
        public double? RequestedEndpointDistance { get; internal set; }
        public bool DelegatesFishingHud { get; internal set; }
        public string Readout { get; internal set; }
        public string ReadoutColor { get; internal set; }
        public string UnavailableReason { get; internal set; }
        public int? MiningLevel { get; internal set; }
        public int? RequiredMiningLevel { get; internal set; }
        // Source held-hit particles use truthiness, NOT the authoritative vx ore palette.
        public int? HeldHitParticleColor { get; internal set; }
        public bool UpdateSkipped { get; internal set; }
    }
    public static class ProposedMiningPresentation
    {
        static void Finite(V3 v)
        {
            if (!MiningPresentationCatalog.Valid(v.X) || !MiningPresentationCatalog.Valid(v.Y)
                || !MiningPresentationCatalog.Valid(v.Z)) throw new ArgumentException("Nonfinite pose/direction");
        }
        public static MiningPresentationResult Evaluate(MiningPresentationCatalog catalog, MiningPresentationInput input)
        {
            if (catalog == null || input == null) throw new ArgumentNullException();
            double? rigRange;
            bool fitKnown = catalog.Fit(input.FitKnown,input.FittedId,out rigRange);
            var result = new MiningPresentationResult { Hit = input.PreviousHit, HitKnown = true,
                Beam = input.PreviousBeam ?? MiningBeamPresentation.Hidden,
                UpdateSkipped = !(input.HasSector && input.HasField) };
            if (!result.UpdateSkipped)
            {
                if (!input.HasLocal || !input.LocalAlive) result.Beam = result.Beam.Hide();
                else if (!input.Tool) { result.Hit = null; result.Beam = result.Beam.Hide(); }
                else if (!fitKnown)
                {
                    result.HitKnown = false; result.Hit = null; result.Beam = result.Beam.Hide();
                    result.UnavailableReason = "Fitted tool unavailable";
                }
                else
                {
                    Finite(input.PredictedPosition); Finite(input.VisualPosition);
                    Q4 q = input.Rotation;
                    if (!MiningPresentationCatalog.Valid(q.X) || !MiningPresentationCatalog.Valid(q.Y)
                        || !MiningPresentationCatalog.Valid(q.Z) || !MiningPresentationCatalog.Valid(q.W)
                        || Math.Abs(q.X*q.X+q.Y*q.Y+q.Z*q.Z+q.W*q.W-1) > 1e-6)
                        throw new ArgumentException("Known unit source rotation required");
                    V3 nose = q.Rotate(new V3(0,0,-1));
                    V3 dir = input.AimDirection ?? nose; Finite(dir);
                    // Do NOT normalize source's dir or replace its off-axis aim with nose.
                    result.QueryRequested = true; result.QueryOrigin = input.PredictedPosition;
                    result.QueryDirection = dir; result.QueryRange = rigRange ?? catalog.MineRange;
                    result.HitKnown = input.QueryResultKnown;
                    result.Hit = input.QueryResultKnown ? input.QueryHit : null;
                    if (result.Hit != null && result.Hit.Metres > result.QueryRange.Value)
                        throw new ArgumentException("Observed hit exceeds source query range");
                    if (!input.QueryResultKnown) result.UnavailableReason = "Target query unavailable";
                    result.Beam = result.Beam.Hide();
                    if (!input.Released && !rigRange.HasValue && (input.Fire1 || input.Fire2) && result.HitKnown)
                    {
                        double range = result.Hit != null ? Math.Max(5,result.Hit.Metres)
                            : input.WhalePacket ? catalog.MineRange : catalog.MineRange + 4;
                        result.RequestedEndpointDistance = range;
                        if (!input.ResolvedWhaleDistance.HasValue)
                            result.UnavailableReason = "Whale surface distance unavailable";
                        else
                        {
                            double clip = input.ResolvedWhaleDistance.Value;
                            if (!MiningPresentationCatalog.Valid(clip) || clip < 0 || clip > range
                                || !MiningPresentationCatalog.Valid(input.OpacityRandom)
                                || input.OpacityRandom < 0 || input.OpacityRandom >= 1)
                                throw new ArgumentException("Invalid recorded beam presentation sample");
                            result.Beam = new MiningBeamPresentation(true,input.VisualPosition + nose * 4,
                                input.VisualPosition + dir * clip,.5 + input.OpacityRandom * .4);
                            if (result.Hit != null)
                                result.HeldHitParticleColor = result.Hit.Ore != 0 ? 0x5ff7e6 : 0xffd9a0;
                        }
                    }
                }
            }
            if (!input.HasSector || !input.HudAdmitted) return result;
            if (input.FishActive || input.Tool && fitKnown && rigRange.HasValue)
            { result.DelegatesFishingHud = true; return result; }
            if (input.Tool && !fitKnown)
            { result.UnavailableReason = "Fitted tool unavailable"; return result; }
            // Browser HUD itself does NOT gate on field/tool/alive/released/freecam/readiness.
            if (!result.HitKnown || result.Hit == null) return result;
            if (!catalog.Ore(result.Hit.Ore)) throw new ArgumentException("Unknown source ore");
            if (!input.MiningXP.HasValue || !MiningPresentationCatalog.Valid(input.MiningXP.Value)
                || input.MiningXP.Value < 0)
            { result.UnavailableReason = "Mining XP unavailable"; return result; }
            int lv = catalog.Level(input.MiningXP.Value), ore = result.Hit.Ore, need = catalog.Need(ore);
            result.MiningLevel = lv; result.RequiredMiningLevel = need;
            result.ReadoutColor = lv < need ? "#ffb35c" : ore == 3 ? "#c58bff"
                : ore != 0 ? "#5ff7e6" : "rgba(255,255,255,.85)";
            result.Readout = catalog.Name(ore) + " · " + Math.Floor(result.Hit.Metres + .5).ToString(CultureInfo.InvariantCulture)
                + " m" + (lv < need ? " · needs Mining " + need.ToString(CultureInfo.InvariantCulture) : "");
            return result;
        }
    }
}
