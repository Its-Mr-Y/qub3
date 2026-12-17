using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

// Conservative model-space envelopes, not an editor render. Check the same outer
// limits at aspect/FOV extremes and against the original screen and lamp vertices.
static class Projection
{
    static Q4 Rotation(V3 degrees)
    {
        var axis = degrees.Unit;
        double a = degrees.Length * Math.PI / 360, s = Math.Sin(a);
        return new Q4(axis.X * s, axis.Y * s, axis.Z * s, Math.Cos(a));
    }

    static void Require(bool ok, string label)
    {
        if (!ok) throw new Exception("Projection: " + label);
    }

    public static void Check()
    {
        var export = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "cockpit.json")));
        double upper = 0, lower = 0;
        int instruments = 0;
        foreach (var mesh in export["meshes"])
        {
            if (string.IsNullOrEmpty((string)mesh["id"])) continue;
            instruments++;
            var points = (JArray)mesh["positions"];
            for (int i = 0; i < points.Count; i += 3)
            {
                double x = Math.Abs((double)points[i] / (double)points[i + 2]);
                if ((double)points[i + 1] / -(double)points[i + 2] < -.36) lower = Math.Max(lower, x);
                else upper = Math.Max(upper, x);
            }
        }
        Require(instruments == 7 && upper < .89 && lower < .87, "expected five screens + two lamps");
        foreach (double aspect in new[] { 9d / 16, 1, 4d / 3, 1.5, 1.6, 16d / 9, 21d / 9, 32d / 9 })
        {
            var layout = new DashboardMotionLayout(aspect);
            foreach (double fov in new[] { 60, 70, 80, 100, 110 })
            {
                double half = Math.Tan(fov * Math.PI / 360);
                double fit = Math.Min(1, Math.Min(half * 2.55 / 1.78, half * aspect));
                Require(layout.Outer * fit < half * aspect, "side rails within viewport");
            }
            // The enclosing box of the three species' cuffs, switches and fingers.
            foreach (double i in new[] { -1d, 0, 1 })
            foreach (double j in new[] { -1d, 0, 1 })
            foreach (double k in new[] { -1d, 0, 1 })
            {
                var r = Rotation(new V3(i * DashboardMotion.GripPitch, j * DashboardMotion.GripYaw,
                    k * DashboardMotion.GripRoll)) * Rotation(new V3(0, 45, 0));
                foreach (double x in new[] { -4.5, 7.5 })
                foreach (double y in new[] { -6.5, 12.5 })
                foreach (double z in new[] { -7.5, 2.5 })
                {
                    var p = r.Rotate(new V3(x, y, z)) * layout.GripScale;
                    double depth = 1 + p.Z / Math.Sqrt(2);
                    double px = (layout.GripX + p.X / Math.Sqrt(2)) / depth;
                    double py = (DashboardMotionLayout.GripY + p.Y) / depth;
                    Require(px > lower + .01 && px < layout.Outer && py < -.45, "hand clears screens and toy");
                }
            }
            // Tilt an asymmetric sculpture with an extra hip joint through the full
            // cone. It must fit at a single, pose-independent scale.
            var e = new DashboardMotionLayout.Envelope();
            var pivot = new V3(0, .10, 0);
            var hip = new V3(.08, .44, 0);
            var tip = new V3(-.63, .5, -.53);
            e.Include(pivot + hip + tip, (hip + tip).Length, tip.Length);
            double size = e.Scale(layout.Width);
            for (int i = 0; i < 360; i++)
            {
                double angle = i * Math.PI / 180;
                var tilt = Rotation(new V3(Math.Cos(angle), 0, Math.Sin(angle)) * DashboardMotion.MaxTilt);
                foreach (int direction in new[] { -1, 1 })
                {
                    var sway = Rotation(new V3(0, 0, direction * DashboardMotion.MaxHips));
                    var p = (pivot + tilt.Rotate(hip + sway.Rotate(tip))) * size;
                    double depth = 1 + (p.Z - p.X) * .5;
                    double x = (layout.MountX + (p.X + p.Z) * .5) / depth;
                    double y = (DashboardMotionLayout.Deck + p.Y) / depth;
                    Require(x > upper + .01 && x <= layout.Outer && y <= -.13, "spring envelope");
                }
            }
        }
        Console.WriteLine("PASS: projected mount envelopes, 8 aspects × 5 FOVs, original instruments (geometry only)");
    }
}
