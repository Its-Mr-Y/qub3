// Actual all-Core fishing state vs freshly executed original JS fishMsg/fishCatch fixture.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using Qub3.Native.ProposedFishing;
using Qub3.Native.ProposedFishingRope;

static class FishingRuntimeChecks
{
    static int checkedCount;
    static void Assert(bool pass, string label) { checkedCount++; if (!pass) throw new Exception("Fishing check: " + label); }
    static void Refuse(Action action, string label)
    {
        bool rejected = false; try { action(); } catch (Exception ex) when (ex is FormatException || ex is ArgumentException) { rejected = true; }
        Assert(rejected, label);
    }
    static bool Same(JToken a, JToken b)
    {
        if (a == null || b == null) return a == b;
        if (a.Type == JTokenType.Null || b.Type == JTokenType.Null) return a.Type == b.Type;
        if ((a.Type == JTokenType.Float || a.Type == JTokenType.Integer)
            && (b.Type == JTokenType.Float || b.Type == JTokenType.Integer))
            return (double)a == (double)b; // JSON 12 and 12.0 represent the same exact number.
        if (a.Type != b.Type) return false;
        if (a is JObject o && b is JObject p)
        {
            if (o.Count != p.Count) return false;
            foreach (var entry in o.Properties()) if (!p.ContainsKey(entry.Name) || !Same(entry.Value, p[entry.Name])) return false;
            return true;
        }
        if (a is JArray x && b is JArray y)
        {
            if (x.Count != y.Count) return false;
            for (int i = 0; i < x.Count; i++) if (!Same(x[i], y[i])) return false;
            return true;
        }
        return JToken.DeepEquals(a, b);
    }
    static void Compare(JToken a, JToken b, string label)
    {
        if (!Same(a, b) && a is JObject x && b is JObject y)
            foreach (var prop in x.Properties())
                if (!Same(prop.Value, y[prop.Name])) Console.Error.WriteLine("DIFF " + prop.Name + " " + prop.Value.Type + "/" + y[prop.Name]?.Type);
        Assert(Same(a, b), label + " expected=" + b + " got=" + a);
    }
    static V3 Vector(JToken t) => new V3((double)t[0], (double)t[1], (double)t[2]);
    static void Numeric(V3 got, JToken expected, string name)
    {
        var source = Vector(expected);
        Assert((got - source).Length < 1e-9, name + " source=" + source.X + "," + source.Y + "," + source.Z
            + " native=" + got.X + "," + got.Y + "," + got.Z);
    }
    static void RouteFixture(string file)
    {
        var trace = JObject.Parse(File.ReadAllText(file));
        var cases = (JArray)trace["cases"]; var results = (JArray)trace["result"];
        Assert(cases.Count == 4 && cases.Count == results.Count, "real original rope fixture count");
        for (int i = 0; i < cases.Count; i++)
        {
            var c = (JObject)cases[i]; var result = (JObject)results[i];
            var sphere = c["sphere"] as JObject;
            var rocks = sphere == null ? Array.Empty<FishingRock>()
                : new[] { new FishingRock(FishingRockKind.Sphere, Vector(sphere["c"]), (double)sphere["r"]) };
            var scene = new ProposedFishingCollisionScene(rocks, Array.Empty<FishingShip>(), null);
            V3 a = Vector(c["a"]), b = Vector(c["b"]);
            Numeric(scene.Move(a, b, false, 1.6), result["moved"], "original swept hook " + c["name"]);
            var state = new ProposedFishingRopeState();
            var route = ProposedFishingRopeRouter.Update(state, a, b, scene, 400, false);
            var expectedRoute = result["route"] as JArray;
            Assert((route == null && expectedRoute == null) ||
                (route != null && expectedRoute != null && route.Count == expectedRoute.Count), "route points " + c["name"]);
            if (route != null) for (int j = 0; j < route.Count; j++)
                Numeric(route[j], expectedRoute[j], "route point " + c["name"] + " / " + j);
            Assert(state.Blocked == (bool)result["blocked"], "original route blocked flag " + c["name"]);
            Assert(Math.Abs(state.Length - (double)result["length"]) < 1e-9, "original route length " + c["name"]);
        }
    }
    // Controlled 1.6 protocol overlay over two tracked SYNTHETIC disposable recordings.
    // No reflection into Game.LocalAlive: only actual match/m reconciliation admits Step.
    static void AdmittedGameStep(string recordedPath, string profilePath)
    {
        var recorded = JObject.Parse(File.ReadAllText(recordedPath));
        var station = JObject.Parse(File.ReadAllText(profilePath));
        Assert((bool?)recorded["synthetic"] == true && (bool?)station["synthetic"] == true,
            "only synthetic disposable server recordings");
        var messages = (JArray)recorded["trace"];
        JObject Message(string t) => (JObject)messages.First(row => (string)row["direction"] == "server"
            && (string)row["message"]?["t"] == t)["message"].DeepClone();
        var welcome = (JObject)((JArray)station["frames"]).First(row => (string)row["message"]?["t"] == "welcome")["message"].DeepClone();
        welcome["protocol"] = JObject.Parse("{\"name\":\"qub3-native\",\"major\":1,\"minor\":6,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\"]}");
        welcome["protocol"]["catalogHash"] = VerifiedFitCatalog.Hash;
        welcome["prof"]["fit"]["tool"] = "rig1";
        using (var session = new Session("http://127.0.0.1:18080", 6))
        {
            session.Generation = 1; session.Connected = true;
            var game = new Game(session, VerifiedFitCatalog.Hash);
            session.Incoming.Enqueue(new InboundFrame(1, welcome)); game.Pump(1);
            Assert(game.FishingSupported && game.Station.Supported && game.FishingRigFitted
                && !game.FishingInputAllowed, "welcome fit verified but no world/owner yet");
            var match = Message("match");
            int you = (int)match["you"];
            match["ships"] = new JArray(((JArray)match["ships"]).First(x => (int)x["id"] == you).DeepClone());
            match["mid"] = 77; match["mode"] = match["sector"] = "drift";
            match["nativeFlight"]["hub"] = false; match["nativeFlight"]["free"] = 0;
            game.Accept(match, 1.01);
            Assert(!game.FishingInputAllowed && !game.Playing, "match without world and ACK cannot send tool32");
            var begin = Message("nw");
            begin["mid"] = 77; begin["mode"] = begin["sector"] = "drift";
            begin["clouds"] = new JArray(); begin["gates"] = new JArray();
            begin["bodyCount"] = 0; begin["voxelIntegers"] = 0;
            game.Accept(begin, 1.02);
            game.Accept(new JObject { ["t"] = "nw", ["mid"] = 77, ["end"] = true }, 1.03);
            Assert(game.World.Ready && game.World.Edits.Ready && game.World.DeclaredBodyCount == 0
                && !game.FishingInputAllowed, "declared zero can be published, but ACK still needed");
            var own = Message("m"); own["ack"] = 0; own["sp"] = game.Predictor.Spawn;
            own["nativeFlight"]["free"] = 0; own["nativeFlight"]["hub"] = false;
            game.Accept(own, 1.04);
            Assert(game.Playing && game.LocalAlive && game.FishingScopeCurrent() && game.FishingInputAllowed,
                "real Game match/world/ACK/fit/life admit tool");
            Assert(game.Sector == "drift" && game.Generation == session.Generation
                && game.FishingScopeCurrent() && game.FishingInputAllowed,
                "actual accepted Drift/owner/world admits smoke arm after ordinary gate");
            var pressed = new Command { FishingTool = true, FirePrimary = true, FireSecondary = true,
                FireTimeMs = 1000, FireAimPrimary = new V3(0, 0, -1), FireAimSecondary = new V3(0, 0, -1) };
            game.Step(pressed);
            Assert(game.Predictor.Pending.Count == 1 && game.Predictor.Pending[0].Seq == 1
                && (int)game.Predictor.Pending[0].Wire()[8] == 33
                && game.Predictor.Pending[0].Wire().Count == 16,
                "actual admitted Game.Step emits original 32|1 with current seq and aim");
            game.Step(new Command { FishingTool = true });
            Assert(game.Predictor.Pending.Count == 2 && game.Predictor.Pending[1].Seq == 2
                && (int)game.Predictor.Pending[1].Wire()[8] == 0
                && game.Predictor.Pending[1].Wire().Count == 9, "actual release step stays ordinary input");
            var ordinaryGun = new Command { FirePrimary = true, FireSecondary = true };
            var unchangedGun = NativeFishingState.ModeCommand(ordinaryGun, false, false);
            Assert((unchangedGun.Flags & 3) == 3 && !unchangedGun.FishingTool,
                "outside fishing mode Host preserves both ordinary guns");
            var withheldHost = NativeFishingState.ModeCommand(ordinaryGun, true, false);
            Assert((withheldHost.Flags & 35) == 0,
                "unfitted fishing Host mode withholds fire instead of gun fallback");
            var admittedHost = NativeFishingState.ModeCommand(ordinaryGun, true, true);
            Assert((admittedHost.Flags & 35) == 33,
                "admitted fishing Host uses primary and tool32, never secondary");
            game.Step(new Command { FirePrimary = true });
            Assert(game.Predictor.Pending.Count == 3 && (game.Predictor.Pending[2].Flags & 33) == 1,
                "actual Game.Step still sends normal gun in combat mode");
            var withoutRig = (JObject)welcome["prof"].DeepClone();
            withoutRig["fit"]["tool"] = JValue.CreateNull();
            game.Accept(new JObject { ["t"] = "prof", ["prof"] = withoutRig }, 1.05);
            Assert(game.FishingScopeCurrent() && !game.FishingRigFitted && !game.FishingInputAllowed,
                "accepted unfitted profile withdraws actual fishing rig");
            game.Step(new Command { FishingTool = true, FirePrimary = true, FireSecondary = true });
            Assert(game.Predictor.Pending.Count == 4 && (game.Predictor.Pending[3].Flags & 35) == 0,
                "actual Game.Step unfitted requested tool cannot become primary/secondary guns");
            game.Accept(new JObject { ["t"] = "prof", ["prof"] = welcome["prof"].DeepClone() }, 1.06);
            Assert(game.FishingRigFitted, "accepted source-derived fitted profile restores rig");
            string acceptedSector = game.Sector;
            game.Sector = "hub";
            Assert(!game.FishingScopeCurrent() && !game.FishingInputAllowed
                && !game.FishingRequest("fishx"), "source Hub has no fishing intent even with fitted rig");
            var deniedHub = NativeFishingState.ModeCommand(new Command { FirePrimary = true, FireSecondary = true },
                true, game.FishingInputAllowed);
            Assert((deniedHub.Flags & 35) == 0,
                "Hub scope refuses tool and both guns; smoke must travel before arm");
            game.Sector = acceptedSector;
            Assert(game.Sector == "drift" && game.FishingScopeCurrent() && game.FishingInputAllowed,
                "restored accepted Drift scope admits source rig, unlike Hub");
            var originalWorld = game.World;
            game.World = new World();
            Assert(!game.FishingScopeCurrent() && !game.FishingInputAllowed
                && !game.FishingRequest("fishx"), "detached world cannot authorize fishing");
            game.Step(new Command { FishingTool = true, FirePrimary = true });
            Assert(game.Predictor.Pending.Count == 5 && (game.Predictor.Pending[4].Flags & 35) == 0,
                "actual Game.Step detached World denied tool cannot fire a gun");
            game.World = originalWorld;
            int pendingBeforeDeath = game.Predictor.Pending.Count;
            game.Accept(new JObject { ["t"] = "e", ["e"] = new JArray { new JArray("k", 99, you) } }, 1.07);
            Assert(!game.LocalAlive && !game.FishingInputAllowed,
                "accepted server kill withdraws private local life (not externally assigned)");
            game.Step(new Command { FishingTool = true, FirePrimary = true, FireSecondary = true });
            Assert(game.Predictor.Pending.Count == pendingBeforeDeath,
                "actual Game.Step after accepted death emits neither denied tool nor gun");
            session.Generation++;
            game.Pump(1.08);
            Assert(!game.FishingScopeCurrent() && !game.FishingInputAllowed
                && !game.FishingSupported && !game.LocalAlive,
                "generation reset withdraws life and fishing without externally setting LocalAlive");
        }
    }
    static void AcceptedStationProfileFacts()
    {
        var station = new Station();
        var profile = new JObject {
            ["cargo"] = new JObject(), ["vault"] = new JObject(),
            ["tradeSeq"] = 0, ["credits"] = 0,
            ["skills"] = new JObject { ["fishing"] = 14 }, ["bait"] = JValue.CreateNull(),
        };
        void Accept()
        {
            station.Accept(new JObject { ["t"] = "prof", ["prof"] = (JObject)profile.DeepClone() });
        }
        Accept();
        Assert(FishingProfileFacts.Read(station.Profile).FishingXp == 14
            && FishingProfileFacts.Read(station.Profile).BaitKnown, "Station accepted valid XP and explicit empty bait");
        ((JObject)profile["skills"])["fishing"] = 14.25;
        Accept(); Assert(FishingProfileFacts.Read(station.Profile).FishingXp == 14.25,
            "finite nonnegative fractional existing XP remains known");
        foreach (JToken bad in new JToken[] { new JObject { ["bad"] = true }, new JValue("not-xp"),
            new JValue(-1), new JValue(double.PositiveInfinity), new JValue(9007199254740992d),
            new JValue(System.Numerics.BigInteger.Parse("999999999999999999999999999999999999999999999999999999999999")) })
        {
            ((JObject)profile["skills"])["fishing"] = bad;
            Accept(); Assert(FishingProfileFacts.Read(station.Profile).FishingXp == null,
                "Station accepts but fishing HUD withholds malformed XP: " + bad.Type);
        }
        profile["skills"] = new JArray(14);
        Accept(); Assert(FishingProfileFacts.Read(station.Profile).FishingXp == null,
            "accepted non-object skills container cannot throw at HUD");
        profile.Remove("skills"); profile.Remove("bait");
        station.Reset(); // Station intentionally merges partial profiles; only new scope is unknown.
        Accept(); Assert(FishingProfileFacts.Read(station.Profile).FishingXp == null
            && !FishingProfileFacts.Read(station.Profile).BaitKnown,
            "missing XP/bait remain unknown");
        foreach (JToken invalidBait in new JToken[] { new JValue("bad"), new JObject { ["item"]="softBait", ["n"]="2" },
            new JObject { ["item"]="softBait", ["n"]=0 }, new JObject { ["item"]="softBait", ["n"]=51 },
            new JObject { ["item"]="fakeBait", ["n"]=2 },
            new JObject { ["item"]="softBait", ["n"]=new JValue(System.Numerics.BigInteger.Parse("999999999999999999999999999999999999999999999")) } })
        {
            profile["bait"] = invalidBait; Accept();
            var facts = FishingProfileFacts.Read(station.Profile);
            Assert(!facts.BaitKnown && facts.BaitItem == null && facts.BaitCount == null,
                "accepted malformed bait suppressed instead of cast/invented");
        }
        profile["bait"] = new JObject { ["item"]="softBait", ["n"]=2 };
        Accept(); var validBait = FishingProfileFacts.Read(station.Profile);
        Assert(validBait.BaitKnown && validBait.BaitItem == "softBait" && validBait.BaitCount == 2,
            "Station accepted original item and positive bait count");
    }
    static int Main(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("Need original JS lifecycle/rope + synthetic match/profile fixtures");
        RouteFixture(args[1]);
        AdmittedGameStep(args[2], args[3]);
        AcceptedStationProfileFacts();
        var source = JObject.Parse(File.ReadAllText(args[0]));
        var fish = new NativeFishingState();
        Assert(!fish.HasLines, "fresh state has no active visual lines");
        var actor = new RemoteShip { Id = 1, Hull = "fighter" };
        var actors = new Dictionary<int, RemoteShip> { [1] = actor, [2] = new RemoteShip { Id = 2 } };
        fish.Begin(JObject.Parse("{\"ships\":[{\"id\":1},{\"id\":2}],\"lines\":[]}"), actors);
        Assert(fish.Phase.Known && fish.Phase.Snapshot == null, "match phase known ended without inferred line");
        var packets = (JArray)source["cases"]; var result = (JArray)source["result"];
        Assert(packets.Count == result.Count && packets.Count == 8, "original fixture count");
        for (int i = 0; i < packets.Count; i++)
        {
            var m = (JObject)packets[i];
            if ((string)m["t"] == "fs") fish.State(m, 1000 + i * 10, 1, actor);
            else fish.Catch(m, 1);
            var p = fish.Phase.Snapshot;
            var line = fish.LocalLine(1);
            var observed = new JObject
            {
                ["phase"] = p == null ? JValue.CreateNull() : new JValue(p.Phase.ToString().ToLowerInvariant()),
                ["hook"] = p == null ? null : new JArray(p.Hook.X, p.Hook.Y, p.Hook.Z),
                ["tension"] = p?.Tension,
                ["progress"] = p?.Progress,
                ["pathLength"] = line?.Rope.Path?.Length,
                ["catchTag"] = i == packets.Count - 1 ? fish.OfferedTag : null,
            };
            // On JS catch the card retains m.tag while local phase/line end.
            Compare(observed, result[i], "original fishMsg/fishCatch packet " + i);
        }
        Assert(fish.LastCatch != null && (string)fish.LastCatch["id"] == "haven_peachskip", "catch from server receipt only");
        Assert(fish.CatchCardPending, "card receipt shown once"); fish.AcknowledgeCard();
        Assert(!fish.CatchCardPending, "receipt acknowledgment not a second catch");
        var valid = (JObject)packets[0].DeepClone();
        var bad = (JObject)valid.DeepClone(); bad["b"] = new JArray(1, 2);
        Refuse(() => fish.State(bad, 2000, 1, actor), "malformed hook rejected");
        bad = (JObject)valid.DeepClone(); bad["line"] = new JArray(new JArray(0,0,0));
        Refuse(() => fish.State(bad, 2001, 1, actor), "short route rejected");
        bad = (JObject)valid.DeepClone(); bad["tn"] = "NaN";
        Refuse(() => fish.State(bad, 2002, 1, actor), "non-numeric tension rejected");
        bad = (JObject)valid.DeepClone(); bad["ph"] = "grant";
        Refuse(() => fish.State(bad, 2003, 1, actor), "unknown phase rejected, no local grant");
        bad = (JObject)packets[7].DeepClone(); bad["id"] = "invented_fish";
        Refuse(() => fish.Catch(bad, 1), "unknown species receipt rejected");
        Assert(fish.Phase.Snapshot == null && fish.OfferedTag == 7, "malformed frames do not undo known receipt");
        fish.Event(new JArray("fl", 2, 1, 2, 3, new JArray(new JArray(0,0,0), new JArray(1,2,3))), actors);
        Assert(fish.Phase.Snapshot == null && fish.LocalLine(2) != null, "public line never creates private bite");
        Assert(fish.HasLines, "accepted other-pilot line requires scene work");
        fish.Event(new JArray("fb", 2, 1), actors);
        Assert(fish.Phase.Snapshot == null && !fish.CatchCardPending, "splash never grants catch");
        fish.Event(new JArray("fl", 2), actors);
        Assert(fish.LocalLine(2) == null, "broadcast line removal");
        Refuse(() => fish.PocketReceived(JObject.Parse("{\"tag\":7,\"p\":[0,0,0]}")),
            "pocket without accepted trail rejected");
        fish.TrailReceived(JObject.Parse("{\"tag\":7,\"path\":[[0,0,0],[2,3,4]],\"speed\":16}"));
        Assert(fish.OfferedTag == null && fish.TrailTag == 7 && fish.Trail.Count == 2,
            "accepted trail replaces offer, not a catch reward");
        Refuse(() => fish.PocketReceived(JObject.Parse("{\"tag\":8,\"p\":[2,3,4]}")),
            "wrong tagged pocket rejected");
        Assert(fish.TrailTag == 7 && fish.PocketTag == null, "wrong tag cannot clear valid trail");
        fish.PocketReceived(JObject.Parse("{\"tag\":7,\"p\":[2,3,4]}"));
        Assert(fish.PocketTag == 7 && fish.Trail == null, "matching server pocket only");
        fish.Mark(JObject.Parse("{\"rock\":1,\"support\":2,\"p\":[30,30,30],\"by\":\"Synthetic\"}"));
        Assert(fish.PocketTag == 7, "unrelated mark cannot release pocket");
        fish.Mark(JObject.Parse("{\"rock\":1,\"support\":2,\"p\":[2,3,4],\"by\":\"Synthetic\"}"));
        Assert(fish.PocketTag == null && fish.Marks.Count == 1, "matching author-supplied mark clears pocket");
        var scene = new Game(new Session("http://127.0.0.1:18080", 5));
        Assert(!scene.FishingSupported && !scene.FishingScopeCurrent()
            && !scene.FishingInputAllowed && !scene.FishingRequest("fishTag", 7), "1.5 never enables fishing");
        Assert(!NativeFishingScene.TryCapture(scene, 1, out _, out _), "unknown/unpublished world not clear space");
        var policy = new FishingPhasePolicy(); policy.BeginKnownEnded();
        var reel = new FishingPhasePacket { Phase = FishingPhase.Reel, Hook = new V3(1, 2, 3),
            Tension = .8, Progress = .6, Pull = .2, WindowSeconds = 0 };
        Assert(policy.TryAccept(reel, 1000, out _, out _), "known reel packet");
        var context = new FishingHudContext { State = "match", Sector = "haven", HasPlayer = true,
            PlayerAlive = false, ViewWidth = 1280, ReticleX = 640, ReticleY = 360, AnimationSeconds = 2 };
        Assert(policy.TryDraw(context, 1020, out var dead, out _) && !dead.Admitted,
            "dead player blocked before HUD easing");
        Assert(policy.Snapshot.DisplayTension == .8, "dead draw leaves easing untouched");
        context.PlayerAlive = true;
        Assert(policy.TryDraw(context, 1020, out var live, out _) && live.Admitted,
            "alive admitted HUD draw");
        Assert(Math.Abs(live.Strain.Value - .8) < 1e-12, "reel initial tension already known");
        Assert(policy.TryAccept(new FishingPhasePacket { Phase = FishingPhase.Reel, Hook = new V3(1, 2, 3),
            Tension = .2, Progress = .2, Pull = .2 }, 1030, out _, out _), "new authoritative tension");
        Assert(policy.TryDraw(context, 1040, out var eased, out _) && Math.Abs(eased.Strain.Value - .59) < 1e-12,
            "exact .35 once per HUD repaint");
        var tool = new Command { FirePrimary = true, FishingTool = true };
        Assert((tool.Flags & 33) == 33, "tool32 only with primary");
        tool.FirePrimary = false; Assert((tool.Flags & 32) == 0, "release sends no tool bit");
        tool.FirePrimary = true; tool.FireSecondary = true; Assert((tool.Flags & 32) == 0, "32|1|2 impossible");
        Assert(FishingMountCatalog.TrySourceRadius("fighter", out double radius) && radius == 3.8,
            "source hull radius product");
        Assert(!FishingMountCatalog.TrySourceRadius("unknown", out _), "unknown hull not fighter fallback");
        fish.Reset();
        Assert(!fish.HasLines, "scope reset removes all active visual scene work");
        Assert(fish.Phase.Snapshot == null && !fish.Phase.Known && fish.OfferedTag == null
            && fish.LocalLine(1) == null && fish.LastCatch == null, "scope reset withdraws line, tag, receipt");
        Console.WriteLine("PASS actual all-Core fishing checks=" + checkedCount + " (JS original 8 frames, malformed/scope/HUD/input negatives)");
        return 0;
    }
}
