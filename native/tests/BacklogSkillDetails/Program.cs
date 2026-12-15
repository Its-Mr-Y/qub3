using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class Program
{
    static int count;
    static void Check(bool yes, string why) { count++; if (!yes) throw new Exception(why); }
    static int Main(string[] args)
    {
        try
        {
        if (args.Length != 1) throw new ArgumentException("Expected original source oracle fixture");
        var original = JObject.Parse(File.ReadAllText(args[0]));
        var thresholds = original["xpAt"].Values<long>().ToArray();
        Check(original["max"].Value<int>() == SkillProgressDetails.SkillMax, "original max");
        var definitions = (JObject)original["definitions"];
        Check(SkillProgressDetails.All.Count == 7 && definitions.Count == 7, "seven original skills");
        foreach (var pair in SkillProgressDetails.All)
        {
            var source = definitions[pair.Key];
            Check(source != null && pair.Name == source["n"].Value<string>() && pair.How == source["how"].Value<string>(), "original skill identity/how " + pair.Key);
            var perks = (JArray)source["perks"];
            Check(perks.Count == pair.Perks.Count, "original perk count " + pair.Key);
            for (int j = 0; j < perks.Count; ++j)
                Check(pair.Perks[j].Level == perks[j][0].Value<int>() && pair.Perks[j].Text == perks[j][1].Value<string>(),
                    "original perk " + pair.Key + " " + j);
        }
        foreach (var token in original["cases"])
        {
            string key=token["key"].Value<string>(); double xp=token["xp"].Value<double>();
            var d = new Dictionary<string,double?> { [key]=xp };
            var actual=SkillProgressDetails.Build(d,thresholds,key).Selected;
            var expected=token["progress"];
            Check(actual.Known && actual.Level == expected["lv"].Value<int>() && actual.Xp == expected["xp"].Value<double>(),"source level " + key + " " + xp);
            Check(Math.Abs(actual.NextXp.Value - expected["next"].Value<double>()) < 1e-9 &&
                Math.Abs(actual.Percent.Value - expected["pct"].Value<double>()) < 1e-9 &&
                actual.Maxed == (actual.Level.Value == 60),"source XP progress " + key + " " + xp);
        }
        foreach (var hint in original["hackHints"])
            Check(SkillProgressDetails.HackingNow(hint["level"].Value<int>()) == hint["text"].Value<string>(), "actual shared.hackSpec detail");
        var all = SkillProgressDetails.All.ToDictionary(s => s.Key,s => (double?)thresholds[20],StringComparer.Ordinal);
        var full = SkillProgressDetails.Build(all,thresholds,"hacking");
        Check(full.TotalLevel == 7*20 && full.TotalXp == 7d*thresholds[20] && full.MaxTotalLevel == 420,"server seven skill totals");
        Check(full.Selected.Details().Count == 3 && full.Selected.Details()[1].Perk.Level == 0 && !full.Selected.Details()[1].Reached,"informational hacking perk is not a grant");
        all.Remove("piloting");var missing=SkillProgressDetails.Build(all,thresholds,"piloting");
        Check(!missing.Selected.Known && missing.TotalLevel == null && missing.TotalXp == null,"missing server profile skill not fabricated");
        all["piloting"]=double.NaN;Check(!SkillProgressDetails.Build(all,thresholds,"piloting").Selected.Known,"NaN unknown");
        all["piloting"]=-1;Check(!SkillProgressDetails.Build(all,thresholds,"piloting").Selected.Known,"negative unknown");
        all["piloting"]=double.PositiveInfinity;Check(!SkillProgressDetails.Build(all,thresholds,"piloting").Selected.Known,"infinity unknown");
        var wrongThresholds=(long[])thresholds.Clone();wrongThresholds[22]=wrongThresholds[21];
        bool refused=false;try { SkillProgressDetails.Build(all,wrongThresholds,"mining"); }catch(ArgumentException){refused=true;}
        Check(refused,"nonmonotonic catalog refused");
        var fallback=SkillProgressDetails.Build(all,thresholds,"__unknown");Check(fallback.SelectedKey=="mining"&&fallback.Selected.Skill.Key=="mining","invalid selection fallback original mining");
        var profile=new JObject { ["skills"] = new JObject() };foreach (var key in SkillProgressDetails.All) ((JObject)profile["skills"])[key.Key]=thresholds[20];
        var catalog=new JObject { ["SKILL_MAX"]=60,["XP_AT"]=new JArray(thresholds) };
        var renderer=new NativeSkillDetails();var labels=new List<string>();bool selected=false;
        renderer.Draw(profile,catalog,(s,heading)=>labels.Add(s),(id,text)=>{ if(!selected&&id=="journey:skill:hacking") {selected=true;return true;}return false; });
        Check(renderer.SelectedKey=="hacking" && labels.Any(v=>v.Contains("At your level: about")) && labels.Any(v=>v.Contains("Unlocked · Level 1")),"received profile renders selectable original hacking detail");
        Check(labels.Any(v=>v.Contains("Total level 140 / 420")),"rendered total level from seven received facts");
        ((JObject)profile["skills"])["mining"] = thresholds[60];
        labels.Clear();renderer.Draw(profile,catalog,(s,h)=>labels.Add(s),(id,text)=>id=="journey:skill:mining");
        Check(labels.Any(v=>v.Contains("total XP · Max level")) && !labels.Any(v=>v.Contains("100% to next")),"max level never promises nonexistent next level");
        ((JObject)profile["skills"])["mining"] = thresholds[20];
        ((JObject)profile["skills"]).Remove("piloting");labels.Clear();renderer.Draw(profile,catalog,(s,h)=>labels.Add(s),(id,text)=>false);
        Check(labels.Any(v=>v.Contains("Loading…")) && !labels.Any(v=>v.Contains("Total level 1")),"renderer never invents missing server total");
        profile["skills"] = new JObject { ["mining"]="invalid" };labels.Clear();renderer.Draw(profile,catalog,(s,h)=>labels.Add(s),(id,text)=>false);
        Check(labels.Any(v=>v.Contains("XP unavailable")),"malformed received XP remains unknown");
        catalog["XP_AT"] = new JArray(0,0,83);labels.Clear();renderer.Draw(profile,catalog,(s,h)=>labels.Add(s),(id,text)=>false);
        Check(labels.Count == 1 && labels[0]=="Skill catalog unavailable","truncated catalog never becomes a new curve");
        Console.WriteLine("PASS original SKINFO+XP_AT+hackSpec and received-profile seven skill presentation: " + count + " assertions; no Unity or progression authority");
        return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("REFUSED " + error.Message); return 1; }
    }
}
