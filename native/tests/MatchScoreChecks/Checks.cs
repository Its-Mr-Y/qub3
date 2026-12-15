using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int count;
    static void Check(bool ok, string name) { count++; if (!ok) throw new Exception(name); }
    static void Reject(Action action, string name)
    {
        try { action(); } catch (FormatException) { count++; return; }
        throw new Exception("Expected rejection: " + name);
    }
    static JObject Begin() => JObject.Parse(@"{
        'mode':'dom','sc':[2,3],'time':95,'cd':0,'goal':250,'practice':true,'skirmish':true,
        'ships':[
          {'id':5,'team':1,'name':'Me','human':true,'alive':true,'k':2,'a':1,'d':0,'c':3},
          {'id':6,'team':0,'name':'Bot','human':false,'alive':false,'k':4,'a':1,'d':2,'c':1}
        ],'bc':[[0,0,0],[-1,0,0],[1,1,2]]
    }");
    static JArray SnapRow(int id, int kills, int assists, int deaths, int captures, int flags = 1) =>
        new JArray(id, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 50, 50, flags, 0, 0, kills, assists, deaths, 0, captures);
    static JObject Snap(int mid, JArray rows) => new JObject {
        ["mid"] = mid, ["sc"] = new JArray(3, 4), ["tm"] = 90, ["cd"] = 0,
        ["bc"] = new JArray(new JArray(0, 0, 0), new JArray(-1, 0, 0), new JArray(1, 1, 2)), ["s"] = rows
    };
    static void Main(string[] args)
    {
        var s = new CompetitiveMatchState(); s.Reset(4); s.Begin(Begin(), 4, 8, 77, 5);
        Check(s.LiveRows.Count == 2 && s.LiveRows[0].Kills == 2 && s.LiveRows[1].Human == false, "info(s) initial facts");
        Check(MatchScoreLayout.Objective(s) == "unranked skirmish · first to 250", "source objective prefix");
        Check(MatchScoreLayout.Pilot(s.LiveRows[1], true) == "Bot · AI · down  K 4  A 1  D 2  Caps 1", "source down and caps");
        s.Snapshot(Snap(78, new JArray { SnapRow(5, 999, 0, 0, 0) }), 4, 8);
        Check(s.LiveRows[0].Kills == 2, "wrong MID");
        s.Snapshot(Snap(77, new JArray { SnapRow(5, 999, 0, 0, 0) }), 3, 8);
        s.Snapshot(Snap(77, new JArray { SnapRow(5, 999, 0, 0, 0) }), 4, 7);
        Check(s.LiveRows[0].Kills == 2, "wrong generation and epoch");
        var malformed = Snap(77, new JArray { SnapRow(5, -1, 0, 0, 0) });
        Reject(() => s.Snapshot(malformed, 4, 8), "negative kill");
        Check(s.Score0 == 2 && s.LiveRows[0].Kills == 2, "failed parse atomic");
        malformed = Snap(77, new JArray { SnapRow(5, 1, 0, 0, 0), SnapRow(5, 2, 0, 0, 0) });
        Reject(() => s.Snapshot(malformed, 4, 8), "duplicate snapshot id");
        malformed = Snap(77, new JArray { SnapRow(5, 1, 0, 0, 0) }); ((JArray)((JArray)malformed["s"])[0])[16] = "oops";
        Reject(() => s.Snapshot(malformed, 4, 8), "malformed score row");
        s.Snapshot(Snap(77, new JArray { SnapRow(5, 9, 2, 1, 5, 0), SnapRow(6, 10, 0, 2, 1) }), 4, 8);
        Check(s.LiveRows[0].Kills == 9 && !s.LiveRows[0].Alive && s.Score1 == 4, "server snapshot facts");
        Check(MatchScoreLayout.Wing(s, 1).Single().Id == 5 && MatchScoreLayout.Wing(s, 0).Single().Id == 6, "team partition");
        s.Snapshot(Snap(77, new JArray { SnapRow(1000, 100, 0, 0, 0) }), 4, 8);
        Check(s.LiveRows.Count == 0, "unadmitted dynamic ship never shown");
        s.RequestLeave(); s.Snapshot(Snap(77, new JArray { SnapRow(5, 500, 0, 0, 0) }), 4, 8);
        Check(s.LiveRows.Count == 0, "leave prevents fresh score");
        s.Abandon(); Check(s.LiveRows == null && MatchScoreLayout.Objective(s) == null, "left clears rows");
        s.Begin(Begin(), 4, 9, 78, 5);
        var end = JObject.Parse(@"{
          'mid':78,'mode':'dom','res':1,'d':0,'cr':0,'practice':true,'skirmish':true,'forfeit':false,
          'sc':[4,5],'prof':{'rating':1000,'credits':75},
          'rows':[{'id':5,'team':1,'name':'Me','human':true,'k':9,'a':2,'d':1,'c':5,'dmg':800},
                  {'id':6,'team':0,'name':'Bot','human':false,'k':10,'a':0,'d':2,'c':1,'dmg':900}]
        }");
        var wrongEnd = (JObject)end.DeepClone(); wrongEnd["mid"] = 77;
        Check(!s.End(wrongEnd, 4, 9) && s.LiveRows != null, "prior MID cannot clear rows or show results");
        Check(s.End(end, 4, 9) && s.Finished.Outcome == 1 && s.Finished.Practice
            && s.Finished.Score1 == 5 && s.LiveRows == null, "server over replaces live score with received result");
        Check(!s.End(end, 4, 9), "duplicate result cannot replay");
        var missingHuman = (JObject)end.DeepClone(); ((JObject)((JArray)missingHuman["rows"])[0]).Remove("human");
        s.Begin(Begin(), 4, 9, 79, 5); missingHuman["mid"] = 79;
        Reject(() => s.End(missingHuman, 4, 9), "malformed result does not invent pilot identity");
        Check(s.Finished == null && s.LiveRows != null, "malformed result keeps live state intact");
        s.Begin(Begin(), 4, 9, 78, 5); s.Reset(5); Check(s.LiveRows == null, "reconnect clears rows");
        var missing = Begin(); ((JObject)((JArray)missing["ships"])[0]).Remove("human");
        s.Begin(missing, 5, 10, 79, 5); Check(s.LiveRows == null, "incomplete admission withheld");
        var repeated = Begin();
        var roster = (JArray)repeated["ships"];
        var shadow = (JObject)roster[0].DeepClone(); shadow["id"] = 7; shadow["human"] = false; shadow["k"] = 99;
        roster.Add(shadow); // Same name, same wing: browser retains first admitted row.
        var opposite = (JObject)roster[1].DeepClone(); opposite["id"] = 8; opposite["name"] = "Me";
        roster.Add(opposite); // Same name, other wing: browser keeps both.
        var distinct = (JObject)roster[0].DeepClone(); distinct["id"] = 9; distinct["name"] = "me";
        roster.Add(distinct); // JS comparison is case sensitive.
        s.Begin(repeated, 7, 12, 82, 5);
        Check(MatchScoreLayout.Wing(s, 1).Select(row => row.Id).SequenceEqual(new[] { 5, 9 })
            && MatchScoreLayout.Wing(s, 0).Select(row => row.Id).SequenceEqual(new[] { 6, 8 }),
            "browser first admitted per-wing name and case-sensitive equality");
        var duplicateUpdate = Snap(82, new JArray {
            SnapRow(5, 2, 1, 0, 3), SnapRow(6, 4, 1, 2, 1),
            SnapRow(7, 100, 0, 0, 0), SnapRow(8, 1, 0, 0, 0), SnapRow(9, 1, 0, 0, 0) });
        s.Snapshot(duplicateUpdate, 7, 12);
        Check(MatchScoreLayout.Wing(s, 1).First().Id == 5
            && !MatchScoreLayout.Wing(s, 1).Any(row => row.Id == 7),
            "snapshot ordering cannot reintroduce same-name shadow row");
        if (args.Length > 0)
        {
            var source = JObject.Parse(File.ReadAllText(args[0]));
            s.Begin((JObject)source["match"], 6, 11, (int)source["mid"], (int)source["you"]);
            Check((bool)source["browserDedup"]["firstPerWing"] && (bool)source["browserDedup"]["caseSensitive"],
                "executed original browser dedup variants");
            Check(s.LiveRows != null && s.LiveRows.Count == 2, "browser source initial rows");
            Check(MatchScoreLayout.Objective(s) == (string)source["objective"], "browser source objective");
            s.Snapshot((JObject)source["snapshot"], 6, 11);
            Check(s.LiveRows[0].Kills == (int)source["kills"] && s.LiveRows[1].Alive == false,
                "browser server-row indices");
            foreach (JObject variant in (JArray)source["resultCases"])
            {
                var incoming = (JObject)variant["result"];
                s.Begin((JObject)source["match"], 8, 14, (int)incoming["mid"], (int)source["you"]);
                Check(s.End(incoming, 8, 14), "source-rendered synthetic server result admitted");
                var accepted = s.Finished;
                string html = (string)variant["html"];
                Check(html.Contains((string)variant["title"])
                    && html.Contains(accepted.TotalCredits + " total")
                    && html.Contains("+" + accepted.Credits + " credits")
                    && html.Contains(accepted.Score1 + "</h3>")
                    && accepted.Outcome == (double)incoming["res"]
                    && accepted.Rating == (int)incoming["prof"]["rating"]
                    && accepted.Delta == (int)incoming["d"],
                    "source result renderer uses same received facts as Core");
                Check(accepted.Practice ? html.Contains("no rating change")
                    : html.Contains(accepted.Rating.ToString()) && html.Contains(ArenaPresentation.Tier(accepted.Rating)),
                    "result practice versus ranked rating only from receipt");
            }
        }
        Console.WriteLine("PASS " + count + " actual Core live match score checks");
    }
}
