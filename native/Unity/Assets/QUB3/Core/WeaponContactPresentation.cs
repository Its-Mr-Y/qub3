// Receive-only visual facts. The host must call these methods only after admitting the
// complete event in the current generation/world/match; no collision or damage is inferred.
using System;

namespace Qub3.Native
{
    public enum ContactQuality { Low, Medium, High }

    public sealed class WeaponContactPresentation
    {
        public const int SparkCapacity = 288, FlashCapacity = 48;
        public struct Spark
        {
            public V3 Position, Velocity;
            public double Born, Life, Size, Drag, Ax, Ay;
            public int Color;
        }
        public struct Glow
        {
            public V3 Position;
            public double Born, Life, Size;
            public int Color;
        }
        readonly Spark[] sparks = new Spark[SparkCapacity];
        readonly Glow[] glows = new Glow[FlashCapacity];
        readonly Func<double> random;
        int nextSpark, nextGlow;
        public int SparkCount { get; private set; }
        public int FlashCount { get; private set; }
        public WeaponContactPresentation(Func<double> sample = null)
        {
            var rng = new Random();
            random = sample ?? rng.NextDouble;
        }
        public void Clear()
        {
            SparkCount = FlashCount = nextSpark = nextGlow = 0;
        }
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && Math.Abs(v) <= 1e12;
        static bool Valid(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);
        double Draw()
        {
            double v = random();
            return Finite(v) && v >= 0 && v < 1 ? v : .5;
        }
        double Range(double lo, double hi) => lo + Draw() * (hi - lo);
        static bool ColorValid(int color) => color >= 0 && color <= 0xffffff;
        bool Flash(V3 at, double size, int color, double life, double now, ContactQuality quality)
        {
            // Original flash() suppresses sub-4 flashes on low and half on medium.
            if (quality != ContactQuality.High && size < 4
                && (quality == ContactQuality.Low || Draw() < .5)) return false;
            if (quality == ContactQuality.Low) size *= .75;
            glows[nextGlow] = new Glow { Position = at, Size = size, Color = color, Life = life, Born = now };
            nextGlow = (nextGlow + 1) % FlashCapacity;
            if (FlashCount < FlashCapacity) FlashCount++;
            return true;
        }
        void Spawn(V3 at, V3 velocity, double life, double size, int color, double drag, double now)
        {
            sparks[nextSpark] = new Spark
            {
                Position = at, Velocity = velocity, Life = life, Size = size, Color = color,
                Drag = drag, Born = now, Ax = Range(-4, 4), Ay = Range(-4, 4)
            };
            nextSpark = (nextSpark + 1) % SparkCapacity;
            if (SparkCount < SparkCapacity) SparkCount++;
        }
        public Spark GetSpark(int index) => sparks[(nextSpark - SparkCount + SparkCapacity + index) % SparkCapacity];
        public Glow GetFlash(int index) => glows[(nextGlow - FlashCount + FlashCapacity + index) % FlashCapacity];

        // 'bz' alone contains length and hit id, not the source's srange, muzzle or
        // world-space beam endpoint. Host must supply a witnessed endpoint and range.
        public bool Beam(V3 endpoint, double length, double range, bool hit, int color,
            double now, ContactQuality quality)
        {
            if (!Valid(endpoint) || !Finite(length) || length < 0 || length > 1e5
                || !Finite(range) || range <= 0 || range > 1e5 || !Finite(now)
                || !ColorValid(color) || quality < ContactQuality.Low || quality > ContactQuality.High) return false;
            if (!hit && !(length < range - 1)) return false;
            Flash(endpoint, hit ? 2.6 : 1.6, color, .09, now, quality);
            for (int i = 0; i < 2; i++)
                Spawn(endpoint, new V3(Range(-1, 1), Range(-1, 1), Range(-1, 1)) * 18,
                    .25, .22, color, 2, now);
            return true;
        }
        // Source projectile loop: a bolt that visibly meets a ship or rock. Own splash shots flash
        // splash*1.6 in their colour; other rockets flash 20.
        public bool Impact(V3 at, int color, bool own, double splash, bool rocket, double now, ContactQuality quality)
        {
            if (!Valid(at) || !ColorValid(color) || !Finite(splash) || splash < 0 || splash > 1e5
                || !Finite(now) || quality < ContactQuality.Low || quality > ContactQuality.High) return false;
            for (int i = 0; i < 4; i++)
                Spawn(at, new V3(Range(-1, 1), Range(-1, 1), Range(-1, 1)) * 18,
                    .35, .3, color, 2, now);
            if (own) { if (splash > 0) Flash(at, splash * 1.6, color, .25, now, quality); }
            else if (rocket) Flash(at, 20, 0xffb060, .3, now, quality);
            return true;
        }
        // Accepted server ['b',0,x,y,z,radius] only, never a guessed impact radius.
        public bool Blast(V3 at, double radius, double now, ContactQuality quality)
        {
            if (!Valid(at) || !Finite(radius) || radius <= 0 || radius > 1e5
                || !Finite(now) || quality < ContactQuality.Low || quality > ContactQuality.High) return false;
            Flash(at, radius * 2.4, 0xffb060, .5, now, quality);
            for (int i = 0; i < 18; i++)
            {
                var dir = new V3(Range(-1, 1), Range(-1, 1), Range(-1, 1)).Unit;
                Spawn(at, dir * Range(10, 45), Range(.3, .8), Range(.4, 1),
                    Draw() < .5 ? 0xffd27a : 0xff8a3d, 1.5, now);
            }
            return true;
        }
        // Only a witnessed, accepted non-beam shot has the browser's muzzle flash.
        public bool Muzzle(V3 origin, double weaponSize, int color, double now, ContactQuality quality)
        {
            if (!Valid(origin) || !Finite(weaponSize) || weaponSize <= 0 || weaponSize > 1e5
                || !Finite(now) || !ColorValid(color) || quality < ContactQuality.Low || quality > ContactQuality.High) return false;
            return Flash(origin, weaponSize * 5, color, .08, now, quality);
        }
    }
}
