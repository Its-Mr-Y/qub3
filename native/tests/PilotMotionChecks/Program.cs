using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

// Only the null-world free-flight branch of the real Predictor is exercised here.
// No sector loader, gravity sources or collision model are simulated.
namespace Qub3.Native
{
    public sealed class World { public void Collide(FlightState state) => throw new NotSupportedException(); }
    static class VoxelGravity
    {
        public static V3 At(V3 point, World world) => world == null ? default : throw new NotSupportedException();
    }
}

static class Program
{
    static readonly string[] ids = { "crumbpod", "whale", "hub", "hula" };
    static readonly Command forward = new Command { Throttle = 1 };
    static readonly Command sideways = new Command { Strafe = 1 };
    static void Require(bool test, string message)
    {
        if (!test) throw new Exception(message);
    }

    static Predictor Ship(V3 velocity = default) => new Predictor
    {
        State = new FlightState { Speed = 92, Turn = 3, Hub = false, Velocity = velocity }
    };

    static void Frame(DashboardMotion m, Predictor p, double now = 0, string id = "crumbpod") =>
        m.Frame(p, 1, 2, 3, 4, "interceptor", id, now);

    static void Advance(Predictor p, Command c)
    {
        p.Predict(c);
        // Keep no outstanding commands in the constant-rate flight runs.
        p.Pending.Clear();
    }

    static V3 Response(Command c, string id, V3 velocity = default, Q4? rotation = null)
    {
        var m = new DashboardMotion();
        var p = Ship(velocity);
        if (rotation.HasValue) p.State.Rotation = rotation.Value;
        Frame(m, p, 0, id);
        for (int i = 1; i <= 11; i++)
        {
            Advance(p, c);
            Frame(m, p, i * Flight.Step, id);
        }
        return m.Tilt;
    }

    static void Loads()
    {
        var responses = new HashSet<double>();
        foreach (string id in ids)
        {
            double pitch = Response(forward, id).X;
            double boost = Response(new Command { Throttle = 1, Boost = true }, id).X;
            double brake = Response(new Command { Brake = true }, id, new V3(0, 0, -92)).X;
            double roll = Response(sideways, id).Z;
            var rotated = Response(sideways, id, default, Q4.EulerXYZ(new V3(.5, -.8, .3)));
            Require(pitch < -2 && boost < pitch && brake > .5 && roll > 1, "thrust / boost / brake / side load " + id);
            Require(Math.Abs(rotated.Z - roll) < 1e-10 && Math.Abs(rotated.X) < 1e-10, "ship-local axes");
            Require(Response(new Command { Lift = 1 }, id).X < -.5, "lift");
            Require(Response(new Command { Roll = 1 }, id).Z < -.5 && Response(new Command { Yaw = 1 }, id).Z < -.5
                && Response(new Command { Pitch = 1 }, id).X < -.5, "turn response without translation");
            Require(Response(forward, id, new V3(0, 0, -92)).Length < 1e-10, "cruise");
            responses.Add(Math.Round(pitch, 2));
            Console.WriteLine($"{id,-8} 183ms angles ° thrust {pitch:F2}, boost {boost:F2}, brake {brake:F2}, strafe {roll:F2}");
        }
        Require(responses.Count == 4, "distinct spring responses");
        Require(Response(forward, "none").Length == 0, "removed collectible must not simulate a spring");
    }

    // Identical 60 Hz prediction timeline, rendered at different cadences. Compare
    // poses at common sample times, not a second spring implementation.
    static List<V3> Run(string id, int fps)
    {
        var m = new DashboardMotion();
        var p = Ship();
        var poses = new List<V3>();
        Frame(m, p, 0, id);
        double maxHip = 0, maxGrip = 0;
        for (int frame = 1; frame <= 8 * fps; frame++)
        {
            while (p.Sequence < frame * 60 / fps)
            {
                long tick = p.Sequence;
                var c = tick < 30 ? forward : tick < 60 ? new Command { Boost = true, Throttle = 1 }
                    : tick < 90 ? sideways : tick < 120 ? new Command { Brake = true }
                    : tick < 240 ? new Command { Yaw = tick % 10 < 5 ? 1 : -1, Roll = -1, Strafe = -1, Lift = 1, Throttle = 1 }
                    : new Command { EngineOff = true };
                Advance(p, c);
                Require(m.Tilt.Length <= DashboardMotion.MaxTilt + 1e-10 && m.Hips.Length <= DashboardMotion.MaxHips + 1e-10,
                    "motion envelope");
                maxHip = Math.Max(maxHip, m.Hips.Length);
                maxGrip = Math.Max(maxGrip, m.Grip.Length);
            }
            Frame(m, p, (double)frame / fps, id);
            if (frame % (fps / 6) == 0) { poses.Add(m.Tilt); poses.Add(m.Hips); poses.Add(m.Grip); }
        }
        Require(maxGrip > 3 && (id == "hula" ? maxHip > 1 : maxHip == 0), "hands / independent hips");
        Require(m.Tilt.Length < .001 && m.Hips.Length < .001 && m.Grip.Length < .001, "settled coasting");
        return poses;
    }

    static JObject Ack(Predictor p, long sequence, V3 velocity) => new JObject
    {
        ["sp"] = p.Spawn, ["ack"] = sequence, ["p"] = new JArray(p.State.Position.Array()),
        ["v"] = new JArray(velocity.Array()), ["av"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1),
        ["be"] = 1, ["bcd"] = 0, ["thr"] = 0, ["eo"] = true,
        ["nativeFlight"] = new JObject
        {
            ["speed"] = 92, ["turn"] = 3, ["radius"] = 3, ["hub"] = false, ["boosting"] = false, ["free"] = 0,
            ["handling"] = new JObject { ["turn"] = 1, ["brake"] = 1 }
        }
    };

    static void Corrections()
    {
        var m = new DashboardMotion();
        var p = Ship();
        int ticks = 0, acks = 0;
        p.AfterCommandTick = (_, _, _) => ticks++;
        p.AcceptedBeforeReplay = (_, _, _) => acks++;
        var beforeTick = p.AfterCommandTick;
        var beforeAck = p.AcceptedBeforeReplay;
        Frame(m, p);
        for (int i = 1; i <= 60; i++)
        {
            p.Predict(new Command { EngineOff = true });
            // Alternate a replayed command and an empty replay; inject a velocity correction.
            Require(p.Reconcile(Ack(p, i - i % 2, new V3(i % 2 == 1 ? 1 : -1, 0, 0))), "accepted correction");
            Frame(m, p, i * Flight.Step);
            Require(m.Tilt.Length == 0, "ACK/replay cannot shake the dashboard");
        }
        Require(ticks == 90 && acks == 60, "pre-existing observers preserved");
        p.Predict(forward);
        var angle = m.Tilt;
        Require(p.Reconcile(Ack(p, 60, new V3(-1, 0, 0))) && angle.Length > 0 && (angle - m.Tilt).Length == 0,
            "replay cannot double-advance the spring");
        m.Stop();
        Require(beforeTick == p.AfterCommandTick && beforeAck == p.AcceptedBeforeReplay, "observers detached");
        Advance(p, sideways);
        Require(m.Tilt.Length == 0 && m.Grip.Length == 0, "retired cockpit cannot respond to old predictor");
    }

    static void Resets()
    {
        var m = new DashboardMotion();
        for (int i = 0; i < 15; i++)
        {
            var p = Ship();
            Frame(m, p);
            Advance(p, new Command { Strafe = 1, Roll = 1 });
            Frame(m, p, .02);
            Require(m.Tilt.Length > 0 && m.Grip.Length > 0, "live before reset");
            switch (i)
            {
                case 0: Frame(m, null); break; // hidden / paused / reduced motion
                case 1: Frame(m, p, .8); break;
                case 2: Frame(m, p, .01); break;
                case 3: p.Spawn++; Frame(m, p, .03); break;
                case 4: p.State.Parked = true; Frame(m, p, .03); break;
                case 5: p.State.Position.X += 5000; Frame(m, p, .03); break;
                case 6: p.State.Velocity.Z += 100; Frame(m, p, .03); break;
                case 7: p.State.Angular.Y = double.NaN; Frame(m, p, .03); break;
                case 8: Frame(m, Ship(), .03); break;
                case 9: Frame(m, p, .03, "whale"); break;
                case 10: m.Frame(p, 1, 2, 3, 4, "recon", "crumbpod", .03); break;
                case 11: m.Frame(p, 1, 2, 3, 5, "interceptor", "crumbpod", .03); break;
                case 12: m.Frame(p, 1, 2, 5, 4, "interceptor", "crumbpod", .03); break;
                case 13: m.Frame(p, 1, 5, 3, 4, "interceptor", "crumbpod", .03); break;
                case 14: m.Frame(p, 5, 2, 3, 4, "interceptor", "crumbpod", .03); break;
            }
            Require(m.Tilt.Length == 0 && m.Hips.Length == 0 && m.Grip.Length == 0, "stale movement " + i);
            m.Stop();
            Require(p.AfterCommandTick == null && p.AcceptedBeforeReplay == null, "no dangling observer");
        }
    }

    static void Isolation()
    {
        var m = new DashboardMotion();
        var observed = Ship();
        var control = Ship();
        Frame(m, observed, 0, "hula");
        long delta = 0;
        for (int tick = 1; tick <= 10240; tick++)
        {
            var cmd = tick % 90 < 45 ? sideways : new Command { Throttle = 1, Roll = .6, Pitch = -.75, Yaw = .7 };
            long start = GC.GetAllocatedBytesForCurrentThread();
            Advance(control, cmd);
            long between = GC.GetAllocatedBytesForCurrentThread();
            Advance(observed, cmd);
            Frame(m, observed, tick * Flight.Step, "hula");
            if (tick > 240) delta += (GC.GetAllocatedBytesForCurrentThread() - between) - (between - start);
            var a = observed.State;
            var b = control.State;
            Require((a.Position - b.Position).Length == 0 && (a.Velocity - b.Velocity).Length == 0
                && (a.Angular - b.Angular).Length == 0 && a.Rotation.Equals(b.Rotation)
                && a.Energy == b.Energy && observed.Sequence == control.Sequence, "flight must be unchanged");
        }
        Console.WriteLine($"10,000 post-warmup predictor ticks + poses: {delta} additional managed bytes vs bare predictor (.NET only)");
    }

    static void Main()
    {
        Loads();
        foreach (var id in ids)
        {
            var baseline = Run(id, 60);
            foreach (int fps in new[] { 30, 90, 144 })
            {
                var run = Run(id, fps);
                for (int i = 0; i < baseline.Count; i++) Require((run[i] - baseline[i]).Length < 1e-10, "frame independence");
            }
        }
        Corrections();
        Resets();
        Isolation();
        Projection.Check();
        Console.WriteLine("PASS: 4 springs; 30/60/90/144 fps; prediction replay, settle and discontinuities (simulated, no Unity)");
    }
}
