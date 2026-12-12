using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class TutorialGuideChecks
{
    static int checks;
    static void Eq(object actual, object expected, string label)
    {
        checks++;
        if (!Equals(actual, expected)) throw new Exception(label + ": actual=" + actual + " expected=" + expected);
    }
    static void Yes(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
    static JObject Clone(JObject obj) => (JObject)obj.DeepClone();
    static JObject Profile(JObject source)
    {
        var p=Clone(source); p["credits"]=0; p["tradeSeq"]=0;
        return p;
    }
    static void Compare(FirstOutingGuide.Card c, JObject expected, string name)
    {
        Yes(c != null, name + " expected card");
        Eq(c.Title, (string)expected["title"], name+" title");
        Eq(c.Text, (string)expected["text"], name+" text");
        Eq(c.Tab, (string)expected["tab"], name+" action tab");
        Eq(c.Destination, (string)expected["destination"], name+" destination");
        Eq(c.Done, (bool?)expected["done"] == true, name+" done");
    }
    static void Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("oracle JSON and synthetic recorded session JSON required");
        var oracle=JObject.Parse(File.ReadAllText(args[0]));
        var trace=(JArray)JObject.Parse(File.ReadAllText(args[1]))["trace"];
        foreach (JObject row in (JArray)oracle["cases"])
        {
            var profile=(JObject)row["profile"];
            Compare(FirstOutingGuide.From(profile,(string)row["sector"]),(JObject)row["expected"],(string)row["name"]);
        }
        var species=(JArray)oracle["species"];
        Eq(species.Count, 36, "source-executed species inventory");
        foreach (string fish in species.Select(x=>(string)x))
        {
            JObject p=Clone((JObject)oracle["cases"][0]["profile"]);
            p["flog"]=new JObject { [fish]=1 };
            Eq(FirstOutingGuide.From(p,"hub").Done,true,"source fish "+fish);
        }
        JObject baseP=Profile((JObject)oracle["cases"][0]["profile"]);
        Yes(FirstOutingGuide.From(null,"hub")==null,"absent profile unknown");
        foreach (string field in new[]{"cargo","vault","fit","flog","project"})
        {
            var p=Clone(baseP);p.Remove(field);
            Yes(FirstOutingGuide.From(p,"hub")==null,"missing "+field+" not empty");
        }
        foreach (var value in new JToken[] { new JValue(-1),new JValue(1.2),new JValue("2") })
        {
            var p=Clone(baseP);p["cargo"]["ferrite"]=value;
            Yes(FirstOutingGuide.From(p,"hub")==null,"invalid quantity rejected: "+value);
        }
        {
            var p=Clone(baseP);p["flog"]["haven_crumbpod"]=JToken.Parse("184467440737095516160");
            Yes(FirstOutingGuide.From(p,"hub")==null,"malformed oversized fish count stays unknown");
        }
        {
            var p=Clone(baseP);((JObject)p["fit"]).Remove("tool");
            Yes(FirstOutingGuide.From(p,"hub")==null,"missing fit is not empty tool");
        }
        Yes(FirstOutingGuide.TutorialDone(baseP)==false,"source profile not-done gate");
        Yes(FirstOutingGuide.TutorialOffer(baseP)==false,"source server-owned offer gate");
        Yes(FirstOutingGuide.Named(baseP)==true,"source named gate");
        Yes(FirstOutingGuide.TutorialDone(new JObject())==null,"unknown lesson status");
        var card=FirstOutingGuide.From(baseP,"hub");
        Yes(FirstOutingGuide.Visible(card,baseP,"hub",true,false,false,false),"ordinary Hub guide");
        foreach (var condition in new[]{(false,false,false,false),(true,true,false,false),(true,false,true,false),(true,false,false,true)})
            Yes(!FirstOutingGuide.Visible(card,baseP,"hub",condition.Item1,condition.Item2,condition.Item3,condition.Item4),"overlay/fish/race/cockpit gate");
        Yes(!FirstOutingGuide.Visible(card,baseP,"drift",true,false,false,false),"Drift hides unpinned");
        Yes(!FirstOutingGuide.Visible(card,baseP,"rim",true,false,false,false),"Rim hides unpinned");
        var pin=Clone(baseP);pin["project"]["selected"]="arena";pin["project"]["count"]["arena"]=0;
        Yes(FirstOutingGuide.Visible(FirstOutingGuide.From(pin,"drift"),pin,"drift",true,false,false,false),"Drift with project");
        Yes(FirstOutingGuide.Visible(FirstOutingGuide.From(pin,"rim"),pin,"rim",true,false,false,false),"Rim with project");
        using var session=new Session("http://127.0.0.1:1",2);
        session.Generation=-1; // Direct recorded ingestion, before Pump advances a real socket generation.
        var game=new Game(session,"5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa");
        var welcome=Clone((JObject)trace.Select(x=>x["message"]).First(x=>(string)x["t"]=="welcome"));
        welcome["prof"]=Profile((JObject)oracle["cases"][0]["profile"]);
        welcome["protocol"]=new JObject { ["name"]="qub3-native",["major"]=1,["minor"]=2,
            ["catalogHash"]="5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa",
            ["features"]=new JArray("hub-flight","hub-services","hub-docking") };
        Yes(FirstOutingGuide.Current(game)==null,"unknown before welcome");
        game.Accept(welcome,0);
        Yes(game.Station.Supported,"profile admitted via actual Station parser");
        Yes(FirstOutingGuide.Current(game)==null,"welcome alone cannot show flight card");
        var match=Clone((JObject)trace.Select(x=>x["message"]).First(x=>(string)x["t"]=="match"));
        game.Accept(match,0);
        Yes(FirstOutingGuide.Current(game)==null,"loading match cannot show guide");
        foreach (JObject nw in trace.Select(x=>x["message"]).OfType<JObject>().Where(x=>(string)x["t"]=="nw"))
            game.Accept(Clone(nw),.5);
        Yes(game.World.Ready,"recorded world assembled");
        Yes(FirstOutingGuide.Current(game)==null,"without ACK guide stays hidden");
        var ack=Clone((JObject)trace.Select(x=>x["message"]).First(x=>(string)x["t"]=="m"));
        session.Connected=true;
        game.Accept(ack,1);
        Yes(game.Playing,"original ACK admitted");
        Compare(FirstOutingGuide.Current(game),(JObject)oracle["cases"][0]["expected"],"integrated accepted Game");
        game.Accept(new JObject { ["t"]="prof", ["prof"]=Profile((JObject)oracle["cases"][9]["profile"]) },1.2);
        Compare(FirstOutingGuide.Current(game),(JObject)oracle["cases"][9]["expected"],"integrated profile replacement");
        // A malformed profile cannot turn missing information into false zero progress.
        var malformed=Profile((JObject)oracle["cases"][0]["profile"]);malformed.Remove("flog");
        game.Accept(new JObject { ["t"]="prof",["prof"]=malformed },1.3);
        Yes(FirstOutingGuide.Current(game)==null,"profile missing flog not known empty");
        game.Accept(new JObject { ["t"]="prof",["prof"]=Profile(baseP) },1.4);
        // Partial cg updates only explicitly supplied fields, retaining other accepted guide facts.
        game.Accept(new JObject { ["t"]="cg",["cargo"]=new JObject { ["ferrite"]=10 },
            ["vault"]=new JObject(),["credits"]=0,["tradeSeq"]=0 },1.41);
        Eq(FirstOutingGuide.Current(game).Title,"Bring your ore home","accepted cg guide refresh");
        game.Accept(new JObject { ["t"]="prof",["prof"]=Profile(baseP) },1.42);
        var dead=Clone((JObject)trace.Select(x=>x["message"]).First(x=>(string)x["t"]=="s"));
        var own=(JArray)((JArray)dead["s"]).First(x=>(int)x[0]==game.You);
        own[13]=0;
        game.Accept(dead,1.5);
        Yes(FirstOutingGuide.Current(game)==null,"dead own life hides guide");
        own[13]=1;
        game.Accept(dead,1.6);
        Yes(FirstOutingGuide.Current(game)!=null,"same-life accepted recovery");
        game.World.Ready=false;
        Yes(FirstOutingGuide.Current(game)==null,"new world downloading hides old card");
        game.World.Ready=true;
        game.Ships[game.You].ScopeSpawn++;
        Yes(FirstOutingGuide.Current(game)==null,"stale own spawn rejected");
        game.Ships[game.You].ScopeSpawn--;
        Yes(FirstOutingGuide.Current(game)!=null,"known own spawn restored");
        session.Connected=false;
        Yes(FirstOutingGuide.Current(game)==null,"disconnected state hides guide");
        session.Connected=true;
        var routes=new[]{new FirstOutingRoute(),new FirstOutingRoute()};
        foreach (JObject row in (JArray)oracle["routeCases"])
        {
            int side=(int)row["side"];
            var p=FlightState.Vector(row["pos"]);
            var r=routes[side<0?0:1].Advance(game.World,1,game.World.Mid,1,1,"hub",true,true,"haven",p);
            Yes(r!=null,(string)row["name"]+" route");
            var expected=(JObject)row["expected"];
            Eq(r.Step,(int)expected["step"],(string)row["name"]+" step");
            Eq(r.Distance,(int)expected["distance"],(string)row["name"]+" metres");
            Eq(r.Label,(string)expected["label"],(string)row["name"]+" label");
            Eq(r.Position.X,(double)expected["p"][0],"route X");
            Eq(r.Position.Y,(double)expected["p"][1],"route Y");
            Eq(r.Position.Z,(double)expected["p"][2],"route Z");
        }
        var route=routes[0];
        Yes(route.Advance(game.World,1,game.World.Mid,1,1,"hub",false,true,"haven",new V3(0,0,0))==null,"dead route hidden");
        Yes(route.Advance(game.World,1,game.World.Mid,1,1,"hub",true,false,"haven",new V3(0,0,0))==null,"overlay route hidden");
        Yes(route.Advance(game.World,1,game.World.Mid,1,1,"hub",true,true,null,new V3(0,0,0))==null,"no objective route hidden");
        Yes(route.Advance(game.World,1,game.World.Mid+1,1,1,"hub",true,true,"haven",new V3(0,0,0))==null,"stale world route hidden");
        var newLife=route.Advance(game.World,2,game.World.Mid,2,2,"hub",true,true,"haven",new V3(100,0,400));
        Eq(newLife.Label,"Clear the station right","new-life route reset");
        Console.WriteLine("TUTORIAL GUIDE: "+checks+" integrated all-Core and source-executed assertions PASS");
    }
}
