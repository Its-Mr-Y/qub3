using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Current-world oracle comes only from executed shared fly/collide and browser applyCmd.
// Historical Program.Parity and its fixtures remain unchanged.
static class CurrentParityChecks
{
    static void Need(bool value, string label) { if (!value) throw new Exception(label); }
    static double Distance(V3 v, JToken a) => (v - FlightState.Vector(a)).Length;
    static void Compare(FlightState s, JToken e, string label)
    {
        Need(Distance(s.Position, e["p"]) < 1e-7, label + " position error " + Distance(s.Position, e["p"]));
        Need(Distance(s.Velocity, e["v"]) < 1e-7, label + " velocity error " + Distance(s.Velocity, e["v"]));
        Need(Distance(s.Angular, e["av"]) < 1e-8, label + " angular");
        var q = FlightState.Quaternion(e["q"]);
        double dot = Math.Abs(s.Rotation.X*q.X + s.Rotation.Y*q.Y + s.Rotation.Z*q.Z + s.Rotation.W*q.W);
        Need(Math.Abs(1-dot) < 1e-12, label + " quaternion");
        Need(Math.Abs(s.Energy-(double)e["be"]) < 1e-10, label + " energy");
        Need(Math.Abs(s.Cooldown-(double)e["bcd"]) < 1e-10, label + " cooldown");
        Need(Math.Abs(s.Throttle-(double)e["thr"]) < 1e-12, label + " throttle");
        Need(s.Parked == ((int)e["park"] > 0) && s.GearDown == (bool)e["gd"] && s.EngineOff == (bool)e["eo"], label + " flags");
    }
    public static int Run(string file)
    {
        var f = JObject.Parse(File.ReadAllText(file));
        CurrentFixtureReceipt.Verify(f,file);
        var badReceipt=(JObject)f.DeepClone(); badReceipt["sourceHashes"]["shared.js"]="not-the-source";
        bool receiptRejected=false; try { CurrentFixtureReceipt.Verify(badReceipt,file); } catch (Exception) { receiptRejected=true; }
        Need(receiptRejected,"changed current source receipt must fail");
        Need((string)f["schema"] == "current-world-v325", "current fixture required");
        var world = new World();
        foreach (JObject m in (JArray)f["world"]) world.Read(m);
        Need(world.Ready && world.Bodies.Count >= 30, "complete current Hub geometry required");
        int cases=0, frames=0, impacts=0, docks=0, negative=0;
        foreach (JObject row in (JArray)f["cases"])
        {
            string name = (string)row["name"];
            var state = new FlightState(); state.Authoritative((JObject)row["initial"]);
            var noGear = state.Copy();
            var commands = (JArray)row["commands"];
            Need(commands.Count == 600 && row["clocks"].Count() == commands.Count, name + " complete command/clock coverage");
            int next=0, corrected=0, parked=0; bool gearDiverged=false;
            for (int i=0; i<commands.Count; i++)
            {
                CockpitDockGuidance.HubClockSeconds = (double)row["clocks"][i];
                world.SyncHubDiscs(CockpitDockGuidance.HubClockSeconds);
                var free = state.Copy();
                var cmd = Command.From((JArray)commands[i]);
                Flight.Advance(free, cmd);
                Flight.Advance(state, cmd); world.Collide(state); state.Skill.Tick(Flight.Step);
                if ((free.Position-state.Position).Length > 1e-8 || (free.Velocity-state.Velocity).Length > 1e-8) corrected++;
                if (state.Parked) parked++;
                if (row["disc"] != null)
                {
                    cmd.GearDown=false;
                    Flight.Advance(noGear, cmd); world.Collide(noGear); noGear.Skill.Tick(Flight.Step);
                    gearDiverged |= noGear.Parked != state.Parked;
                }
                var expected = (JArray)row["expected"];
                if (next<expected.Count && i+1 == (int)expected[next]["step"])
                    Compare(state, expected[next++], name + "/" + (i+1));
                frames++;
            }
            Need(next == row["expected"].Count(), name + " checkpoints executed");
            Need(corrected == (int)row["collisionCorrections"], name + " collision count " + corrected + " != " + row["collisionCorrections"]);
            Need(parked == (int)row["dockedSteps"], name + " docking coverage");
            if (name.Contains("collision")) { Need(corrected > 0, name + " missing real collision"); impacts++; negative++; }
            if (row["disc"] != null)
            {
                if ((bool)row["rejectDock"]) Need(parked==0 && !gearDiverged, name + " rejected docking");
                else { Need(parked>0 && gearDiverged, name + " no-gear negative control"); docks++; negative++; }
            }
            if (name.EndsWith("corner-gap", StringComparison.Ordinal))
            {
                Need(corrected==0, name + " circular hull gap must remain open");
                var square = state.Copy(); square.Hub=false; // Removes only Hub cylinder dispatch; uses production box branch.
                world.Collide(square);
                Need((square.Position-state.Position).Length > 1, name + " square-cylinder negative control");
                negative++;
            }
            if (name.StartsWith("orbit-follow/", StringComparison.Ordinal))
            {
                var frozen = new FlightState(); frozen.Authoritative((JObject)row["initial"]);
                CockpitDockGuidance.HubClockSeconds = (double)row["clocks"][0];
                world.SyncHubDiscs(CockpitDockGuidance.HubClockSeconds);
                foreach (JArray command in commands) { Flight.Advance(frozen,Command.From(command)); world.Collide(frozen); }
                Need((frozen.Position-state.Position).Length > 1, name + " frozen-orbit clock negative control");
                negative++;
            }
            // A changed expected position must fail at the original 1e-7 tolerance.
            var bad = (JObject)row["expected"].Last.DeepClone(); bad["p"][0] = (double)bad["p"][0] + .01;
            bool rejected=false; try { Compare(state,bad,name+" corrupt expected"); } catch (Exception) { rejected=true; }
            Need(rejected, name + " corrupted reference escaped"); negative++;
            cases++;
        }
        Console.WriteLine($"PASS current-world actual Core parity: {cases} cases / {frames} steps / {impacts} terrain impacts / {docks} dock cases / {negative} negative controls");
        return 0;
    }
}
