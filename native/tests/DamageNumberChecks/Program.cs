using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class DamageNumberChecks
{
    static int checks;
    static void Check(bool ok, string label) { checks++; if (!ok) throw new Exception(label); }
    static JObject Copy(JToken t) => (JObject)t.DeepClone();
    static Game SourceFixture(JObject oracle, out Session session)
    {
        session = new Session("http://127.0.0.1:1", 4) { Generation = 2, Connected = true };
        var localSession = session;
        var g = new Game(localSession);
        void Deliver(JObject packet, double now)
        { localSession.Incoming.Enqueue(new InboundFrame(2, packet)); g.Pump(now); }
        Deliver(Copy(oracle["welcome4"]), 1);
        var match = Copy(oracle["match4"]);
        foreach (JObject ship in (JArray)match["ships"])
            ship["lo"] = ((int)ship["id"] == (int)oracle["own"]
                ? oracle["sourceLoadout"] : oracle["targetLoadout"]).DeepClone();
        Deliver(match, 2);
        Check(g.CombatFireSupported && g.SectorTravelSupported && !g.Fatal,
            "real Game accepts original negotiated 1.4 welcome and recorded-shape match");
        // Existing fixture omits world chunks and own m; only standalone Core test stages
        // that accepted readiness boundary. No player, hit or Node receipt is synthesized.
        g.World.Ready = true; g.Playing = true;
        Deliver(Copy(oracle["aliveSnapshot"]), 3);
        Check(g.LocalAlive && g.IsAdmittedOwnActor(g.Ships[g.You])
            && g.Ships[(int)oracle["target"]].HudShield.HasValue,
            "actual Game.Accept typed own/remote actor scope admitted");
        return g;
    }
    static JArray Dm(int src=7,int target=9,int amount=17,int slot=0)
        => new JArray("dm",src,target,amount,slot);
    static void Event(Game g,double now,JArray row,int? mid=null)
    {
        var packet = new JObject { ["t"]="e", ["e"]=new JArray { row } };
        if (mid.HasValue) packet["mid"] = mid.Value;
        g.Session.Incoming.Enqueue(new InboundFrame(g.Session.Generation,packet));
        g.Pump(now);
    }
    static void Refuse(Game g,double now,JArray row,string label,int? mid=null)
    {
        int before = g.DamageNumbers.Count;
        long[] values = new long[before]; double[] born = new double[before];
        for (int i=0; i<before; ++i) { values[i]=g.DamageNumbers.Get(i).Amount;
            born[i]=g.DamageNumbers.Get(i).Born; }
        Event(g,now,row,mid);
        bool unchanged = !g.Fatal && g.DamageNumbers.Count == before;
        for (int i=0; unchanged && i<before; ++i)
            unchanged = g.DamageNumbers.Get(i).Amount == values[i]
                && g.DamageNumbers.Get(i).Born == born[i];
        Check(unchanged, label);
    }
    static void Main(string[] args)
    {
        var browser = JObject.Parse(File.ReadAllText(args[0]));
        string runtime = File.ReadAllText("native/Unity/Assets/QUB3/Runtime/NativeDamageNumbers.cs");
        Check(runtime.Contains("game.DamageNumbers.Prune(game, now);")
            && runtime.IndexOf("game.DamageNumbers.Prune(game, now);") < runtime.IndexOf("game.DamageNumbers.Get(i)")
            && runtime.Contains("if (Event.current.type != EventType.Repaint")
            && runtime.Contains("if (alpha <= 0) continue;"),
            "literal Runtime repaint calls scoped Core prune before credited number drawing");
        Check(browser["lethalPopupAfterTargetK"]?.Value<bool>() == true,
            "executed original k/draw/age oracle retains credited popup after lethal target death");
        Check((string)browser["source"] ==
            "executed public/_partB.js dm plus shared.js wepOf/through; bounded original visual oracle",
            "only executed original browser/source fixture");
        var g = SourceFixture(browser, out var session);
        int mid = g.MatchMid;
        Check(g.DamageNumbers.Count == 0, "parent missing presentation is no longer unchanged");
        Event(g, 3.1, Dm());
        Check(g.DamageNumbers.Count == 1, "actual Game.Accept positive received own dm");
        var number = g.DamageNumbers.Get(0);
        Check(number.TargetId == 9 && number.TargetSpawn == 1 && number.Slot == 0
            && number.Amount == 17
            && number.Color == Convert.ToInt32(((string)browser["initialColor"]).Substring(1),16)
            && DamageNumberPresentation.WeakColor == number.Color
            && number.RandomOffset && number.Generation == g.Generation
            && number.Mid == mid && number.Epoch == g.WorldEpoch
            && Object.ReferenceEquals(number.Owner,g.Ships[g.You])
            && Object.ReferenceEquals(number.Target,g.Ships[9]), "actual own/source weak-color scope, never local hit");
        Check(Math.Abs(number.Radius+2-(((JArray)browser["initial"])[1].Value<double>()-20))<.001,
            "source t.r+2 visual vertical offset");
        Check(DamageNumberPresentation.CoalesceSeconds == (double)browser["coalesceSeconds"]
            && DamageNumberPresentation.LifeSeconds == (double)browser["lifeSeconds"]
            && DamageNumberPresentation.FloatPixelsPerSecond == (double)browser["floatPixelsPerSecond"]
            && DamageNumberPresentation.JitterMeters == (double)browser["jitterMeters"],
            "original browser timing/float/rnd ranges not invented");
        Refuse(g,3.11,Dm(src:8),"nonown source");
        Refuse(g,3.12,Dm(target:10),"missing target");
        Refuse(g,3.13,Dm(amount:0),"zero damage");
        Refuse(g,3.14,Dm(amount:-2),"negative damage");
        Refuse(g,3.15,Dm(slot:3),"invalid slot");
        Refuse(g,3.16,Dm(),"stale explicit MID",mid-1);
        Refuse(g,3.17,new JArray("dm",7,9,"17",0),"string damage");
        Refuse(g,3.18,new JArray("dm",7,9,17.5,0),"fractional damage");
        Refuse(g,3.19,new JArray("dm",7,9,17,0,true),"extra field");
        Refuse(g,3.20,new JArray("dm",7,9,17),"missing slot");
        Refuse(g,3.21,new JArray("dm",7,9,(long)int.MaxValue+1,0),"overflow damage");
        var old=number;
        Event(g,3.22,Dm(amount:5));
        Check(g.DamageNumbers.Count==1 && Object.ReferenceEquals(old,g.DamageNumbers.Get(0))
            && old.Amount==22 && !old.RandomOffset && old.Born==3.22,
            "actual accepted e coalesces same actor+slot within source .3 and reanchors center");
        Event(g,3.23,Dm(slot:1));
        Check(g.DamageNumbers.Count==2 && g.DamageNumbers.Get(1).Color==0x9ff4ff,
            "original slot1 laser uses exact source type color and does not merge slot0");
        Event(g,3.521,Dm(amount:8));
        Check(g.DamageNumbers.Count==3 && g.DamageNumbers.Get(2).Amount==8,
            "source strict .3 boundary produces new popup");
        Check(Math.Abs(DamageNumberPresentation.Alpha(1.2)-(double)browser["alphaAt1_2"])<1e-9,
            "original alpha clamp at 1.2");
        g.DamageNumbers.Prune(g,4.70);
        Check(g.DamageNumbers.Count==1,"browser >1.2 keeps only final popup within boundary");
        g.DamageNumbers.Prune(g,4.723);
        Check(g.DamageNumbers.Count==0,"all original-aged popups expire");
        // Node can emit own credited dm then target k in one e; the same Pump can
        // also apply a dead typed s before the very first Unity OnGUI repaint.
        // Browser G.dn retains the number, but current ingress must reject dead dm.
        var lethal = SourceFixture(browser, out var lethalSession);
        var killFrame = new JObject { ["t"]="e", ["e"]=new JArray {
            Dm(), new JArray("k",7,9,105,20,-500,0,0,0,0) } };
        var targetDead = Copy(browser["aliveSnapshot"]);
        ((JArray)((JArray)targetDead["s"])[1])[13] = 0;
        ((JArray)((JArray)targetDead["s"])[1])[11] = 0;
        lethalSession.Incoming.Enqueue(new InboundFrame(lethalSession.Generation,killFrame));
        lethalSession.Incoming.Enqueue(new InboundFrame(lethalSession.Generation,targetDead));
        lethal.Pump(3.10);
        Check(lethal.Ships[9].SnapshotFlags == 0 && lethal.LocalAlive,
            "same Pump applied real Game.Accept target k and typed dead snapshot before paint");
        Check(lethal.DamageNumbers.Count == 1 && lethal.DamageNumbers.Get(0).Amount == 17,
            "credited popup survives accepted target k and typed death before first repaint");
        var lethalNumber = lethal.DamageNumbers.Get(0);
        lethal.DamageNumbers.Prune(lethal,3.11); // literal NativeDamageNumbers.OnGUI prepaint seam
        Check(lethal.DamageNumbers.Count == 1 && Object.ReferenceEquals(lethalNumber,lethal.DamageNumbers.Get(0))
            && lethalNumber.Position.X == 100,
            "OnGUI prune retains original ingress-time position across target death");
        Refuse(lethal,3.12,Dm(),"dead target cannot emit new popup or coalesce lethal popup");
        lethal.DamageNumbers.Prune(lethal,4.29);
        Check(lethal.DamageNumbers.Count == 1,"browser life boundary retains lethal popup before 1.2s");
        lethal.DamageNumbers.Prune(lethal,4.31);
        Check(lethal.DamageNumbers.Count == 0,"lethal popup expires after original 1.2s");
        // Scope invalidation remains active for already admitted, dead-target numbers.
        var replaced = SourceFixture(browser,out var replacementSession);
        Event(replaced,3.1,Dm());
        var dead = Copy(browser["aliveSnapshot"]);
        ((JArray)((JArray)dead["s"])[1])[13] = 0;
        replaced.Accept(dead,3.11);
        replaced.DamageNumbers.Prune(replaced,3.115);
        Check(replaced.DamageNumbers.Count==1,"typed dead-only snapshot cannot erase prior credited popup");
        replaced.Ships[9]=new RemoteShip { Id=9 };
        replaced.DamageNumbers.Prune(replaced,3.12);
        Check(replaced.DamageNumbers.Count==0,"same-ID replacement retires already admitted lethal popup");
        replacementSession.Dispose();
        var respawn = SourceFixture(browser,out var respawnSession);
        Event(respawn,3.1,Dm());
        respawn.Accept(Copy(targetDead),3.11);
        respawn.Ships[9].ScopeSpawn++;
        respawn.DamageNumbers.Prune(respawn,3.12);
        Check(respawn.DamageNumbers.Count==0,"target spawn transition retires old credited popup");
        respawnSession.Dispose();
        lethalSession.Dispose();
        var targetActor=g.Ships[9];
        targetActor.Hidden=true;Refuse(g,5,Dm(),"hidden target");targetActor.Hidden=false;
        targetActor.SnapshotFlags=null;Refuse(g,5.01,Dm(),"unknown typed alive");targetActor.SnapshotFlags=1;
        targetActor.SnapshotFlags=0;Refuse(g,5.02,Dm(),"dead target");targetActor.SnapshotFlags=1;
        int sp=targetActor.ScopeSpawn;targetActor.ScopeSpawn++;Refuse(g,5.03,Dm(),"stale remote spawn sample");targetActor.ScopeSpawn=sp;
        targetActor.ScopeMid--;Refuse(g,5.04,Dm(),"foreign actor match");targetActor.ScopeMid++;
        targetActor.Team=g.Ships[g.You].Team;Refuse(g,5.05,Dm(),"ally target");targetActor.Team=2;
        targetActor.HudShield=null;Refuse(g,5.06,Dm(),"unknown shield, never guessed weak");targetActor.HudShield=100;
        var owner=g.Ships[g.You];g.Ships[g.You]=new RemoteShip { Id=g.You };
        Refuse(g,5.07,Dm(),"same-ID foreign private own actor");g.Ships[g.You]=owner;
        var world=g.World;g.World=new World { Ready=true };
        Refuse(g,5.08,Dm(),"replaced private world ref");g.World=world;
        g.Playing=false;Refuse(g,5.09,Dm(),"not playing");g.Playing=true;
        g.World.Ready=false;Refuse(g,5.10,Dm(),"not world ready");g.World.Ready=true;
        Event(g,5.11,Dm());Check(g.DamageNumbers.Count==1,"normal receipt resumes only current scope");
        Event(g,5.12,new JArray("rem",9));Check(g.DamageNumbers.Count==0,"remote removal retires popup");
        Event(g,5.13,new JArray("dm",7,9,17,0));Check(g.DamageNumbers.Count==0,"removed actor cannot be resurrected by dm");
        // A newly accepted popup dies with own authoritative snapshot death.
        // The original browser clears own hit HUD on match teardown; no old life survives.
        Event(g,5.135,Dm());Check(g.DamageNumbers.Count==0,"removed target not re-created");
        g.Accept(new JObject { ["t"]="left" },5.14);
        Check(g.DamageNumbers.Count==0 && !g.Playing && !g.LocalAlive,"accepted leave removes damage presentation");
        var dying = SourceFixture(browser,out var deathSession);
        Event(dying,6,Dm());Check(dying.DamageNumbers.Count==1,"own death precondition");
        var deadRow = Copy(browser["aliveSnapshot"]);
        ((JArray)((JArray)deadRow["s"])[0])[13]=0;
        dying.Accept(deadRow,6.01);
        dying.DamageNumbers.Prune(dying,6.01);
        Check(!dying.LocalAlive && dying.DamageNumbers.Count==0,"own accepted death clears old damage number");
        Refuse(dying,6.02,Dm(),"dead own actor cannot receive credited UI");
        deathSession.Dispose();
        using var oldSession = new Session("http://127.0.0.1:1",2);
        var oldGame=new Game(oldSession);
        Check(!oldGame.DamageNumbers.Accept(oldGame,new JObject { ["t"]="e" },Dm(),0),
            "default1.2 cannot gain unported combat damage permission");
        session.Dispose();
        Console.WriteLine("PASS " + checks + " actual Core Game.Accept damage-number source/lifecycle/negative checks; fixture-only, no player/Node server/Unity");
    }
}
