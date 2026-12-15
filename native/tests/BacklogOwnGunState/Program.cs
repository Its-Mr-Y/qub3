using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using Qub3.Native;

static class Program
{
    static int checks;
    static JsonElement At(JsonElement e,string key) => e.GetProperty(key);
    static double N(JsonElement e) => e.GetDouble();
    static long L(JsonElement e) => e.GetInt64();
    static bool B(JsonElement e) => e.GetBoolean();
    static string S(JsonElement e) => e.GetString();
    static void Check(bool yes,string why) {checks++;if(!yes)throw new Exception(why);}
    static void Near(double a,double b,string why,double tol=1e-9)
    {
        Check(!double.IsNaN(a)&&!double.IsInfinity(a)&&Math.Abs(a-b)<=tol*Math.Max(1,Math.Max(Math.Abs(a),Math.Abs(b))),
            $"{why}: actual={a:R} source={b:R}");
    }
    static V3 V(JsonElement row) => new V3(ReadComponent(row[0]),ReadComponent(row[1]),ReadComponent(row[2]));
    static double ReadComponent(JsonElement n) => n.ValueKind==JsonValueKind.Null?double.NaN:n.GetDouble();
    static void Vector(V3 a,JsonElement b,string label) {Near(a.X,N(b[0]),label+" x");Near(a.Y,N(b[1]),label+" y");Near(a.Z,N(b[2]),label+" z");}
    static Q4 Quat(JsonElement a)=>new Q4(N(a[0]),N(a[1]),N(a[2]),N(a[3]));
    static OwnGunVisualState.Telemetry Tele(JsonElement g) => new OwnGunVisualState.Telemetry {
        HeatPrimary=N(g[0]),HeatSecondary=N(g[1]),OverheatedPrimary=g[2].GetInt32()!=0,
        OverheatedSecondary=g[3].GetInt32()!=0,FirePrimary=N(g[4]),FireSecondary=N(g[5]),
        SidePrimary=g[6].GetInt32(),SideSecondary=g[7].GetInt32()
    };
    static void State(OwnGunVisualState state,JsonElement g,string why)
    {
        Check(state.Known,why+" known");var t=state.Current;
        Near(t.HeatPrimary,N(g[0]),why+" heat1");Near(t.HeatSecondary,N(g[1]),why+" heat2");
        Check(t.OverheatedPrimary==(g[2].GetInt32()!=0),why+" hot1");
        Check(t.OverheatedSecondary==(g[3].GetInt32()!=0),why+" hot2");
        Near(t.FirePrimary,N(g[4]),why+" cd1");Near(t.FireSecondary,N(g[5]),why+" cd2");
        Check(t.SidePrimary==g[6].GetInt32(),why+" side1");Check(t.SideSecondary==g[7].GetInt32(),why+" side2");
    }
    static OwnGunVisualState.Scope Scope(int spawn=2) => new OwnGunVisualState.Scope { Generation=1, WorldEpoch=3, MatchId=7, Spawn=spawn };
    static OwnGunVisualState.CommandFacts Input(JsonElement test,JsonElement row,JsonElement fixture,OwnGunVisualState.Scope scope)
    {
        return new OwnGunVisualState.CommandFacts {
            Scope=scope, Sequence=L(At(row,"seq")), Live=true, Replay=B(At(row,"replay")),
            FirePermission=true,FirePrimary=B(At(row,"fire0")),FireSecondary=B(At(row,"fire1")),
            LoadoutVerified=true,FitVerified=true,PostFlightPoseKnown=true,
            Hull=S(At(test,"hull")),WeaponPrimary=S(At(test,"wep")),WeaponSecondary=S(At(test,"wep2")),
            AcceptedHeatFactor=N(At(test,"heatFactor")),OverchargeAfterSkillTick=N(At(row,"ocAfter")),
            SiegeAfterSkillTick=N(At(row,"sgAfter")),Position=V(At(fixture,"pose")),Velocity=V(At(fixture,"vel")),
            Rotation=Quat(At(fixture,"q")),PrimaryAim=V(At(row,"aimInput0")),SecondaryAim=V(At(row,"aimInput1"))
        };
    }
    static void Compare(OwnGunVisualState.Visual actual,JsonElement row,int slot,JsonElement fixture,JsonElement root,string where)
    {
        var shot=At(row,"shots")[slot];bool requested=B(At(row,slot==0?"fire0":"fire1"));
        bool replay=B(At(row,"replay"));string id=S(At(fixture,slot==0?"wep":"wep2"));
        OwnGunVisualState.Decision want= !requested?OwnGunVisualState.Decision.NotRequested:
            shot.ValueKind!=JsonValueKind.Null?(replay?OwnGunVisualState.Decision.ReplayOnly:OwnGunVisualState.Decision.Fired):
            (id=="laser"&&!replay && !(slot==0?At(row,"gun")[2]:At(row,"gun")[3]).GetInt32().Equals(1)?OwnGunVisualState.Decision.BeamHold:OwnGunVisualState.Decision.NotReady);
        Check(actual.Result==want,$"{where} slot{slot} status {actual.Result} vs {want}");
        Check(actual.MayDraw == (want==OwnGunVisualState.Decision.Fired),where+" MayDraw");
        Check(actual.MayRefreshHeldBeam == (want==OwnGunVisualState.Decision.BeamHold),where+" hold-candidate only");
        if (shot.ValueKind==JsonValueKind.Null)return;
        Vector(actual.Muzzle,At(shot,"muzzle"),where+" muzzle");
        var q=At(root,"q");Near(actual.MuzzleRotation.X,N(q[0]),where+" qx");
        Near(actual.MuzzleRotation.Y,N(q[1]),where+" qy");Near(actual.MuzzleRotation.Z,N(q[2]),where+" qz");
        Near(actual.MuzzleRotation.W,N(q[3]),where+" qw");
        Vector(actual.Velocity,At(shot,"velocity"),where+" velocity");
        Vector(actual.Aim,At(row,"aim")[slot],where+" aim");
        Check(actual.WeaponKey==id,where+" id");
    }
    static void Catalog(JsonElement json)
    {
        var hulls=At(At(json,"catalog"),"hulls");
        Check(OwnGunSourceCatalog.Hulls.Count==hulls.EnumerateObject().Count(),"no missing or extra hulls");
        foreach(var h in hulls.EnumerateObject()) {
            Check(OwnGunSourceCatalog.Hulls.TryGetValue(h.Name,out var value),"missing hull "+h.Name);
            Near(value.Size,N(At(h.Value,"size")),h.Name+" size");
            Vector(value.Primary,At(h.Value,"mount")[0],h.Name+" primary");
            Vector(value.Secondary,At(h.Value,"mount")[1],h.Name+" secondary");
        }
        var weapons=At(At(json,"catalog"),"weapons");
        Check(OwnGunSourceCatalog.Weapons.Count==weapons.EnumerateObject().Count(),"no extra weapon ids");
        foreach(var w in weapons.EnumerateObject()) {
            Check(OwnGunSourceCatalog.Weapons.TryGetValue(w.Name,out var value),"missing weapon "+w.Name);
            foreach(var key in new[]{"rate","speed","heat","spread","size","life"}) {
                double actual=key switch {"rate"=>value.Rate,"speed"=>value.Speed,"heat"=>value.Heat,"spread"=>value.Spread,"size"=>value.Size,_=>value.Life};
                Near(actual,N(At(w.Value,key)),w.Name+" "+key);
            }
            Check(value.Color==At(w.Value,"color").GetInt32() && value.Beam==B(At(w.Value,"beam")) && value.Rocket==B(At(w.Value,"rocket")),w.Name+" visual facts");
        }
        Near(OwnGunSourceCatalog.Voxel,.21,"voxel");Near(OwnGunSourceCatalog.OverchargeRate,1.3,"overcharge rate");
        Near(OwnGunSourceCatalog.SiegeProjectile,1.35,"siege proj");Near(OwnGunSourceCatalog.SiegeHeat,.6,"siege heat");
    }
    static void Guards(JsonElement json)
    {
        var test=At(json,"cases")[0];var row=At(test,"rows")[0];var good=Scope();
        OwnGunVisualState Make() {var s=new OwnGunVisualState();Check(s.BeginScope(good),"begin scope");Check(s.AcceptTelemetry(good,Tele(At(test,"initial")),0,false),"accepted telemetry");return s;}
        var unknown=Make();var bad=Input(test,row,json,good);bad.AcceptedHeatFactor=null;
        Check(unknown.Advance(bad).Primary.Result==OwnGunVisualState.Decision.Unknown&&!unknown.Known,"unknown heat never nominal");
        var fit=Make();bad=Input(test,row,json,good);bad.FitVerified=false;
        Check(fit.Advance(bad).Primary.Result==OwnGunVisualState.Decision.Unknown&&!fit.Known,"unknown fit never base fallback");
        var hull=Make();bad=Input(test,row,json,good);bad.Hull="unknown";
        Check(hull.Advance(bad).Primary.Result==OwnGunVisualState.Decision.Unknown,"no unknown hull guessed");
        var scope=Make();bad=Input(test,row,json,Scope(3));
        Check(scope.Advance(bad).Primary.Result==OwnGunVisualState.Decision.Unknown,"stale spawn rejected");
        Check(!scope.AcceptTelemetry(Scope(3),Tele(At(test,"initial")),0,false),"stale spawn telemetry rejected");
        Check(scope.BeginScope(Scope(3))&&!scope.Known,"new spawn reset");
        var missing=Make();Check(!missing.AcceptTelemetry(good,null,0,true)&&!missing.Known,"missing replay anchor fail-closed");
        var gap=Make();Check(!gap.AcceptTelemetry(good,null,1,false)&&!gap.Known,"unwitnessed ACK cannot retain old gun prediction");
        var order=Make();bad=Input(test,row,json,good);bad.Sequence=2;
        Check(order.Advance(bad).Primary.Result==OwnGunVisualState.Decision.Unknown&&!order.Known,"skipped command requires authoritative reanchor");
        var mismatch=Make();bad=Input(test,row,json,good);bad.MiningTool=true;
        Check(mismatch.Advance(bad).Primary.Result==OwnGunVisualState.Decision.Unknown,"no tool-fire fallback");
        var denied=Make();bad=Input(test,row,json,good);bad.FirePermission=false;
        var r=denied.Advance(bad);Check(r.Primary.Result==OwnGunVisualState.Decision.NotRequested&&!r.Primary.MayDraw,"denied fire never emits");
        Check(!denied.AcceptTelemetry(good,Tele(At(test,"initial")),-1,false),"negative ACK rejected");
        Check(!denied.AcceptTelemetry(good,Tele(At(test,"initial")),9007199254740992L,false),"unrepresentable ACK rejected");
        // Both overheat transitions use strictly less than .35, not <=; each
        // authoritative sample is the only legal source of state between trials.
        var hyst=Make();var sample=Tele(At(test,"initial"));sample.HeatPrimary=.3501;sample.OverheatedPrimary=true;
        sample.FirePrimary=2;Check(hyst.AcceptTelemetry(good,sample,0,false),"hysteresis anchor");
        bad=Input(test,row,json,good);bad.FirePrimary=false;bad.FireSecondary=false;
        hyst.Advance(bad);Check(!hyst.Current.OverheatedPrimary,"heat falls below .35 clears overheat");
        sample.HeatPrimary=.36;sample.OverheatedPrimary=true;sample.FirePrimary=2;
        Check(hyst.AcceptTelemetry(good,sample,1,false),"second hyst anchor");bad.Sequence=2;
        hyst.Advance(bad);Check(hyst.Current.OverheatedPrimary,"heat >= .35 remains hot");
        Check(!hyst.AcceptTelemetry(good,sample,0,false),"older ACK never rewinds heat");
        var unknownModifier=Make();bad=Input(test,row,json,good);bad.SiegeAfterSkillTick=null;
        Check(unknownModifier.Advance(bad).Primary.Result==OwnGunVisualState.Decision.Unknown,"unknown siege timer blocks nominal fallback");
        var invalid=Make();sample.SidePrimary=0;
        Check(!invalid.AcceptTelemetry(good,sample,0,false)&&!invalid.Known,"invalid authoritative side not accepted");
        // Accepted server correction discards the optimistic heat/cadence and anchors replay.
        var correction=Make();correction.Advance(Input(test,row,json,good));
        Check(correction.AcceptTelemetry(good,Tele(At(test,"rows")[4].GetProperty("gun")),5,true),"authoritative reanchor");
        State(correction,At(test,"rows")[4].GetProperty("gun"),"source authoritative correction");
        for(int i=5;i<7;i++) {
            var next=At(test,"rows")[i];correction.Advance(Input(test,next,json,good));
            State(correction,At(next,"gun"),"replayed row"+i);
        }
    }
    static void Main(string[] args)
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(args[0]));var json=doc.RootElement;Catalog(json);
        int randoms=0;foreach(var r in At(json,"random").EnumerateArray()) {
            long seq=L(At(r,"seq"));int slot=At(r,"slot").GetInt32();int i=0;
            foreach(var sample in At(r,"samples").EnumerateArray()) {Near(OwnGunVisualState.ShotRandom(seq,slot,i),N(sample),$"JS imul/Mulberry32 {seq}/{slot}/{i}",1e-15);i++;randoms++;}
        }
        int steps=0;foreach(var test in At(json,"cases").EnumerateArray()) {
            var scope=Scope();var state=new OwnGunVisualState();Check(state.BeginScope(scope),"start scope");
            Check(state.AcceptTelemetry(scope,Tele(At(test,"initial")),0,false),"initial authoritative m.w");
            foreach(var row in At(test,"rows").EnumerateArray()) {
                var result=state.Advance(Input(test,row,json,scope));
                string where=$"{S(At(test,"hull"))}/{S(At(test,"wep"))}/{S(At(test,"wep2"))}/mode{At(test,"mode")}/seq{At(row,"seq")}";
                Compare(result.Primary,row,0,test,json,where);Compare(result.Secondary,row,1,test,json,where);
                State(state,At(row,"gun"),where);steps++;
            }
        }
        Guards(json);
        Console.WriteLine($"PASS: {checks} original-browser checks; {steps} source-ordered commands, {randoms} random vectors, 16 hulls, four weapons, scope/replay/reconciliation guards");
    }
}
