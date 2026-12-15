// Actual all-Core Game/Session and AccountNaming, in-memory synthetic frames only.
using System;
using System.Collections.Concurrent;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

static class Checks
{
    static void Eq(bool condition, string label) { if (!condition) throw new Exception("FAIL " + label); }
    static JObject Welcome(string user = "tester", bool named = false, bool capability = true)
    {
        return new JObject {
            ["t"]="welcome", ["pid"]="synthetic-pilot",
            ["protocol"]=new JObject {
                ["name"]="qub3-native",["major"]=1,["minor"]=2,
                ["features"]=new JArray("hub-flight","account-cookie","world-chunks","ack-replay","hub-docking","hub-services",
                    capability ? "account-naming" : "old-server-feature")
            },
            ["acct"]=new JObject { ["user"]=user,["named"]=named },
            ["prof"]=new JObject { ["callsign"]="Old Pilot",["named"]=named }
        };
    }
    // Compose the original 1.12 welcome's complete inherited feature set with
    // an authenticated unnamed account; a minor-2-only test misses this seam.
    static JObject TutorialWelcome(bool named = false)
    {
        var m = Welcome(named:named);
        var p = (JObject)m["protocol"];
        p["minor"] = 12;
        p["features"] = new JArray("hub-flight", "account-cookie", "world-chunks", "ack-replay",
            "hub-docking", "hub-services", "account-naming", "sector-travel", "combat-fire",
            "skill-requests", "fishing-intent", "mining-intent", "sector-social", "competitive-match",
            "salvage-intent", "race-intent", "tutorial-intent");
        m["chatDisabled"] = false;
        return m;
    }
    static JObject Reply(bool ok, string user="tester", string name="New Pilot") =>
        new JObject { ["t"]="pname",["ok"]=ok,
            ["acct"]=new JObject { ["user"]=user,["named"]=ok },
            ["prof"]=new JObject { ["callsign"]=name,["named"]=ok } };
    static void In(Session s, Game g, JObject message, int gen)
    {
        s.Incoming.Enqueue(new InboundFrame(gen,message));
        g.Pump(0);
    }
    static void Main()
    {
        using (var session=new Session("http://127.0.0.1:1/"))
        {
            session.Connected=true; // never starts socket or HTTP
            var game=new Game(session,null,"tester");
            AccountNameOutcome accepted=AccountNameOutcome.None;
            int events=0;
            game.PilotNameAccepted += outcome => {accepted=outcome;events++;};
            In(session,game,Welcome(),0);
            Eq(!game.Fatal && game.Welcomed && game.NameSupported && game.NameRequired && !game.NameConfirmed,"unnamed welcome admitted");
            var outgoing=(ConcurrentQueue<string>)typeof(Session).GetField("outgoing",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session);
            Eq(outgoing.IsEmpty,"unnamed welcome must not send refused sector");
            Eq(game.TryNamePilot(" New Pilot! ") && game.NamePending && !game.NameConfirmed,"request stays pending");
            string wire=null;
            while (outgoing.TryDequeue(out string sent)) wire=sent;
            Eq(wire != null && (string)JObject.Parse(wire)["t"]=="pname" && (string)JObject.Parse(wire)["callsign"]==" New Pilot! ","only existing authenticated Session sends original request");
            In(session,game,Reply(true,"other"),0);
            Eq(game.NamePending && !game.NameConfirmed && events==0,"other account cannot grant naming");
            In(session,game,Reply(true,"tester","Different"),0);
            Eq(game.NamePending && !game.NameConfirmed && events==0,"stale request name cannot grant naming");
            In(session,game,Reply(true),-1);
            Eq(game.NamePending && events==0,"old generation cannot grant naming");
            In(session,game,Reply(false,"tester","Old Pilot"),0);
            Eq(!game.NamePending && game.NameRequired && accepted==AccountNameOutcome.Refused && events==1,"collision leaves unnamed");
            Eq(outgoing.IsEmpty,"collision does not route early");
            Eq(game.TryNamePilot(" New Pilot! "),"retry after collision");
            In(session,game,Reply(true),0);
            Eq(!game.NameRequired && game.NameConfirmed && !game.NamePending && game.Callsign=="New Pilot" && events==2 && accepted==AccountNameOutcome.Named,"accepted current receipt names pilot");
            Eq(outgoing.TryDequeue(out string retryName) && (string)JObject.Parse(retryName)["t"]=="pname", "retry is a name request");
            Eq(outgoing.TryDequeue(out string route) && (string)JObject.Parse(route)["t"]=="sector"
                && (string)JObject.Parse(route)["s"]=="hub" && outgoing.IsEmpty,
                "accepted name sends exactly one original hub route");
            In(session,game,Reply(true),0);
            Eq(events==2 && outgoing.IsEmpty,"duplicate success cannot route twice");
        }
        using (var session=new Session("http://127.0.0.1:1/"))
        {
            session.Connected=true;
            var game=new Game(session,null,"tester");
            var mixed=Welcome(named:true);
            mixed["prof"]["named"]=false;
            In(session,game,mixed,0);
            Eq(game.NameRequired && !game.NameConfirmed && game.NameSupported,
                "named account plus unnamed pilot still requires server naming");
        }
        using (var session=new Session("http://127.0.0.1:1/"))
        {
            session.Connected=true;
            var game=new Game(session,null,"tester");
            In(session,game,Welcome(capability:false),0);
            Eq(game.NameRequired && !game.NameSupported && !game.TryNamePilot("New Pilot")
                && ((ConcurrentQueue<string>)typeof(Session).GetField("outgoing",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session)).IsEmpty,
                "older server remains browser-only without rejected early sector");
        }
        using (var session=new Session("http://127.0.0.1:1/"))
        {
            session.Connected=true;
            var game=new Game(session,null,"tester");
            In(session,game,Welcome(named:true),0);
            var queue=(ConcurrentQueue<string>)typeof(Session).GetField("outgoing",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(session);
            Eq(queue.TryDequeue(out string route) && (string)JObject.Parse(route)["t"]=="sector" && queue.IsEmpty,
                "already named welcome preserves one immediate route");
        }
        using (var session=new Session("http://127.0.0.1:1/"))
        {
            session.Connected=true;
            var game=new Game(session,null,"tester");
            In(session,game,Welcome(user:"other"),0);
            Eq(game.Fatal && !game.NameConfirmed,"cookie/account mismatch fails closed");
        }
        using (var session=new Session("http://127.0.0.1:1/"))
        {
            session.Connected=true;
            var game=new Game(session,null,"tester");
            In(session,game,Welcome(),0);
            Eq(game.TryNamePilot("New Pilot"),"first-generation request");
            session.Generation=1;
            game.Pump(0);
            Eq(!game.NamePending && !game.NameConfirmed && !game.NameSupported && !game.TryNamePilot("New Pilot"),"reconnect clears old name intent");
            In(session,game,Reply(true),0);
            Eq(!game.NameConfirmed,"stale generation dropped after reconnect");
        }
        foreach (var kind in new [] { "signin", "ban", "malformed" })
        using (var session = new Session("http://127.0.0.1:1/"))
        {
            session.Connected = true;
            var game = new Game(session, null, "tester");
            var form = new NativeAccountUI { Current = NativeAccountUI.Form.Password,
                Password = "synthetic-secret", OldPassword = "synthetic-secret" };
            int accepted = 0;
            game.AccountRefusalAccepted += problem => { accepted++; form.PresentServerRefusal(problem); };
            var msg = new JObject { ["t"]="refused",
                ["msg"]="This pilot is banned: synthetic-private-reason." };
            if (kind == "signin") { msg["kind"] = "signin"; msg["ban"] = JValue.CreateNull(); }
            if (kind == "ban") msg["ban"] = new JObject {
                ["reason"]="synthetic-private-reason",["until"]=0 };
            if (kind == "malformed") msg["ban"] = new JObject {
                ["reason"]=new JArray("synthetic-private-reason"),["until"]=0 };
            In(session,game,msg,0);
            Eq(game.Fatal && !game.Note.Contains("synthetic-private-reason")
                && !form.Message.Contains("synthetic-private-reason"), "refusal never displays raw private reason " + kind);
            Eq(kind == "signin" ? accepted==1 && game.RefusalProblem==AccountServerProblem.SignInRequired
                && form.Current==NativeAccountUI.Form.SignIn && form.Password==""
                : kind == "ban" ? accepted==1 && game.RefusalProblem==AccountServerProblem.PilotBanned
                    && form.Message.Contains("banned") && form.OldPassword==""
                : accepted==0 && game.RefusalProblem==AccountServerProblem.None,
                "typed refusal only on exact accepted envelope " + kind);
        }
        // Existing source 1.12 tutorial/writer gates must coexist with current
        // account identity and the server's no-sector-until-named rule.
        foreach (var named in new[] { false, true })
        using (var session = new Session("http://127.0.0.1:1/", 12))
        {
            session.Connected = true; // no transport opened
            var game = new Game(session, null, "tester");
            var outbox = (ConcurrentQueue<string>)typeof(Session)
                .GetField("outgoing", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
            In(session, game, TutorialWelcome(named), 0);
            Eq(game.Welcomed && game.TutorialSupported && game.RaceSupported
                && game.SalvageSupported && game.CompetitiveSupported && game.Social.Supported
                && game.FishingSupported && game.MiningSupported && game.NameSupported,
                "current exact tutorial12 and naming capabilities survive account welcome");
            if (named)
                Eq(game.NameConfirmed && !game.NameRequired && outbox.TryDequeue(out string initial)
                    && (string)JObject.Parse(initial)["t"] == "sector" && outbox.IsEmpty,
                    "named tutorial account routes exactly once");
            else
            {
                Eq(game.NameRequired && !game.NameConfirmed && outbox.IsEmpty,
                    "unnamed tutorial account never sends refused early sector");
                Eq(game.TryNamePilot("New Pilot"), "unnamed tutorial account requests current name");
                In(session, game, Reply(true), 0);
                Eq(game.NameConfirmed && game.TutorialSupported
                    && outbox.TryDequeue(out string name) && (string)JObject.Parse(name)["t"] == "pname"
                    && outbox.TryDequeue(out string route) && (string)JObject.Parse(route)["t"] == "sector"
                    && outbox.IsEmpty, "accepted tutorial account routes after matching name exactly once");
                In(session, game, Reply(true), 0);
                Eq(outbox.IsEmpty, "duplicate tutorial pname cannot route twice");
            }
        }
        Console.WriteLine("PASS actual all-Core naming welcome, cookie identity, current generation, post-name route, safe refusal, collision, stale receipt and reconnect guards");
    }
}
