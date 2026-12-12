using System;
using Newtonsoft.Json.Linq;

namespace Qub3.UnityClient
{
    // Read-only adaptation of public/_whale.js whaleFrame and hub-whale.js whaleSnapshot.
    // No fishing/combat/collision authority, inferred phase, synthetic time or client outcome.
    public sealed class WhalePresentation
    {
        public long Id { get; private set; }
        public string Phase { get; private set; }
        public double Age { get; private set; }
        public double[] Position { get; private set; }
        public double[] Direction { get; private set; }
        public double[] Cloud { get; private set; } // Null is absent OR unknown; never a fabricated origin.
        public double[] Portal { get; private set; }
        public bool CloudFieldPresent { get; private set; }
        public bool PortalFieldPresent { get; private set; }

        static bool Finite(JToken token, out double value)
        {
            value = 0;
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer)) return false;
            value = (double)token;
            return !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) <= 1e12;
        }

        static bool Vector(JToken token, out double[] result)
        {
            result = null;
            if (!(token is JArray a) || a.Count != 3) return false;
            var values = new double[3];
            for (int i = 0; i < 3; i++)
                if (!Finite(a[i], out values[i])) return false;
            result = values;
            return true;
        }

        public static bool TryRead(JObject packet, out WhalePresentation result)
        {
            result = null;
            if (packet == null || packet["id"]?.Type != JTokenType.Integer
                || !long.TryParse(packet["id"].ToString(), out long id) || id < 0 || id > 9007199254740991L
                || packet["phase"]?.Type != JTokenType.String || !Finite(packet["age"], out double age)
                || age < 0 || age > 1e6 || !Vector(packet["p"], out double[] p)
                || !Vector(packet["dir"], out double[] dir)) return false;
            string phase = (string)packet["phase"];
            if (phase != "cruise" && phase != "cloud" && phase != "chase"
                && phase != "swallowed" && phase != "wormhole") return false;
            if (dir[0] * dir[0] + dir[1] * dir[1] + dir[2] * dir[2] < 1e-12) return false;
            bool cloudField = packet.ContainsKey("cloud"), portalField = packet.ContainsKey("portal");
            double[] cloud = null, portal = null;
            if (cloudField && packet["cloud"].Type != JTokenType.Null
                && !Vector(packet["cloud"], out cloud)) return false;
            if (portalField && packet["portal"].Type != JTokenType.Null
                && !Vector(packet["portal"], out portal)) return false;
            result = new WhalePresentation
            {
                Id = id, Phase = phase, Age = age, Position = p, Direction = dir,
                Cloud = cloud, Portal = portal, CloudFieldPresent = cloudField,
                PortalFieldPresent = portalField,
            };
            return true;
        }

        // public/_partC.js frame(): Math.min(0.05, raw / 1000) || 0.016.
        // Unity supplies seconds already. Do not reuse any ship/target/flight dt.
        public static double BrowserFrameSeconds(double rawSeconds)
        {
            if (double.IsNaN(rawSeconds) || double.IsInfinity(rawSeconds) || rawSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(rawSeconds), "Nonmonotonic whale frame clock");
            double capped = Math.Min(.05, rawSeconds);
            return capped == 0 ? .016 : capped;
        }

        static double Smoothstep(double x, double lo, double hi)
        {
            double t = Math.Max(0, Math.Min(1, (x - lo) / (hi - lo)));
            return t * t * (3 - 2 * t);
        }

        public readonly struct Frame
        {
            public readonly double Age, TailX, FinZ, JawX, Fade, MistOpacity,
                EyeOpacity, PortalScale, DiscRotation, LipOpacity, BodyBlend;
            public readonly bool Angry, CloudVisible, PortalVisible, Clipping;

            public Frame(double age, double tail, double fin, double jaw, double fade,
                double mist, double eye, double portalScale, double discRotation,
                double lipOpacity, double bodyBlend, bool angry, bool cloudVisible,
                bool portalVisible, bool clipping)
            {
                Age = age; TailX = tail; FinZ = fin; JawX = jaw; Fade = fade;
                MistOpacity = mist; EyeOpacity = eye; PortalScale = portalScale;
                DiscRotation = discRotation; LipOpacity = lipOpacity; BodyBlend = bodyBlend;
                Angry = angry; CloudVisible = cloudVisible; PortalVisible = portalVisible;
                Clipping = clipping;
            }
        }

        public Frame Evaluate(double now, double received, double dt, double previousJaw)
        {
            if (double.IsNaN(now) || double.IsInfinity(now) || double.IsNaN(received)
                || double.IsInfinity(received) || double.IsNaN(dt) || double.IsInfinity(dt)
                || dt < 0 || dt > 10 || double.IsNaN(previousJaw) || double.IsInfinity(previousJaw))
                throw new ArgumentOutOfRangeException(nameof(now), "Invalid whale presentation clock");
            // Draw's captured clock may precede Pump by a fraction of a frame. No negative extrapolation.
            double age = Age + Math.Min(.25, Math.Max(0, now - received));
            bool chasing = Phase == "chase", swallowed = Phase == "swallowed",
                wormhole = Phase == "wormhole", cloud = Phase == "cloud";
            bool angry = chasing || swallowed || wormhole;
            double stroke = Math.Sin((cloud ? 240 + age : age) * (chasing ? 3.8 : .85));
            double gape = chasing ? .39 : swallowed ? Math.Max(0, .39 - age * 1.6) : .032;
            double jaw = previousJaw + (gape - previousJaw) * (1 - Math.Exp(-dt * 12));
            double fade = cloud ? 1 - Smoothstep(age, 1.5, 14.8) : 1;
            double mist = cloud ? (.19 + .12 * Math.Min(age / 6, 1)) * (1 - Smoothstep(age, 11, 15)) : .14;
            bool portalVisible = Portal != null && (swallowed || wormhole);
            double open = swallowed ? Smoothstep(age, .15, 1.9) : 1 - Smoothstep(age, 3.3, 4);
            return new Frame(age, stroke * (chasing ? .23 : .11), .075 + .065 * stroke,
                jaw, fade, mist, (angry ? .95 : .47) * fade,
                portalVisible ? Math.Max(.01, open) * 700 : 0, now * .31,
                .65 + .18 * Math.Sin(now * 4), 1 - Math.Exp(-dt * (chasing ? 28 : 19)),
                angry, Cloud != null && !angry, portalVisible,
                wormhole && Portal != null);
        }
    }
}
