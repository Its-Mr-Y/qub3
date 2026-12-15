using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class ShipVideoChecks
{
    static void Need(bool test, string what) { if (!test) throw new Exception(what); }
    static V3 Point(JToken a) => new V3((double)a[0],(double)a[1],(double)a[2]);
    static void Close(double a,double b,string what) => Need(Math.Abs(a-b)<.00002,what+" source="+b+" native="+a);
    sealed class MemoryStore : ISettingsStore
    {
        public string Value;
        public string Read(string key) => key==NativeSettings.Prefix+"enhancedGraphics" ? Value : null;
        public void Write(string key,string value) { if(key==NativeSettings.Prefix+"enhancedGraphics") Value=value; }
    }
    static void Main(string[] args)
    {
        var data=JObject.Parse(File.ReadAllText(args[0]));
        var skins=new Dictionary<string,int>();
        foreach (JObject row in (JArray)data["vertices"])
        {
            string skin=(string)row["skin"];
            skins[skin]=skins.TryGetValue(skin,out var n)?n+1:1;
            Need((int)row["indexed"]==0 && (int)row["count"]>150,"original full nonindexed Garden skin");
            var box=new ShipLiveryBox(Point(row["box"]["min"]),Point(row["box"]["max"]));
            // The exported Unity model reflects source +Z. Exercise the real
            // conversion on both the source Garden vertex and bounds before
            // invoking installed Core, never copy a test-only livery projection.
            var source=Point(row["point"]);
            var unity=new V3(source.X,source.Y,-source.Z);
            var reflected=new ShipLiveryBox(
                new V3(box.Min.X,box.Min.Y,-box.Max.Z),
                new V3(box.Max.X,box.Max.Y,-box.Min.Z));
            var returned=new ShipLiveryBox(
                new V3(reflected.Min.X,reflected.Min.Y,-reflected.Max.Z),
                new V3(reflected.Max.X,reflected.Max.Y,-reflected.Min.Z));
            Need(ShipLiveryCoordinates.TryVertex(new V3(unity.X,unity.Y,-unity.Z),
                Point(row["before"]),'\0',returned,out var value),skin+" projected");
            Close(value.U,(double)row["uv"][0],skin+" U");Close(value.V,(double)row["uv"][1],skin+" V");
            Close(value.X,(double)row["coord"][0],skin+" coordX");
            Close(value.Y,(double)row["coord"][1],skin+" coordY");
            Close(value.Z,(double)row["coord"][2],skin+" coordZ");
            Close(value.Bare,(double)row["coord"][3],skin+" bare");
            Close(value.Color.X,(double)row["color"][0],skin+" red");
            Close(value.Color.Y,(double)row["color"][1],skin+" green");
            Close(value.Color.Z,(double)row["color"][2],skin+" blue");
        }
        Need(skins.Count==6,"all six original skin geometry variants");
        foreach (var x in skins) Need(x.Value>100,"enough actual skin vertices "+x.Key);
        var video=JObject.Parse(File.ReadAllText(args[1]));
        Need((bool)video["defaultOn"] && new NativeSettings().EnhancedGraphics,"original missing/unset preference defaults on");
        var memory=new MemoryStore();
        var pref=NativeSettings.Load(memory);
        Need(pref.EnhancedGraphics,"fresh native preference defaults on");
        memory.Value="garbage"; Need(NativeSettings.Load(memory).EnhancedGraphics,"malformed preference defaults on");
        memory.Value="0"; Need(!NativeSettings.Load(memory).EnhancedGraphics,"explicit off preference");
        memory.Value="1"; Need(NativeSettings.Load(memory).EnhancedGraphics,"explicit on preference");
        pref.Adjust(9,-1); pref.Save(memory); Need(memory.Value=="0","settings persisted off");
        pref.Reset(); pref.Save(memory); Need(memory.Value=="1","reset source default on");
        ShipShieldPulse pulse=new ShipShieldPulse();
        bool prior=true;
        int checkedModes=0;
        foreach(JObject row in (JArray)video["rows"])
        {
            bool enabled=(bool)row["enhanced"], cloaked=(bool)row["cloaked"];
            if(enabled!=prior) pulse=new ShipShieldPulse(); // WorldView.ModeChanged drops all slots
            bool on=ShipVideoEffects.Combat(enabled,!cloaked);
            Need(on==(bool)row["visible"],"source enhanced combat visibility");
            double t=(double)row["t"];
            pulse.Observe(t,(int)row["sh"],on);
            Close(pulse.HitAt,(double)row["hitAt"],"source mode reset/drop time");
            if(on) Need((pulse.Age(t)<1)==(bool)row["shield"],"source shield fade when on");
            Need((bool)row["sameLivery"] && (bool)row["sameGeometry"] && (bool)row["sameCloak"],
                "standard and enhanced retain same original livery/cloak");
            prior=enabled;checkedModes++;
        }
        Need(checkedModes==9,"complete source mode timeline");
        Console.WriteLine($"PASS six full original Garden skins {((JArray)data["vertices"]).Count} vertices, 9 source mode frames and settings guards vs installed Core");
    }
}
