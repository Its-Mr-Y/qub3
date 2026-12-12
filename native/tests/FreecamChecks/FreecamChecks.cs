using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class FreecamChecks
{
    static void Check(bool x, string msg) { if (!x) throw new Exception(msg); }
    static void Near(double x, double y, string msg)
    {
        if (double.IsNaN(x) || Math.Abs(x - y) > 1e-8 * Math.Max(1, Math.Abs(y)))
            throw new Exception(msg + " actual=" + x.ToString("R", CultureInfo.InvariantCulture)
                + " original=" + y.ToString("R", CultureInfo.InvariantCulture));
    }
    static V3 Vec(JToken v) => new V3((double)v[0], (double)v[1], (double)v[2]);
    static void Position(SourceFreecam f, JToken pos, string label)
    {
        var v = Vec(pos); Near(f.Position.X, v.X, label + " x");
        Near(f.Position.Y, v.Y, label + " y"); Near(f.Position.Z, v.Z, label + " z");
    }
    static int Main(string[] args)
    {
        Check(args.Length == 1, "original source-executed fixture required");
        var data = JObject.Parse(File.ReadAllText(args[0]));
        int count = 0;
        foreach (JObject row in (JArray)data["rows"])
        {
            var f = new SourceFreecam();
            var a = (JObject)row["start"];
            var q = a["q"];
            bool admitted = (bool)a["admitted"];
            bool started = f.Start(admitted, Vec(a["ship"]),
                new Q4((double)q[0], (double)q[1], (double)q[2], (double)q[3]),
                (double)a["radius"], 7, 51, 11, 2, "hub");
            Check(started == (bool)row["started"], "source admission " + count);
            Check(!started || f.SameScope(7, 51, 11, 2, "hub"), "scope entered");
            Check(!f.SameScope(7, 51, 11, 3, "hub") && !f.SameScope(7, 52, 11, 2, "hub")
                && !f.SameScope(7, 51, 12, 2, "hub") && !f.SameScope(8, 51, 11, 2, "hub")
                && !f.SameScope(7, 51, 11, 2, "rim"), "epoch/spawn/sector/gen/mid isolation");
            if (!started) { count++; continue; }
            Position(f, row["initial"], "initial " + count);
            var initial = (JArray)row["initialAngles"];
            Near(f.Pitch, (double)initial[0], "initial pitch");
            Near(f.Yaw, (double)initial[1], "initial yaw");
            Near(f.Roll, (double)initial[2], "initial roll");
            var look = (JObject)row["mouse"];
            f.MouseLook((double)look["dx"], (double)look["dy"], (double)look["sens"], (bool)look["inv"]);
            var frame = (JObject)row["frame"];
            SourceFreecam.Dead((double)frame["rawLx"], (double)frame["rawLy"], (double)frame["dead"], out double lx, out double ly);
            SourceFreecam.Dead((double)frame["rawRx"], (double)frame["rawRy"], (double)frame["dead"], out double rx, out double ry);
            f.Update((double)frame["dt"], rx, ry, (double)frame["padSens"], (bool)frame["padInv"],
                (double)frame["strafeR"], (double)frame["strafeL"],
                (double)frame["up"], (double)frame["down"],
                (double)frame["back"], (double)frame["forward"], lx, ly,
                (bool)frame["boost"], (double)frame["bound"]);
            Position(f, row["final"], "final " + count);
            var angles = (JArray)row["angles"];
            Near(f.Pitch, (double)angles[0], "pitch " + count);
            Near(f.Yaw, (double)angles[1], "yaw " + count);
            Near(f.Roll, (double)angles[2], "roll " + count);
            var rotation = f.Rotation; var expected = (JArray)row["quaternion"];
            Near(rotation.X, (double)expected[0], "quat x"); Near(rotation.Y, (double)expected[1], "quat y");
            Near(rotation.Z, (double)expected[2], "quat z"); Near(rotation.W, (double)expected[3], "quat w");
            f.Stop(); Check(!f.Active && !f.SameScope(7, 51, 11, 2, "hub"), "stop retires identity");
            count++;
        }
        var neutral = SourceFreecam.Neutral(true, true);
        Check(neutral.Brake && neutral.EngineOff && neutral.GearDown && !neutral.Stop
            && !neutral.FirePrimary && !neutral.FireSecondary && !neutral.FishingTool && !neutral.MiningTool
            && neutral.SkillMask == 0 && neutral.Throttle == 0 && neutral.Yaw == 0 && neutral.Pitch == 0
            && neutral.Roll == 0 && neutral.Strafe == 0 && neutral.Lift == 0 && !neutral.Boost
            && neutral.Flags == (64 | 128 | 256), "source ZERO+brake, persistent host toggles");
        Console.WriteLine("PASS " + count + " original-source camera rows, scoped retirement, exact neutral command");
        return 0;
    }
}
