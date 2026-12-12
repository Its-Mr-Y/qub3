// Native mining presentation only. No client inventory or hit authority.
using System;
using System.Collections.Generic;
using Qub3.Proposed;
using Qub3.Native.Proposed;

namespace Qub3.Native.Proposed.MiningAdapter
{
    // Caller attestations, NOT additional Game/Host APIs or action permission.
    public sealed class MiningFrameAdmission
    {
        public bool AfterPump, PresentationAdmitted, VisualWorldReady;
    }
    public enum MiningWhaleKnowledge { Unknown, KnownNoActualView, ActualSurface }
    public delegate double? MiningWhaleSurface(V3 visualOrigin, V3 direction, double requestedDistance);
    public sealed class MiningFrameKnownInput
    {
        // Optional caller knowledge, NOT currently accepted mining metadata.
        public bool? Tool, Released, Fire1, Fire2, FishActive, HudAdmitted;
        public double? MiningXP, OpacityRandom;
        public V3? VisualPosition;
        public bool AimKnown; // false = unavailable, true + null = known source nose
        public V3? AimDirection;
        public MiningWhaleKnowledge WhaleKnowledge;
        public MiningWhaleSurface WhaleSurface;
    }
    public enum MiningFrameStatus { Known, Partial, Unknown, Invalidated }

    public sealed class MiningFrameResult
    {
        readonly MiningFrameCapture capture;
        readonly MiningPresentationResult plan, presentation;
        readonly Func<bool> observationCurrent;
        readonly MiningFrameStatus status;
        readonly string reason;
        internal MiningFrameResult(MiningFrameCapture c, MiningFrameStatus s, string why,
            MiningPresentationResult p, MiningPresentationResult final, int queries, Func<bool> fresh = null)
        { capture=c; status=s; reason=why; plan=p; presentation=final; QueryCount=queries; observationCurrent=fresh; }
        public bool IsCurrent
        {
            get
            {
                if (!capture.IsCurrent) return false;
                if (observationCurrent == null || observationCurrent()) return true;
                capture.Retire(); return false; // observed invalidation is terminal, never resurrect old output
            }
        }
        public MiningFrameStatus Status => IsCurrent ? status : MiningFrameStatus.Invalidated;
        public string Reason => IsCurrent ? reason : "Frame retired or observation changed";
        public MiningPresentationResult Plan => IsCurrent ? plan : null;
        public MiningPresentationResult Presentation => IsCurrent ? presentation : null;
        // One full currentness check for one synchronous consumer. Never cache this
        // result across OnGUI events, edits or frames: old public getters stay strict.
        public bool TryPresentationSnapshot(out MiningFrameStatus currentStatus,
            out MiningPresentationResult currentPresentation)
        {
            currentStatus = MiningFrameStatus.Invalidated;
            currentPresentation = null;
            if (!IsCurrent) return false;
            currentStatus = status;
            currentPresentation = presentation;
            return true;
        }
        public bool TryKnownReadout(out string text, out string color)
        {
            text = color = null;
            if (!TryPresentationSnapshot(out var currentStatus, out var currentPresentation)
                || currentStatus != MiningFrameStatus.Known) return false;
            text = currentPresentation?.Readout;
            color = currentPresentation?.ReadoutColor;
            return true;
        }
        public int QueryCount { get; }
    }

    public sealed class ProposedMiningFrameAdapter
    {
        MiningFrameCapture current;
        long lastFrame = -1;
        public void Retire() { current?.Retire(); current=null; }
        public bool TryCapture(Game game, long presentationFrame, MiningFrameAdmission admission,
            out MiningFrameCapture capture, out string reason)
        {
            Retire(); capture=null;
            if (presentationFrame < 0 || presentationFrame <= lastFrame)
            { reason="Presentation frame must increase"; return false; }
            lastFrame=presentationFrame;
            if (admission == null || !admission.AfterPump || !admission.PresentationAdmitted || !admission.VisualWorldReady)
            { reason="Caller Pump/presentation/visual-world admission unavailable"; return false; }
            if (!MiningFrameCapture.Ready(game)) { reason="Actual Game lifecycle unavailable"; return false; }
            if (!ProposedMiningWorldBridge.TryCapture(game.World,out var world,out reason)) return false;
            current=capture=new MiningFrameCapture(game,world);
            reason=null; return true;
        }
    }

    public sealed class MiningFrameCapture
    {
        readonly Game game;
        readonly MiningWorldCapture world;
        readonly RemoteShip self;
        readonly int generation, mid, you, spawn, selfSpawn, stationRevision;
        readonly long epoch;
        readonly string pilot, sector, fittedId;
        readonly bool fitKnown;
        readonly V3 position;
        readonly Q4 rotation;
        readonly object whale;
        bool retired, evaluated;
        internal MiningFrameCapture(Game g, MiningWorldCapture w)
        {
            game=g; world=w; self=g.Ships[g.You]; generation=g.Generation; mid=g.MatchMid;
            epoch=g.WorldEpoch; you=g.You; spawn=g.Predictor.Spawn; selfSpawn=self.ScopeSpawn;
            stationRevision=g.Station.Revision;
            pilot=g.PilotId; sector=g.Sector; position=g.Predictor.State.Position; rotation=g.Predictor.State.Rotation;
            whale=g.Whale;
            var tool=g.Fitted.Get("tool"); fitKnown=g.Fitted.HasAcceptedProfile && tool!=null; fittedId=tool?.Id;
        }
        internal static bool Ready(Game g) => g!=null && !g.Fatal && g.Welcomed && g.Playing
            && g.Session!=null && g.Session.Connected && g.Generation==g.Session.Generation
            && g.LocalAlive && g.World!=null && g.World.Ready && g.SectorTravelSupported
            && g.World.StrictSector && g.MatchMid==g.World.Mid && g.WorldEpoch==g.World.Edits.WorldEpoch
            && g.Sector==g.World.Sector && g.Predictor.Spawn>=0
            && ReferenceEquals(g.Predictor.World,g.World) && !string.IsNullOrEmpty(g.PilotId)
            && g.Ships.TryGetValue(g.You,out var s) && !s.Hidden
            && s.ScopeGeneration==g.Generation && s.ScopeMid==g.MatchMid && s.ScopeWorldEpoch==g.WorldEpoch;
        static bool Same(V3 a,V3 b) => a.X==b.X && a.Y==b.Y && a.Z==b.Z;
        static bool Same(Q4 a,Q4 b) => a.X==b.X && a.Y==b.Y && a.Z==b.Z && a.W==b.W;
        public bool IsCurrent
        {
            get
            {
                if (retired || !Ready(game) || !world.IsCurrent || !ReferenceEquals(game.World,world.World)
                    || stationRevision!=game.Station.Revision
                    || generation!=game.Generation || mid!=game.MatchMid || epoch!=game.WorldEpoch
                    || you!=game.You || spawn!=game.Predictor.Spawn || pilot!=game.PilotId || sector!=game.Sector
                    || !ReferenceEquals(self,game.Ships[you]) || selfSpawn!=self.ScopeSpawn
                    || !Same(position,game.Predictor.State.Position) || !Same(rotation,game.Predictor.State.Rotation)
                    || !ReferenceEquals(whale,game.Whale)) { retired=true; return false; }
                var t=game.Fitted.Get("tool");
                if (fitKnown==(game.Fitted.HasAcceptedProfile && t!=null) && fittedId==t?.Id) return true;
                retired=true; return false;
            }
        }
        public void Retire() { retired=true; }
        MiningFrameResult Unknown(string reason,int queries=0,MiningPresentationResult plan=null) =>
            new MiningFrameResult(this,MiningFrameStatus.Unknown,reason,plan,null,queries);

        // One synchronous, main-thread use after Pump/prediction; no interleaved edits/callback Pump.
        public MiningFrameResult Evaluate(MiningFrameKnownInput known)
        {
            if (evaluated) { Retire(); return Unknown("Capture already evaluated"); }
            evaluated=true;
            if (!IsCurrent) return Unknown("Capture no longer current");
            if (known==null || !known.Tool.HasValue || !known.AimKnown)
                return Unknown("Tool/aim knowledge unavailable");
            // Snapshot caller values before invoking any external callback.
            bool tool=known.Tool.Value, released=known.Released ?? true;
            bool? fire1=known.Fire1, fire2=known.Fire2, fish=known.FishActive, hud=known.HudAdmitted;
            V3? visual=known.VisualPosition, aim=known.AimDirection;
            double? xp=known.MiningXP, random=known.OpacityRandom;
            MiningWhaleKnowledge whaleKnowledge=known.WhaleKnowledge;
            MiningWhaleSurface surface=known.WhaleSurface;
            var input=new MiningPresentationInput {
                HasSector=true, HasField=world.World.Edits.FieldCount>0, HasLocal=true, LocalAlive=true, Tool=tool,
                FitKnown=fitKnown, FittedId=fittedId, PredictedPosition=position, Rotation=rotation,
                AimDirection=aim, VisualPosition=new V3(), Released=true, HudAdmitted=false,
                WhalePacket=whale!=null, PreviousHit=null, PreviousBeam=MiningBeamPresentation.Hidden
            };
            MiningPresentationResult plan;
            try { plan=ProposedMiningPresentation.Evaluate(SourceMiningCatalog.Create(),input); }
            catch (ArgumentException) { return Unknown("Invalid source pose or direction"); }
            // Zero visual position above is private planning scratch only; released=true ensures no beam.
            // It is never used as a visual-origin observation or exposed as a rendered beam.
            int queries=0;
            if (plan.QueryRequested)
            {
                queries++;
                if (!world.TryQueryMapped(plan.QueryOrigin,plan.QueryDirection,plan.QueryRange.Value,
                    out var ray,out var hit,out var why))
                    return Unknown(why,queries,plan);
                if (ray.Status!=ProposedMiningRay.Outcome.Hit && ray.Status!=ProposedMiningRay.Outcome.Miss)
                    return Unknown("Query observation unavailable",queries,plan);
                input.QueryResultKnown=true; input.QueryHit=hit;
            }
            else if (tool) return Unknown(plan.UnavailableReason ?? "Fitted query unavailable",queries,plan);
            // Snapshot exact removed ordinals, NOT count/radius, for post-result invalidation.
            var occupancy=new List<(SectorVoxelEdits.Field field, HashSet<int> removed)>();
            foreach(var body in world.World.Bodies)
                if(body.SourceKind=="asteroid") occupancy.Add((body.Field,new HashSet<int>(body.Field.Mined)));
            Func<bool> unchanged=()=> {
                foreach(var item in occupancy)
                    if(!item.field.IsCurrent || !item.removed.SetEquals(item.field.Mined)) return false;
                return true;
            };
            bool firesKnown = fire1==true || fire2==true || fire1.HasValue && fire2.HasValue;
            bool heldKnown = known.Released.HasValue && (released || firesKnown);
            bool needsVisual = false;
            input.Released=released || !heldKnown || !visual.HasValue || !random.HasValue;
            input.Fire1=fire1 ?? false; input.Fire2=fire2 ?? false;
            input.VisualPosition=visual ?? new V3(); input.OpacityRandom=random ?? 0;
            // Unknown fish state must not become a mining HUD. Readout can remain unknown independently.
            input.HudAdmitted=hud==true && fish.HasValue; input.FishActive=fish ?? false; input.MiningXP=xp;
            MiningPresentationResult final;
            try
            {
                // Query is NOT repeated: all subsequent leaf calls consume the same fresh observation.
                var endpointPlan=ProposedMiningPresentation.Evaluate(SourceMiningCatalog.Create(),input);
                // A known rig never requests a mining beam.
                needsVisual = tool && !released && (fire1==true || fire2==true)
                    && !endpointPlan.DelegatesFishingHud && !SourceMiningCatalog.IsFishingRig(fittedId);
                if(endpointPlan.RequestedEndpointDistance.HasValue)
                {
                    double range=endpointPlan.RequestedEndpointDistance.Value;
                    if(whaleKnowledge==MiningWhaleKnowledge.KnownNoActualView) input.ResolvedWhaleDistance=range;
                    else if(whaleKnowledge==MiningWhaleKnowledge.ActualSurface && surface!=null)
                        input.ResolvedWhaleDistance=surface(input.VisualPosition,plan.QueryDirection,range);
                }
                if(!IsCurrent || !unchanged()) { Retire(); return Unknown("Scope or occupancy changed during evaluation",queries); }
                final=ProposedMiningPresentation.Evaluate(SourceMiningCatalog.Create(),input);
            }
            catch(ArgumentException) { return Unknown("Invalid controlled presentation input",queries,plan); }
            catch(Exception e) when (!(e is OutOfMemoryException))
            { Retire(); return Unknown("Surface callback or world unavailable",queries); }
            string reason=final.UnavailableReason;
            if(!heldKnown && tool) reason=reason ?? "Held-state knowledge unavailable";
            if(needsVisual && (!visual.HasValue || !random.HasValue)) reason=reason ?? "Visual position/random unavailable";
            if(!hud.HasValue || hud==true && !fish.HasValue) reason=reason ?? "HUD/fishing admission unavailable";
            return new MiningFrameResult(this,reason==null?MiningFrameStatus.Known:MiningFrameStatus.Partial,
                reason,plan,final,queries,unchanged);
        }
    }
}
