using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // Presentation-only browser _partB.js constants. No simulation or random outcome state.
    public static class ShipFxRules
    {
        public const int TrailPoints = 28;
        public const double TrailInterval = .03;

        public static double EngineScale(double radius, double throttle, bool boosting, double flicker) =>
            radius * (.5 + Math.Max(0, throttle) * .5 + (boosting ? .9 : 0)) * (.9 + flicker * .2);

        // _partB.js: low scales the engine billboard by .7; medium and high use 1.
        // The low quality trail gate applies only to the historical line, not the engine
        // or its achievement plume. Other source particles have their own consumers.
        public static double EngineQualityScale(NativeVisualQuality quality) =>
            quality == NativeVisualQuality.Low ? .7 : 1;

        public static bool TrailVisible(NativeVisualQuality quality) =>
            quality != NativeVisualQuality.Low;

        // The draw slot's last quality is stored independently from actor/spawn.
        // Re-prime every changed tier so waking a previously hidden line cannot
        // connect an old 28-point world-space history to a new position.
        public static bool QualityChanged(ref NativeVisualQuality previous, ref bool valid,
            NativeVisualQuality next)
        {
            if (valid && previous == next) return false;
            previous = next;
            valid = true;
            return true;
        }

        // buildShip() scales the complete ship group by HULLS[hull].size;
        // the free-standing Unity billboard must inherit that scale explicitly.
        public static double EngineWorldScale(double radius, double throttle, bool boosting, double flicker, double hullSize) =>
            EngineScale(radius, throttle, boosting, flicker) * hullSize;

        // v26.1: each ship owns one exhaust clock, which runs twice as fast under boost and
        // drives its glow, achievement plume and the pulse along its existing wake.
        public static double ExhaustRate(bool boosting) => boosting ? 2 : 1;

        // Feeds EngineScale's 0..1 flicker: .9 + .2 * this == source 1 + .1 * sin(time * 22).
        public static double EngineFlicker(double time) => .5 + .5 * Math.Sin(time * 22);

        public static double TrailPulse(int index, double time) =>
            .86 + .14 * Math.Cos(index * .7 - time * 7);

        public static double TrailFade(int index) =>
            Math.Pow(1 - index / (double)TrailPoints, 1.5) * .7;

        public static double TrailBlend(int index) =>
            Math.Min(1, index / (double)TrailPoints * 3);

        // Original trail.t -= dt; when <= 0 reset to .03 and shift ONCE, not a catch-up loop.
        public static bool AdvanceTrail(ref double clock, double dt)
        {
            clock -= dt;
            if (clock > 0) return false;
            clock = TrailInterval;
            return true;
        }

        // Source RAF: Math.min(0.05, raw / 1000) || 0.016. Input is
        // Unity unscaled seconds; zero uses browser's fallback, not a zero tick.
        public static double BrowserFrameSeconds(double rawSeconds)
        {
            double limited = Math.Min(.05, rawSeconds);
            return limited == 0 || double.IsNaN(limited) ? .016 : limited;
        }

        // Own source skillTick/useSkill.ckT is locally predicted/reconciled. The
        // native self snapshot does NOT update SnapshotFlags on the own actor.
        public static bool OwnCloaked(double predictedCloakSeconds) => predictedCloakSeconds > 0;

        // Enemy cloak already withholds poses in Game.TryRemotePose. Allied cloaks
        // retain a sampled pose; their latest typed bit128 still hides FX.
        public static bool RemoteCloaked(int? latestFlags) =>
            !latestFlags.HasValue || (latestFlags.Value & 128) != 0;

        public static bool EmissionVisible(bool engineOff, bool cloaked) => !engineOff && !cloaked;

        // Source shipGeo: standard 'e' voxels after damage cuts. This reproduces sg.ez, not an approximate hull bound.
        public static float EngineSocket(JObject catalog, JObject loadout, int stage)
        {
            string hull = (string)loadout["hull"];
            float size = (float)catalog["hulls"][hull]["size"];
            float vox = (float)catalog["voxelSize"];
            var cuts = (JArray)catalog["ships"][hull]["cuts"];
            var cut = new HashSet<string>();
            for (int i = 0; i < Math.Floor(cuts.Count * .1 * stage); i++) cut.Add((string)cuts[i]);
            int max = 0;
            foreach (JArray v in (JArray)catalog["ships"][hull]["vox"])
                if ((string)v[3] == "e" && !cut.Contains((int)v[0] + "," + (int)v[1] + "," + (int)v[2]))
                    max = Math.Max(max, (int)v[2]);
            return (max + 1) * vox * size;
        }


        public struct Particle
        {
            public double X, Y, Z, U, ScaleX, ScaleY, ScaleZ, RotX, RotY, RotZ;
        }

        // Browser updateAchievementPlume(s, eng), without Unity transforms. Euler
        // angles are source radians. The caller applies actor rotation and -Z mapping.
        public static Particle AchievementParticle(string shape, int i, int count, double time, double power)
        {
            double length = 5.4 * power, width = .73 * Math.Sqrt(power);
            var p = new Particle { U = (time * .48 + (double)i / count) % 1 };
            double u = p.U, size;
            if (shape == "rings")
            {
                size = width * (.24 + 1.25 * u);
                p.ScaleX = p.ScaleY = p.ScaleZ = size;
            }
            else if (shape == "cinder")
            {
                u = (time * (.42 + .08 * Math.Sin(i)) + i * .618) % 1;
                p.X = Math.Cos(i * 2.4) * width * 2 * u;
                p.Y = Math.Sin(i * 2.4) * width * 1.7 * u - u * u * .65;
                p.RotX = i + time; p.RotY = i * 2 + time * 1.9; p.RotZ = i * 3;
                size = (.1 + .055 * (i % 3)) * (1 - u * .8);
                p.ScaleX = p.ScaleY = p.ScaleZ = size;
            }
            else if (shape == "shoal")
            {
                int school = i / 3, member = i % 3 - 1;
                u = (time * .37 + school / 7.0) % 1;
                p.X = Math.Sin(u * 7 + school) * width * (.16 + u) * 1.5 + member * width * .2;
                p.Y = Math.Cos(u * 7 + school) * width * u * .6 + member * .1;
                p.Z = member * .16;
                size = .105 * (1 - u * .75);
                p.ScaleX = size * 1.2; p.ScaleY = size; p.ScaleZ = size * 1.9;
            }
            else if (shape == "bits")
            {
                int lane = i % 3 - 1, step = i / 3;
                u = (time * .46 + (step + (lane + 1) * .32) / 13.0) % 1;
                p.X = lane * width * (.28 + .7 * u); p.Y = lane * width * .18;
                p.ScaleX = .1; p.ScaleY = .072;
                p.ScaleZ = (step + i) % 5 == 0 ? .001 : length * .045;
            }
            else if (shape == "stitch")
            {
                u = ((time * 3) % (Math.PI * 2) + i * Math.PI * 2) / 13;
                p.RotZ = .65;
                size = u < 1 ? (1 - u) * .15 : 0;
                p.ScaleX = size * 1.5; p.ScaleY = p.ScaleZ = size;
            }
            else if (shape == "aurora")
            {
                u = (time * .27 + i * .618) % 1;
                p.X = Math.Sin(u * 10 - time * 2 + i * .7) * width * (.25 + u) * 1.4;
                p.Y = Math.Cos(i * 2.4) * width * (.22 + u);
                size = (1 - u) * .09;
                p.ScaleX = size; p.ScaleY = size * 1.45; p.ScaleZ = size;
            }
            else throw new ArgumentException("Unknown source achievement shape", nameof(shape));
            p.U = u;
            p.Z += u * length;
            return p;
        }

        // A remote snapshot without typed flags or velocity is not a valid sampled pose.
        // Throttle is not present in the native RemoteShip type: never infer it from speed.
        public static bool RemoteReady(int? flags, bool sampledPose, bool velocity) =>
            flags.HasValue && (flags.Value & 1) != 0 && sampledPose && velocity;
    }
}
