using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

class Checks
{
    static void Near(double actual, double want, string label)
    {
        if (double.IsNaN(actual) || Math.Abs(actual - want) > 2e-8 * Math.Max(1, Math.Abs(want)))
            throw new Exception(label + " actual=" + actual + " source=" + want);
    }

    static void Vec(V3 v, JToken a, string label)
    {
        Near(v.X, (double)a[0], label + ".x");
        Near(v.Y, (double)a[1], label + ".y");
        Near(v.Z, (double)a[2], label + ".z");
    }

    static void Q(Q4 q, JToken a, string label)
    {
        Near(q.X, (double)a[0], label + ".qx");
        Near(q.Y, (double)a[1], label + ".qy");
        Near(q.Z, (double)a[2], label + ".qz");
        Near(q.W, (double)a[3], label + ".qw");
    }

    static Command Cmd(JToken j) =>
        new Command
        {
            SkillMask = (int)j["mask"],
            Throttle = (double)j["throttle"],
            Yaw = (double)j["yaw"],
            Pitch = (double)j["pitch"],
            Roll = (double)j["roll"],
            Strafe = (double)j["strafe"],
            Lift = (double)j["lift"],
            Boost = (bool)j["boost"],
            Brake = (bool)j["brake"],
            EngineOff = (bool)j["engineOff"],
            GearDown = (bool)j["gearDown"],
            Stop = (bool)j["stop"],
        };

    static FlightState Init(JToken j)
    {
        var s = new FlightState
        {
            Position = FlightState.Vector(j["p"]),
            Velocity = FlightState.Vector(j["v"]),
            Angular = FlightState.Vector(j["av"]),
            Rotation = FlightState.Quaternion(j["q"]),
            Speed = (double)j["speed"],
            Turn = (double)j["turn"],
            Radius = (double)j["radius"],
            LandingHeight = (double)j["landing"],
            Throttle = (double)j["thr"],
            Energy = (double)j["be"],
            Cooldown = (double)j["bcd"],
            Free = (double)j["free"],
            Hub = (bool)j["hub"],
        };
        s.Skill.Hull = (string)j["hull"];
        s.Skill.Accept(j["sk"]);
        if (j["owner"].Type != JTokenType.Null)
            s.Skill.TetherOwnerPosition = FlightState.Vector(j["owner"]);
        return s;
    }

    static void Compare(FlightState s, JToken j, string id)
    {
        Vec(s.Position, j["p"], id + ".pos");
        Vec(s.Velocity, j["v"], id + ".vel");
        Vec(s.Angular, j["av"], id + ".av");
        Q(s.Rotation, j["q"], id);
        Near(s.Throttle, (double)j["thr"], id + ".thr");
        Near(s.Energy, (double)j["be"], id + ".be");
        Near(s.Cooldown, (double)j["bcd"], id + ".bcd");
        if (
            s.Boosting != (bool)j["boosting"]
            || s.EngineOff != (bool)j["eo"]
            || s.GearDown != (bool)j["gd"]
            || s.Parked != (bool)j["park"]
        )
            throw new Exception(id + ".flags");
        var a = j["sk"];
        double[] v =
        {
            s.Skill.Cd[0],
            s.Skill.Cd[1],
            s.Skill.Cd[2],
            s.Skill.Flare,
            s.Skill.Repair,
            s.Skill.Dash,
            s.Skill.Overcharge,
            s.Skill.Bulwark,
            s.Skill.Cloak,
            s.Skill.Siege,
            s.Skill.Ambush,
            s.Skill.Active,
            s.Skill.Tethered,
            s.Skill.Ram,
            s.Skill.Recall,
        };
        for (int i = 0; i < v.Length; i++)
            Near(v[i], (double)a[i], id + ".sk" + i);
        if (s.Skill.TetherOwnerId != (int)a[15])
            throw new Exception(id + ".ownerId");
    }

    static void Main(string[] args)
    {
        int frames = 0,
            skipped = 0,
            negative = 0,
            rewinds = 0;
        var data = JToken.Parse(File.ReadAllText(args.Length > 0 ? args[0] : "native/fixtures/skill-flight.json"));
        bool current = data is JObject;
        if (current) CurrentFixtureReceipt.Verify((JObject)data,args[0]);
        var rows = current ? (JArray)data["cases"] : (JArray)data;
        if (current && (string)data["schema"] != "current-skill-flight-v325") throw new Exception("current schema");
        var world = new World();
        if (current) foreach (JObject message in (JArray)data["world"]) world.Read(message);
        int impacts = 0, docks = 0;
        foreach (var row in rows)
        {
            if (current) CockpitDockGuidance.HubClockSeconds = (double)row["clocks"][0];
            var id = (string)row["id"];
            var s = Init(row["initial"]);
            var noGear = s.Copy();
            int stepIndex=0, corrections=0, parked=0;
            bool gearDiverged=false;
            if (
                id == "interceptor-activation"
                || id == "lancer-activation"
                || id == "breacher-activation"
                || id == "harpoon-activation"
            )
            {
                var wrong = Init(row["initial"]);
                var cmd = Cmd(row["commands"][0]["in"]);
                cmd.SkillMask = 0;
                Flight.Advance(wrong, cmd);
                wrong.Skill.Tick(Flight.Step);
                var expected = row["commands"][0]["out"];
                if (
                    (wrong.Position - FlightState.Vector(expected["p"])).Length < 1e-6
                    && (wrong.Angular - FlightState.Vector(expected["av"])).Length < 1e-6
                )
                    throw new Exception("negative mask control did not diverge: " + id);
                negative++;
            }
            if (
                id == "interceptor-expiring-dash"
                || id == "breacher-expiring-ram"
                || id == "lancer-expiring-siege"
            )
            {
                var wrong = Init(row["initial"]);
                wrong.Skill.Tick(Flight.Step);
                Flight.Advance(wrong, Cmd(row["commands"][0]["in"]));
                var expected = row["commands"][0]["out"];
                if (
                    (wrong.Position - FlightState.Vector(expected["p"])).Length < 1e-7
                    && (wrong.Angular - FlightState.Vector(expected["av"])).Length < 1e-7
                )
                    throw new Exception("negative tick-before-fly control did not diverge: " + id);
                negative++;
            }
            if (id == "interceptor-activation" || id == "breacher-activation")
            {
                var p = new Predictor { State = Init(row["initial"]) };
                var first = Cmd(row["commands"][0]["in"]);
                p.Predict(first);
                var second = Cmd(row["commands"][1]["in"]);
                p.Predict(second);
                var accepted = row["commands"][0]["out"];
                var snap = new JObject
                {
                    ["sp"] = 0,
                    ["ack"] = 1,
                    ["p"] = accepted["p"].DeepClone(),
                    ["v"] = accepted["v"].DeepClone(),
                    ["av"] = accepted["av"].DeepClone(),
                    ["q"] = accepted["q"].DeepClone(),
                    ["be"] = accepted["be"].DeepClone(),
                    ["bcd"] = accepted["bcd"].DeepClone(),
                    ["thr"] = accepted["thr"].DeepClone(),
                    ["eo"] = accepted["eo"].DeepClone(),
                    ["gd"] = accepted["gd"].DeepClone(),
                    ["park"] = (bool)accepted["park"] ? 1 : 0,
                    ["sk"] = accepted["sk"].DeepClone(),
                    ["nativeFlight"] = new JObject
                    {
                        ["speed"] = row["initial"]["speed"].DeepClone(),
                        ["turn"] = row["initial"]["turn"].DeepClone(),
                        ["radius"] = row["initial"]["radius"].DeepClone(),
                        ["landingHeight"] = row["initial"]["landing"].DeepClone(),
                        ["hub"] = row["initial"]["hub"].DeepClone(),
                        ["free"] = row["initial"]["free"].DeepClone(),
                        ["boosting"] = accepted["boosting"].DeepClone(),
                        ["handling"] = new JObject { ["turn"] = 1, ["brake"] = 1 },
                    },
                };
                if (!p.Reconcile(snap) || p.Pending.Count != 1)
                    throw new Exception("replay lost pending");
                Compare(p.State, row["commands"][1]["out"], id + "/replay");
                rewinds++;
                // Optional absent skill wire does not zero previous accepted timers.
                var hold = p.State.Skill.Cd[2];
                snap.Remove("sk");
                snap["ack"] = 2;
                if (!p.Reconcile(snap))
                    throw new Exception("optional replay rejected");
                Near(p.State.Skill.Cd[2], hold, "absent-sk-replay");
            }
            foreach (var step in row["commands"])
            {
                if (current)
                {
                    CockpitDockGuidance.HubClockSeconds = (double)row["clocks"][stepIndex];
                    world.SyncHubDiscs(CockpitDockGuidance.HubClockSeconds);
                }
                Flight.Advance(s, Cmd(step["in"]));
                if (current && (bool)row["useWorld"])
                {
                    var free = s.Copy();
                    world.Collide(s);
                    if ((free.Position-s.Position).Length>1e-8 || (free.Velocity-s.Velocity).Length>1e-8) corrections++;
                    var cmd = Cmd(step["in"]); cmd.GearDown=false;
                    Flight.Advance(noGear, cmd); world.Collide(noGear); noGear.Skill.Tick(Flight.Step);
                    gearDiverged |= noGear.Parked != s.Parked;
                }
                if (s.Parked) parked++;
                stepIndex++;
                s.Skill.Tick(Flight.Step); // source collision then skillTick
                if (id == "harpoon-missing-owner")
                {
                    skipped++;
                    if (!s.Skill.PullUnresolved)
                        throw new Exception("unresolved tether must stay unknown");
                    continue;
                }
                Compare(s, step["out"], id + "/" + frames);
                frames++;
            }
            if (current)
            {
                if (corrections != (int)row["collisionCorrections"] || parked != (int)row["dockedSteps"])
                    throw new Exception(id + " source collision/dock coverage mismatch: " + corrections + "/" + parked);
                if (id.EndsWith("current-cube-collision")) { if (corrections==0) throw new Exception(id+" missing physical collision"); impacts++; }
                if (id.EndsWith("current-disc-dock")) { if (parked==0 || !gearDiverged) throw new Exception(id+" no-gear negative control"); docks++; }
            }
        }
        if (current && (impacts != 16 || docks != 16)) throw new Exception("all hulls require current terrain/dock coverage");
        if (current) Console.WriteLine("PASS current skill-world: " + impacts + " hull collision cases / " + docks + " hull dock cases and no-gear controls");
        var old = new FlightSkillState { Hull = "breacher" };
        old.Accept(new JArray(1, 2, 3, 4, 5, 6, 7, 8));
        if (old.OwnerKnown || old.TetherOwnerId != 0)
            throw new Exception("legacy owner fabricated");
        old.Cd[0] = .8;
        old.Accept(null);
        Near(old.Cd[0], .8, "absent-sk");
        old.Accept(new JArray(0, 0, 0, 0, 0, 0, 0, 0, 2, 3, 4, 5, 6, 7, 8, 27));
        old.Accept(new JArray(0, 0, 0, 0, 0, 0, 0, 0, 2, 3, 4));
        Near(old.Ram, 7, "legacy-11-retention");
        old.Accept(new JArray(0, 0, 0, 0, 0, 0, 0, 0));
        Near(old.Ram, 7, "legacy-8-retention");
        var copy = old.Copy();
        copy.Cd[0] = 8;
        Near(old.Cd[0], 0, "clone-alias");
        var ship = new FlightState { Skill = old };
        var other = ship.Copy();
        other.Skill.Cd[1] = 3;
        Near(ship.Skill.Cd[1], 0, "flight-clone-alias");
        var unknown = new FlightSkillState { Tethered = 1 };
        if (!unknown.PullUnresolved || unknown.OwnerKnown)
            throw new Exception("missing owner metadata guessed zero");
        Console.WriteLine(
            "PASS: "
                + frames
                + " original-JS flight frames; "
                + skipped
                + " missing-owner frames explicitly blocked; optional/clone controls; "
                + negative
                + " adversarial masks; "
                + rewinds
                + " pending replays"
        );
    }
}
