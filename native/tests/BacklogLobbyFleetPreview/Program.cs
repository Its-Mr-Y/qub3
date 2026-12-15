using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class ModelChecks
{
    static int count;
    static void Yes(bool ok,string why) { count++; if(!ok) throw new Exception(why); }
    static JObject Lo(string hull) => new JObject { ["hull"]=hull,["wep"]="laser",["wep2"]="laser",
        ["shd"]="adaptive",["skin"]="",["trail"]="",["paint"]=2,["trim"]=6,["gearPaint"]=-1,["eng"]=0 };
    static void Main(string[] args)
    {
        var catalog=JObject.Parse(File.ReadAllText(args[0]));
        var profile=new JObject { ["lo"]=Lo("fighter"),["mounts"]=new JObject { ["fighter"]=new JObject { ["hold"]="center",["winch"]="port" } } };
        var original=(JObject)profile.DeepClone();
        var social=new NativeSocial();social.Negotiate(true,new JValue(false),"own");
        bool Plan(JObject frame, out LobbyFleetPresentation result) {
            if (frame!=null) social.Accept(frame,0);
            return LobbyFleetPresentation.TryCreate(profile,"own","skill-mining",social.Code,social.Members,
                frame,true,catalog,out result);
        }
        Yes(Plan(null,out var solo) && solo.Ships.Count==1 && solo.Ships[0].Own
            && solo.Ships[0].X==0 && solo.Ships[0].Mount["winch"].ToString()=="port",
            "own ship center, accepted mount only");
        var hulls=new List<string>(new[]{"fighter","frigate","recon","breacher","aegis","prism","sapper","anchor","oracle","furnace"});
        JObject Frame(int n) {
            var members=new JArray();
            for(int i=0;i<n;i++) members.Add(new JObject { ["pid"]=i==0?"own":"peer"+i,
                ["name"]=i==0?"Owner":"Peer",["hull"]=hulls[i], ["lo"]=Lo(hulls[i]),
                ["livery"]=i==0?"skill-mining":null,["leader"]=i==0,["rating"]=1000,["busy"]="" });
            return new JObject { ["t"]="party",["code"]="ABCDE",["max"]=10,["lead"]=true,["members"]=members };
        }
        double Radius(string hull) => (double)catalog["HULLS"][hull]["r"]*(double)catalog["HULLS"][hull]["size"];
        var oracle=new JArray();
        for(int n=1;n<=10;n++) {
            var f=Frame(n);Yes(Plan(f,out var p) && p.Ships.Count==n,"party size "+n);
            var ids=new List<int>();for(int i=n-1;i>=1;i--) if(i%2==1) ids.Add(i);
            ids.Add(0);for(int i=2;i<n;i+=2) ids.Add(i);
            double max=0;foreach(var h in hulls.GetRange(0,n)) max=Math.Max(max,Radius(h));
            Yes(Math.Abs(p.Gap-(max*2.9+4))<1e-8 && Math.Abs(p.Span-((n-1)*p.Gap+max*3))<1e-8,
                "source gap/span "+n);
            for(int k=0;k<n;k++) {
                var item=p.Ships[k];
                Yes(item.Pid==(ids[k]==0?"own":"peer"+ids[k])
                    && Math.Abs(item.X-(k-(n-1)/2.0)*p.Gap)<1e-8
                    && item.Z==(ids[k]==0?0:-3)
                    && Math.Abs(item.InitialYaw-ids[k]*.9)<1e-8
                    && Math.Abs(item.TagY-(Radius(item.Hull)+2))<1e-8,
                    "alternating original crew pose "+n+" "+k);
            }
            var fit=p.Fit(1280,720,60); var narrow=p.Fit(760,720,60);
            var rowOracle=new JArray();
            foreach(var item in p.Ships) rowOracle.Add(new JObject { ["pid"]=item.Pid,["name"]=item.Name,
                ["hull"]=item.Hull,["livery"]=item.Livery,["x"]=item.X,["z"]=item.Z,
                ["yaw"]=item.InitialYaw,["tagY"]=item.TagY });
            var cameras=new JArray();
            foreach(int width in new[]{320,760,761,1280}) {
                var view=p.Fit(width,720,60);
                cameras.Add(new JObject { ["width"]=width,["distance"]=view.Distance,
                    ["y"]=view.PositionY,["z"]=view.PositionZ,["targetX"]=view.TargetX,
                    ["targetY"]=view.TargetY,["targetZ"]=view.TargetZ });
            }
            oracle.Add(new JObject { ["count"]=n,["span"]=p.Span,["gap"]=p.Gap,
                ["ships"]=rowOracle,["cameras"]=cameras });
            double d=Radius("fighter")*4.2+7,tv=Math.Tan(60*Math.PI/360);
            double wideFree=Math.Max(.35,(1280d-500)/1280)*.72;
            Yes(Math.Abs(fit.Distance-Math.Max(d,p.Span/(wideFree*2*tv*(1280d/720))))<1e-8
                && Math.Abs(narrow.Distance-Math.Max(d,p.Span/(.9*2*tv*(760d/720))))<1e-8
                && narrow.TargetX==0 && fit.TargetX<0 && narrow.TargetY<fit.PositionY,
                "wide/narrow source camera fit "+n);
        }
        // Every original 16-hull radius participates in the largest-member gap, not just the 10
        // simultaneously visible slots; party changes must retire the old arrangement.
        foreach (var pair in (JObject)catalog["HULLS"])
        {
            var own=(JObject)profile["lo"];own["hull"]=pair.Key;
            var frame=Frame(2);
            ((JObject)((JArray)frame["members"])[0])["lo"]=own.DeepClone();
            ((JObject)((JArray)frame["members"])[0])["hull"]=pair.Key;
            Yes(Plan(frame,out var two) && two.Ships.Count==2
                && Math.Abs(two.Gap-(Math.Max(Radius(pair.Key),Radius("frigate"))*2.9+4))<1e-8,
                "heterogeneous source radius for hull "+pair.Key);
        }
        profile["lo"]=original["lo"].DeepClone();
        var rejoin=Frame(3);Yes(Plan(rejoin,out var joined) && joined.Ships.Count==3,
            "admitted rejoin after own profile changes");
        ((JObject)((JObject)((JArray)rejoin["members"])[1])["lo"])["wep"]="rocket";
        Yes(Plan(rejoin,out var changed) && changed.Identity!=joined.Identity,
            "accepted peer weapon change rebuilds source row even when callsign is unchanged");
        ((JObject)((JArray)rejoin["members"])[1])["livery"]="skill-fishing";
        Yes(Plan(rejoin,out var repainted) && repainted.Identity!=changed.Identity,
            "accepted peer livery change rebuilds source row");
        ((JObject)((JArray)rejoin["members"])[1])["pid"]="peer-new";
        Yes(Plan(rejoin,out var replacement) && replacement.Identity!=repainted.Identity,
            "remove/rejoin with duplicate name is keyed by accepted pid");
        var garden=Frame(2);
        ((JObject)((JObject)((JArray)garden["members"])[1])["lo"])["skin"]="bee";
        Yes(Plan(garden,out var gardenPlan) && gardenPlan.Ships.Count==2,
            "accepted original garden skin is not incorrectly rejected");
        var ten=Frame(10);Yes(Plan(ten,out var before),"ten plan");
        ((JObject)((JArray)ten["members"])[1])["name"]="Changed";
        social.Accept(ten,0);Yes(LobbyFleetPresentation.TryCreate(profile,"own","skill-mining",social.Code,social.Members,ten,true,catalog,out var after)
            && before.Identity!=after.Identity && after.Ships.Count==10,"accepted renamed peer rebuilds despite duplicate names");
        ((JObject)((JArray)ten["members"])[1]).Remove("lo");social.Accept(ten,0);
        Yes(LobbyFleetPresentation.TryCreate(profile,"own","skill-mining",social.Code,social.Members,ten,true,catalog,out var missing)
            && missing.Ships.Count==9 && missing.Ships[0].Own==false,"missing peer lo skipped, no fighter invention");
        Yes(!LobbyFleetPresentation.TryCreate(profile,"own","skill-mining",social.Code,social.Members,Frame(10),false,catalog,out _),
            "raw unadmitted frame cannot grant crew");
        Yes(!LobbyFleetPresentation.TryCreate(profile,"own","skill-mining",social.Code,social.Members,Frame(9),true,catalog,out _),
            "stale member list not admitted");
        // Host may consume only a clone of the post-validated current party.
        var acceptedFrame=social.AcceptedPartyVisualFrame;
        Yes(acceptedFrame != null && social.PartyVisualRevision > 0
            && (string)acceptedFrame["code"] == social.Code, "sidecar carries accepted party code");
        long admittedRevision = social.PartyVisualRevision;
        ((JObject)((JArray)acceptedFrame["members"])[0])["pid"] = "forged";
        Yes((string)social.AcceptedPartyVisualFrame["members"][0]["pid"] == "own",
            "caller cannot mutate admitted visual sidecar");
        social.ChangeSector();
        Yes(social.PartyVisualRevision>admittedRevision && social.AcceptedPartyVisualFrame==null
            && social.Code=="ABCDE" && social.Members.Count==10,
            "sector change keeps server-owned membership but retires old world visuals");
        // New same-generation partyState must explicitly refresh visual facts.
        social.Accept(Frame(10),0);
        admittedRevision=social.PartyVisualRevision;
        Yes(social.AcceptedPartyVisualFrame!=null,"new party frame restores scoped visuals");
        var duplicate=Frame(3); ((JObject)((JArray)duplicate["members"])[2])["pid"]="peer1";
        try {social.Accept(duplicate,0);throw new Exception("NativeSocial unexpectedly accepted duplicate pid");}
        catch(FormatException) {Yes(true,"native party rejects duplicate PID even when name repeats");}
        Yes(social.PartyVisualRevision==admittedRevision
            && (string)social.AcceptedPartyVisualFrame["members"][0]["pid"]=="own",
            "malformed membership cannot install a sidecar or advance its revision");
        social.Accept(new JObject{["t"]="party",["code"]=JValue.CreateNull()},0);
        Yes(social.AcceptedPartyVisualFrame==null && social.PartyVisualRevision>admittedRevision,
            "party null immediately clears accepted visual facts");
        Yes(Plan(null,out var removed) && removed.Ships.Count==1 && removed.PartyCode==null,
            "party removal retires peers, own ship remains");
        var corrupt=Frame(2);((JObject)((JArray)corrupt["members"])[1])["lo"] = new JObject { ["hull"]="fighter" };
        social.Accept(corrupt,0);
        Yes(social.AcceptedPartyVisualFrame!=null && (string)corrupt["members"][1]["pid"]=="peer1",
            "optional malformed gear does not revoke otherwise valid membership");
        var tooLarge=Frame(2);
        ((JObject)((JObject)((JArray)tooLarge["members"])[1])["lo"])["paint"]=long.MaxValue;
        social.Accept(tooLarge,0);
        Yes(!LobbyFleetPresentation.TryCreate(profile,"own","skill-mining",social.Code,
            social.Members,social.AcceptedPartyVisualFrame,true,catalog,out _)
            && social.Members.Count==2, "overflow visual paint cannot throw or become membership authority");
        social.Accept(corrupt,0);
        Yes(!LobbyFleetPresentation.TryCreate(profile,"own","skill-mining",social.Code,social.Members,corrupt,true,catalog,out _),
            "partial peer gear refused rather than defaulted");
        social.Reset();
        Yes(social.AcceptedPartyVisualFrame==null && social.Code==null && social.Members.Count==0,
            "session reset retires party visuals and membership");
        Yes(JToken.DeepEquals(profile,original),"owned accepted profile/loadout not mutated");
        if(args.Length>1) File.WriteAllText(args[1],oracle.ToString());
        Console.WriteLine("LOBBY FLEET MODEL: "+count+" source-shaped controls PASS");
    }
}
