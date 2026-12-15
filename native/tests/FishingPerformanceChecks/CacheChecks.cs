using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedFishingRope;

static class CacheChecks
{
    static int assertions;
    static void Check(bool yes, string why) { assertions++; if (!yes) throw new Exception("Cache: " + why); }
    static JObject Recorded(JArray rows, string type) => (JObject)rows.First(row =>
        (string)row["direction"] == "server" && (string)row["message"]?["t"] == type)["message"].DeepClone();

    internal static void Run(string driftPath, string sessionPath, string profilePath)
    {
        var original = JObject.Parse(File.ReadAllText(driftPath));
        var session = JObject.Parse(File.ReadAllText(sessionPath));
        var profile = JObject.Parse(File.ReadAllText(profilePath));
        Check((int)original["counts"]["bodies"] == 113
            && (int)original["counts"]["fields"] == 110 && (bool?)session["synthetic"] == true
            && (bool?)profile["synthetic"] == true, "original 113-body Drift + disposable auth frames");
        var rows = (JArray)session["trace"];
        var welcome = (JObject)((JArray)profile["frames"])
            .First(row => (string)row["message"]?["t"] == "welcome")["message"].DeepClone();
        welcome["protocol"] = JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":6,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\"]}");
        welcome["protocol"]["catalogHash"] = VerifiedFitCatalog.Hash;
        welcome["prof"]["fit"]["tool"] = "rig1";
        using (var transport = new Session("http://127.0.0.1:18080",6))
        {
            transport.Generation = 1; transport.Connected = true;
            var game = new Game(transport, VerifiedFitCatalog.Hash);
            transport.Incoming.Enqueue(new InboundFrame(1,welcome)); game.Pump(1);
            var match = Recorded(rows,"match"); int you = (int)match["you"];
            match["ships"] = new JArray(((JArray)match["ships"]).First(x => (int)x["id"] == you).DeepClone());
            match["mid"] = 77; match["mode"] = match["sector"] = "drift";
            match["nativeFlight"]["hub"] = false; match["nativeFlight"]["free"] = 0;
            game.Accept(match,1.01);
            foreach(JObject frame in (JArray)original["frames"]) game.Accept(frame,1.02);
            var ack = Recorded(rows,"m"); ack["ack"] = 0; ack["sp"] = game.Predictor.Spawn;
            ack["nativeFlight"]["hub"] = false; ack["nativeFlight"]["free"] = 0;
            game.Accept(ack,1.04);
            Check(game.FishingScopeCurrent() && game.World.Ready && game.World.Bodies.Count == 113
                && game.World.Edits.FieldCount == 110 && game.FishingRigFitted,
                "actual accepted Game/Drift/world/own ACK scope");
            // A new, fully accepted parser publication (not just a begin attempt)
            // also grants a fresh full-validation capture on its own owner/scope.
            var newWorld = new World { StrictSector=true };
            var beforeBegin = newWorld.WriterWitness;
            newWorld.BeginSectorEpoch(1,77);
            Check(ReferenceEquals(beforeBegin,newWorld.WriterWitness),
                "epoch attempt alone does not grant publication permission");
            foreach (JObject frame in (JArray)original["frames"]) newWorld.Read(frame);
            FishingWorldRockCapture newPublication=null;
            Check(newWorld.Ready && !ReferenceEquals(beforeBegin,newWorld.WriterWitness)
                && ProposedPublishedFishingWorldBridge.TryCapture(newWorld,()=>newWorld.Ready,
                    out newPublication,out _) && newPublication.TryGetRocks(out var newRocks,out _)
                && newRocks.Count==113, "new accepted parser publication fully validates rock DTO");
            newPublication.Retire();
            var acceptedPublication=newWorld.WriterWitness;
            int directField=newWorld.Bodies.First(x=>x.SourceKind=="asteroid").SourceId;
            Check(newWorld.Edits.Apply(newWorld.Edits.WorldEpoch,77,directField,0,true)
                    == SectorVoxelEdits.EditResult.Changed
                && ReferenceEquals(acceptedPublication,newWorld.WriterWitness),
                "direct edits helper cannot impersonate accepted World.Mine");
            Check(newWorld.Edits.Apply(newWorld.Edits.WorldEpoch,77,directField,0,false)
                    == SectorVoxelEdits.EditResult.Changed
                && ReferenceEquals(acceptedPublication,newWorld.WriterWitness),
                "direct edit-and-undo ABA cannot grant writer permission");
            try { newWorld.Read(new JObject { ["mid"]=76, ["body"]=new JObject() });
                throw new Exception("Wrong-MID read was accepted"); }
            catch (InvalidOperationException) { }
            Check(ReferenceEquals(acceptedPublication,newWorld.WriterWitness),
                "wrong-MID published read grants no accepted-writer permission");
            try { newWorld.Mine(511,0,true);
                throw new Exception("Unknown field edit was accepted"); }
            catch (InvalidOperationException) { }
            Check(ReferenceEquals(acceptedPublication,newWorld.WriterWitness),
                "unknown published edit grants no accepted-writer permission");
            var failedChunk=new World { StrictSector=true };
            failedChunk.BeginSectorEpoch(1,77);
            failedChunk.Read((JObject)((JArray)original["frames"])[0]);
            var beforeFailedChunk=failedChunk.WriterWitness;
            var beforeAttempt=failedChunk.ChangeWitness;
            try { failedChunk.Read(new JObject { ["mid"]=77,["id"]=511,["offset"]=0,
                    ["vox"]=new JArray() });
                throw new Exception("Failed voxel chunk was accepted"); }
            catch (InvalidOperationException) { }
            Check(ReferenceEquals(beforeFailedChunk,failedChunk.WriterWitness)
                && !ReferenceEquals(beforeAttempt,failedChunk.ChangeWitness),
                "failed chunk rotates attempt but grants no accepted-writer permission");
            var cache = new NativeFishingSceneCache();
            bool Frame(double clock, out FishingWorldRockCapture capture, out System.Collections.Generic.IReadOnlyList<FishingRock> rock)
                => cache.TryFrame(game,clock,out capture,out rock,out _);
            Check(Frame(1.1,out var initial,out var rocks) && rocks.Count == 113,
                "first actual-scoped capture");
            Check(Frame(1.2,out var same,out var current) && ReferenceEquals(initial,same)
                && ReferenceEquals(rocks,current), "reuse exact immutable DTOs, not arbitrary Game global");
            // Capture the current Game clock each time; no clock/projection synthesis.
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            var allocations = GC.GetAllocatedBytesForCurrentThread(); var timer=Stopwatch.StartNew();
            for(int i=0;i<5;i++) Check(Frame(1.3+i*.016,out var again,out var list)
                && ReferenceEquals(initial,again) && ReferenceEquals(rocks,list), "steady draw " + i);
            timer.Stop();
            Console.WriteLine("actual Core Game TryFrame 113-body source Drift: draws=5 ms_per_draw="
                + (timer.Elapsed.TotalMilliseconds/5).ToString("F3")+" bytes_per_draw="
                + ((GC.GetAllocatedBytesForCurrentThread()-allocations)/5));
            var w=game.World; var b=w.Bodies[0];
            // An attempt invalidates a live index but does NOT grant the accepted-
            // writer permission required to rebuild it, even if the bytes are equal.
            var beforeWorldWitness=w.ChangeWitness;
            var beforeWriterWitness=w.WriterWitness;
            try { w.Read(new JObject { ["mid"]=77, ["body"]=new JObject() });
                throw new Exception("Rejected world read was accepted"); }
            catch (InvalidOperationException) { }
            Check(w.Ready && game.FishingScopeCurrent()
                && !ReferenceEquals(beforeWorldWitness,w.ChangeWitness)
                && ReferenceEquals(beforeWriterWitness,w.WriterWitness),
                "rejected World.Read invalidates without granting writer permission");
            Check(!Frame(1.42,out _,out _) && !initial.IsCurrent,
                "rejected read retires old DTO without granting a new one");
            int fieldId=w.Bodies.First(x=>x.SourceKind=="asteroid").SourceId;
            Check(w.Edits.Apply(w.Edits.WorldEpoch,76,fieldId,0,true)
                    == SectorVoxelEdits.EditResult.Stale
                && ReferenceEquals(beforeWriterWitness,w.WriterWitness)
                && !Frame(1.43,out _,out _), "wrong-MID edit is not a writer permission");
            Check(w.Mine(fieldId,0,true), "accepted mine changes occupancy after rejected read");
            Check(Frame(1.44,out var postWorldRead,out _) && !ReferenceEquals(postWorldRead,initial),
                "new accepted writer permits a fresh fully validated DTO");
            var unchangedWriter=w.WriterWitness;
            Check(!w.Mine(fieldId,0,true) && ReferenceEquals(unchangedWriter,w.WriterWitness)
                && Frame(1.445,out var unchanged,out _) && ReferenceEquals(unchanged,postWorldRead),
                "same-value mine cannot grant writer permission or retire current DTO");
            Check(w.Mine(fieldId,0,false), "inverse mine rotates accepted writer non-ABA");
            Check(Frame(1.45,out postWorldRead,out _) && !initial.IsCurrent,
                "inverse mine permits a new DTO without reviving old index");
            var originalPosition=b.Position;
            Check(ProposedPublishedFishingWorldBridge.TryCapture(w,()=>game.FishingScopeCurrent(),
                out var standalone,out _), "independent same-world published bridge capture");
            b.Position=new V3(b.Position.X+2,b.Position.Y,b.Position.Z);
            Check(!standalone.TryGetRocks(out _,out _), "full metadata scan refuses direct mutation");
            b.Position=originalPosition;
            Check(!standalone.TryGetRocks(out _,out _),
                "terminal bridge capture cannot revive after direct metadata undo");
            b.Position=new V3(b.Position.X+2,b.Position.Y,b.Position.Z);
            Check(!Frame(1.5,out _,out _), "direct public body metadata edit rejected");
            b.Position=originalPosition;
            Check(!Frame(1.6,out _,out _), "direct metadata undo cannot revive poisoned capture");
            Check(!postWorldRead.TryGetRocks(out _,out _), "old immutable DTO terminal after bad metadata");
            // Exact reviewer counterexample: poisoning followed by rejected read must
            // NOT unpoison the cache while Ready and the Game scope remain current.
            var poisonedAttempt=w.ChangeWitness;
            var poisonedWriter=w.WriterWitness;
            try { w.Read(new JObject { ["mid"]=77, ["body"]=new JObject() });
                throw new Exception("Poisoned rejected read was accepted"); }
            catch (InvalidOperationException) { }
            Check(w.Ready && game.FishingScopeCurrent()
                && !ReferenceEquals(poisonedAttempt,w.ChangeWitness)
                && ReferenceEquals(poisonedWriter,w.WriterWitness),
                "poisoned rejected read invalidates but grants no writer permission");
            Check(!Frame(1.65,out _,out _) && !postWorldRead.IsCurrent,
                "rejected read cannot unpoison restored metadata or revive old DTO");
            // Genuine accepted writer revision, not direct mutation, permits building a new world DTO.
            Check(w.Mine(fieldId,0,true), "accepted source ordinal edit changes occupancy");
            Check(Frame(1.7,out var edited,out var changed) && !ReferenceEquals(edited,initial)
                && !ReferenceEquals(changed,rocks), "accepted edit rebuilds current rock index");
            Check(w.Mine(fieldId,0,false), "accepted inverse edit is another witness");
            Check(!edited.TryGetRocks(out _,out _), "edit+undo ABA retires prior DTO");
            Check(Frame(1.8,out var restored,out _ ) && !ReferenceEquals(restored,edited), "regrowth rebuilds");
            var body=w.Bodies[1]; var before=body.Radius;
            body.Radius=before+1; Check(!Frame(1.9,out _,out _), "direct public radius mutation rejected");
            body.Radius=before; Check(!Frame(1.95,out _,out _), "radius undo cannot revive");
            // Direct public packed-cell edits (outside approved writers) must not be
            // treated as a new valid world when restored on the same witness.
            Check(w.Mine(fieldId,0,true), "writer starts fresh packed-cell scope");
            Check(Frame(2.0,out var packedLease,out _), "accepted edit permits fresh DTO");
            var voxel=w.Bodies.First(x=>x.SourceKind=="asteroid");
            int packedBefore=voxel.Voxels[0];
            bool packedDenied=false;
            try { ((System.Collections.Generic.IList<int>)voxel.Voxels)[0]=packedBefore==127?126:packedBefore+1; }
            catch (NotSupportedException) { packedDenied=true; }
            Check(packedDenied && voxel.Voxels[0]==packedBefore,
                "public packed voxel alias cannot write original source bytes");
            int sourceBefore=voxel.SourceId;voxel.SourceId=-1;
            Check(!Frame(2.01,out _,out _), "tracked source identity mutation rejected");
            voxel.SourceId=sourceBefore;
            Check(!Frame(2.02,out _,out _) && !packedLease.IsCurrent,
                "source identity undo cannot revive retired DTO");
            Check(w.Mine(fieldId,0,false), "writer restores fresh scope after bad public edit");
            Check(Frame(2.03,out var gatesLease,out _), "writer revision rebuilds indexes");
            w.Gates.Add(new JObject { ["to"]="hub", ["p"]=new JArray(1,2,3) });
            Check(!Frame(2.04,out _,out _), "direct mutable gates metadata rejected");
            w.Gates.RemoveAt(w.Gates.Count-1);
            Check(!Frame(2.05,out _,out _) && !gatesLease.IsCurrent,
                "gates undo cannot revive retired DTO");
            Check(w.Mine(fieldId,0,true), "writer refreshes gate-test scope");
            Check(Frame(2.06,out var actorLease,out _), "new accepted witness rebuilt");
            var own=game.Ships[you];
            game.Ships[you]=new RemoteShip { Id=you, Hull=own.Hull };
            Check(!Frame(2.07,out _,out _) && !actorLease.IsCurrent,
                "changed own actor reference immediately retires leased DTO");
            game.Ships[you]=own;
            Check(Frame(2.08,out var afterActor,out _) && !ReferenceEquals(afterActor,actorLease),
                "restored actor reference does not resurrect old lease");
            var attached=game.World;
            game.World=new World();
            Check(!Frame(2.09,out _,out _) && !afterActor.IsCurrent,
                "detached actual Game.World immediately retires old lease");
            game.World=attached;
            Check(Frame(2.1,out var afterWorld,out _) && !ReferenceEquals(afterWorld,afterActor),
                "restored Game.World reference requires fresh capture");
            // Same accepted Game clock used by WorldView: exact unrounded pre-Pump
            // render time. A bounded synthetic remote actor supplies typed known samples
            // to exercise Game.TryRemotePose, not a fabricated production ship pose.
            game.Accept(new JObject { ["t"]="s", ["ts"]=2000, ["s"]=new JArray() },2);
            int remoteId=600;
            var remote=new RemoteShip { Id=remoteId, Hull="fighter", SnapshotFlags=1,
                ScopeGeneration=game.Generation, ScopeMid=game.MatchMid,
                ScopeWorldEpoch=game.WorldEpoch, ScopeSpawn=game.Predictor.Spawn };
            remote.Add(new RemoteSample { ScopeSpawn=remote.ScopeSpawn,
                ServerMilliseconds=2000, Velocity=new V3(), P=new V3(0,0,0), Q=new Q4(0,0,0,1), Alive=true });
            remote.Add(new RemoteSample { ScopeSpawn=remote.ScopeSpawn,
                ServerMilliseconds=3000, Velocity=new V3(), P=new V3(100,0,0), Q=new Q4(0,0,0,1), Alive=true });
            game.Ships[remoteId]=remote; game.Fishing.AddShip(remoteId);
            RemoteSample poseA=null; FishingWorldRockCapture clockLease=null;
            Check(game.TryRemotePose(remoteId,2.5,out poseA) &&
                cache.TryFrame(game,2.5,out clockLease,out _,out var shipsA)
                && shipsA.Count==2 && ReferenceEquals(shipsA[1].Identity,remote)
                && shipsA[1].Position.X==poseA.P.X,
                "live typed remote actor uses exact Game frame clock");
            Check(game.TryRemotePose(remoteId,2.75,out var poseB) &&
                cache.TryFrame(game,2.75,out var clockAgain,out _,out var shipsB)
                && ReferenceEquals(clockLease,clockAgain) && shipsB[1].Position.X==poseB.P.X
                && poseB.P.X > poseA.P.X,
                "immutable world reused but remote pose is sampled anew each draw");
            remote.SnapshotFlags=null;
            Check(!cache.TryFrame(game,2.8,out _,out _,out _),
                "unknown remote flags never infer empty or stale pose");
            remote.SnapshotFlags=1;
            Check(cache.TryFrame(game,2.85,out var resumed,out _,out _)
                && ReferenceEquals(resumed,clockLease), "authoritative known remote facts resume without rock rebuild");
            cache.Retire();
            Check(!afterWorld.IsCurrent, "explicit view retirement closes DTO");
            transport.Generation++; game.Pump(2);
            Check(!Frame(2.01,out _,out _) && !game.FishingScopeCurrent(), "retired generation refuses old Game");
        }
        Console.WriteLine("PASS fishing cache actual all-Core assertions=" + assertions);
    }
}
