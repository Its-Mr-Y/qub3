// Independent adversarial checks. Compiles actual Core/draft sources; no parallel World/Game model.
// Valid Hub messages come from the accepted-base disposable-server recording. Other messages are
// deliberate mutations, not a claim that synthetic metadata was emitted by the original server.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Qub3.Native.Tests
{
    public static class SectorWorldAdversarialChecks
    {
        static JObject recordedMatch, recordedState, recordedBegin;
        static readonly List<JObject> recordedWorld = new List<JObject>();
        static int passed, failed;
        static string filter = "";

        static JObject Copy(JObject j) => (JObject)j.DeepClone();
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        static void Check(string name, Action action)
        {
            if (!name.Contains(filter)) return;
            try { action(); passed++; Console.WriteLine("PASS " + name); }
            catch (Exception e) { failed++; Console.WriteLine("FAIL " + name + " :: " + e.GetType().Name + ": " + e.Message); }
        }
        static bool Rejected(Action action)
        {
            try { action(); return false; }
            catch (Exception e) when (!(e is OutOfMemoryException)) { return true; }
        }
        static JObject Begin(int mid = 77, string sector = "haven", int bodyCount = 1, int voxelIntegers = 4)
        {
            var b = Copy(recordedBegin);
            b["mid"] = mid; b["mode"] = sector; b["sector"] = sector;
            b["clouds"] = new JArray();
            b["bodyCount"] = bodyCount; b["voxelIntegers"] = voxelIntegers;
            return b;
        }
        static JObject End(int mid = 77) => new JObject { ["t"] = "nw", ["mid"] = mid, ["end"] = true };
        static JObject Body(int id = 0, string kind = "voxels", int mid = 77, int voxelIntegers = 4)
        {
            // Actual recorded voxel body header; add the review-gated 1.3 identity explicitly.
            var frame = Copy(recordedWorld.First(x => (string)x["body"]?["kind"] == "voxels"));
            frame["mid"] = mid;
            var b = (JObject)frame["body"];
            b["id"] = id; b["kind"] = kind;
            b["sourceKind"] = "asteroid"; b["sourceId"] = id; b["tint"] = 0;
            b["voxelIntegers"] = kind == "voxels" ? voxelIntegers : 0;
            if (kind == "box") b["half"] = new JArray(2, 3, 4);
            return frame;
        }
        static JObject Vox(JArray values = null, int offset = 0, int id = 0, int mid = 77) =>
            new JObject { ["t"] = "nw", ["mid"] = mid, ["id"] = id, ["offset"] = offset,
                ["vox"] = values ?? new JArray(0, 0, 0, 1) };
        static World StrictWorld()
        {
            var w = new World { StrictSector = true }; w.BeginSectorEpoch(1, 77); return w;
        }
        static World Pending(bool body = true, int bodyCount = 1, int voxelIntegers = 4, int bodyVoxelIntegers = 4)
        {
            var w = StrictWorld(); w.Read(Begin(bodyCount: bodyCount, voxelIntegers: voxelIntegers)); if (body) w.Read(Body(voxelIntegers: bodyVoxelIntegers)); return w;
        }
        static void InvalidBegin(string name, Action<JObject> mutate)
        {
            Check("metadata/" + name, () => {
                var w = StrictWorld(); var b = Begin(); mutate(b);
                Require(Rejected(() => w.Read(b)), "unsafe begin was accepted");
                Require(!w.Ready, "unsafe begin certified a world");
            });
        }
        static void InvalidBody(string name, Action<JObject> mutate)
        {
            Check("body/" + name, () => {
                var w = Pending(false); var b = Body(); mutate((JObject)b["body"]);
                Require(Rejected(() => w.Read(b)), "unsafe body was accepted");
                Require(w.Bodies.Count == 0 && !w.Ready, "invalid body mutated pending state");
            });
        }
        static void WorldChecks()
        {
            Check("source/accepted-base recorded Hub roundtrip", () => {
                var w = new World();
                foreach (var frame in recordedWorld) w.Read(Copy(frame));
                Require(w.Ready && w.Mid == (int)recordedMatch["mid"], "actual recorded world did not finish");
                Require(w.Bodies.Count == recordedWorld.Count(x => x["body"] != null), "body count drift");
                foreach (var body in w.Bodies)
                {
                    var ints = recordedWorld.Where(x => (int?)x["id"] == body.Id && x["vox"] != null)
                        .SelectMany(x => ((JArray)x["vox"]).Select(n => (int)n)).ToArray();
                    Require(body.Voxels.SequenceEqual(ints), "actual recorded integer offsets changed");
                    Require(body.Solid.Count == ints.Length / 4, "actual recorded cell index not preserved");
                }
            });
            Check("lifecycle/orphan end", () => {
                var w = new World(); Require(Rejected(() => w.Read(End(0))) && !w.Ready, "orphan end accepted");
            });
            Check("lifecycle/duplicate begin", () => {
                var w = Pending(); Require(Rejected(() => w.Read(Begin())), "duplicate begin erased an active world");
            });
            Check("lifecycle/new MID begin without match reset", () => {
                var w = Pending(); Require(Rejected(() => w.Read(Begin(78))), "nested new MID begin accepted");
            });
            Check("lifecycle/duplicate end", () => {
                var w = Pending(); w.Read(Vox()); w.Read(End());
                Require(Rejected(() => w.Read(End())), "duplicate end accepted");
            });
            Check("lifecycle/post-end body", () => {
                var w = Pending(); w.Read(Vox()); w.Read(End());
                Require(Rejected(() => w.Read(Body(1))) && w.Bodies.Count == 1, "post-end body changed world");
            });
            foreach (string kind in new[] { "body", "vox", "end" })
                Check("identity/wrong MID " + kind, () => {
                    var w = Pending(); var f = kind == "body" ? Body(1) : kind == "vox" ? Vox() : End();
                    f["mid"] = 78; Require(Rejected(() => w.Read(f)) && !w.Ready, "wrong MID was retained");
                });
            foreach (string bad in new[] { "black-rim", "arena", "", "Haven" })
                InvalidBegin("unknown sector " + bad, b => b["sector"] = bad);
            InvalidBegin("mode sector disagreement", b => b["mode"] = "rim");
            InvalidBegin("noninteger MID", b => b["mid"] = 77.25);
            InvalidBegin("negative MID", b => b["mid"] = -1);
            foreach (var n in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1 })
            {
                var value = n;
                InvalidBegin("bound " + value, b => b["bound"] = value);
                InvalidBegin("voxelSize " + value, b => b["voxelSize"] = value);
                InvalidBegin("torus R " + value, b => b["torus"]["R"] = value);
                InvalidBegin("torus r " + value, b => b["torus"]["r"] = value);
            }
            InvalidBegin("oversized bound", b => b["bound"] = double.MaxValue);
            InvalidBegin("missing gates", b => b.Remove("gates"));
            InvalidBegin("unknown gate destination", b => b["gates"] = new JArray(new JObject { ["p"] = new JArray(0, 0, 0), ["to"] = "arena" }));
            InvalidBegin("NaN gate position", b => b["gates"][0]["p"][0] = double.NaN);
            InvalidBegin("unknown cloud kind", b => b["clouds"] = new JArray(new JObject { ["id"] = 0, ["kind"] = "solid", ["p"] = new JArray(0, 0, 0), ["r"] = 10 }));
            InvalidBegin("NaN cloud radius", b => b["clouds"] = new JArray(new JObject { ["id"] = 0, ["kind"] = "gas", ["p"] = new JArray(0, 0, 0), ["r"] = double.NaN }));
            InvalidBegin("missing cloud id", b => b["clouds"] = new JArray(new JObject { ["kind"] = "gas", ["p"] = new JArray(0, 0, 0), ["r"] = 10 }));
            InvalidBegin("cloud count limit", b => b["clouds"] = new JArray(Enumerable.Range(0, 33).Select(i => new JObject { ["id"] = i, ["kind"] = "gas", ["p"] = new JArray(0, 0, 0), ["r"] = 10 })));
            InvalidBody("unknown kind", b => b["kind"] = "terrain");
            InvalidBody("unknown source kind", b => b["sourceKind"] = "ore-grant");
            InvalidBody("negative wire id", b => b["id"] = -1);
            InvalidBody("nonsequential wire id", b => b["id"] = 1000);
            InvalidBody("fractional wire id", b => b["id"] = 0.25);
            InvalidBody("fractional source id", b => b["sourceId"] = 0.25);
            InvalidBody("missing asteroid tint", b => b.Remove("tint"));
            InvalidBody("fractional tint", b => b["tint"] = 0.25);
            InvalidBody("negative radius", b => b["r"] = -1);
            InvalidBody("NaN radius", b => b["r"] = double.NaN);
            InvalidBody("infinite position", b => b["p"][1] = double.PositiveInfinity);
            InvalidBody("short position", b => b["p"] = new JArray(0, 0));
            InvalidBody("tint above 3", b => b["tint"] = 4);
            InvalidBody("negative source id", b => b["sourceId"] = -1);
            Check("body/duplicate wire id", () => {
                var w = Pending(); Require(Rejected(() => w.Read(Body())), "duplicate wire id accepted");
                Require(w.Bodies.Count == 1, "duplicate header appended");
            });
            Check("body/duplicate source identity", () => {
                var w = Pending(); var b = Body(1); b["body"]["sourceId"] = 0;
                Require(Rejected(() => w.Read(b)), "ambiguous mined source id accepted");
            });
            Check("body/512-body cap", () => {
                var w = Pending(false, bodyCount: 512, voxelIntegers: 0);
                for (int i = 0; i < 512; i++) w.Read(Body(i, "sphere"));
                Require(Rejected(() => w.Read(Body(512, "sphere"))) && w.Bodies.Count == 512, "body limit failed");
            });
            Check("chunk/valid integer offsets and cell indexes", () => {
                var w = Pending(voxelIntegers: 8, bodyVoxelIntegers: 8); w.Read(Vox()); w.Read(Vox(new JArray(1, 0, 0, 2), 4)); w.Read(End());
                Require(w.Bodies[0].Voxels.Count == 8 && w.Bodies[0].Solid.Count == 2, "offset interpreted as cells");
                w.Mine(0, 1, true);
                Require(w.Bodies[0].Solid.Contains((0, 0, 0)) && !w.Bodies[0].Solid.Contains((1, 0, 0)), "Mine did not use 0-based cell index");
                w.Mine(0, 1, false); Require(w.Bodies[0].Solid.Count == 2, "restore did not restore same cell");
            });
            foreach (int offset in new[] { -4, 1, 4, int.MaxValue })
                Check("chunk/noncontiguous offset " + offset, () => {
                    var w = Pending(); Require(Rejected(() => w.Read(Vox(offset: offset))), "bad offset accepted");
                    Require(w.Bodies[0].Voxels.Count == 0 && w.Bodies[0].Solid.Count == 0, "bad offset mutated body");
                });
            Check("chunk/fractional offset", () => {
                var w = Pending(); var f = Vox(); f["offset"] = 0.25;
                Require(Rejected(() => w.Read(f)), "fractional offset truncated to zero");
            });
            Check("chunk/declared body count prevents shortened world", () => {
                var w = StrictWorld(); var b = Begin(); b["bodyCount"] = 2; w.Read(b); w.Read(Body()); w.Read(Vox());
                Require(Rejected(() => w.Read(End())) && !w.Ready, "missing declared body certified");
            });
            Check("chunk/declared integer count prevents missing final chunk", () => {
                var w = StrictWorld(); var b = Begin(); b["voxelIntegers"] = 8; w.Read(b); w.Read(Body(voxelIntegers: 8)); w.Read(Vox());
                Require(Rejected(() => w.Read(End())) && !w.Ready, "truncated declared integer stream certified");
            });
            Check("chunk/duplicate chunk", () => {
                var w = Pending(); w.Read(Vox());
                Require(Rejected(() => w.Read(Vox())) && w.Bodies[0].Voxels.Count == 4, "duplicate chunk retained");
            });
            Check("chunk/unknown body", () => { var w = Pending(); Require(Rejected(() => w.Read(Vox(id: 1))), "unknown body accepted"); });
            Check("chunk/nonvoxel target", () => {
                var w = Pending(false); w.Read(Body(kind: "sphere"));
                Require(Rejected(() => w.Read(Vox())), "voxels attached to a sphere");
            });
            Check("chunk/quadruple alignment", () => {
                var w = Pending(); Require(Rejected(() => w.Read(Vox(new JArray(0, 0, 0)))) && w.Bodies[0].Voxels.Count == 0, "partial cell retained");
            });
            Check("chunk/empty chunk", () => { var w = Pending(); Require(Rejected(() => w.Read(Vox(new JArray()))), "empty chunk accepted"); });
            Check("chunk/frame integer cap", () => {
                var w = Pending(voxelIntegers: 4100, bodyVoxelIntegers: 4100); var a = new JArray(Enumerable.Range(0, 4100).Select(i => i % 4 == 0 ? i / 4 : 0));
                Require(Rejected(() => w.Read(Vox(a))) && w.Bodies[0].Voxels.Count == 0, ">4096 integer frame retained");
            });
            Check("chunk/fractional coordinate", () => { var w = Pending(); Require(Rejected(() => w.Read(Vox(new JArray(0.5, 0, 0, 1)))), "fraction silently truncated"); });
            Check("chunk/failed conversion is atomic", () => {
                var w = Pending(voxelIntegers: 8, bodyVoxelIntegers: 8); var b = w.Bodies[0];
                Require(Rejected(() => w.Read(Vox(new JArray(0, 0, 0, 1, 1, 0, 0, "not-an-int")))), "invalid integer accepted");
                Require(b.Voxels.Count == 0 && b.Solid.Count == 0, "failed conversion partially appended packed array");
            });
            Check("chunk/duplicate coordinate aliases mined index", () => {
                var w = Pending(voxelIntegers: 8, bodyVoxelIntegers: 8);
                Require(Rejected(() => { w.Read(Vox(new JArray(0, 0, 0, 1, 0, 0, 0, 2))); w.Read(End()); }), "duplicate coordinate made two mined indices alias one solid cell");
            });
            Check("chunk/mixed body and end envelope", () => {
                var w = Pending(false); var b = Body(); b["end"] = true;
                Require(Rejected(() => w.Read(b)), "one frame can certify an empty voxel body");
            });
            Check("chunk/voxel body must contain cells", () => {
                var w = Pending(); Require(Rejected(() => w.Read(End())) && !w.Ready, "empty voxel body certified");
            });
            foreach (int index in new[] { -1, 1, 4, int.MaxValue })
                Check("mined/out-of-range cell " + index, () => {
                    var w = Pending(); w.Read(Vox()); w.Read(End());
                    Require(Rejected(() => w.Mine(0, index, true)) && w.Bodies[0].Solid.Count == 1, "invalid cell mutated occupancy");
                });
            Check("mined/hulk cannot be mined", () => {
                var w = Pending(false); var b = Body(); b["body"]["sourceKind"] = "hulk"; b["body"]["sourceId"] = 1000;
                b["body"].Value<JObject>().Remove("tint"); w.Read(b); w.Read(Vox()); w.Read(End());
                Require(Rejected(() => w.Mine(1000, 0, true)), "hulk accepted field mining event");
            });
        }

        sealed class Harness : IDisposable
        {
            public readonly Session Session;
            public readonly Game Game;
            public Harness(bool travel = true)
            {
                Session = new Session("http://127.0.0.1:1", travel ? 3 : 2);
                Game = new Game(Session); Game.Pump(0); Session.Connected = true;
                var welcome = new JObject { ["t"] = "welcome", ["pid"] = "synthetic-adversarial", ["prof"] = new JObject { ["callsign"] = "Adversarial" },
                    ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = travel ? 3 : 1,
                        ["features"] = travel ? new JArray("hub-flight", "hub-docking", "sector-travel") : new JArray("hub-flight", "hub-docking") } };
                Feed(welcome); Require(!Game.Fatal && Game.Welcomed, "test welcome failed");
            }
            public void Feed(JObject m, int? generation = null)
            {
                Session.Incoming.Enqueue(new InboundFrame(generation ?? Session.Generation, m)); Game.Pump(1);
            }
            public void Match(int mid = 77, string sector = "haven")
            {
                var m = Copy(recordedMatch); m["mid"] = mid; m["mode"] = sector; m["sector"] = sector; m["mined"] = new JArray(); m["nativeFlight"]["free"] = 0;
                Feed(m); Require(!Game.Fatal, "synthetic transition setup failed");
            }
            public void Complete(int mid = 77, string sector = "haven")
            {
                Feed(Begin(mid, sector)); Feed(Body(mid: mid)); Feed(Vox(mid: mid)); Feed(End(mid));
                Require(!Game.Fatal && Game.World.Ready, "test world did not finish");
                var state = Copy(recordedState); state["ack"] = 0; state["nativeFlight"]["free"] = 0;
                Feed(state); Require(Game.Playing, "initial authoritative state did not enable flight");
            }
            public void Dispose() { Session.Dispose(); }
        }
        static void Closed(Harness h)
        {
            Require(h.Game.Fatal && !h.Game.Playing && !h.Game.World.Ready && h.Game.World.Bodies.Count == 0
                && h.Game.Ships.Count == 0 && !h.Game.ConfirmedDock && !h.Game.ServerParked
                && h.Game.Predictor.Pending.Count == 0 && h.Game.PendingRimWarning == null, "malformed frame did not fail closed");
        }
        static void GameChecks()
        {
            Check("game/atomic world waits for end and state", () => {
                using (var h = new Harness()) {
                    int changed = 0; h.Game.WorldChanged += () => changed++; h.Match();
                    h.Feed(Begin()); h.Feed(Body()); h.Feed(Vox()); h.Feed(Copy(recordedState));
                    Require(!h.Game.Playing && changed == 0, "partial world enabled presentation or flight");
                    h.Feed(End()); Require(!h.Game.Playing && changed == 1, "end should publish once but still wait for state");
                }
            });
            Check("game/match resets old world commands dock ships whale warning", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); h.Game.Whale = new JObject { ["old"] = true };
                    h.Game.ConfirmedDock = h.Game.ServerParked = h.Game.ServerGearDown = true;
                    h.Game.Step(new Command { Throttle = .4 });
                    h.Feed(new JObject { ["t"] = "rimwarn", ["to"] = "rim", ["cargo"] = new JObject(), ["v"] = 0 });
                    h.Match(78, "drift");
                    Require(!h.Game.Playing && !h.Game.World.Ready && h.Game.World.Bodies.Count == 0
                        && h.Game.Predictor.Pending.Count == 0 && h.Game.Predictor.Sequence == 0
                        && !h.Game.ConfirmedDock && !h.Game.ServerParked && !h.Game.ServerGearDown
                        && h.Game.PendingRimWarning == null && h.Game.Whale == null, "old match state leaked across transition");
                }
            });
            foreach (string fault in new[] { "wrong MID", "wrong sector", "duplicate begin", "duplicate body", "NaN bound", "malformed cell" })
                Check("game/failclosed " + fault, () => {
                    using (var h = new Harness()) {
                        h.Match(); if (fault != "NaN bound") h.Feed(Begin());
                        if (fault == "wrong MID") h.Feed(End(78));
                        if (fault == "wrong sector") h.Feed(Begin(77, "rim"));
                        if (fault == "duplicate begin") h.Feed(Begin());
                        if (fault == "duplicate body") { h.Feed(Body()); h.Feed(Body()); }
                        if (fault == "NaN bound") { var b = Begin(); b["bound"] = double.NaN; h.Feed(b); }
                        if (fault == "malformed cell") { h.Feed(Body()); h.Feed(Vox(new JArray(0, 0, 0, "bad"))); }
                        Closed(h);
                    }
                });
            Check("game/unknown match mode revokes previous flight", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); var m = Copy(recordedMatch); m["mode"] = "arena"; h.Feed(m); Closed(h);
                }
            });
            Check("game/fatal latch cannot be rewelcomed in same generation", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); h.Feed(End(78)); Closed(h);
                    h.Feed(new JObject { ["t"] = "welcome", ["pid"] = "synthetic-adversarial",
                        ["prof"] = new JObject { ["callsign"] = "Adversarial" },
                        ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = 3,
                        ["features"] = new JArray("hub-flight", "hub-docking", "sector-travel") } });
                    Require(h.Game.Fatal && !h.Game.Welcomed && !h.Game.Playing, "queued welcome revived fatal connection");
                }
            });
            Check("game/unsupported welcome revokes previous flight", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); h.Feed(new JObject { ["t"] = "welcome",
                        ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 9, ["minor"] = 0 } }); Closed(h);
                }
            });
            Check("game/stale generation ignored", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); var world = h.Game.World;
                    h.Feed(Begin(999, "rim"), h.Session.Generation - 1);
                    Require(!h.Game.Fatal && h.Game.World == world && h.Game.Playing && h.Game.Sector == "haven", "stale transport frame changed active world");
                }
            });
            Check("game/generation reset clears all presentation state", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); h.Game.Whale = new JObject { ["old"] = true };
                    h.Session.Generation++; h.Session.Connected = false; h.Game.Pump(2);
                    Require(!h.Game.Playing && !h.Game.Welcomed && !h.Game.World.Ready && h.Game.Ships.Count == 0
                        && h.Game.Predictor.Pending.Count == 0 && h.Game.PendingRimWarning == null && h.Game.Whale == null,
                        "transport generation retained presentation or authorization");
                }
            });
            Check("game/disconnect clears pending world and dock immediately", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); h.Game.ConfirmedDock = true; h.Game.Step(new Command());
                    h.Session.Connected = false; h.Game.Pump(2);
                    Require(!h.Game.Playing && !h.Game.World.Ready && !h.Game.ConfirmedDock
                        && h.Game.Predictor.Pending.Count == 0 && h.Game.Ships.Count == 0, "disconnect left stale world or dock active");
                }
            });
            Check("game/match missing own ship rejected", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); var m = Copy(recordedMatch); m["mid"] = 78; m["mode"] = m["sector"] = "haven";
                    m["ships"] = new JArray(); h.Feed(m); Closed(h);
                }
            });
            foreach (string identity in new[] { "current", "stale MID", "missing MID", "stale generation" })
                Check("warning/rim explicit match identity " + identity, () => {
                    using (var h = new Harness()) {
                        h.Match(77, "hub"); h.Complete(77, "hub");
                        var nearGate = Copy(recordedState); nearGate["ack"] = 0;
                        nearGate["p"] = recordedBegin["gates"].OfType<JObject>().First(g => (string)g["to"] == "rim")["p"].DeepClone();
                        h.Feed(nearGate);
                        var warning = new JObject { ["t"] = "rimwarn", ["mid"] = identity == "stale MID" ? 78 : 77,
                            ["to"] = "rim", ["cargo"] = new JObject { ["iron"] = 3 }, ["v"] = 100 };
                        if (identity == "missing MID") warning.Remove("mid");
                        h.Feed(warning, identity == "stale generation" ? h.Session.Generation - 1 : h.Session.Generation);
                        Require(!h.Game.Fatal && h.Game.Playing, "warning identity should not break current authorized flight");
                        if (identity == "current") {
                            Require(h.Game.PendingRimWarning != null, "current warning was not presented at actual source gate");
                            Require(h.Game.ConfirmRim() && h.Game.PendingRimWarning == null && !h.Game.ConfirmRim(), "explicit acceptance was not exactly once");
                        }
                        else Require(h.Game.PendingRimWarning == null && !h.Game.ConfirmRim(), "stale/unidentified warning could be confirmed");
                    }
                });
            Check("game/old capability cannot accept nonHub world", () => {
                using (var h = new Harness(false)) {
                    var m = Copy(recordedMatch); m["mode"] = "haven"; h.Feed(m);
                    Require(h.Game.Fatal && !h.Game.Playing && !h.Game.World.Ready, "1.1 was allowed to enter Haven");
                }
            });
            Check("game/invalid initial mined indexes failclosed", () => {
                using (var h = new Harness()) {
                    var m = Copy(recordedMatch); m["mid"] = 77; m["mode"] = m["sector"] = "haven";
                    m["mined"] = new JArray { new JArray(0, new JArray(1)) }; h.Feed(m);
                    h.Feed(Begin()); h.Feed(Body()); h.Feed(Vox()); h.Feed(End()); Closed(h);
                }
            });
            Check("game/out-of-range voxel event failclosed", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); h.Feed(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("vx", 0, 4, 100) } }); Closed(h);
                }
            });
            Check("game/voxel event changes exact cell once without world rebuild", () => {
                using (var h = new Harness()) {
                    h.Match(); h.Complete(); int cells = 0, worlds = 0;
                    h.Game.WorldChanged += () => worlds++;
                    h.Game.VoxelChanged += (field, cell, removed) => { Require(field == 0 && cell == 0 && removed, "wrong cell event"); cells++; };
                    h.Feed(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("vx", 0, 0, 100) } });
                    Require(!h.Game.Fatal && cells == 1 && worlds == 0 && h.Game.World.Bodies[0].Solid.Count == 0, "voxel edit rebuilt or missed actual world");
                }
            });
        }
        static JObject NumericMatch()
        {
            var m = Copy(recordedMatch); m["mid"] = 77; m["mode"] = m["sector"] = "haven";
            m["mined"] = new JArray(); m["nativeFlight"]["free"] = 0; return m;
        }
        static void NumericAdmissionChecks(string sourceFile)
        {
            // All positive strict-wire fixtures now declare true counts. Omission is deliberate ONLY here.
            foreach (string field in new[] { "bodyCount", "voxelIntegers" })
            {
                foreach (string valueKind in new[] { "fractional", "string", "missing", "sentinel -1" })
                    Check("numeric/count/begin " + field + " " + valueKind, () => {
                        var w = StrictWorld(); var b = Begin(); int n = (int)b[field];
                        if (valueKind == "fractional") b[field] = n + .25;
                        if (valueKind == "string") b[field] = n.ToString();
                        if (valueKind == "missing") b.Remove(field);
                        if (valueKind == "sentinel -1") b[field] = -1;
                        Require(Rejected(() => w.Read(b)) && !w.Ready, "strict1.3 count accepted as optional/coerced: " + field);
                    });
            }
            foreach (string valueKind in new[] { "fractional", "string", "missing", "sentinel -1" })
                Check("numeric/count/voxel body " + valueKind, () => {
                    var w = Pending(false); var b = Body();
                    if (valueKind == "fractional") b["body"]["voxelIntegers"] = 4.25;
                    if (valueKind == "string") b["body"]["voxelIntegers"] = "4";
                    if (valueKind == "missing") ((JObject)b["body"]).Remove("voxelIntegers");
                    if (valueKind == "sentinel -1") b["body"]["voxelIntegers"] = -1;
                    Require(Rejected(() => w.Read(b)) && !w.Ready, "voxel body count accepted as optional/coerced");
                });
            foreach (string field in new[] { "mid", "you", "ship id", "spawn" })
                foreach (string valueKind in new[] { "fractional", "string" })
                    Check("numeric/match/" + field + " " + valueKind, () => {
                        using (var h = new Harness()) {
                            var m = NumericMatch(); var own = ((JArray)m["ships"]).OfType<JObject>().Single(j => (int)j["id"] == (int)m["you"]);
                            var target = field == "ship id" || field == "spawn" ? own : m;
                            string key = field == "ship id" ? "id" : field == "spawn" ? "sp" : field;
                            int n = (int)target[key]; target[key] = valueKind == "fractional" ? (JToken)(n + .25) : new JValue(n.ToString());
                            h.Feed(m); Closed(h);
                        }
                    });
            foreach (string field in new[] { "field id", "cell index" })
                foreach (string valueKind in new[] { "fractional", "string" })
                    Check("numeric/initial mined/" + field + " " + valueKind, () => {
                        using (var h = new Harness()) {
                            var m = NumericMatch(); JToken bad = valueKind == "fractional" ? (JToken).25 : new JValue("0");
                            m["mined"] = new JArray { new JArray(field == "field id" ? bad : new JValue(0),
                                new JArray { field == "cell index" ? bad : new JValue(0) }) };
                            h.Feed(m); if (!h.Game.Fatal) h.Complete(); Closed(h);
                        }
                    });
            foreach (string operation in new[] { "vx", "vr" })
                foreach (string field in new[] { "field id", "cell index" })
                    foreach (string valueKind in new[] { "fractional", "string" })
                        Check("numeric/edit/" + operation + " " + field + " " + valueKind, () => {
                            using (var h = new Harness()) {
                                h.Match(); h.Complete(); JToken bad = valueKind == "fractional" ? (JToken).25 : new JValue("0");
                                var row = new JArray(operation, field == "field id" ? bad : new JValue(0),
                                    field == "cell index" ? bad : new JValue(0), 999);
                                h.Feed(new JObject { ["t"] = "e", ["e"] = new JArray { row } }); Closed(h);
                            }
                        });
            Check("numeric/world/fractional MID is rejected without rounding", () => {
                var w = StrictWorld(); var b = Begin(); b["mid"] = 77.25;
                Require(Rejected(() => w.Read(b)) && !w.Ready, "fractional nw MID accepted");
            });
            foreach (string valueKind in new[] { "fractional", "string" })
                Check("numeric/warning/MID " + valueKind, () => {
                    using (var h = new Harness()) {
                        h.Match(77, "hub"); h.Complete(77, "hub"); var state = Copy(recordedState); state["ack"] = 0;
                        state["p"] = recordedBegin["gates"].OfType<JObject>().First(g => (string)g["to"] == "rim")["p"].DeepClone(); h.Feed(state);
                        var warning = new JObject { ["t"] = "rimwarn", ["mid"] = valueKind == "fractional" ? (JToken)77.25 : new JValue("77"),
                            ["to"] = "rim", ["cargo"] = new JObject(), ["v"] = 0 }; h.Feed(warning);
                        Require(h.Game.PendingRimWarning == null && !h.Game.ConfirmRim(), "noninteger warning MID aliases active match");
                    }
                });
            var malformed = new Dictionary<string, JArray> {
                { "x below signed byte", new JArray(-129, 0, 0, 0) }, { "x above signed byte", new JArray(128, 0, 0, 0) },
                { "y above signed byte", new JArray(0, 128, 0, 0) }, { "z below signed byte", new JArray(0, 0, -129, 0) },
                { "negative material", new JArray(0, 0, 0, -1) }, { "unknown material5", new JArray(0, 0, 0, 5) },
                { "Int32 material", new JArray(0, 0, 0, int.MaxValue) },
                { "duplicate coordinate", new JArray(0, 0, 0, 0, 0, 0, 0, 4) }
            };
            foreach (var item in malformed)
                Check("numeric/hulk/" + item.Key, () => {
                    var w = StrictWorld(); w.Read(Begin(voxelIntegers: item.Value.Count)); var b = Body(voxelIntegers: item.Value.Count);
                    b["body"]["sourceKind"] = "hulk"; b["body"]["sourceId"] = 1000; ((JObject)b["body"]).Remove("tint"); w.Read(b);
                    Require(Rejected(() => { w.Read(Vox((JArray)item.Value.DeepClone())); w.Read(End()); }) && !w.Ready,
                        "hulk bypassed packed source-format validation");
                });
            Check("numeric/hulk/material4 and signed-byte endpoints remain valid", () => {
                var w = StrictWorld(); w.Read(Begin(voxelIntegers: 8)); var b = Body(voxelIntegers: 8);
                b["body"]["sourceKind"] = "hulk"; b["body"]["sourceId"] = 1000; ((JObject)b["body"]).Remove("tint"); w.Read(b);
                w.Read(Vox(new JArray(-128, 0, 127, 4, 127, -128, 0, 0))); w.Read(End());
                Require(w.Ready && w.Bodies[0].Solid.Count == 2, "valid hulk material4/range rejected using asteroid material limits");
            });
            if (sourceFile != null)
                Check("numeric/count/omission permits truncated original-source prefix", () => {
                    var fixture = JObject.Parse(File.ReadAllText(sourceFile));
                    var section = ((JArray)fixture["sections"]).OfType<JObject>().First(x => (string)x["sector"] == "haven");
                    var frames = (JArray)section["frames"]; var start = Copy((JObject)frames[0]); start.Remove("bodyCount"); start.Remove("voxelIntegers");
                    var body = Copy(frames.OfType<JObject>().First(f => f["body"] != null)); ((JObject)body["body"]).Remove("voxelIntegers");
                    var chunk = Copy(frames.OfType<JObject>().First(f => f["vox"] != null));
                    var w = new World { StrictSector = true }; w.BeginSectorEpoch(1, (int)section["mid"]);
                    Require(Rejected(() => { w.Read(start); w.Read(body); w.Read(chunk); w.Read(End((int)section["mid"])); }) && !w.Ready,
                        "truncated genuine source-world prefix certified Ready after all declarations removed");
                });
        }

        static void SourceWorldChecks(string file)
        {
            var fixture = JObject.Parse(File.ReadAllText(file));
            foreach (JObject section in (JArray)fixture["sections"])
                Check("source/original JS " + (string)section["sector"] + " subset with source/wire identity", () => {
                    var w = new World { StrictSector = true }; w.BeginSectorEpoch(1, (int)section["mid"]);
                    foreach (JObject frame in (JArray)section["frames"]) w.Read(Copy(frame));
                    Require(w.Ready && w.Sector == (string)section["sector"], "actual emitted sector was not ready");
                    Require(w.Clouds.Count == (int)section["expectedCloudCount"], "actual gas-cloud metadata drift");
                    Require(w.Bodies.Count == ((JArray)section["expected"]).Count, "source body count changed");
                    foreach (JObject expected in (JArray)section["expected"])
                    {
                        var b = w.Bodies[(int)expected["id"]];
                        Require(b.Voxels.Count == (int)expected["integerCount"], "actual source integer count changed");
                        Require(b.SourceId == (int)expected["sourceId"] && b.SourceKind == (string)expected["sourceKind"], "wire index confused with original field/hulk identity");
                        byte[] bytes = new byte[b.Voxels.Count * 4];
                        for (int i = 0; i < b.Voxels.Count; i++)
                        {
                            int v = b.Voxels[i]; for (int j = 0; j < 4; j++) bytes[i * 4 + j] = (byte)(v >> (8 * j));
                        }
                        string hash;
                        using (var sha = System.Security.Cryptography.SHA256.Create())
                            hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                        Require(hash == (string)expected["packedInt32LeSha256"], "C# retained stream differs from original JS packed cells");
                    }
                });
        }
        static void BudgetCheck(long cap)
        {
            Check("budget/perworld total integers cap " + cap, () => {
                Require(cap >= 4096 && cap <= 32000000 && cap % 4 == 0, "choose a documented multiple-of-four cap between 4096 and 32m");
                var w = Pending(false, bodyCount: 512, voxelIntegers: (int)cap); long total = 0; int id = 0; bool rejected = false;
                // Each body stays below the existing 2m-integer body limit; all chunks <=4096.
                while (total <= cap && !rejected)
                {
                    w.Read(Body(id, voxelIntegers: 1000000)); int offset = 0;
                    while (offset < 1000000 && total <= cap)
                    {
                        int count = (int)Math.Min(4096, Math.Min(1000000 - offset, cap + 4 - total));
                        var a = new JArray();
                        for (int i = 0; i < count; i += 4) { int cell = (offset + i) / 4; a.Add(cell % 128 - 64); a.Add(cell / 128 % 128 - 64); a.Add(cell / 16384 - 64); a.Add(0); }
                        try { w.Read(Vox(a, offset, id)); }
                        catch (InvalidOperationException) { rejected = true; break; }
                        offset += count; total += count;
                    }
                    id++;
                }
                Require(rejected && total == cap, "world did not admit exactly its declared cap before rejecting overflow: " + total + " integers across " + id + " bodies");
                Require(w.Bodies.Sum(b => (long)b.Voxels.Count) == cap, "rejected overflow chunk mutated retained packed cells");
            });
        }
        public static int Main(string[] args)
        {
            if (args.Length == 0) { Console.Error.WriteLine("Usage: checker recorded-session.json [--filter substring] [--budget-cap integerCount]"); return 2; }
            long budget = 0; string sourceWorlds = null;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--filter") filter = args[++i];
                else if (args[i] == "--source-worlds") sourceWorlds = args[++i];
                else if (args[i] == "--budget-cap") budget = long.Parse(args[++i]);
                else throw new ArgumentException("Unknown option " + args[i]);
            }
            var fixture = JObject.Parse(File.ReadAllText(args[0]));
            Require((bool?)fixture["synthetic"] == true, "must use sanitized disposable-server fixture");
            foreach (JObject row in (JArray)fixture["trace"])
            {
                if ((string)row["direction"] != "server") continue;
                var m = (JObject)row["message"];
                if ((string)m["t"] == "match" && recordedMatch == null) recordedMatch = Copy(m);
                if ((string)m["t"] == "m" && recordedState == null) recordedState = Copy(m);
                if ((string)m["t"] == "nw") { recordedWorld.Add(Copy(m)); if ((bool?)m["begin"] == true) recordedBegin = Copy(m); }
            }
            Require(recordedMatch != null && recordedState != null && recordedBegin != null, "recording lacks real server messages");
            WorldChecks(); recordedMatch["nativeFlight"]["free"] = 0; recordedState["nativeFlight"]["free"] = 0; GameChecks(); NumericAdmissionChecks(sourceWorlds); if (sourceWorlds != null) SourceWorldChecks(sourceWorlds); if (budget > 0) BudgetCheck(budget);
            Console.WriteLine("RESULT passed=" + passed + " failed=" + failed + (budget == 0 ? " (large perworld allocation check not requested)" : ""));
            Console.WriteLine("Actual C# Core/draft sources only. No Unity/player/server/hardware acceptance claim.");
            return failed == 0 ? 0 : 1;
        }
    }
}
