using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

static class Program
{
    static void Eq<T>(T actual, T expected, string name)
    { if (!object.Equals(actual, expected)) throw new Exception(name + ": expected " + expected + ", got " + actual); }
    static void Must(bool yes, string name) { if (!yes) throw new Exception(name); }
    static void Main(string[] args)
    {
        var fixture = JObject.Parse(File.ReadAllText(args[0]));
        var service = JObject.Parse(File.ReadAllText(args[1]));
        var catalog = (JArray)fixture["catalog"];
        Eq(catalog.Count, 12, "source item count");
        foreach (JObject scenario in (JArray)fixture["cases"])
        {
            string name = (string)scenario["name"];
            string equipped = (string)scenario["equipped"];
            var state = new LiveryShowroomState();
            var profile = new JObject { ["skillLiveries"] = scenario["skill"].DeepClone() };
            var tester = new JArray();
            foreach (var ownedId in (JArray)scenario["tester"]) tester.Add(new JObject { ["id"] = ownedId.DeepClone() });
            var loadout = new JObject { ["hull"] = scenario["hull"].DeepClone(), ["paint"] = 0, ["trim"] = 6, ["skin"] = "" };
            bool online=(bool)scenario["online"], docked=(bool)scenario["docked"], pending=(bool)scenario["pending"];
            state.Refresh(catalog, profile, tester, equipped, loadout, online, docked, pending);
            if (scenario["chosen"].Type != JTokenType.Null) Must(state.Select((string)scenario["chosen"]), name + " selection");
            for(int i=0;i<(int)scenario["turn"];i++) state.Rotate();
            state.Refresh(catalog, profile, tester, equipped, loadout, online, docked, pending);
            var expected=(JObject)scenario["expected"];
            Eq(state.Options.Count, ((JArray)expected["options"]).Count, name + " option count");
            for(int i=0;i<state.Options.Count;i++)
            {
                Eq(state.Options[i].Caption,(string)expected["options"][i]["name"],name + " option "+i);
                Eq(state.Options[i].Id,(string)expected["options"][i]["value"],name + " id "+i);
            }
            Eq(state.SelectedId,(string)expected["selected"],name + " selected");
            Eq(state.SelectedId,(string)expected["preview"],name + " original preview id");
            Eq(state.Detail,(string)expected["detail"],name + " detail");
            Eq(state.HullCaption(service),(string)expected["hull"],name + " hull");
            Eq(state.PreviewLabel(service),(string)expected["previewLabel"],name + " alt");
            Eq(state.ApplyCaption,(string)expected["applyCaption"],name + " action");
            Eq(state.CanApply,(bool)expected["canApply"],name + " apply gate");
            Eq(state.Turn,(int)scenario["turn"],name + " turn");
            Must(JToken.DeepEquals(state.PreviewLoadout,loadout),name + " loadout copy");
            bool requested=state.TryApply(out string id);
            Eq(requested,state.CanApply,name+" request intent");
            if (requested) Eq(id,state.SelectedId,name+" request id");
            Eq(state.EquippedId,equipped,name+" no local equip");
            if (requested) { state.Refresh(catalog,profile,tester,equipped,loadout,online,docked,true); Eq(state.EquippedId,equipped,name+" pending cannot equip"); Must(!state.TryApply(out _),name+" pending prevents duplicate"); }
        }
        var fresh=new LiveryShowroomState();
        var lo=JObject.Parse("{\"hull\":\"fighter\",\"paint\":0}");
        fresh.Refresh(catalog,new JObject(),null,"",lo,true,true,false);
        Must(!fresh.Select("fabricated-id"),"unknown selection denied");
        fresh.Select("event-horizon");
        var owned = new JArray(new JObject { ["id"]="event-horizon" });
        fresh.Refresh(catalog,new JObject(),owned,"",lo,true,true,false);
        Must(fresh.CanApply,"account grant appears only on accepted refresh");
        var previewKey=fresh.PreviewKey;
        fresh.Refresh(catalog,new JObject(),null,"",lo,true,true,false);
        Must(!fresh.CanApply && fresh.SelectedId=="event-horizon" && fresh.ApplyCaption=="Locked",
            "revoked ownership cannot apply even while preview remains selected");
        var detached=fresh.PreviewLoadout;
        detached["hull"]="untrusted";
        Eq(fresh.HullId,"fighter","preview cannot mutate accepted hull");
        fresh.Rotate();
        Must(fresh.PreviewKey!=previewKey,"rotation invalidates the preview key");
        fresh.Refresh(new JArray(catalog[0]),new JObject(),null,"",lo,true,true,false);
        Eq(fresh.SelectedId,"","stale selection falls back to default");
        for(int i=0;i<8;i++) fresh.Rotate();
        Eq(fresh.Turn,1,"eight rotations wrap");
        fresh.Clear();
        Eq(fresh.PreviewLoadout,null,"teardown drops accepted source loadout");
        Must(!fresh.TryApply(out _),"teardown cannot request equip");
        Console.WriteLine("PASS 12 source catalog entries, 10 source-executed scenarios, stale selection, 8-angle wrap, accepted-equipped safety");
    }
}
