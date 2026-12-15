using System;
using System.IO;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Checks
{
    static int assertions;
    static void Yes(bool okay,string name) { assertions++; if(!okay) throw new Exception(name); }
    static void Same(object actual,object expected,string name) => Yes(Equals(actual,expected),name+" actual="+actual+" expected="+expected);
    static void Near(double actual,double expected,string name) => Yes(Math.Abs(actual-expected)<1e-9,name);
    static long SourceRound(double value) => (long)Math.Floor(value+.5);
    static string SourceDelta(int row,double current,double candidate)
    {
        if(row==3) {
            double difference=Math.Round(candidate-current,2,MidpointRounding.AwayFromZero);
            return (difference>0?"+":"")+difference.ToString("F2",CultureInfo.InvariantCulture);
        }
        long differenceInteger=row>=6 ? SourceRound(candidate*100)-SourceRound(current*100)
            : SourceRound(candidate)-SourceRound(current);
        string unit=row>=6?" pp":row==2?" m/s":row==4?" dps":row==5?" m":"";
        return (differenceInteger>0?"+":"")+differenceInteger.ToString(CultureInfo.InvariantCulture)+unit;
    }
    static void Main(string[] args)
    {
        var catalog=JObject.Parse(File.ReadAllText(args[0]));
        var fixture=JObject.Parse(File.ReadAllText(args[1]));
        var examples=(JArray)fixture["cases"];
        var source=examples.First(x=>(string)x["lo"]["hull"]=="fighter" && (string)x["lo"]["wep"]=="laser"
            && (string)x["lo"]["wep2"]=="laser" && (string)x["lo"]["shd"]=="adaptive");
        var profile=new JObject { ["lo"]=source["lo"].DeepClone(),["owned"]=new JObject {
            ["hull"]=new JArray("fighter","recon") },["picked"]=true,["credits"]=999999 };
        var original=profile.DeepClone();
        Same((string)catalog["hash"],(string)fixture["sourceSha256"],"browser shared.js hash pinned");
        foreach(var property in ((JObject)catalog["HULLS"]).Properties())
        {
            string id=property.Name;
            if(id=="fighter") continue;
            bool ok=HullComparisonPresentation.TryBuild(catalog,profile,id,out var snapshot);
            Yes(ok,"source hull "+id);Same(snapshot.ConfirmedHull,"fighter",id+" current immutable hull");
            Same(snapshot.PreviewHull,id,id+" proposed catalog hull");
            Same(snapshot.Rows.Count,9,id+" nine original stats");
            var expected=examples.First(x=>(string)x["lo"]["hull"]==id && (string)x["lo"]["wep"]=="laser"
                && (string)x["lo"]["wep2"]=="laser" && (string)x["lo"]["shd"]=="adaptive");
            for(int row=0;row<9;row++)
            {
                var actual=snapshot.Rows[row];var want=expected["rows"][row];
                Same(actual.Label,(string)want["label"],id+" name "+row);
                Same(actual.Confirmed,(string)source["rows"][row]["text"],id+" confirmed text "+row);
                Same(actual.Preview,(string)want["text"],id+" preview text "+row);
                Near(actual.PreviewValue,(double)want["value"],id+" source numeric "+row);
                Same(actual.ConfirmedValue,snapshot.Confirmed.Rows[row].Value,id+" confirmed numeric "+row);
                Yes(actual.Delta.StartsWith("+")||actual.Delta.StartsWith("-")||actual.Delta.StartsWith("0"),
                    id+" signed/zero delta "+row);
                Same(actual.Delta,SourceDelta(row,(double)source["rows"][row]["value"],
                    (double)want["value"]),id+" original display-unit delta "+row);
            }
            if(id=="recon") {Same(snapshot.Owned,(bool?)true,"owned disclosure");Yes(snapshot.Disclosure.StartsWith("Owned"),"owned caption");}
            else {Same(snapshot.Owned,(bool?)false,"locked disclosure");Yes(snapshot.Disclosure.StartsWith("Locked"),"locked caption");}
        }
        Same(JToken.DeepEquals(profile,original),true,"accepted profile untouched after every preview");
        Same(HullComparisonPresentation.TryBuild(catalog,profile,"fighter",out _),false,"same confirmed hull not second preview");
        Same(HullComparisonPresentation.TryBuild(catalog,profile,"future-unknown",out _),false,"unknown proposed hull withheld");
        foreach(var name in new[]{"hull","shd","wep","wep2"}) {
            var altered=(JObject)profile.DeepClone();altered["lo"][name]="unknown-id";
            Same(HullComparisonPresentation.TryBuild(catalog,altered,"recon",out _),false,
                "unknown confirmed "+name+" cannot use catalog fallback");
        }
        var noOwned=(JObject)profile.DeepClone();noOwned.Remove("owned");
        Yes(HullComparisonPresentation.TryBuild(catalog,noOwned,"recon",out var missing),"unconfirmed ownership snapshot");
        Same(missing.Owned,null,"missing owned not interpreted locked");
        Yes(missing.Disclosure.StartsWith("Ownership unconfirmed"),"unknown ownership caption");
        var wrongCatalog=(JObject)catalog.DeepClone();wrongCatalog["hash"]="unreviewed";
        Same(HullComparisonPresentation.TryBuild(wrongCatalog,profile,"recon",out _),false,"catalog pin guard");
        var starter=(JObject)profile.DeepClone();starter["picked"]=false;
        starter["lo"]["hull"]="recon";
        ((JArray)starter["owned"]["hull"]).RemoveAt(0);
        string starterId=(string)((JArray)catalog["STARTERS"]).First();
        Yes(HullComparisonPresentation.TryBuild(catalog,starter,starterId,out var openStarter),"starter preview");
        Yes(openStarter.Disclosure.StartsWith("Starter available"),"unpicked starter not mislabeled locked");
        Same(JToken.DeepEquals(profile,original),true,"candidate selection never mutates accepted account");
        Console.WriteLine("HULL COMPARISON PASS "+assertions+" source fixture/locked/signed/no-send controls");
    }
}
