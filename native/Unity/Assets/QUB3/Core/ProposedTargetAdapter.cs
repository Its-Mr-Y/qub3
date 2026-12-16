// Opt-in browser-local targeting; never owns hits, damage or lock authority.
using System;
using System.Collections.Generic;
using Qub3.TargetProposal;
using Qub3.TargetAssist.Proposal;

namespace Qub3.Native.ProposedTargetAdapter
{
    // Browser RAF frame(now): Math.min(0.05, raw / 1000) || 0.016.
    // Unity provides raw unscaled SECONDS, not the separately capped flight dt.
    public static class TargetFrameClock
    {
        public static bool TrySeconds(double rawUnscaledSeconds, out double lockSeconds)
        {
            lockSeconds=0;
            if (double.IsNaN(rawUnscaledSeconds) || double.IsInfinity(rawUnscaledSeconds)
                || rawUnscaledSeconds<0) return false; // Invalid host clock, not a lock grant.
            lockSeconds=rawUnscaledSeconds==0 ? .016 : Math.Min(.05,rawUnscaledSeconds);
            return true;
        }
    }

    public sealed class AdvisoryResult
    {
        public readonly long Frame;
        public readonly int AcceptedSteps, SelectedId, LockedId, LockToId;
        public readonly object SelectionIdentity;
        public readonly bool FrameKnown, AimKnown, LockInputsKnown;
        public readonly double LockProgress;
        public readonly AimResult Aim;
        public readonly V3? LeadPosition;
        internal AdvisoryResult(long frame, int steps, bool known, bool aimKnown, AimResult aim, TargetPolicy policy, V3? leadPosition=null)
        {
            Frame=frame; AcceptedSteps=steps; FrameKnown=known; AimKnown=aimKnown; Aim=aim;
            SelectedId=policy.Selected?.Id ?? 0; LockedId=policy.Locked?.Id ?? 0;
            LockToId=policy.LockTo?.Id ?? 0; // Browser-local P.lkTo, not a server lock grant.
            SelectionIdentity=policy.Selected; LockInputsKnown=policy.LockInputsKnown; LockProgress=policy.Progress;
            LeadPosition=leadPosition;
        }
    }

    public sealed class ProposedTargetAdapter : IDisposable
    {
        sealed class Entry
        {
            public RemoteShip Ship;
            public RemoteSample Anchor;
            public long Revision;
            public int Spawn, Flags;
            public readonly TargetActor Actor = new TargetActor();
            public V3 Velocity;
        }
        readonly Game game;
        readonly Func<Game,KnownTargetCombatFacts> factsProducer;
        readonly TargetPolicy policy = new TargetPolicy();
        readonly Dictionary<int,Entry> retained = new Dictionary<int,Entry>();
        readonly List<Entry> frameEntries = new List<Entry>();
        readonly List<TargetActor> ordered = new List<TargetActor>();
        long frame=-1, world, selfRevision;
        int generation, mid, spawn, steps;
        RemoteShip self;
        bool open, usable, tutorialEarly, playerControl, disposed;
        AimResult aim;
        bool aimKnown;
        public AdvisoryResult LastStep { get; private set; }
        public AdvisoryResult FrameResult { get; private set; }
        // Exception type only, no payload/credentials. Producer failures become unknown, not guessed stats.
        public string FactsFailure { get; private set; }

        public ProposedTargetAdapter(Game game, Func<Game,KnownTargetCombatFacts> factsProducer)
        {
            this.game=game ?? throw new ArgumentNullException(nameof(game));
            this.factsProducer=factsProducer;
            if (game.TargetStep != null || game.TargetForWire != null)
                throw new InvalidOperationException("Target hook already owned");
            game.TargetStep = BeforeAcceptedStep;
            game.TargetForWire = CurrentSelectedForWire;
            game.AdvisoryRemoteEngineOff += RemoteEngineOff;
        }
        static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static bool KnownHull(RemoteShip s) => SourceCombatCatalog.IsHull(s?.Hull)
            && s.Loadout != null && s.Loadout["hull"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
            && (string)s.Loadout["hull"] == s.Hull;
        bool ScopeReady() => !disposed && game.Playing && game.LocalAlive && !game.Fatal
            && game.Session.Connected && game.Generation==game.Session.Generation
            && game.World.Ready && game.MatchMid>=0 && game.Ships.TryGetValue(game.You,out var owner)
            && owner.Id==game.You && owner.ScopeGeneration==game.Generation
            && owner.ScopeMid==game.MatchMid && owner.ScopeWorldEpoch==game.WorldEpoch
            && owner.ScopeSpawn==game.Predictor.Spawn;
        bool SameScope() => ScopeReady() && generation==game.Generation && world==game.WorldEpoch
            && mid==game.MatchMid && spawn==game.Predictor.Spawn
            && game.Ships.TryGetValue(game.You,out var actor) && ReferenceEquals(actor,self) && self.MotionRevision==selfRevision;
        void Clear()
        {
            usable=false; policy.Leave(); retained.Clear(); frameEntries.Clear(); ordered.Clear();
            aimKnown=false; LastStep=null;
        }
        public void CaptureAfterPump(long frameNumber, double sameFrameLocalSeconds,
            bool tutorialEarly=false, bool runPlayerControl=true)
        {
            if(disposed) throw new ObjectDisposedException(nameof(ProposedTargetAdapter));
            if(open || frameNumber<=frame || !Finite(sameFrameLocalSeconds) || sameFrameLocalSeconds<0)
                throw new InvalidOperationException("Capture once after Pump, before steps, with increasing frame numbers");
            frame=frameNumber; open=true; steps=0; LastStep=null; FrameResult=null;
            this.tutorialEarly=tutorialEarly; playerControl=runPlayerControl;
            aim=default; aimKnown=false;
            if(!SameScope()) Clear();
            if(!ScopeReady()) { Clear(); return; }
            self=game.Ships[game.You]; generation=game.Generation; world=game.WorldEpoch;
            mid=game.MatchMid; spawn=game.Predictor.Spawn; selfRevision=self.MotionRevision;
            usable=policy.EnterScope(generation,world,mid,self,true,true);
            frameEntries.Clear(); ordered.Clear();
            var ships=new List<RemoteShip>(game.Ships.Values);
            ships.Sort((a,b)=>a.AdmissionOrder.CompareTo(b.AdmissionOrder));
            var seen=new HashSet<int>();
            foreach(var ship in ships)
            {
                if(ship.Id==game.You) continue;
                // One sampler call for each remote, ONLY here. No receipt/wall/rounded clock fallback.
                if(!game.TryRemotePose(ship.Id,sameFrameLocalSeconds,out var pose) || !pose.Velocity.HasValue)
                { Forget(ship.Id); continue; }
                var anchor=ship.Samples[ship.Samples.Count-1];
                if(retained.TryGetValue(ship.Id,out var entry)
                    && (!ReferenceEquals(entry.Ship,ship) || entry.Spawn!=ship.ScopeSpawn
                        || entry.Revision!=ship.MotionRevision || !ship.Samples.Contains(entry.Anchor)
                        || !entry.Anchor.ServerMilliseconds.HasValue || !entry.Anchor.Velocity.HasValue))
                { Forget(ship.Id); entry=null; }
                if(entry==null)
                {
                    entry=new Entry { Ship=ship, Spawn=ship.ScopeSpawn, Revision=ship.MotionRevision };
                    retained[ship.Id]=entry;
                }
                entry.Anchor=anchor; entry.Flags=ship.SnapshotFlags.Value; entry.Velocity=pose.Velocity.Value;
                var actor=entry.Actor;
                actor.Id=ship.Id; actor.Team=ship.Team; actor.Hidden=ship.Hidden;
                // LATEST typed flags, NOT delayed RemoteSample.Alive/GearDown.
                actor.Alive=(entry.Flags&1)!=0; actor.EngineOff=(entry.Flags&4096)!=0;
                actor.Cloaked=(entry.Flags&128)!=0; actor.Flare=(entry.Flags&8)!=0;
                actor.PositionKnown=true; actor.Position=pose.P; actor.Hull=KnownHull(ship)?ship.Hull:null;
                // Preserve the reviewed browser invalidation timing, plus unknown-data safety above.
                if(actor.EngineOff==true) policy.BrowserInvalidate(actor,true);
                else if(actor.Cloaked==true) policy.BrowserInvalidate(actor,false);
                frameEntries.Add(entry); ordered.Add(actor); seen.Add(ship.Id);
            }
            var removed=new List<int>();
            foreach(var id in retained.Keys) if(!seen.Contains(id)) removed.Add(id);
            foreach(var id in removed) Forget(id);
        }
        void RemoteEngineOff(RemoteShip ship)
        {
            // Exact original immediate invalidation; no actor reconstruction or lock grant.
            if (ship!=null && retained.TryGetValue(ship.Id,out var entry)
                && ReferenceEquals(entry.Ship,ship)) policy.BrowserInvalidate(entry.Actor,true);
        }
        void Forget(int id)
        {
            if(!retained.TryGetValue(id,out var e)) return;
            policy.InvalidateActor(e.Actor); retained.Remove(id);
        }
        // No resampling after capture. A second Pump/changed tail invalidates this frame instead.
        bool ValidateFrame()
        {
            if(!usable || !SameScope()) { Clear(); return false; }
            foreach(var e in frameEntries)
                if(!game.Ships.TryGetValue(e.Ship.Id,out var ship) || !ReferenceEquals(ship,e.Ship)
                    || ship.Hidden || ship.ScopeSpawn!=e.Spawn || ship.MotionRevision!=e.Revision
                    || ship.ScopeGeneration!=generation || ship.ScopeMid!=mid || ship.ScopeWorldEpoch!=world
                    || ship.SnapshotFlags!=e.Flags || ship.Samples.Count==0
                    || !ReferenceEquals(ship.Samples[ship.Samples.Count-1],e.Anchor)
                    || !e.Anchor.ServerMilliseconds.HasValue || !e.Anchor.Velocity.HasValue)
                { Clear(); return false; }
            return true;
        }
        KnownTargetCombatFacts Facts()
        {
            FactsFailure=null;
            KnownTargetCombatFacts facts=null;
            try { facts=factsProducer?.Invoke(game); }
            catch(Exception e) when(!(e is OutOfMemoryException)) { FactsFailure=e.GetType().Name; }
            return facts!=null && KnownHull(self) && facts.Hull==self.Hull ? facts : null;
        }
        static bool HasHealingWeapon(RemoteShip s)
        {
            var lo = s?.Loadout;
            if (lo == null) return false;
            string w1 = lo["wep"]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? (string)lo["wep"] : null;
            string w2 = lo["wep2"]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? (string)lo["wep2"] : null;
            return w1 == "medbeam" || w2 == "medbeam";
        }
        LocalTargetInput Local(KnownTargetCombatFacts facts) => new LocalTargetInput
        {
            Position=game.Predictor.State.Position, Rotation=game.Predictor.State.Rotation,
            Team=self.Team, Alive=game.LocalAlive, Hull=facts?.Hull,
            Slot0Range=facts?.Slot0Range, Slot1Range=facts?.Slot1Range, LockX=facts?.LockX,
            AllowAllies=HasHealingWeapon(self)
        };
        Command BeforeAcceptedStep(Command command)
        {
            if(!open || !ValidateFrame()) { policy.Reset(); aimKnown=false; return command; }
            ++steps;
            var facts=Facts(); var local=Local(facts); var state=game.Predictor.State;
            // Original playerCtl is skipped for released/freecam/countdown; the host supplies this gate.
            if(playerControl) policy.Pick(local,ordered,tutorialEarly);
            Entry selected=null;
            foreach(var e in frameEntries) if(ReferenceEquals(e.Actor,policy.Selected)) { selected=e; break; }
            aimKnown=AimLeadModel.TryEvaluate(state.Position,state.Velocity,state.Rotation,
                selected!=null && playerControl, selected?.Actor.Hidden ?? false, selected?.Actor.Position ?? default,
                selected==null?(V3?)null:selected.Velocity, facts?.PrimarySpeed,facts?.SecondarySpeed,
                ReferenceEquals(policy.Locked,policy.Selected),command.Yaw,command.Pitch,out aim);
            // Per-step original playerCtl picks before prediction. No guessed lead on missing facts.
            if (playerControl && aimKnown)
            {
                // Source playerCtl recomputes both nose aims BEFORE every admitted Step,
                // including steps with no selected target (fire buttons stay frame-sampled).
                command.FireAimPrimary=aim.Primary; command.FireAimSecondary=aim.Secondary;
                if (selected != null) { command.Yaw=aim.Yaw; command.Pitch=aim.Pitch; }
            }
            LastStep=new AdvisoryResult(frame,steps,true,aimKnown,aim,policy);
            return command;
        }
        public AdvisoryResult CompleteAfterSteps(long frameNumber,double frameDt)
        {
            if(!open || frameNumber!=frame || !Finite(frameDt) || frameDt<0)
                throw new InvalidOperationException("Complete the captured frame exactly once with known dt");
            bool known=ValidateFrame();
            var facts=known ? Facts() : null;
            if(known) policy.AdvanceLock(Local(facts),frameDt); // once AFTER every admitted step
            V3? lead=null;
            if(known && facts != null && policy.Selected != null)
                foreach(var e in frameEntries)
                    if(ReferenceEquals(e.Actor,policy.Selected))
                        lead=AimLeadModel.LeadPoint(game.Predictor.State.Position,
                            game.Predictor.State.Velocity,e.Actor.Position,e.Velocity,facts.PrimarySpeed);
            open=false;
            FrameResult=new AdvisoryResult(frame,steps,known,aimKnown,aim,policy,lead);
            return FrameResult;
        }
        // Called by Flush (including its immediate two-command flush), before CompleteAfterSteps.
        // An overlay, zero-step frame or changed actor/scope cannot emit an old selection.
        public int CurrentSelectedForWire()
        {
            if (!open || !playerControl || steps == 0 || !ValidateFrame()) return 0;
            foreach (var e in frameEntries)
                if (ReferenceEquals(e.Actor, policy.Selected) && TargetPolicy.Targetable(e.Actor)
                    && !e.Actor.Hidden) return e.Ship.Id;
            return 0;
        }
        public AdvisoryResult ReadFrameResult()
        {
            return !open && FrameResult != null && ValidateFrame() ? FrameResult : null;
        }
        public void Suspend()
        {
            open=false; Clear(); FrameResult=null;
        }
        public void Dispose()
        {
            if(disposed) return;
            if (game.TargetStep == BeforeAcceptedStep) game.TargetStep=null;
            if (game.TargetForWire == CurrentSelectedForWire) game.TargetForWire=null; game.AdvisoryRemoteEngineOff-=RemoteEngineOff; Clear(); open=false; disposed=true;
        }
    }
}
