// Actual CURRENT Core Game.Accept with nested server-shaped k/s rows. No Unity, socket or player.
using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class AcceptedDeathChecks
{
    static int checks;
    static void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
    static JObject Lo() => new JObject { ["hull"]="fighter", ["wep"]="laser", ["wep2"]="plasma",
        ["paint"]=2, ["trim"]=6, ["eng"]=0 };
    static JObject Info(int id, int team, bool alive = true, int spawn = 1) => new JObject {
        ["id"]=id, ["team"]=team, ["name"]="Same name", ["alive"]=alive, ["sp"]=spawn,
        ["p"]=new JArray(id, 0, 0), ["v"]=new JArray(0, 0, 0), ["q"]=new JArray(0, 0, 0, 1),
        ["thr"]=0, ["lo"]=Lo(), ["st"]=new JObject { ["hp"]=100, ["sh"]=0, ["visualHp"]=100 }
    };
    static Game Make(out Session session, bool alive = true)
    {
        session = new Session("http://127.0.0.1:1",4) { Generation=1, Connected=true };
        var g = new Game(session); g.Pump(1);
        g.Accept(new JObject { ["t"]="welcome", ["pid"]="source35", ["prof"]=new JObject { ["callsign"]="Pilot" },
            ["protocol"]=new JObject { ["name"]="qub3-native", ["major"]=1, ["minor"]=4,
                ["features"]=new JArray("hub-docking", "sector-travel", "combat-fire") } }, 1);
        g.Accept(new JObject { ["t"]="match", ["mid"]=700, ["mode"]="hub", ["sector"]="hub", ["you"]=41,
            ["ships"]=new JArray { Info(41, 1, alive), Info(42,0), Info(43,1) },
            ["nativeFlight"]=new JObject { ["speed"]=80,["turn"]=1,["radius"]=3,["hub"]=true,
                ["boosting"]=false,["free"]=0,["handling"]=new JObject{["turn"]=1,["brake"]=1} }
        }, 1);
        g.World.Ready = true; g.Playing = true;
        return g;
    }
    static JObject K(Game g, JToken mid = null, JToken slot = null, JToken x = null) =>
        new JObject { ["t"]="e", ["mid"]=mid ?? new JValue(g.MatchMid), ["e"]=new JArray {
            new JArray("k",42,41,x ?? new JValue(10),20,30, 0,0,0, slot ?? new JValue(1)) } };
    static JObject S(Game g, bool alive, JToken x = null, bool mid = true) =>
        new JObject { ["t"]="s", ["ts"]=2000, ["mid"]=mid ? new JValue(g.MatchMid) : null,
            ["s"]=new JArray { new JArray(41,x ?? new JValue(15),25,35, 0,0,0,1,
                0,0,0, alive ? 100 : 0, 0, alive ? 1 : 0, 0,3, 0,0,0,0,0,0) } };
    static void Main()
    {
        Session session;
        var g=Make(out session); int n=0; SpectatorDeathFact fact=default;
        g.OwnDeathSpectatorAccepted += f => { n++; fact=f; };
        var killerActor=g.Ships[42]; long order=killerActor.AdmissionOrder;
        g.Accept(K(g),2);
        Check(n==1 && g.Death.Show && !g.LocalAlive && fact.Position.X==10 && fact.Position.Y==20
            && fact.Position.Z==30 && fact.KillerId==42 && fact.KillSlot==1
            && fact.KillerOrder==order && fact.KillerSpawn==killerActor.ScopeSpawn
            && fact.KillerWeaponKey=="plasma" && fact.KillerName=="Same name"
            && fact.Scope.Mid==700 && fact.Scope.OwnShip==41 && fact.Scope.OwnSpawn==1,
            "typed accepted own k: server position, original slot, admitted instance/order/spawn/scope");
        g.Accept(K(g),2.01); Check(n==1,"duplicate kill cannot republish");
        g.Accept(S(g,false,new JValue(99)),2.02);
        Check(n==1 && fact.Position.X==10,"subsequent dead snapshot cannot overwrite known kill");
        // Actual new registration replaces the same numeric ID, but not that killer's identity.
        g.Accept(new JObject { ["t"]="e", ["mid"]=g.MatchMid,
            ["e"]=new JArray { new JArray("add",Info(42,0)) } },2.03);
        Check(!ReferenceEquals(killerActor,g.Ships[42]) && fact.KillerOrder==order
            && g.Ships[42].AdmissionOrder>order,"same-ID re-add cannot rewrite captured killer identity");
        g.Accept(new JObject { ["t"]="e", ["mid"]=g.MatchMid,
            ["e"]=new JArray { new JArray("sp",41,0,0,0,0,0,0,0,2) } },2.04);
        Check(g.LocalAlive && g.Death.Alive && g.Death.Spawn==2 && g.Predictor.Spawn==2
            && n==1,"accepted own respawn retires death life without republishing");
        session.Dispose();

        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(K(g, new JValue(699)),2);
        Check(n==0,"wrong MID cannot publish death even if legacy gameplay handles packet"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(new JObject{ ["t"]="refused" },1.9);
        g.Accept(K(g),2);
        Check(n==0 && g.Fatal,"accepted fatal refusal retires old spectator authority"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(K(g,new JValue("700")),2);
        Check(n==0,"string MID cannot publish death"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        session.Generation++;
        g.Accept(K(g),2);
        Check(n==0,"old socket generation cannot publish death"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(new JObject{ ["t"]="left" },1.9);
        g.Accept(K(g),2);
        Check(n==0 && !g.Playing && !g.Death.HasShip,"accepted leave retires own death scope"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Ships[41].ScopeSpawn=5;
        g.Accept(K(g),2);
        Check(n==0,"unbound own spawn cannot publish death"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Ships[41]=InfoActorReplacement(g);
        g.Accept(K(g),2);
        Check(n==0,"replaced own actor cannot publish death"); session.Dispose();
        g=Make(out session); n=0; fact=default;
        g.OwnDeathSpectatorAccepted += f => { n++; fact=f; };
        g.Accept(K(g,slot:new JValue(15)),2);
        // Invalid slot cannot silently become the secondary weapon.
        Check(n==1 && fact.KillSlot==15 && fact.KillerWeaponKey==null,
            "invalid slot has no weapon caption"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(K(g,x:new JValue("not-a-number")),2);
        Check(n==0,"string death coordinate cannot publish death"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(K(g,x:new JValue(double.NaN)),2);
        Check(n==0,"nonfinite death coordinate cannot publish death"); session.Dispose();
        g=Make(out session, alive:false); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(K(g),2);
        Check(n==0,"initially dead match cannot fabricate death"); session.Dispose();
        g=Make(out session); n=0; fact=default; g.OwnDeathSpectatorAccepted += f => { n++; fact=f; };
        g.Accept(S(g,false),2);
        Check(n==1 && fact.Position.X==15 && fact.KillerId==0 && fact.KillSlot==-1
            && fact.KillerName==null && g.Death.Show,"scoped live-to-dead s fallback has no killer");
        g.Accept(K(g),2.01); Check(n==1,"kill following known dead snapshot never overwrites"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(S(g,false,mid:false),2);
        Check(n==0,"legacy unMID snapshot cannot prove death origin"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.Accept(S(g,false,new JValue(double.PositiveInfinity)),2);
        Check(n==0,"nonfinite own snapshot coordinate cannot publish"); session.Dispose();
        g=Make(out session); n=0; g.OwnDeathSpectatorAccepted += _ => n++;
        g.OwnDeathSpectatorAccepted += _ => throw new Exception("optional renderer failure");
        g.Accept(K(g),2);
        Check(n==1 && !g.LocalAlive && g.Death.Show,"failing optional callback never changes death state"); session.Dispose();
        Console.WriteLine("PASS source35 actual Core accepted k/s envelopes and typed presentation boundary: "+checks);
    }
    static RemoteShip InfoActorReplacement(Game g) => new RemoteShip { Id=41, Team=1,
        ScopeGeneration=g.Generation,ScopeWorldEpoch=g.WorldEpoch,ScopeMid=g.MatchMid,ScopeSpawn=g.Predictor.Spawn };
}
