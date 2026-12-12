using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // _partB.js havenGuidance: original outer approach, not a line through the spindle.
    // Advisory only; native gate geometry still comes from the fully published World.
    public sealed class FirstOutingRoute
    {
        public sealed class Hint
        {
            public V3 Position;
            public int Step, Distance;
            public string Label;
        }
        int step;
        int? side;
        int generation = -1, mid = -1, spawn = -1;
        long epoch = -1;
        public void Reset() { side = null; step = 0; generation = mid = spawn = -1; epoch = -1; }
        public Hint Advance(World world, int currentGeneration, int currentMid, long currentEpoch, int currentSpawn,
            string sector, bool alive, bool visible, string destination, V3 position)
        {
            if (!visible || !alive || sector != "hub" || destination != "haven" || world == null
                || !world.Ready || world.Mid != currentMid || currentMid < 0 || currentSpawn < 0
                || double.IsNaN(position.X) || double.IsNaN(position.Y) || double.IsNaN(position.Z)
                || double.IsInfinity(position.X) || double.IsInfinity(position.Y) || double.IsInfinity(position.Z))
            { Reset(); return null; }
            if (generation != currentGeneration || mid != currentMid || epoch != currentEpoch || spawn != currentSpawn)
            { Reset(); generation = currentGeneration; mid = currentMid; epoch = currentEpoch; spawn = currentSpawn; }
            if (world.Gates == null) { Reset(); return null; }
            V3? gate = null;
            foreach (JToken token in world.Gates)
            {
                if (!(token is JObject item) || (string)item["to"] != "haven") continue;
                if (!(item["p"] is JArray a) || a.Count != 3) { Reset(); return null; }
                for (int i = 0; i < 3; i++)
                    if (a[i].Type != JTokenType.Integer && a[i].Type != JTokenType.Float) { Reset(); return null; }
                var p = new V3((double)a[0], (double)a[1], (double)a[2]);
                if (double.IsNaN(p.X) || double.IsInfinity(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.Y)
                    || double.IsNaN(p.Z) || double.IsInfinity(p.Z)) { Reset(); return null; }
                if (gate.HasValue) { Reset(); return null; }
                gate = p;
            }
            if (!gate.HasValue) { Reset(); return null; }
            if (!side.HasValue) side = position.X < 0 ? -1 : 1;
            var points = new[] { new V3(side.Value * 850, 180, 650),
                new V3(side.Value * 850, 180, -900), gate.Value };
            if (position.Z < -900) step = 2;
            else if (step == 0 && position.Z < 450 && Math.Abs(position.X) > 650) step = 1;
            int iStep = step;
            while (iStep < 2 && (points[iStep] - position).Length < 140) iStep++;
            step = iStep;
            double distance = (points[step] - position).Length;
            if (double.IsInfinity(distance) || distance > int.MaxValue - 1) { Reset(); return null; }
            return new Hint { Position = points[step], Step = step + 1, Distance = (int)Math.Floor(distance + .5),
                Label = step == 0 ? "Clear the station " + (side > 0 ? "right" : "left")
                    : step == 1 ? "Follow the outer approach" : "Fly through the Haven gate" };
        }
    }
}
