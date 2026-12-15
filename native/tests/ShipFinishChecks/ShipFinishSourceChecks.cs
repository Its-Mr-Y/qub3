using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class ShipFinishSourceChecks
{
    static void Need(bool value, string why) { if (!value) throw new Exception("Source comparison: " + why); }
    static V3 V(JToken row) => new V3((double)row[0],(double)row[1],(double)row[2]);
    static void Close(double x, double y, string why, double epsilon = .00002) =>
        Need(Math.Abs(x-y) < epsilon, why + " actual=" + x + " source=" + y);
    static void Main(string[] args)
    {
        var oracle = JObject.Parse(File.ReadAllText(args[0]));
        int checkedVertices = 0;
        foreach(JObject row in (JArray)oracle["surface"])
        {
            bool face = ShipLiveryCoordinates.TryCell(V(row["first"]), V(row["opposite"]), V(row["normal"]),
                (double)row["voxel"], out int x, out int y, out int z);
            Need(face,"finite face cell");
            // The original fixture's shade is looked up from the real full shipVox.
            // Check x/y/z independently via its source geometry's axis rule.
            var p = V(row["first"]); var q = V(row["opposite"]); var n = V(row["normal"]);
            double voxel = (double)row["voxel"];
            int Cell(double a,double b,double normal) => (int)Math.Floor((a+b)/(2*voxel)+.5-normal/2+.5);
            Need(x==Cell(p.X,q.X,n.X) && y==Cell(p.Y,q.Y,n.Y) && z==Cell(p.Z,q.Z,n.Z),
                "source face cell index");
            var box=new ShipLiveryBox(V(row["box"]["min"]),V(row["box"]["max"]));
            string shade=(string)row["shade"];
            Need(ShipLiveryCoordinates.TryVertex(V(row["point"]),V(row["before"]),shade[0],box,out var data),
                "finite source livery projection");
            var uv=row["uv"]; var coord=row["coord"]; var color=row["color"];
            Close(data.U,(double)uv[0],"source UV u"); Close(data.V,(double)uv[1],"source UV v");
            Close(data.X,(double)coord[0],"normalized x"); Close(data.Y,(double)coord[1],"normalized y");
            Close(data.Z,(double)coord[2],"normalized z"); Close(data.Bare,(double)coord[3],"bare face gate");
            Close(data.Color.X,(double)color[0],"source face red");
            Close(data.Color.Y,(double)color[1],"source face green");
            Close(data.Color.Z,(double)color[2],"source face blue");
            checkedVertices++;
        }
        Need(checkedVertices >= 400, "fixture volume/coverage");
        ShipShieldPulse pulse = null;
        int checkedFrames=0;
        foreach(JObject row in (JArray)oracle["shield"])
        {
            string id=(string)row["caseId"];
            bool on=(bool)row["on"];
            if(id=="start" || id=="new mesh") pulse=new ShipShieldPulse();
            // Browser keeps lastShield on disabled FX, but WorldView hides a hidden
            // actor completely. New mesh/new identity resets the observation.
            double t=(double)row["t"];
            bool fired=pulse.Observe(t,(int)row["value"],on);
            Close(pulse.HitAt,(double)row["hitAt"],"source hit timestamp "+id,1e-10);
            Need(fired == (Math.Abs(pulse.HitAt-t)<1e-10 && t>0),"source hit edge "+id);
            if(on){ Close(pulse.Age(t),(double)row["age"],"source fade age "+id,1e-10);
                Need((pulse.Age(t)<1)==(bool)row["visible"],"shield visibility "+id); }
            checkedFrames++;
        }
        Need(checkedFrames>=15, "original shield timeline");
        var unknown=new ShipShieldPulse();
        Need(!unknown.Observe(1,null,true) && !unknown.Observe(2,0,true),"missing shield not zero");
        Need(!unknown.Observe(2.1,-1,true),"malformed negative shield withheld");
        Need(!unknown.Observe(double.NaN,4,true) && !unknown.Observe(3,1,true),"nonfinite time resets");
        Need(!unknown.Observe(2,0,true) && unknown.LastShield==null,"stale clock resets");
        Need(!ShipLiveryCoordinates.TryCell(new V3(double.NaN,0,0),new V3(),new V3(),1,
            out _,out _,out _),"nonfinite face withheld");
        Need(!ShipLiveryCoordinates.TryVertex(new V3(),new V3(1,1,1),'p',
            new ShipLiveryBox(new V3(),new V3()),out _),"zero-dimension bounds refused");
        Need(!ShipLiveryCoordinates.TryVertex(new V3(double.PositiveInfinity,0,0),new V3(1,1,1),'p',
            new ShipLiveryBox(new V3(),new V3(1,1,1)),out _),"malformed vertex refused");
        Console.WriteLine($"PASS source-executed original livery UV/colors {checkedVertices} vertices, shield {checkedFrames} frames and unknown/stale negatives");
    }
}
