using System;
using System.Collections.Concurrent;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Real Core host and station. Synthetic, in-memory transport only: never start Session.
static class Checks
{
    const string Default = "000023", Alien = "121453", Robot = "210315";
    const string Pilot = "pilot-style", Market = "hub-market", Correlation = "station-correlation";
    static int count;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL " + label);
        count++;
    }

    static JObject Profile(string look = Default, bool confirmed = false, bool named = true)
    {
        var p = JObject.Parse(@"{callsign:'Test Pilot',picked:true,cargo:{},vault:{},credits:350,tradeSeq:4,
            lo:{hull:'fighter'},owned:{hull:['fighter','interceptor']},dashboardOwned:['crumbpod'],dashboardByHull:{}}");
        p["named"] = named;
        if (!named) p["callsign"] = "Newcomer";
        p["pilotLook"] = look;
        p["pilotConfirmed"] = confirmed;
        return p;
    }

    static JObject LegacyProfile()
    {
        var p = Profile();
        foreach (var field in new[] { "pilotLook", "pilotConfirmed", "dashboardOwned", "dashboardByHull" }) p.Remove(field);
        return p;
    }

    static JObject Welcome(JObject profile = null, string user = "alpha", int minor = 12, JArray suffix = null)
    {
        var features = new JArray("hub-flight", "account-cookie", "world-chunks", "ack-replay", "hub-docking",
            "hub-services", "account-naming", "sector-travel", "combat-fire", "skill-requests", "fishing-intent",
            "mining-intent", "sector-social", "competitive-match", "salvage-intent", "race-intent", "tutorial-intent");
        if (minor == 13) features.Add("ship-trial");
        foreach (var f in suffix ?? new JArray(Pilot, Market, Correlation)) features.Add(f);
        profile ??= Profile();
        return new JObject {
            ["t"] = "welcome", ["pid"] = "synthetic-" + user, ["chatDisabled"] = false,
            ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = minor, ["features"] = features },
            ["acct"] = new JObject { ["user"] = user, ["named"] = profile["named"] }, ["prof"] = profile
        };
    }

    static JObject NameReply(bool ok, string user = "alpha") => new JObject {
        ["t"] = "pname", ["ok"] = ok, ["acct"] = new JObject { ["user"] = user, ["named"] = ok },
        ["prof"] = Profile(named: ok)
    };
    static JObject Prof(JObject p) => new JObject { ["t"] = "prof", ["prof"] = p };
    static JObject Done(string cid) => new JObject { ["t"] = "cdone", ["cid"] = cid };
    static JObject Set(JToken look) => new JObject { ["t"] = "setPilot", ["look"] = look };
    static JObject Equip(JToken id, string hull = "fighter") => new JObject {
        ["t"] = "equipDashboard", ["hull"] = hull, ["id"] = id
    };

    sealed class Host : IDisposable
    {
        public readonly Session Link;
        public readonly Game Game;
        public Station Station => Game.Station;
        readonly ConcurrentQueue<string> outgoing;
        public double Now;

        public Host(string user = "alpha", bool trial = false, bool offer = true)
        {
            Link = new Session("https://example.invalid", 12, trial) { Connected = true, Generation = 3 };
            Game = new Game(Link, null, user) { OfferPilotSetup = offer };
            outgoing = (ConcurrentQueue<string>)typeof(Session).GetField("outgoing",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Link);
        }
        public void Dispose() => Link.Dispose();
        public void Receive(JObject frame, int? generation = null, bool fatal = false)
        {
            // Same normalization order as the Session reader, before Game's generation gate.
            Session.NormalizeCorrelationWelcome(frame, Link.OfferCorrelation);
            Session.NormalizeTrialWelcome(frame, Link.OfferTrial);
            Link.Incoming.Enqueue(new InboundFrame(generation ?? Link.Generation, frame));
            Game.Pump(Now += .01);
            Check(Game.Fatal == fatal, "handling " + frame["t"] + ": " + Game.Note);
        }
        public void Quiet(string label) => Check(outgoing.IsEmpty, "unexpected send: " + label);
        public void Expect(JObject expected)
        {
            Check(outgoing.TryDequeue(out string raw) && JToken.DeepEquals(JObject.Parse(raw), expected),
                "expected " + expected + ", got " + (raw ?? "no message"));
            Quiet("after " + expected["t"]);
        }
        public void Route()
        {
            Expect(new JObject { ["t"] = "sector" }); // authoritative sector, not a forced Hub
            Check(!Game.PilotSetupRequired && !Game.ContinueAfterPilotSetup(), "sector cannot be requested twice");
            Quiet("duplicate continue");
        }
        public void Block(JObject request, string reason)
        {
            Check(!Game.Service(request, Now), "blocked " + request["t"] + ": " + reason);
            Quiet(reason);
        }
        public string Send(JObject request, JObject wire = null)
        {
            var expected = (JObject)(wire ?? request).DeepClone();
            Check(Game.Service(request, Now), "submit " + request["t"]);
            string cid = Station.PendingCid;
            Check(Station.PendingRequest && !Station.PendingTrade && !Station.RecoveryRequired
                && !string.IsNullOrEmpty(cid) && cid.Length <= 32, "correlated cosmetic write, not trade");
            expected["cid"] = cid;
            Expect(expected);
            return cid;
        }
        public void Disconnect()
        {
            Link.Connected = false;
            Game.Pump(Now += .01);
            Check(!Game.Welcomed && !Game.PilotSetupRequired && !Game.ContinueAfterPilotSetup()
                && !Station.PilotSupported && !Station.PilotConfirmed && Station.GuideProfile == null,
                "disconnect releases setup and all account-specific presentation");
            Block(Set(Robot), "offline");
            Link.Generation++;
            Link.Connected = true;
        }
    }

    static void Capabilities()
    {
        Check(JToken.DeepEquals(Session.StationCapabilities(2), new JArray(Correlation)), "lower minor smoke unchanged");
        foreach (int minor in new[] { 12, 13 })
        foreach (bool market in new[] { false, true })
        {
            using var h = new Host(trial: minor == 13);
            Check(h.Link.HelloMinor == minor && JToken.DeepEquals(Session.StationCapabilities(h.Link.HelloMinor),
                new JArray(Pilot, Market, Correlation)), "offer order " + minor);
            var w = Welcome(minor: minor, suffix: market ? new JArray(Pilot, Market, Correlation) : new JArray(Pilot, Correlation));
            h.Receive(w);
            Check((bool?)w["pilotAdmitted"] == true && (bool?)w["correlationAdmitted"] == true
                && JToken.DeepEquals(w["protocol"], Welcome(suffix: new JArray())["protocol"])
                && h.Game.TutorialSupported && h.Game.TrialSupported == (minor == 13)
                && h.Station.MarketSupported == market && h.Station.PilotSupported && h.Game.PilotSetupRequired,
                "optional suffix stripped before tutorial/trial admission " + minor + "/" + market);
            h.Quiet("creator");
        }
        foreach (var suffix in new[] { new JArray(), new JArray(Correlation), new JArray(Market, Correlation) })
        {
            using var h = new Host();
            var old = Welcome(LegacyProfile(), suffix: suffix);
            old["pilotAdmitted"] = true;
            h.Receive(old);
            Check(old["pilotAdmitted"] == null && h.Game.Welcomed && !h.Station.PilotSupported
                && h.Station.Dashboard("fighter") == "none", "old server cannot authorize pilot via local marker");
            h.Route();
            Dock(h);
            h.Block(Set(Alien), "unnegotiated");
            h.Block(Equip("none"), "unnegotiated");
        }
        foreach (var suffix in new[] {
            new JArray(Pilot), new JArray(Pilot, Market), new JArray(Correlation, Pilot),
            new JArray(Market, Pilot, Correlation), new JArray(Pilot, Pilot, Correlation),
            new JArray(Pilot, "other", Correlation), new JArray(Pilot, new JObject(), Correlation),
            new JArray(Pilot, Market, Market, Correlation), new JArray(Pilot, Correlation, Correlation)
        })
        {
            var w = Welcome(suffix: suffix);
            w["pilotAdmitted"] = true;
            Session.NormalizeCorrelationWelcome(w, true);
            Check(w["pilotAdmitted"] == null && !Session.TutorialWelcome(w), "malformed suffix " + suffix);
        }
        foreach (var minor in new JToken[] { 2, 11, 14, "12", 12.5, JValue.CreateNull() })
        {
            var w = Welcome();
            w["protocol"]["minor"] = minor;
            Session.NormalizeCorrelationWelcome(w, true);
            Check(w["pilotAdmitted"] == null, "no pilot admission for minor " + minor);
        }
        var unsolicited = Welcome(suffix: new JArray(Pilot, Correlation));
        unsolicited["pilotAdmitted"] = true;
        Session.NormalizeCorrelationWelcome(unsolicited, false);
        Check(unsolicited["pilotAdmitted"] == null && !Session.TutorialWelcome(unsolicited), "no offer, no admission");
        var station = new Station();
        var plain = Welcome(suffix: new JArray());
        station.Negotiate((JObject)plain["protocol"], null);
        station.NegotiateCorrelation(false, pilotAdmitted: true);
        station.Accept(plain);
        Check(!station.PilotSupported && !station.TryRequest(Set(Alien), true, true, 0, out _)
            && !station.TryRequest(Equip("none"), true, true, 0, out _), "correlation mandatory even with pilot marker");
    }

    static void NamingAndSetup(bool named)
    {
        using var h = new Host();
        var g = h.Game;
        var s = h.Station;
        h.Block(Set(Alien), "before welcome");
        h.Receive(Welcome(named ? LegacyProfile() : Profile(named: false)));
        if (!named)
        {
            Check(g.NameRequired && !g.NameConfirmed && !g.PilotSetupRequired && !g.ContinueAfterPilotSetup(),
                "creator cannot bypass naming");
            h.Block(Set(Alien), "unnamed");
            var name = JObject.Parse("{t:'pname',callsign:'Test Pilot'}");
            Check(g.TryNamePilot("Test Pilot"), "request name");
            h.Expect(name);
            h.Receive(NameReply(true, "beta"));
            h.Receive(NameReply(true), h.Link.Generation - 1);
            Check(g.NamePending && !g.PilotSetupRequired, "unrelated naming receipts");
            h.Receive(NameReply(false));
            Check(!g.NamePending && g.NameRequired && !g.PilotSetupRequired, "collision leaves naming active");
            h.Quiet("refused name");
            Check(g.TryNamePilot("Test Pilot"), "retry name");
            h.Expect(name);
            h.Receive(NameReply(true));
            h.Receive(NameReply(true));
        }
        Check(g.Welcomed && g.NameConfirmed && g.Callsign == "Test Pilot" && !g.NameRequired && g.PilotSetupRequired
            && !g.Playing && !g.World.Ready && !s.PilotConfirmed && s.PilotLook == Default
            && s.Dashboard("fighter") == "crumbpod", "hold after naming, not starter selection");
        h.Quiet("initial sector deferred");
        h.Link.Generation++;
        Check(!g.PilotSetupRequired && !g.ContinueAfterPilotSetup(), "stale UI cannot release prejoin hold");
        h.Block(Set(Alien), "stale prejoin generation");
        h.Link.Generation--;
        h.Block(Equip("none"), "prejoin dashboard");
        h.Block(JObject.Parse("{t:'craft'}"), "prejoin is not a dock");
        h.Block(Set("300000"), "invalid species");
        string first = h.Send(Set(Alien));
        h.Receive(new JObject { ["t"] = "note", ["cid"] = first, ["msg"] = "Choose a valid pilot appearance." });
        Check(s.PendingRequest && !s.PilotConfirmed && s.Note.Length > 0, "rejection note is not an ACK");
        h.Receive(Done(first));
        Check(g.PilotSetupRequired && !s.PendingRequest && !s.PilotConfirmed, "completion alone cannot confirm");
        h.Quiet("rejection");
        string cid = h.Send(Set(Robot));
        Check(cid != first && s.PilotLook == Default, "new id, no speculative appearance");
        h.Block(Set(Alien), "pending write");
        h.Receive(Done(first));
        h.Receive(Done(cid), h.Link.Generation - 1);
        h.Receive(Prof(Profile(Alien, true)), h.Link.Generation - 1);
        Check(s.PendingCid == cid && !s.PilotConfirmed, "stale completion and profile ignored");
        h.Receive(Prof(Profile(Robot, true)));
        Check(s.PilotConfirmed && PilotStyle.Confirmed(s.GuideProfile) && s.PilotLook == Robot
            && s.PendingRequest && g.PilotSetupRequired, "accepted profile only; lane still occupied");
        h.Receive(Done(cid));
        Check(!s.PendingRequest && !s.CommandError && g.PilotSetupRequired, "UI still owns continuation");
        h.Quiet("save receipt");
        Check(g.ContinueAfterPilotSetup(), "release setup");
        h.Route();
        h.Receive(Done(cid));
        h.Block(Set(Alien), "no longer prejoin");
        h.Disconnect();
        h.Receive(Welcome(Profile(Robot, true)));
        Check(s.PilotConfirmed && s.PilotLook == Robot, "repeat login restores confirmed look");
        h.Route();
    }

    static void Interruptions()
    {
        using var h = new Host();
        var g = h.Game;
        var s = h.Station;
        h.Receive(Welcome());
        Check(g.ContinueAfterPilotSetup() && !s.PilotConfirmed, "explicit Later does not confirm");
        h.Route();
        h.Disconnect();
        h.Receive(Welcome());
        Check(g.PilotSetupRequired, "skipped account reoffered");
        string abandoned = h.Send(Set(Alien));
        int oldGeneration = h.Link.Generation;
        h.Disconnect();
        Check(s.RecoveryRequired && s.PendingCid == null, "unknown write is not replayable");
        h.Receive(Welcome(Profile(Robot, true)), oldGeneration);
        Check(!g.Welcomed && !g.PilotSetupRequired, "stale welcome ignored");
        h.Receive(Welcome());
        Check(!s.RecoveryRequired && g.PilotSetupRequired, "fresh welcome reopens setup");
        h.Quiet("no reconnect replay");
        string pending = h.Send(Set(Robot));
        h.Receive(Prof(Profile(Alien, true)), oldGeneration);
        h.Receive(Done(abandoned));
        Check(s.PendingCid == pending && !s.PilotConfirmed, "new command survives old ACK");
        Check(g.ContinueAfterPilotSetup(), "escape while saving");
        h.Route();
        h.Receive(Prof(Profile(Robot, true)));
        h.Receive(Done(pending));
        Check(s.PilotConfirmed && !g.PilotSetupRequired && !s.PendingRequest, "late success without modal");
        h.Quiet("no second route on late success");
        h.Disconnect();
        h.Receive(Welcome());
        string timedOut = h.Send(Set(Alien));
        g.Pump(h.Now += 10);
        h.Receive(Done(timedOut));
        Check(s.RecoveryRequired && g.PilotSetupRequired, "unknown result remains locked");
        h.Block(Set(Alien), "unknown result");
        Check(g.ContinueAfterPilotSetup(), "timeout cannot trap player");
        h.Route();
        h.Disconnect();
        h.Receive(Welcome(Profile(Alien, true)));
        Check(s.PilotConfirmed && s.PilotLook == Alien && !s.RecoveryRequired, "interrupted save committed on server");
        h.Route();
    }

    static void Accounts()
    {
        using (var unbound = new Host(user: null))
        {
            var w = Welcome();
            w.Remove("acct");
            unbound.Receive(w);
            unbound.Route();
            Dock(unbound);
            unbound.Block(Set(Alien), "no signed-in user");
            unbound.Block(Equip("none"), "no signed-in user");
        }
        using (var smoke = new Host(offer: false))
        {
            smoke.Receive(Welcome());
            smoke.Route();
        }
        using (var mismatch = new Host())
        {
            mismatch.Receive(Welcome(user: "beta"), fatal: true);
            Check(!mismatch.Game.PilotSetupRequired && !mismatch.Game.NameConfirmed, "wrong account fails closed");
            mismatch.Block(Set(Robot), "identity rejected");
        }
        using var a = new Host();
        var p = Profile(Alien, true);
        p["dashboardByHull"]["fighter"] = "none";
        a.Receive(Welcome(p));
        a.Route();
        using var b = new Host("beta");
        b.Receive(Welcome(user: "beta"));
        Check(b.Game.PilotSetupRequired && !b.Station.PilotConfirmed && b.Station.PilotLook == Default
            && b.Station.Dashboard("fighter") == "crumbpod" && a.Station.PilotLook == Alien
            && a.Station.Dashboard("fighter") == "none", "separate account state");
        b.Quiet("second account still needs setup");
        a.Disconnect();
        var changed = Welcome();
        changed["pid"] = "synthetic-beta";
        a.Receive(changed, fatal: true);
        Check(!a.Game.PilotSetupRequired && !a.Station.PilotSupported, "pilot changed on reconnect");
        a.Quiet("pilot swap rejected");
    }

    static JObject Ship(int id, JToken look)
    {
        var ship = JObject.Parse(@"{human:true,alive:true,team:1,sp:1,lo:{hull:'fighter'},
            p:[0,0,0],v:[0,0,0],q:[0,0,0,1],thr:0,gd:true}");
        ship["id"] = id;
        ship["name"] = "Pilot " + id;
        if (look != null) ship["pilotLook"] = look;
        return ship;
    }
    static JObject Match(string look)
    {
        var match = JObject.Parse(@"{t:'match',mode:'hub',sector:'hub',mid:7,you:1,
            nativeFlight:{hub:true,free:0,speed:50,turn:2,radius:3,boosting:false,handling:{turn:1,brake:1}}}");
        match["ships"] = new JArray(Ship(1, look), Ship(2, Alien), Ship(3, null), Ship(4, 210315));
        return match;
    }
    static JObject Events(params JArray[] rows) => new JObject { ["t"] = "e", ["mid"] = 7, ["e"] = new JArray(rows) };
    static void Dock(Host h)
    {
        h.Receive(Match(h.Station.PilotLook));
        // No world download or physics in this fixture. The real match supplies the local
        // living actor and gear; model the host's ready, playing and dock receipt flags.
        h.Game.World.Ready = h.Game.Playing = h.Game.ConfirmedDock = true;
        Check(h.Game.Docked && h.Game.LocalAlive, "living Hub dock");
    }

    static void LiveAndRemote()
    {
        using var h = new Host();
        var g = h.Game;
        h.Receive(Welcome());
        Check(g.PilotSetupRequired && g.ContinueAfterPilotSetup(), "skip before flight");
        h.Route();
        Dock(h);
        g.ConfirmedDock = false;
        h.Block(Set(Robot), "in flight");
        h.Block(Equip("none"), "in flight");
        h.Disconnect();
        var resume = Welcome();
        resume["pilotResume"] = true;
        h.Receive(resume);
        Check(!h.Station.PilotConfirmed, "live ghost bypass is not confirmation");
        h.Route();
        h.Block(Set(Alien), "resuming live ship");
        Dock(h);
        Check(g.Ships[1].PilotLook == Default && g.Ships[2].PilotLook == Alien && g.Ships[3].PilotLook == Default
            && g.Ships[4].PilotLook == Default, "distinct match looks, legacy and malformed fallback");
        h.Receive(Events(new JArray("pilotLook", 2, Robot)), h.Link.Generation - 1);
        h.Receive(Events(new JArray("pilotLook", 2, "000006"), new JArray("pilotLook", 2, 210315),
            new JArray("pilotLook", "2", Robot), new JArray("pilotLook", 99, Robot), new JArray("pilotLook", 2)));
        Check(g.Ships[2].PilotLook == Alien && g.Ships.Count == 4, "invalid or stale events cannot restyle ships");
        h.Receive(Events(new JArray("pilotLook", 2, Robot), new JArray("lo", 2, JObject.Parse("{hull:'interceptor'}"))));
        Check(g.Ships[2].PilotLook == Robot && g.Ships[2].Hull == "interceptor" && g.Ships[1].PilotLook == Default
            && h.Station.PilotLook == Default, "event follows actor across hull swap, not local profile");
        h.Receive(Events(new JArray("add", Ship(2, null)), new JArray("add", Ship(5, Alien))));
        Check(g.Ships[2].PilotLook == Default && g.Ships[5].PilotLook == Alien, "actor reuse cannot inherit another pilot");
        h.Disconnect();
        var invalid = Welcome();
        invalid["pilotResume"] = "true";
        h.Receive(invalid);
        Check(g.PilotSetupRequired, "only explicit true bypasses setup");
        h.Receive(Match(Default));
        Check(!g.PilotSetupRequired && !g.ContinueAfterPilotSetup(), "incoming match supersedes creator before world ready");
        h.Block(Set(Robot), "match loading");
    }

    static void Profiles()
    {
        Check(PilotStyle.DefaultLook == Default && PilotStyle.Valid(Default) && PilotStyle.Valid("222555")
            && PilotStyle.Valid("000000") && PilotStyle.Valid(Alien) && PilotStyle.Valid(Robot), "valid six-slot looks");
        Check(PilotStyle.Look(null) == Default && !PilotStyle.Confirmed(null), "missing profile");
        foreach (string bad in new[] { null, "", "00000", "0000000", "300000", "030000", "003000", "000600",
            "000060", "000006", "00000\n", "000000\n", " 00000", "\u066100000", "00000\0", "-00000" })
            Check(!PilotStyle.Valid(bad), "invalid look: " + bad);
        var p = Profile(Alien, true);
        foreach (var bad in new JToken[] { 1, "true", false, JValue.CreateNull(), new JObject() })
        {
            p["pilotConfirmed"] = bad;
            Check(!PilotStyle.Confirmed(p), "strict boolean confirmation " + bad);
        }
        p["pilotConfirmed"] = true;
        foreach (var bad in new JToken[] { 210315, false, JValue.CreateNull(), new JArray(Alien), new JObject(), "999999" })
        {
            p["pilotLook"] = bad;
            Check(!PilotStyle.Confirmed(p) && PilotStyle.Look(p) == Default, "invalid confirmed look " + bad);
        }
        using var h = new Host();
        h.Receive(Welcome(p));
        Check(h.Game.PilotSetupRequired && !h.Station.PilotConfirmed, "invalid confirmation requires setup");
        h.Quiet("invalid confirmed profile");
        p = LegacyProfile();
        p["vault"] = JObject.Parse("{haven_crumbpod:10,whale:1}");
        Check(PilotStyle.Owns(p, "crumbpod") && !PilotStyle.Owns(p, "whale")
            && PilotStyle.Equipped(p, "fighter") == "crumbpod", "legacy default independent of fish inventory");
        p["dashboardOwned"] = new JArray("whale", "whale", "unknown", new JObject());
        p["dashboardByHull"] = JObject.Parse("{fighter:'none',interceptor:'whale'}");
        Check(!PilotStyle.Owns(p, "unknown") && PilotStyle.Equipped(p, "fighter") == "none"
            && PilotStyle.Equipped(p, "interceptor") == "whale", "known entitlements and explicit per-hull removal");
        p["dashboardOwned"] = "whale";
        Check(!PilotStyle.Owns(p, "whale") && PilotStyle.Equipped(p, "interceptor") == "crumbpod", "not a grant array");
        p["dashboardByHull"] = new JArray("none");
        Check(PilotStyle.Equipped(p, "fighter") == "crumbpod", "bad hull map");
    }

    static void DockedCommands()
    {
        using var h = new Host();
        var g = h.Game;
        var s = h.Station;
        h.Receive(Welcome(Profile(Default, true)));
        h.Route(); // explicitly confirmed default is valid
        Dock(h);
        g.Sector = "haven";
        h.Block(Set(Robot), "not Hub");
        h.Block(Equip("none"), "not Hub");
        g.Sector = "hub";
        h.Link.Generation++;
        h.Block(Set(Robot), "stale generation");
        h.Block(Equip("none"), "stale generation");
        h.Link.Generation--;
        foreach (var bad in new JToken[] { "", "999999", 210315, JValue.CreateNull(), new JArray(Alien), new JObject() })
        {
            h.Block(Set(bad), "invalid look");
            h.Block(Equip(bad), "invalid collectible");
        }
        foreach (var id in new[] { "whale", "hub", "hula", "haven_crumbpod", "NONE" }) h.Block(Equip(id), "not owned");
        h.Block(Equip("none", "interceptor"), "owned but inactive hull");
        var rejected = Done(h.Send(Equip("none")));
        rejected["err"] = true;
        h.Receive(rejected);
        Check(s.CommandError && !s.PendingRequest && s.Dashboard("fighter") == "crumbpod", "failed equip can retry");
        var request = Set(Robot);
        request["pilotConfirmed"] = true;
        request["cid"] = "stale";
        string cid = h.Send(request, Set(Robot));
        Check(cid != "stale" && s.PilotLook == Default, "host owns cid and profile");
        h.Block(Equip("none"), "single station lane");
        var p = Profile(Robot, true);
        h.Receive(Prof(p));
        h.Receive(Done(cid));
        Check(!s.CommandError && s.PilotLook == Robot && s.Dashboard("fighter") == "crumbpod"
            && !PilotStyle.Owns(s.GuideProfile, "whale"), "docked appearance update, no grants");
        p["dashboardOwned"] = new JArray("crumbpod", "whale", "hub", "hula"); // synthetic entitlements only
        p["dashboardByHull"]["interceptor"] = "none";
        h.Receive(Prof(p));
        foreach (string id in new[] { "whale", "hub", "hula", "crumbpod", "none" })
        {
            string previous = s.Dashboard("fighter");
            var equip = Equip(id);
            equip["dashboardOwned"] = new JArray(id);
            string next = h.Send(equip, Equip(id));
            h.Receive(Done(cid));
            Check(s.PendingCid == next && s.Dashboard("fighter") == previous, "no speculative equip " + id);
            p["dashboardByHull"]["fighter"] = id;
            h.Receive(Prof(p));
            Check(s.PendingRequest && s.Dashboard("fighter") == id && s.Dashboard("interceptor") == "none"
                && s.TradeSequence == 4 && s.PilotLook == Robot, "isolated equip " + id);
            h.Receive(Done(next));
            cid = next;
        }
        h.Disconnect();
        h.Receive(Welcome(p));
        h.Route();
        Check(s.Dashboard("fighter") == "none", "reload explicit removal");
        Dock(h);
        var old = Profile();
        old["tradeSeq"] = 3;
        h.Receive(Prof(old));
        Check(s.PilotConfirmed && s.PilotLook == Robot && s.Dashboard("fighter") == "none", "older snapshot ignored");
        p["lo"]["hull"] = "interceptor";
        h.Receive(Prof(p));
        h.Receive(Events(new JArray("lo", 1, p["lo"])));
        h.Block(Equip("whale"), "old active hull after swap");
        string swapped = h.Send(Equip("hub", "interceptor"));
        p["dashboardByHull"]["interceptor"] = "hub";
        h.Receive(Prof(p));
        h.Receive(Done(swapped));
        Check(s.Dashboard("interceptor") == "hub" && s.Dashboard("fighter") == "none" && s.PilotLook == Robot,
            "hull swap preserves pilot and other hull's explicit removal");
        h.Receive(Events(new JArray("lo", 1, JObject.Parse("{hull:'fighter'}"))));
        var fresh = LegacyProfile();
        h.Receive(Prof(fresh));
        Check(!s.PilotConfirmed && s.PilotLook == Default && s.Dashboard("fighter") == "crumbpod",
            "fresh full profile cannot inherit cosmetic fields");
        h.Block(Equip("whale"), "no inherited grants");
        fresh["owned"]["hull"] = new JArray("interceptor");
        h.Receive(Prof(fresh));
        h.Block(Equip("none"), "malformed profile has active but unowned hull");
    }

    static int Main()
    {
        try
        {
            Capabilities();
            Profiles();
            Accounts();
            NamingAndSetup(false);
            NamingAndSetup(true);
            Interruptions();
            LiveAndRemote();
            DockedCommands();
            Console.WriteLine("PASS " + count + " Core pilot-style assertions: protocol, setup, reconnect, remote looks and dashboard");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("After " + count + " passing assertions: " + ex);
            return 1;
        }
    }
}
