using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class TutorialPlayChecks
{
    static int count;
    static void Yes(bool v,string why) { count++; if(!v) throw new Exception(why); }
    static void No(bool v,string why)=>Yes(!v,why);
    static void Eq(object a,object b,string why)=>Yes(Equals(a,b),why+": "+a+" expected "+b);
    static JObject Copy(JObject m)=>(JObject)m.DeepClone();
    static void Throws(Action a,string why) { count++;try { a(); }catch(InvalidOperationException){return;}throw new Exception(why); }
    static JObject Trace(JArray tr,string kind)=>(JObject)tr.Select(x=>x["message"]).First(x=>(string)x["t"]==kind);
    static JObject Welcome(JObject source,int minor)
    {
        var m=Copy(source);
        var p=(JObject)m["protocol"];
        p["name"]="qub3-native";p["major"]=1;p["minor"]=minor;
        p["catalogHash"]="5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa";
        m["chatDisabled"]=false;
        p["features"]=new JArray("hub-flight","account-cookie","world-chunks","ack-replay","hub-docking",
            "hub-services","sector-travel","combat-fire","skill-requests","fishing-intent","mining-intent",
            "sector-social","competitive-match","salvage-intent","race-intent","tutorial-intent");
        return m;
    }
    static JObject Match(JObject source)
    {
        var m=Copy(source);m["mode"]="tut";m["tutorial"]=true;m.Remove("sector");
        m["cd"]=3; m["practice"]=true;
        m["nativeFlight"]["free"]=0;
        var ship=(JObject)((JArray)m["ships"]).First(x=>(int)x["id"]==(int)m["you"]);
        ship["p"]=new JArray(0,200,300);ship["v"]=new JArray(0,0,0);ship["q"]=new JArray(0,0,0,1);
        ship["thr"]=0;
        var drones=new JArray();
        for(int i=0;i<3;i++) { var d=Copy(ship);d["id"]=20+i;d["name"]="Training drone "+(i+1);
            d["human"]=false;d["team"]=1;d["p"]=new JArray((i-1)*45,200,-120);d["sp"]=1;drones.Add(d); }
        drones.Insert(0,ship);m["ships"]=drones;
        return m;
    }
    static JObject Begin(int mid)=>new JObject { ["t"]="nw",["mid"]=mid,["begin"]=true,["mode"]="tut",
        ["tutorial"]=true,["bodyCount"]=0,["voxelIntegers"]=0,["clouds"]=new JArray(),
        ["gates"]=new JArray(),["bound"]=1000,["voxelSize"]=1.5,["torus"]=new JObject { ["R"]=81,["r"]=13 } };
    static void Main(string[] args)
    {
        var tr=(JArray)JObject.Parse(File.ReadAllText(args[0]))["trace"];
        var baseProfile=(JObject)((JArray)JObject.Parse(File.ReadAllText(args[1]))["cases"])[0]["profile"];
        var welcome=Welcome(Trace(tr,"welcome"),12);
        welcome["prof"]=baseProfile.DeepClone();
        welcome["prof"]["credits"]=0;welcome["prof"]["tradeSeq"]=0;
        welcome["prof"]["picked"]=true;welcome["prof"]["named"]=true;
        Yes(Session.TutorialWelcome(welcome),"exact 12 welcome");
        foreach(int minor in new[]{7,8,9,10,11,13}) {
            var wrong=Copy(welcome);wrong["protocol"]["minor"]=minor;
            No(Session.TutorialWelcome(wrong),"no implicit reserved version "+minor);
        }
        foreach(string feature in new[]{"hub-flight","account-cookie","world-chunks","ack-replay","hub-services","mining-intent","sector-social","competitive-match","salvage-intent","race-intent","tutorial-intent","fishing-intent"}) {
            var wrong=Copy(welcome);var features=(JArray)wrong["protocol"]["features"]; features.Remove(features.First(x=>(string)x==feature));
            No(Session.TutorialWelcome(wrong),"missing required feature "+feature);
        }
        var noChat=Copy(welcome); noChat.Remove("chatDisabled");
        No(Session.TutorialWelcome(noChat),"missing typed social host flag");
        var malformed=Copy(welcome);malformed["protocol"]["minor"]="12";
        No(Session.TutorialWelcome(malformed),"malformed version not accepted");
        using var session=new Session("http://127.0.0.1:1",12);
        session.Generation=-1;
        var game=new Game(session,(string)welcome["protocol"]["catalogHash"]);
        game.Accept(welcome,0);
        Yes(game.TutorialSupported && game.RaceSupported && game.SalvageSupported && game.CompetitiveSupported
            && game.Social.Supported && game.MiningSupported && game.SkillRequestsSupported,"exact negotiated 7–12 capabilities");
        No(game.StartTutorial(),"no flight before accepted match");
        var m=Match(Trace(tr,"match"));int mid=(int)m["mid"];
        // Original server tutorial expiry sends only left+full profile; no UI finish/skip.
        // Read Session's real outbound queue, never simulate an auto-Hub in test code.
        void CheckLeft(JObject starting, int minor, bool connected, bool stale, bool expected, string label, bool skip=false)
        {
            using var wire=new Session("http://127.0.0.1:1",minor);wire.Generation=-1;
            var g=new Game(wire,(string)welcome["protocol"]["catalogHash"]);
            var w=Welcome(Trace(tr,"welcome"),minor); w["prof"]=welcome["prof"].DeepClone();
            g.Accept(w,0);g.Accept(Copy(starting),0);
            var queue=(System.Collections.Concurrent.ConcurrentQueue<string>)typeof(Session)
                .GetField("outgoing",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(wire);
            while(queue.TryDequeue(out _)) { }
            wire.Connected=connected;if(stale) wire.Generation=100;
            if(skip) Yes(g.SkipTutorial(),"accepted explicit skip starts leave");
            g.Accept(new JObject { ["t"]="left",["prof"]=w["prof"].DeepClone() },.1);
            var hub=queue.ToArray().Select(JObject.Parse).Count(x=>(string)x["t"]=="sector" && (string)x["s"]=="hub");
            Eq(hub,expected?1:0,label);
            if(expected) { g.Accept(new JObject { ["t"]="left",["prof"]=w["prof"].DeepClone() },.2);
                Eq(queue.ToArray().Select(JObject.Parse).Count(x=>(string)x["t"]=="sector"),1,
                    "duplicate left must not request a second Hub"); }
        }
        CheckLeft(m,12,true,false,true,"ordinary source tutorial timeout returns to Hub");
        CheckLeft(m,12,true,false,true,"explicit skip sends Hub exactly once",true);
        var hubFrame=Copy(Trace(tr,"match"));
        hubFrame["nativeFlight"]=m["nativeFlight"].DeepClone(); hubFrame["sector"]="hub";
        CheckLeft(hubFrame,12,true,false,false,"Hub left cannot auto-join Hub");
        var arena=Copy(m);arena["mode"]="tdm";arena["sector"]="tdm";arena.Remove("tutorial");
        arena["time"]=600;arena["goal"]=100; // Arena source bounded numeric contract, not Hub's unbounded goal.
        CheckLeft(arena,12,true,false,false,"Arena left cannot auto-join Hub");
        CheckLeft(m,12,false,false,false,"disconnected tutorial left cannot send");
        CheckLeft(m,12,true,true,false,"stale session generation cannot send");
        CheckLeft(hubFrame,7,true,false,false,"tutorial-disabled native7 cannot auto-join Hub");
        // Original server always emits practice:true for the tutorial. Malformed
        // string/false/missing variants cannot admit the mode or start local steps.
        foreach(var phase in new[]{"string","false","missing"}) {
            using var phaseWire=new Session("http://127.0.0.1:1",12); phaseWire.Generation=-1;
            var phaseGame=new Game(phaseWire,(string)welcome["protocol"]["catalogHash"]);
            phaseGame.Accept(Copy(welcome),0);
            var badPhase=Copy(m);
            if(phase=="string") badPhase["practice"]="true";
            else if(phase=="false") badPhase["practice"]=false;
            else badPhase.Remove("practice");
            phaseGame.Accept(badPhase,0);
            Yes(phaseGame.Fatal,"malformed tutorial practice phase rejected: "+phase);
            No(phaseGame.Tutorial.Active,"malformed phase cannot begin steps: "+phase);
        }
        game.Accept(m,0);
        Eq(game.Sector,"tut","real tutorial mode not Hub");
        No(game.World.Ready,"loading gate");
        Eq(game.Tutorial.Step,0,"first lesson starts only with accepted match");
        Eq(game.Tutorial.Marker.Z,140d,"source ring 160m along nose");
        No(game.FinishTutorial(),"not all five steps");
        void Reject(JObject bad, string why) {
            var world=new World { StrictSector=true, AllowTutorial=true };
            world.BeginSectorEpoch(8,mid);
            Throws(()=>world.Read(bad),why);
        }
        Reject(new JObject { ["t"]="nw",["mid"]=mid+1,["begin"]=true,["mode"]="tut" },"wrong world mid");
        var bad=Begin(mid);bad["sector"]="hub";
        Reject(bad,"tutorial not Hub");
        bad=Begin(mid);bad["bodyCount"]=1;
        Reject(bad,"no invented tutorial bodies");
        game.Accept(Begin(mid),0);
        game.Accept(new JObject { ["t"]="nw",["mid"]=mid,["end"]=true },0);
        Yes(game.World.Ready && game.World.Bodies.Count==0,"source empty arena completed");
        Eq(game.World.Bound,1000d,"genuine arena bound");
        session.Connected=true;
        var ack=Copy(Trace(tr,"m"));ack["nativeFlight"]["free"]=0;
        ack["p"]=new JArray(0,200,300);ack["q"]=new JArray(0,0,0,1);
        ack["v"]=new JArray(0,0,0);
        game.Accept(ack,1);
        Yes(game.Playing,"accepted ACK");
        var snap=Copy(Trace(tr,"s"));snap["cd"]=0;
        var own=(JArray)((JArray)snap["s"]).First(x=>(int)x[0]==(int)m["you"]);
        own[1]=0;own[2]=200;own[3]=300;own[4]=0;own[5]=0;own[6]=0;own[7]=1;own[8]=0;own[9]=0;own[10]=0;
        snap["s"]=new JArray { own };
        game.Accept(snap,1.1);
        ack["p"]=new JArray(0,200,140);game.Accept(ack,1.2);
        Eq(game.Tutorial.Step,1,"ring from accepted own position");
        game.Tutorial.ObserveBrake(true);ack["v"]=new JArray(0,0,1);game.Accept(ack,1.3);
        Eq(game.Tutorial.Step,2,"brake with accepted speed below two");
        foreach(var wrongMid in new JToken[]{new JValue(mid+1),new JValue(""+mid),new JValue((long)int.MaxValue+1)}) {
            game.Accept(new JObject { ["t"]="e",["mid"]=wrongMid,
                ["e"]=new JArray { new JArray("k", (int)m["you"], 20,0,200,-120,0,0,0,0) } },1.36);
            Eq(game.Tutorial.Step,2,"contradictory/malformed optional MID cannot advance local kill readout");
        }
        game.Accept(new JObject { ["t"]="e",["e"]=new JArray { new JArray("k", (int)m["you"], 20,0,200,-120,0,0,0,0) } },1.4);
        Eq(game.Tutorial.Step,3,"actual own kill event");
        var skill=(JArray)ack["sk"];skill[2]=12;
        game.Accept(ack,1.5);
        Eq(game.Tutorial.Step,4,"accepted hull-skill cooldown increase");
        Yes(game.FinishTutorial(),"completion request from real lesson scope");
        No(game.FinishTutorial(),"no duplicate completion");
        // Completion must remain a server fact, not a local reward/profile change.
        No(game.Tutorial.AcceptedDone,"await accepted server response");
        game.Accept(new JObject { ["t"]="tutdone",["ok"]=false,["msg"]="Finish the tutorial first." },1.6);
        No(game.Tutorial.AcceptedDone,"server refusal cannot claim done");
        Eq(game.Tutorial.Step,4,"server refusal keeps local prompt");
        Yes(game.FinishTutorial(),"retry after server refusal");
        var unproven=Copy(welcome);
        unproven["prof"]["tutDone"]=false;
        game.Accept(new JObject { ["t"]="tutdone",["ok"]=true,["prof"]=unproven["prof"].DeepClone() },1.65);
        No(game.Tutorial.AcceptedDone,"ok without server profile completion cannot claim done");
        Eq(game.Station.GuideProfile["tutDone"],welcome["prof"]["tutDone"],"unproven result cannot replace guide fact");
        Yes(game.FinishTutorial(),"retry after unproven completion profile");
        foreach(var offer in new[]{"string","missing","true"}) {
            var badOffer=Copy(welcome);badOffer["prof"]["tutDone"]=true;
            if(offer=="string") badOffer["prof"]["tutOffer"]="invalid";
            else if(offer=="true") badOffer["prof"]["tutOffer"]=true;
            else ((JObject)badOffer["prof"]).Remove("tutOffer");
            game.Accept(new JObject { ["t"]="tutdone",["ok"]=true,["prof"]=badOffer["prof"].DeepClone() },1.68);
            No(game.Tutorial.AcceptedDone,"malformed tutorial offer cannot claim completion: "+offer);
            Eq((bool)game.Station.GuideProfile["tutDone"],false,"malformed full profile not installed");
            Yes(game.FinishTutorial(),"retry after malformed offer: "+offer);
        }
        var done=Copy(welcome);var prof=(JObject)done["prof"];
        prof["tutDone"]=true;prof["tutOffer"]=false;
        game.Accept(new JObject { ["t"]="tutdone",["ok"]=true,["prof"]=prof },1.7);
        Yes(game.Tutorial.AcceptedDone,"only accepted Node response marks complete");
        Eq((bool)game.Station.GuideProfile["tutDone"],true,"server profile owns done");
        game.Accept(new JObject { ["t"]="left",["prof"]=prof },1.8);
        No(game.Tutorial.Active,"left clears progress");
        No(game.Playing,"left clears flight");
        using var legacy=new Session("http://127.0.0.1:1",7);
        legacy.Generation=-1;
        var old=new Game(legacy);
        var oldWelcome=Welcome(Trace(tr,"welcome"),7);oldWelcome["prof"]=welcome["prof"].DeepClone();
        old.Accept(oldWelcome,0);No(old.TutorialSupported,"installed7 never infers tutorial");
        var wrongMatch=Match(Trace(tr,"match"));old.Accept(wrongMatch,0);
        Yes(old.Fatal,"installed7 refuses tut match even if forged");
        Console.WriteLine("TUTORIAL PLAY: "+count+" installed all-Core assertions PASS");
    }
}
