using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class RetainedProbe
{
    static int checks;
    static void Need(bool value, string label) { checks++; if (!value) throw new Exception(label); }
    static void Put(Game game, JObject frame, double now, int? generation=null)
    {
        game.Session.Incoming.Enqueue(new InboundFrame(generation ?? game.Session.Generation,frame));
        game.Pump(now);
        Need(!game.Fatal,"actual Game rejects frame: " + game.ProtocolFault);
    }
    static void Hello(string output)
    {
        var rows=new JArray();
        for (int minor=2; minor<=12;minor++) foreach (bool trial in new[]{false,true}) {
            if (minor<12 && trial) continue;
            using var session=new Session("http://127.0.0.1:1",minor,trial);
            rows.Add(new JObject { ["minor"]=minor,["trial"]=trial,["hello"]=HelloBuilder.Build(session) });
        }
        File.WriteAllText(output,rows.ToString(Formatting.None));
    }
    static void Protocol(string file)
    {
        var cases=JObject.Parse(File.ReadAllText(file));
        int welcomed=0, ration=0;
        foreach (JObject row in (JArray)cases["welcomes"])
        {
            int minor=(int)row["minor"]; bool trial=(bool)row["trial"];
            using var session=new Session("http://127.0.0.1:1",minor,trial) { Connected=true, Generation=1 };
            var game=new Game(session); game.Pump(0);
            var welcome=(JObject)row["welcome"].DeepClone();
            // Exact production Read() ordering, using the retained methods themselves.
            Session.NormalizeCorrelationWelcome(welcome,session.OfferCorrelation);
            Session.NormalizeTrialWelcome(welcome,session.OfferTrial);
            Put(game,welcome,1);
            Need(game.Welcomed,"actual retained Game welcome admitted");
            Need(game.Station.Supported,"negotiated services retained");
            Need(game.TrialSupported==trial,"trial requires the actual offer + negotiated capability");
            Need(game.Station.CorrelationAdmitted==(minor==12),"correlation requires actual ordinary-client offer");
            Need(!Session.UnsupportedClientRefusal(new JObject { ["t"]="refused",["kind"]="update" }),"update is not protocol refusal");
            Need(Session.UnsupportedClientRefusal(new JObject { ["t"]="refused",["kind"]="protocol" }),"protocol refusal typed");
            welcomed++;
            double time=1;
            var active=(JObject)cases["bio"]["active"].DeepClone();
            foreach (JObject wire in (JArray)cases["bio"]["inactive"])
            {
                Put(game,(JObject)active.DeepClone(),++time);
                Need(RetainedMenuLookup.Flight(game)=="Cryomoss Bastion Broth" && RetainedMenuLookup.Deck(game)=="Cryomoss Bastion Broth","actual retained ration lookup active minor="+minor+" trial="+trial);
                Put(game,(JObject)wire.DeepClone(),++time);
                Need(game.BioState["buff"]==null && RetainedMenuLookup.Flight(game)==null && RetainedMenuLookup.Deck(game)==null,"current native omission clears both retained ration lookups");
                Need(game.BioStateReceivedAt==time && JToken.DeepEquals(game.BioState,wire),"full retained Game replaces snapshot exactly");
                var accepted=game.BioState;
                Put(game,(JObject)active.DeepClone(),++time,0);
                Need(Object.ReferenceEquals(game.BioState,accepted),"stale-generation bio cannot replace current snapshot");
                var caller=(JObject)wire.DeepClone(); Put(game,caller,++time); caller["injected"]=true;
                Need(game.BioState["injected"]==null,"retained Game detaches caller payload");
                // Reproduce the historical null-indexing failure, not a weakened lookup.
                Put(game,new JObject { ["t"]="bio_state",["buff"]=JValue.CreateNull() },++time);
                bool failed=false; try { RetainedMenuLookup.Flight(game); } catch (InvalidOperationException) { failed=true; }
                Need(failed,"legacy JSON-null negative control must still fail");
                Put(game,(JObject)wire.DeepClone(),++time);
                Need(RetainedMenuLookup.Flight(game)==null,"native omission recovers historical lookup");
                session.Connected=false; accepted=game.BioState;
                Put(game,(JObject)active.DeepClone(),++time);
                Need(Object.ReferenceEquals(game.BioState,accepted),"disconnected bio cannot replace snapshot");
                session.Connected=true;
                Put(game,(JObject)welcome.DeepClone(),++time);
                Need(game.Welcomed,"fresh accepted welcome restores receiver after disconnect");
                ration++;
            }
            if (minor==12)
            {
                var station=game.Station;
                var request=new JObject { ["t"]="buy",["item"]="synthetic" };
                Need(!station.TryRequest(request,false,true,++time,out _),"correlated service still requires docking");
                Need(station.TryRequest(request,true,true,++time,out var wire),"correlated service admitted once");
                string cid=(string)wire["cid"];
                Need(!string.IsNullOrEmpty(cid) && request["cid"]==null,"retained client supplies detached command ID");
                Put(game,new JObject { ["t"]="cdone",["cid"]="not-the-pending-command" },++time);
                Need(station.PendingRequest,"wrong completion does not resolve retained request");
                Put(game,new JObject { ["t"]="cdone",["cid"]=cid },++time);
                Need(!station.PendingRequest && !station.CommandError,"matching server completion resolves retained request");
                Need(station.TryRequest(request,true,true,++time,out wire),"next service needs explicit new request");
                Put(game,new JObject { ["t"]="cdone",["cid"]=wire["cid"],["err"]=true },++time);
                Need(!station.PendingRequest && station.CommandError,"failed correlated command reports error without invented inventory");
            }
            // Capability stripping must not silently admit a downgraded 1.13 client.
            if (trial) {
                using var bad=new Session("http://127.0.0.1:1",12,true) { Connected=true,Generation=1 };
                var reject=new Game(bad); reject.Pump(0);
                var malformed=(JObject)row["welcome"].DeepClone();
                foreach (var feature in ((JArray)malformed["protocol"]["features"]).ToArray()) if ((string)feature=="ship-trial") feature.Remove();
                Session.NormalizeCorrelationWelcome(malformed,true); Session.NormalizeTrialWelcome(malformed,true);
                bad.Incoming.Enqueue(new InboundFrame(1,malformed)); reject.Pump(1);
                Need(reject.Fatal && !reject.Welcomed,"missing trial capability fails closed");
            }
        }
        Console.WriteLine($"PASS retained/current actual Core protocol and ration: {welcomed} welcomes / {ration} active-to-inactive transitions / {checks} assertions");
    }
    static void FittedLabels(string root, bool current)
    {
        var catalog=JObject.Parse(File.ReadAllText(Path.Combine(root,"native/Unity/Assets/Resources/service-catalog.json")));
        using var session=new Session("http://127.0.0.1:1",2);
        var game=new Game(session);
        game.Accept(new JObject { ["t"]="welcome",["pid"]="synthetic-retained-fit",
            ["protocol"]=new JObject { ["name"]="qub3-native",["major"]=1,["minor"]=2,
                ["features"]=new JArray("hub-docking","hub-services","account-cookie") },
            ["prof"]=new JObject { ["callsign"]="Synthetic Fit",["cargo"]=new JObject(),["vault"]=new JObject(),
                ["credits"]=0,["tradeSeq"]=0,["fit"]=new JObject(),["lo"]=new JObject { ["hull"]="fighter" } } },0);
        JObject Profile(string slot,string id) => new JObject { ["cargo"]=new JObject(),["vault"]=new JObject(),
            ["credits"]=0,["tradeSeq"]=0,["lo"]=new JObject { ["hull"]="fighter" },["fit"]=new JObject { [slot]=id } };
        int labels=0, wrongSlots=0;
        double speed=game.Predictor.State.Speed,turn=game.Predictor.State.Turn;
        foreach(string family in new[]{"sflak","pmort","aemit","rgat","mbeam"}) for(int tier=1;tier<=5;tier++)
        {
            string id=family+tier;
            var source=(JObject)catalog["CRAFT"][id];
            Need((string)source["slot"]=="gun","source-derived integrated gun slot");
            game.Accept(new JObject { ["t"]="prof",["prof"]=Profile("gun1",id) },tier);
            var label=game.Fitted.Get("gun1");
            Need(label.Id==id && label.VerifiedCatalog==current && label.Name==(current?(string)source["name"]:id),
                "current labels verify; released client keeps unknown ID without inventing a label: "+id);
            labels++;
            game.Accept(new JObject { ["t"]="prof",["prof"]=Profile("tool",id) },tier+.1);
            var wrong=game.Fitted.Get("tool");
            Need(wrong.Id==id && wrong.Name==id && !wrong.VerifiedCatalog,"all new gun labels reject wrong slot: "+id);
            Need(game.Predictor.State.Speed==speed && game.Predictor.State.Turn==turn,"label receipt never grants physics effects");
            wrongSlots++;
        }
        Need(labels==25 && wrongSlots==25,"all 25 reviewed additions and wrong-slot controls are required");
        Console.WriteLine($"PASS {(current?"current":"retained")} fitted-label compatibility: {labels} label outcomes / {wrongSlots} wrong-slot controls; unchanged released catalog for retained");
    }
    static int Main(string[] args)
    {
        try {
            if (args[0]=="hello") { Hello(args[1]); return 0; }
            if (args[0]=="presentation") {
                Console.WriteLine(new JObject { ["gravlabSafe"]=SectorNotices.IsSafe("gravlab"),["gravlabTag"]=SectorNotices.HudTag("gravlab") }.ToString(Formatting.None));
                return 0;
            }
            string root=args[1];
            Protocol(args[2]);
            FittedLabels(root,args[3]=="current");
            foreach (string kind in new[]{"movement","docking","reverse-limit"})
                CurrentParityChecks.Run(Path.Combine(root,"native/fixtures/"+kind+"-v325.json"));
            int code=SectorMovementChecks.Main(new[]{root,"--current"}); if(code!=0)return code;
            code=SectorCollisionChecks.Main(new[]{root,"--current"}); if(code!=0)return code;
            typeof(Checks).GetMethod("Main",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{new[]{Path.Combine(root,"native/fixtures/skill-flight-v325.json")}});
            StationChecks.Run();
            StationChecks.Recorded(Path.Combine(root,"native/fixtures/recorded-station-v325.json"));
            AdversarialChecks.Run();
            return 0;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
