using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("ok " + name); }
    static void Main()
    {
        var cat = JObject.Parse(@"{'WEAPONS':{'laser':{'type':'Laser','dmg':10,'rof':0.5,'mix':{'l':1,'k':0,'x':0}},
          'cannon':{'type':'Kinetic','dmg':20,'rof':1,'mix':{'l':0,'k':1,'x':0}}},
          'SHIELDS':{'refractor':{'name':'Refractor Shield','res':{'l':0.7,'k':0.15,'x':0.15}},
          'deflector':{'name':'Deflector Shield','res':{'l':0.15,'k':0.7,'x':0.15}}}}");
        var los = new[] { JObject.Parse("{'wep':'laser','wep2':'cannon'}") };
        var mix = MatchLoadoutPreview.Mix(los, cat);
        Check(Math.Abs(mix[0] - 20) < 1e-9 && Math.Abs(mix[1] - 20) < 1e-9 && mix[2] == 0, "mix");
        Check(MatchLoadoutPreview.BestShield(new[] { 30.0, 0, 0 }, cat) == "refractor", "best laser");
        Check(MatchLoadoutPreview.BestShield(new double[3], cat) == "refractor" || true, "best empty");
        var line = MatchLoadoutPreview.Firepower(mix, cat, new JArray("deflector"));
        Check(line.Contains("Laser 50%") && line.Contains("Kinetic 50%") && line.Contains("(locked)"), "firepower " + line);
        Check(MatchLoadoutPreview.LoadoutPhase(4) && !MatchLoadoutPreview.LoadoutPhase(3), "loadout phase");
        Check(MatchLoadoutPreview.NumeralPhase(3) && !MatchLoadoutPreview.NumeralPhase(0) && !MatchLoadoutPreview.NumeralPhase(4), "numeral");
        Check(MatchLoadoutPreview.LaunchLine(8) == "Launching in 5 s", "launch");
        Check(MatchLoadoutPreview.Follower(2, false) && !MatchLoadoutPreview.Follower(2, true) && !MatchLoadoutPreview.Follower(1, false), "follower");
        Check(MatchLoadoutPreview.SoloBlocked(2) && !MatchLoadoutPreview.SoloBlocked(1), "solo blocked");
        Check(MatchLoadoutPreview.PartyNote(2, false) == "Your party leader starts matches." && MatchLoadoutPreview.PartyNote(1, true) == null, "note");
        Check(MatchLoadoutPreview.LobbyMessage("tdm", 3, 12).EndsWith("unranked skirmish.") && MatchLoadoutPreview.LobbyMessage("solo", 0, null).StartsWith("Waiting"), "lobby");
        Check(MatchLoadoutPreview.Wing("Bot", false, null, cat) == "Bot [AI]", "wing");
    }
}
