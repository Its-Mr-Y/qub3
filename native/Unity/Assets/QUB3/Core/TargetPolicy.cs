using System;
using System.Collections.Generic;
using Qub3.Native;

namespace Qub3.TargetProposal
{
    // Opt-in source-local ingress DTO. Identity is OBJECT identity, never the reusable wire Id.
    // Null means unavailable, NOT false. No velocity/lead/aim/fire or transport responsibility.
    public sealed class TargetActor
    {
        public int Id;
        public int? Team;
        public bool? Alive, EngineOff, Cloaked, Flare;
        public bool Hidden, PositionKnown;
        public V3 Position;
        public string Hull;
    }

    public sealed class LocalTargetInput
    {
        public V3 Position;
        public Q4 Rotation = Q4.Identity;
        public int Team;
        public bool Alive;
        public string Hull;
        // Already evaluated original shared.srange(slot), including Siege. Unknown stays null.
        public double? Slot0Range, Slot1Range;
        // Explicit original s.lockX: null = unknown. Supply 1 only if known original default.
        public double? LockX;
        // True when the pilot has a healing weapon (e.g. medbeam) equipped and can target allies.
        public bool AllowAllies;
    }

    public sealed class TargetPolicy
    {
        public TargetActor Selected { get; private set; }
        public TargetActor LockTo { get; private set; }
        public TargetActor Locked { get; private set; }
        public double Elapsed { get; private set; }
        public bool LockInputsKnown { get; private set; }
        public const double LockSeconds = .9;
        static double Clamp(double x, double lo, double hi) => x < lo ? lo : x > hi ? hi : x;
        public static bool Targetable(TargetActor a) => a != null && a.Alive == true
            && a.EngineOff == false && a.Cloaked == false;
        static bool Selectable(TargetActor a, int team, bool allowAllies) => Targetable(a) && !a.Hidden
            && a.Team.HasValue && (allowAllies || a.Team.Value != team) && a.PositionKnown;
        public void ResetLock() { LockTo = Locked = null; Elapsed = 0; LockInputsKnown = false; }
        public void Reset() { Selected = null; ResetLock(); }

        // Raw original picker: caller controls its actual fixed-step scheduling and local-alive gate.
        // No local-alive/engine-off veto, no LoS/range/flare/protection/decoy exclusion.
        public void Pick(LocalTargetInput self, IEnumerable<TargetActor> ordered, bool tutorialEarly)
        {
            if (tutorialEarly) { Selected = null; return; }
            V3 forward = self.Rotation.Rotate(new V3(0, 0, -1));
            TargetActor best = null, prev = Selected;
            double bs = 1e9, cur = 1e9;
            foreach (var e in ordered)
            {
                if (!Selectable(e, self.Team, self.AllowAllies)) continue;
                V3 d = e.Position - self.Position;
                double dist = d.Length;
                // Three divides by (dist || 1). Do not use V3.Unit's 1e-15 cutoff.
                double ang = Math.Acos(Clamp(forward.Dot(d / (dist == 0 ? 1 : dist)), -1, 1));
                if (ang > .55) continue;
                double score = ang * 3 + dist / 900;
                if (ReferenceEquals(e, prev)) cur = score;
                if (score < bs) { bs = score; best = e; }
            }
            Selected = prev != null && prev.Alive == true && cur < 1e9 && bs > cur * .65 ? prev : best;
        }

        public static double LockRange(string hull, double slot0, double slot1) =>
            Math.Max(slot0, slot1) * (hull == "recon" ? 1.25 : hull == "harpoon" ? 1.32 : 1.1);

        // Advisory LOCAL presentation only; never a server lock/result/target grant.
        // Call ONCE after all frame fixed steps/prediction, using frame dt (not one dt per command).
        public void AdvanceLock(LocalTargetInput self, double dt)
        {
            if (Selected != null && Selected.EngineOff == true) Selected = null;
            var t = Selected;
            bool known = t != null && t.Team.HasValue && t.Alive.HasValue
                && t.EngineOff.HasValue && t.Cloaked.HasValue && t.Flare.HasValue
                && t.PositionKnown && t.Hull != null && self.Hull != null
                && self.Slot0Range.HasValue && self.Slot1Range.HasValue && self.LockX.HasValue;
            bool ok = false;
            if (known && !t.Hidden && Targetable(t) && self.Alive && (self.AllowAllies || t.Team.Value != self.Team) && t.Flare == false)
            {
                V3 d = t.Position - self.Position;
                double dist = d.Length;
                V3 forward = self.Rotation.Rotate(new V3(0, 0, -1));
                ok = dist < LockRange(self.Hull, self.Slot0Range.Value, self.Slot1Range.Value)
                    && forward.Dot(d) > Math.Cos(.35) * dist;
            }
            if (!ok) { ResetLock(); LockInputsKnown = known; return; }
            LockInputsKnown = true;
            if (!ReferenceEquals(LockTo, t)) { LockTo = t; Elapsed = 0; Locked = null; }
            double x = self.LockX.Value;
            // JavaScript (s.lockX || 1): zero and NaN fall back, including negative zero.
            if (x == 0 || double.IsNaN(x)) x = 1;
            Elapsed += (dt * (self.Hull == "recon" ? 1.45 : 1) * x) / (t.Hull == "mirage" ? 1.3 : 1);
            if (Elapsed >= LockSeconds) Locked = t;
            // Deliberately no else: original latch remains if a negative dt/lockX reduces elapsed.
        }
        public double Progress => Locked != null && ReferenceEquals(Locked, Selected) ? 1 : Clamp(Elapsed / LockSeconds, 0, 1);
        public bool ShowLock => Selected != null && !Selected.Hidden && ReferenceEquals(Selected, LockTo);

        // Exact original selection invalidation timing. Snapshot enemy cloak clears target but
        // leaves lock state until the later lockStep. Engine-off clears BOTH immediately.
        public void BrowserInvalidate(TargetActor actor, bool engineOff)
        {
            if (ReferenceEquals(Selected, actor)) Selected = null;
            if (engineOff && (ReferenceEquals(Locked, actor) || ReferenceEquals(LockTo, actor))) ResetLock();
        }

        // Proposed HOST safety boundary, distinct from the raw browser functions above.
        // Uses actual existing generation/WorldEpoch/MatchMid + actual local actor object.
        // sp/lo/k/rem must additionally invoke Reset/InvalidateActor; no invented spawn metadata.
        bool scoped;
        int generation, mid;
        long world;
        object localActor;
        public bool EnterScope(int nextGeneration, long nextWorld, int nextMid, object nextLocalActor,
            bool acceptedReady, bool localAlive)
        {
            bool changed = !scoped || generation != nextGeneration || world != nextWorld
                || mid != nextMid || !ReferenceEquals(localActor, nextLocalActor);
            if (changed || !acceptedReady || !localAlive || nextLocalActor == null) Reset();
            generation = nextGeneration; world = nextWorld; mid = nextMid; localActor = nextLocalActor;
            scoped = acceptedReady && localAlive && nextLocalActor != null;
            return scoped;
        }
        public void Leave() { Reset(); scoped = false; localActor = null; }
        public void InvalidateActor(TargetActor actor)
        {
            if (ReferenceEquals(Selected, actor) || ReferenceEquals(LockTo, actor) || ReferenceEquals(Locked, actor)) Reset();
        }
    }

    // Semantic gates only; no screen layout, colors, layers, shield damage, or aim/lead helper.
    public static class TargetHudPolicy
    {
        // Browser targetHUD differs from drawHUD: all tutorial stages suppress the card,
        // release suppresses the card, and local death is NOT itself in this expression.
        // Extra Hidden check is mandatory native concealment safety, not an original card test.
        public static bool Card(TargetActor selected, bool tutorialMode, bool released) =>
            selected != null && selected.Alive == true && !selected.Hidden && !tutorialMode && !released;

        // Original per-actor drawHUD bracket eligibility, NOT the picker's targetable policy.
        // Context-wide HUD/freecam/overlay/readiness gates and projection stay host-owned.
        public static bool Bracket(TargetActor actor, bool isLocal, int localTeam, bool tutorialEarly) =>
            actor != null && !isLocal && actor.Alive == true && !actor.Hidden && !tutorialEarly
            && actor.Team.HasValue && (actor.Team.Value == localTeam || actor.EngineOff == false);
    }

}
