using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// All installed Core, source-executed unchanged browser drawHUD/targetHUD/shared.js trace.
// No Unity rendering/Editor/player acceptance or fabricated server hit assertions.
static class Program
{
    static int checks;
    static void Need(bool yes, string message) { checks++; if (!yes) throw new Exception(message); }
    static void Close(double actual, double expected, string label)
    {
        Need(Math.Abs(actual - expected) <= 2e-9 * Math.Max(1, Math.Abs(expected)),
            label + ": " + actual + " vs source " + expected);
    }
    static void Source(JObject trace)
    {
        int brackets = 0, diamonds = 0;
        foreach (JObject row in (JArray)trace["fixtures"])
        {
            string hull=(string)row["hull"], shd=(string)row["shield"],
                primary=(string)row["primary"], secondary=(string)row["secondary"];
            string label=hull+"/"+shd+"/"+primary+"/"+secondary;
            Need(TargetHudGeometry.TryRadius(hull,out double radius),"known source hull "+label);
            Close(radius,(double)row["radius"],"source setLoadout radius "+label);
            bool on=TargetHudGeometry.TryBracket(hull,(double)row["distance"],(double)row["depth"],
                (double)row["x"],(double)row["y"],(double)row["width"],(double)row["height"],out double sz);
            Need(on==(bool)row["bracket"],"source projected visibility "+label);
            Need(TargetHudGeometry.TryShield(shd,out string shieldName),"known source shield "+label);
            Need(shieldName==(string)row["shieldName"],"browser targetcard shield "+label);
            Need(TargetHudGeometry.TryThroughPercent(primary,shd,out int a) && a==(int)row["throughPrimary"],
                "unchanged original shared.through primary "+label);
            Need(TargetHudGeometry.TryThroughPercent(secondary,shd,out int b) && b==(int)row["throughSecondary"],
                "unchanged original shared.through secondary "+label);
            Need(TargetHudGeometry.TryClassification((string)row["npc"],(bool)row["human"],out string classification)
                && classification==(string)row["classification"],"browser targetcard type "+label);
            if (!on) continue;
            brackets++;
            Need((string)row["bracketColor"] == ((bool)row["bright"] ? "#ffd23d" : "#ff5a4c"),
                "source enemy+Spectrum-shift bracket color "+label);
            Close(sz,(double)row["sz"],"browser projected halfSize "+label);
            Close(TargetHudGeometry.CornerLength(sz),(double)row["corner"],"browser bracket corners "+label);
            Need(TargetHudGeometry.TryBars((int)row["sh"],(int)row["hp"],
                (double)row["maxSh"],(double)row["maxHp"],true,out double sf,out double hf),
                "typed accepted row22 numerator and denominator "+label);
            Close(sf,(double)row["shieldFill"],"source shield bar "+label);
            Close(hf,(double)row["hullFill"],"source hull bar "+label);
            int meters=TargetHudGeometry.DistanceLabel((double)row["distance"]);
            Need(meters==(int)row["radiusLabel"],"source Math.round meters "+label);
            bool suffix=(bool)row["bright"] || (bool)row["locked"];
            string text="Original target"+((bool)row["human"]?" ◆":"")+"  "+meters+"m"+
                (suffix?" · "+shieldName.Replace(" Shield", ""):"");
            Need(text==(string)row["label"],"browser selected label "+label);
            if (row["diamondRadius"].Type!=JTokenType.Null)
            {
                diamonds++;
                double progress=(bool)row["locked"]?1:.45/.9;
                Close(TargetHudGeometry.DiamondRadius(sz,progress),(double)row["diamondRadius"],
                    "browser local lock diamond "+label);
            }
        }
        Need(brackets>500 && diamonds>500,"positive original source screen/diamond coverage");
        foreach(JObject row in (JArray)trace["negatives"])
        {
            bool projected=TargetHudGeometry.TryBracket("fighter",(double)row["distance"],(double)row["depth"],
                (double)row["x"],(double)row["y"],1280,720,out _);
            if ((string)row["kind"]=="hidden" || (string)row["kind"]=="engine-off" || (string)row["kind"]=="dead")
                Need(projected && !(bool)row["drawn"],
                    "renderer must gate admitted latest hidden/dead/engine-off BEFORE geometry: "+row["kind"]);
            else Need(!projected && !(bool)row["drawn"],"original projection strict clip "+row["kind"]);
            Need(!(bool)row["label"],"source hides label "+row["kind"]);
        }
        Console.WriteLine("Source HUD cases " + ((JArray)trace["fixtures"]).Count
            + " browser examples / " + brackets + " brackets / " + diamonds + " diamonds");
    }
    static void StrictNegatives()
    {
        Need(!TargetHudGeometry.TryRadius(null,out _) && !TargetHudGeometry.TryRadius("not-fighter",out _),
            "missing/unknown hull cannot inherit fighter radius");
        Need(!TargetHudGeometry.TryBracket("fighter",double.NaN,90,640,360,1280,720,out _)
            && !TargetHudGeometry.TryBracket("fighter",90,90,double.PositiveInfinity,360,1280,720,out _)
            && !TargetHudGeometry.TryBracket("fighter",90,.999,640,360,1280,720,out _)
            && !TargetHudGeometry.TryBracket("fighter",90,90,16,360,1280,720,out _),
            "nonfinite/depth/strict edge rejects projected bracket");
        Need(!TargetHudGeometry.TryBars(null,4,300,500,true,out _,out _)
            && !TargetHudGeometry.TryBars(2,null,300,500,true,out _,out _)
            && !TargetHudGeometry.TryBars(2,4,0,500,false,out _,out _)
            && !TargetHudGeometry.TryBars(2,4,300,0,true,out _,out _)
            && !TargetHudGeometry.TryBars(2,4,double.NaN,500,true,out _,out _),
            "unknown typed health, typed maxima or stale spawn cannot fabricate bars");
        Need(TargetHudGeometry.TryBars(0,10,0,100,true,out double zero,out _)
            && zero==0,"accepted zero shield maximum is NOT unknown");
        Need(!TargetHudGeometry.TryShield(null,out _) && !TargetHudGeometry.TryShield("k",out _)
            && !TargetHudGeometry.TryThroughPercent(null,"adaptive",out _)
            && !TargetHudGeometry.TryThroughPercent("laser",null,out _)
            && !TargetHudGeometry.TryThroughPercent("invented","blast",out _),
            "unknown shield or effective gun never gets invented damage-through");
        Need(!TargetHudGeometry.TryClassification(null,null,out _) &&
            !TargetHudGeometry.TryClassification("unknown",null,out _),
            "unknown human/NPC cannot be labeled AI");
        // Wrong-variant controls must disagree with actual source, not merely return true.
        TargetHudGeometry.TryRadius("interceptor",out double sourceR);
        Need(Math.Abs(sourceR-3.1)>.4,"mutation r without size would be detected");
        Need(TargetHudGeometry.DiamondRadius(20,.5)!=TargetHudGeometry.DiamondRadius(20,1),
            "mutation always-locked diamond would be detected");
        TargetHudGeometry.TryThroughPercent("mag","refractor",out int mixed);
        TargetHudGeometry.TryThroughPercent("laser","refractor",out int laser);
        Need(mixed!=laser,"mutation mag=laser would be detected");
        Need(!TargetHudGeometry.TryBracket("fighter",100,.5,640,360,1280,720,out _),
            "mutation behind at Unity depth>0 would be detected");
    }
    static JObject Ship(int id) => new JObject
    {
        ["id"] = id, ["team"] = id == 7 ? 0 : 1,
        ["name"] = id == 7 ? "Local" : "Remote", ["sp"] = 1,
        ["human"] = id == 7 ? new JValue(true) : new JValue(false),
        ["lo"] = new JObject { ["hull"] = "fighter", ["wep"] = "laser",
            ["wep2"] = "rocket", ["shd"] = "adaptive" },
        ["p"] = new JArray(0, 0, id == 7 ? 1000 : 500),
        ["v"] = new JArray(0, 0, 0), ["q"] = new JArray(0, 0, 0, 1),
        ["thr"] = 0, ["alive"] = true
    };
    static JArray Row(int id, JToken hp, JToken sh, bool maxima = false)
    {
        var row = new JArray(id, 0, 0, id == 7 ? 1000 : 500, 0, 0, 0, 1,
            0, 0, 0, hp, sh, 1, 0, 0);
        if (maxima)
        {
            while (row.Count < 22) row.Add(0);
            row.Add(new JObject { ["hp"] = 777.25, ["sh"] = 453.5, ["visualHp"] = 650.75 });
        }
        return row;
    }
    static void Ingress()
    {
        using var session = new Session("http://127.0.0.1:1",4) { Connected = true, Generation = 1 };
        var game = new Game(session);
        game.Pump(1);
        void Pump(JObject m,double t,int? gen=null)
        {
            session.Incoming.Enqueue(new InboundFrame(gen ?? session.Generation,m));
            game.Pump(t);
            Need(!game.Fatal,"real Game accepted typed HUD input without fatal: "+game.ProtocolFault);
        }
        var flight = JObject.Parse("{'speed':120,'turn':1.8,'radius':3,'hub':true,'free':0,'boosting':false,'handling':{'turn':1,'brake':1}}");
        Pump(new JObject { ["t"]="welcome", ["pid"]="hud-fixture", ["prof"]=new JObject { ["callsign"]="Test" },
            ["protocol"]=new JObject { ["name"]="qub3-native", ["major"]=1, ["minor"]=4,
                ["features"]=new JArray("sector-travel","combat-fire") } },1.1);
        Pump(new JObject { ["t"]="match", ["mid"]=23, ["mode"]="hub", ["sector"]="hub",
            ["you"]=7, ["nativeFlight"]=flight, ["ships"]=new JArray(Ship(7),Ship(9)) },1.2);
        Pump(new JObject { ["t"]="nw", ["begin"]=true, ["mid"]=23, ["mode"]="hub",
            ["sector"]="hub", ["bodyCount"]=0, ["voxelIntegers"]=0, ["bound"]=3300,
            ["voxelSize"]=1.5, ["torus"]=new JObject { ["R"]=81, ["r"]=13 },
            ["gates"]=new JArray(), ["clouds"]=new JArray() },1.3);
        Pump(new JObject { ["t"]="nw", ["end"]=true, ["mid"]=23 },1.4);
        Pump(new JObject { ["t"]="m", ["sp"]=1, ["ack"]=0, ["p"]=new JArray(0,0,1000),
            ["v"]=new JArray(0,0,0),["q"]=new JArray(0,0,0,1),["av"]=new JArray(0,0,0),
            ["be"]=1,["bcd"]=0,["thr"]=0,["eo"]=false,
            ["sk"]=new JArray(0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0),
            ["nativeFlight"]=flight },1.5);
        RemoteShip ship=game.Ships[9];
        Need(game.Playing && game.World.Ready && ship.Human==false && !ship.HudLimitsKnown
            && !ship.HudHp.HasValue && !ship.HudShield.HasValue,"actual match has human witness but no invented bars");
        JObject Snapshot(JArray r,int ts) => new JObject { ["t"]="s",["ts"]=ts,
            ["s"]=new JArray(Row(7,new JValue(700),new JValue(400)),r) };
        Pump(Snapshot(Row(9,new JValue(640),new JValue(312),true),200000),1.6);
        Need(ship.HudHp==640 && ship.HudShield==312 && ship.HudLimitsKnown
            && ship.HpMax==777.25 && ship.ShieldMax==453.5,
            "actual typed row22 maxima preserve fractional values and latest typed numerators");
        Need(TargetHudGeometry.TryBars(ship.HudShield,ship.HudHp,ship.ShieldMax,ship.HpMax,
            ship.HudLimitsKnown,out double shFill,out double hpFill)
            && Math.Abs(shFill-312/453.5)<1e-10 && Math.Abs(hpFill-640/777.25)<1e-10,
            "actual Game accepted fractional maxima drive browser bar ratios");
        var highCarry=Row(9,new JValue(640),new JValue(312),true);
        highCarry[21]=175;
        Pump(Snapshot(highCarry,200008),1.61);
        Need(ship.HudCarryValue==175,"actual accepted row21 credits enable current carry cue");
        var unknownCarry=Row(9,new JValue(640),new JValue(312),true);
        unknownCarry[21]="175";
        Pump(Snapshot(unknownCarry,200010),1.62);
        Need(!ship.HudCarryValue.HasValue,"numeric-looking row21 is not accepted carry");
        Pump(Snapshot(Row(9,new JValue(640),new JValue(312)),200012),1.63);
        Need(!ship.HudCarryValue.HasValue,"missing row21 does not reuse old accepted cargo value");
        var malformedShield=Row(9,new JValue(631),new JValue("309"),true);
        Pump(Snapshot(malformedShield,200030),1.7);
        Need(ship.HudHp==631 && !ship.HudShield.HasValue && !TargetHudGeometry.TryBars(
            ship.HudShield,ship.HudHp,ship.ShieldMax,ship.HpMax,ship.HudLimitsKnown,out _,out _),
            "numeric-looking string shield is missing typed latest row, not inferred from old snapshot");
        var missingMaxima=Row(9,new JValue(622),new JValue(280));
        Pump(Snapshot(missingMaxima,200060),1.8);
        Need(ship.HudHp==622 && ship.HudShield==280 && ship.HudLimitsKnown,
            "same-spawn prior accepted maxima remain known after row22 omitted");
        Pump(new JObject { ["t"]="e",
            ["e"]=new JArray { new JArray("sp",9,0,0,0,0,0,0,0,2) } },1.9);
        Need(!ship.HudCarryValue.HasValue,"spawn invalidates old carry label");
        Need(ship.ScopeSpawn==2 && !ship.HudHp.HasValue && !ship.HudShield.HasValue && !ship.HudLimitsKnown,
            "real remote spawn invalidates prior health, shield and fitted maxima");
        Pump(Snapshot(Row(9,new JValue(611),new JValue(277)),200120),2.0);
        Need(ship.HudHp==611 && ship.HudShield==277 && !ship.HudLimitsKnown
            && !TargetHudGeometry.TryBars(ship.HudShield,ship.HudHp,ship.ShieldMax,ship.HpMax,
                ship.HudLimitsKnown,out _,out _),"post-spawn row without row22 cannot reuse stale maxima");
        Pump(Snapshot(Row(9,new JValue(600),new JValue(260),true),200150),2.1);
        Need(ship.HudLimitsKnown && ship.HudHp==600 && ship.HudShield==260,
            "same-spawn row22 restores typed numerator and maxima");
        int saved=ship.HudHp.Value;
        Pump(Snapshot(Row(9,new JValue(120),new JValue(1),true),200180),2.2,session.Generation-1);
        Need(ship.HudHp==saved,"stale generation ignored by actual session Pump");
        Pump(new JObject { ["t"]="e", ["e"]=new JArray { new JArray("lo", 9,
            new JObject { ["hull"]="recon",["wep"]="kinetic",["wep2"]="rocket",["shd"]="blast" }) } },2.25);
        Need(ship.Hull=="recon" && !ship.HudHp.HasValue && !ship.HudShield.HasValue
            && !ship.HudLimitsKnown && !TargetHudGeometry.TryBars(ship.HudShield,ship.HudHp,
                ship.ShieldMax,ship.HpMax,ship.HudLimitsKnown,out _,out _),
            "accepted loadout change invalidates prior health and maxima, no stale target bar");
        session.Generation++;
        game.Pump(2.3);
        Need(game.Ships.Count==0 && !game.Playing,
            "reconnection generation resets admitted actor; stale target reference unavailable to HUD");
    }

    static void Main(string[] args)
    {
        if(args.Length!=1 || !File.Exists(args[0])) throw new Exception("Provide disposable source trace path");
        Source(JObject.Parse(File.ReadAllText(args[0])));
        StrictNegatives();
        Ingress();
        Console.WriteLine("PASS TargetHudChecks " + checks + " assertions, installed all-Core C#9, no Unity player claim");
    }
}
