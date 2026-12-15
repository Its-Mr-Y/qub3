using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

static class Check
{
    static int checks;
    static void Yes(bool ok, string what) { checks++; if (!ok) throw new Exception("Project Journey: " + what); }
    static JObject Pilot(string selected=null, bool done=false, string claim=null, bool complete=false,
        bool? rewards=null, params string[] owned)
    {
        var project = new JObject {
            ["selected"] = selected == null ? JValue.CreateNull() : new JValue(selected),
            ["count"] = new JObject { ["fish"] = 99, ["crafted"] = 1, ["fitted"] = 0,
                ["hacks"] = 3, ["salvage"] = 2, ["arena"] = 1 },
            ["complete"] = complete ? new JArray("collector") : new JArray(),
            ["done"] = done, ["claim"] = claim == null ? JValue.CreateNull() : new JValue(claim)
        };
        var p = new JObject { ["project"] = project, ["owned"] = new JObject { ["hull"] = new JArray(owned) } };
        if (rewards.HasValue) p["projectRewards"] = rewards.Value;
        return p;
    }
    static ProjectLicensePresentation Snapshot(JObject catalog,JObject pilot) =>
        NativeProjectLicenses.Snapshot(catalog,pilot);
    static void Main(string[] args)
    {
        var catalog=JObject.Parse(File.ReadAllText(args[0]));
        var original=JObject.Parse(File.ReadAllText(args[1]));
        foreach (var entry in (JArray)original["cases"])
        {
            var id=(string)entry["id"];
            var p=id=="empty" ? Pilot()
                : id=="selected" ? Pilot("collector")
                : id=="complete" ? Pilot("collector",complete:true,owned:new[]{"interceptor"})
                : id=="unavailable" ? Pilot("collector",complete:true,rewards:false)
                : id=="claimed" ? Pilot("collector",done:true,claim:"frigate",complete:true,owned:new[]{"frigate"})
                : Pilot("collector",done:true,complete:true,owned:new[]{"interceptor","frigate"});
            if (id=="empty") ((JObject)p["project"]["count"]).RemoveAll();
            if (id=="complete" || id=="unavailable") ((JObject)p["project"]["count"])["fitted"]=1;
            var view=Snapshot(catalog,p);
            Yes(view.Available,"source " + id + " admitted");
            Yes(view.RewardsUnavailable == (bool)entry["unavailable"],"flag false-only " + id);
            var sourceCards=(JArray)entry["cardButtons"];
            Yes(view.Cards.Count==(id=="claimed"||id=="both"?3:sourceCards.Count),"catalog 3 cards " + id);
            for(int i=0;i<sourceCards.Count;i++) {
                var expected=sourceCards[i];var actual=view.Cards[i];
                Yes(actual.Key==(string)expected["key"] && actual.Selected==(bool)expected["selected"]
                    && actual.Caption==(string)expected["caption"],"exact card state " + id + ":" + i);
            }
            var sourceLicenses=(JArray)entry["licenses"];
            Yes(view.Choices.Count==sourceLicenses.Count,"original choice count " + id);
            for(int i=0;i<sourceLicenses.Count;i++) {
                var expected=sourceLicenses[i];var actual=view.Choices[i];
                Yes(actual.Hull==(string)expected["hull"] && actual.Name==(string)expected["name"]
                    && actual.Enabled==(bool)expected["enabled"],"original choice " + id + ":"+i);
            }
            if(id=="selected") Yes(view.Cards[0].Counters[2].Caption=="Fish brought home: 3/3"
                && (string)entry["counterFish"]=="3","source clamp and ordering");
            if(id=="empty") Yes(view.Cards[0].Counters[2].Caption=="Fish brought home: 0/3"
                && (string)entry["counterFish"]=="0","source missing count zero");
            if(view.Done) Yes(view.DoneMessage==(string)entry["doneMessage"],"original done message " + id);
        }
        var chosen=Snapshot(catalog,Pilot("collector",complete:true,rewards:true));
        Yes(chosen.TryProjectIntent("collector",out var unpin) && unpin.ToString(Newtonsoft.Json.Formatting.None)=="{\"t\":\"project\",\"key\":null}","selected unpin null intent");
        Yes(chosen.TryProjectIntent("salvager",out var pin) && (string)pin["key"]=="salvager","other project pin");
        Yes(chosen.TryLicenseIntent("frigate",out var license) && (string)license["t"]=="license","claim intent");
        Yes((string)chosen.Cards[0].Key=="collector" && chosen.Cards[0].Selected,"intent cannot locally change selected");
        Yes(!chosen.TryProjectIntent("forged",out _) && !chosen.TryLicenseIntent("recon",out _),"catalog-only intents");
        var frozen=new List<JObject>();
        NativeProjectLicenses.Draw(chosen,(_,__)=>{}, (id,caption,allowed)=>{ Yes(allowed || id.StartsWith("license"),"disabled button only license");return true; }, r=>frozen.Add(r));
        Yes(frozen.Count==5,"3 projects + 2 eligible licenses through callback, no direct send");
        Yes(frozen[0].ToString(Newtonsoft.Json.Formatting.None)==unpin.ToString(Newtonsoft.Json.Formatting.None),"callback unpin null");
        var noRewards=Snapshot(catalog,Pilot("collector",complete:true,rewards:false));
        var calls=0; var text=new List<string>();
        NativeProjectLicenses.Draw(noRewards,(label,_)=>text.Add(label),(_,__,___)=>true,_=>calls++);
        Yes(calls==3 && text.Contains("Rewards temporarily unavailable. Your progress is saved."),"disabled buttons cannot send even if UI returns true");
        var noProfile=Snapshot(catalog,new JObject());
        Yes(!noProfile.Available && !noProfile.TryProjectIntent("collector",out _),"missing profile cannot issue intents");
        var wrong=Pilot("bogus",complete:true); Yes(!Snapshot(catalog,wrong).Available,"unknown selected id rejects");
        wrong=Pilot("collector",complete:true);wrong["project"]["count"]["fish"]="100";
        Yes(!Snapshot(catalog,wrong).Available,"malformed count rejects rather than fake progress");
        wrong=Pilot("collector",complete:true); ((JObject)wrong["owned"]).Remove("hull");
        Yes(!Snapshot(catalog,wrong).Available,"unknown ownership cannot fabricate unowned reward");
        var old=Snapshot(catalog,Pilot("collector"));var updated=Snapshot(catalog,Pilot("salvager"));
        Yes(old.Cards[0].Selected && !updated.Cards[0].Selected && updated.Cards[1].Selected,"new server snapshot updates; previous snapshot immutable");
        Yes(Snapshot(catalog,Pilot("collector",done:true,claim:"frigate")).DoneMessage=="License earned: Command Frigate. Select it in the Hangar.","server reward name from catalog");
        Console.WriteLine("PASS "+checks+" scoped source-card, profile-revision, reward-guard and adapter checks");
    }
}
