using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class ShipSurfaceSourceChecks
{
    static int count;
    static void Need(bool yes, string what) { count++; if (!yes) throw new Exception(what); }
    static void Main(string[] args)
    {
        var source = JObject.Parse(File.ReadAllText(args[0]));
        var material = source["cloakMaterial"];
        Need((string)material["hex"] == "9fd8ff" && (double)material["opacity"] == .16
            && (bool)material["additive"] && !(bool)material["depthWrite"] && (bool)material["transparent"],
            "executed original MAT_CLOAK color/opacity/blending");
        foreach (JObject row in (JArray)source["cases"])
        {
            bool cloaked = ShipSurfacePolicy.CloakBody(true, true, (double)row["ckT"], null);
            Need(cloaked == (bool)row["cloaked"], "original own source cloak body timer");
            Need((bool)row["gearOriginal"], "source gear material must not be cloaked");
            Need(cloaked != (bool)row["bodyRestored"] && cloaked != (bool)row["glowRestored"],
                "source restores original body/glow material including livery");
        }
        var skill = new FlightSkillState { Hull = "recon" };
        skill.Use(2, true);
        Need(Math.Abs(skill.Cloak - (double)source["ownTimers"][0]) < 1e-12,
            "actual installed Core own recon cloak timer");
        skill.Tick(.05);
        Need(Math.Abs(skill.Cloak - (double)source["ownTimers"][1]) < 1e-12,
            "actual installed Core cloak timer tick");
        skill.Tick(6);
        Need(Math.Abs(skill.Cloak - (double)source["ownTimers"][2]) < 1e-12,
            "actual installed Core cloak expiry");
        foreach (JObject row in (JArray)source["remote"])
        {
            int flag = (int)row["flag"];
            bool visible = (bool)row["buffered"] && !(bool)row["hidden"];
            bool expected = visible && (bool)row["cloaked"];
            Need(ShipSurfacePolicy.CloakBody(visible, false, 0, flag) == expected,
                "source accepted ally/enemy cloak body gate");
        }
        Need(!ShipSurfacePolicy.CloakBody(true, false, 0, null), "unknown flags withhold remote cloak body");
        Need(!ShipSurfacePolicy.CloakBody(false, false, 0, 129), "hidden actor never revealed by material switch");
        Need(!ShipSurfacePolicy.CloakBody(false, true, 6, null), "dead/cockpit-hidden own body not drawn");
        // Installed Game.Accept preserves allied typed cloak and withholds enemy zeroed pose.
        using var session = new Session("http://127.0.0.1:1", 3);
        var game = new Game(session) { You = 1 }; game.World.Ready = true;
        JObject Info(int id,int team)=>new JObject{["id"]=id,["team"]=team,["lo"]=new JObject{["hull"]="recon"},
            ["name"]="synthetic",["p"]=new JArray(0,0,0),["q"]=new JArray(0,0,0,1),["alive"]=true,["sp"]=1};
        foreach(var info in new[]{Info(1,7),Info(2,7),Info(3,8)})
            game.Accept(new JObject{["t"]="e",["e"]=new JArray{new JArray("add",info)}},0);
        JArray Row(int id,int flags)=>new JArray(id,50,60,70,0,0,0,1,1,2,3,100,40,flags,.8,0,0,0,0,0,0,0);
        game.Accept(new JObject{["t"]="s",["ts"]=1000,["s"]=new JArray{Row(2,129),Row(3,129)}},1);
        var ally=game.Ships[2];var enemy=game.Ships[3];
        Need(!ally.Hidden && ally.SnapshotFlags==129 && ally.Samples.Count>1 &&
            ShipSurfacePolicy.CloakBody(true,false,0,ally.SnapshotFlags),"actual admitted allied cloak body");
        Need(enemy.Hidden && enemy.SnapshotFlags==129 && enemy.Samples.Count==1 &&
            !ShipSurfacePolicy.CloakBody(false,false,0,enemy.SnapshotFlags),"actual enemy cloak withheld");
        Console.WriteLine("PASS "+count+" source/actual-Core surface cloak assertions");
    }
}
