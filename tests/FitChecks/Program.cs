using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int n;

    static void Yes(bool v, string label)
    {
        if (!v)
            throw new Exception("FAIL: " + label);
        n++;
    }

    static JObject Copy(JToken v) => (JObject)v.DeepClone();

    static JObject Frame(string type, JObject profile) =>
        new JObject { ["t"] = type, ["prof"] = profile };

    static JObject Protocol(string hash) =>
        new JObject
        {
            ["name"] = "qub3-native",
            ["major"] = 1,
            ["minor"] = 2,
            ["features"] = new JArray("hub-docking", "hub-services"),
            ["catalogHash"] = hash,
        };

    static JObject Welcome(
        JObject p,
        string hash = "5226c7ee24f0055999e4fc8ecaf188d3974025b475e134e772d730df615c05aa",
        string id = "pilot-a"
    ) =>
        new JObject
        {
            ["t"] = "welcome",
            ["pid"] = id,
            ["prof"] = p,
            ["protocol"] = Protocol(hash),
        };

    static void Fit(Game g, string slot, string id, string name, bool verified)
    {
        var item = g.Fitted.Get(slot);
        Yes(
            item != null && item.Id == id && item.Name == name && item.VerifiedCatalog == verified,
            "fit " + slot + " = " + id
        );
    }

    static bool Rejected(JObject msg, JObject p)
    {
        using var s = new Session("http://localhost:1/");
        var g = new Game(s, (string)p["hash"]);
        var prof = Copy(p["profile"]);
        g.Accept(Welcome(prof), 0);
        try
        {
            g.Accept(msg, 1);
            return false;
        }
        catch (FormatException)
        {
            return true;
        }
    }

    static void Main(string[] args)
    {
        var oracle = JObject.Parse(
            File.ReadAllText(args.Length > 0 ? args[0] : "native/fixtures/fit-profile.json")
        );
        var hash = (string)oracle["hash"];
        using var s = new Session("http://localhost:1/");
        var g = new Game(s, hash);
        Yes(!g.Fitted.HasAcceptedProfile && g.Fitted.Get("gun1") == null, "prewelcome UNKNOWN");
        // No permissions or metadata from ship loadout, vault possession, or snapshot flags.
        var baseProfile = Copy(oracle["profile"]);
        baseProfile["vault"]["rig1"] = 9;
        g.Accept(Welcome(baseProfile), 0);
        Yes(g.Fitted.HasAcceptedProfile, "received exact original server pubProf.fit");
        foreach (string slot in (JArray)oracle["slots"])
        {
            string id = (string)baseProfile["fit"][slot];
            Fit(g, slot, id, (string)oracle["names"][id][0], true);
        }
        Yes(
            (string)oracle["effective"]["wep"] != (string)baseProfile["lo"]["wep"],
            "mounted effective gun differs from profile lo"
        );
        baseProfile["fit"]["tool"] = "cargo1";
        Fit(g, "tool", "rig1", (string)oracle["names"]["rig1"][0], true); // original input detached
        var cg = Copy(oracle["profile"]);
        cg["t"] = "cg";
        cg["fit"] = new JObject
        {
            ["tool"] = JValue.CreateNull(),
            ["gun2"] = "unknown-future-item",
        };
        g.Accept(cg, 1);
        Fit(g, "tool", null, "Empty", true);
        Fit(g, "gun2", "unknown-future-item", "unknown-future-item", false);
        Yes(
            g.Fitted.Get("mod") == null
                && g.Fitted.Get("util") == null
                && g.Fitted.Get("gun1") == null,
            "omitted cg slots UNKNOWN rather than EMPTY"
        );
        var without = Copy(oracle["profile"]);
        without.Remove("fit");
        g.Accept(Frame("prof", without), 2);
        Yes(
            !g.Fitted.HasAcceptedProfile && g.Fitted.Get("tool") == null,
            "absent full profile fit UNKNOWN, not retained"
        );
        // A wrong-slot or unrecognized ID stays a raw profile ID, never a named/usable module.
        var badSlotProfile = Copy(oracle["profile"]);
        badSlotProfile["fit"] = new JObject { ["tool"] = "cargo1" };
        g.Accept(Frame("prof", badSlotProfile), 2.5);
        Fit(g, "tool", "cargo1", "cargo1", false);
        Yes(
            g.Fitted.Get("gun1") == null && g.Fitted.Get("gun2") == null,
            "ship weapon loadout and vault possession never fill absent profile gun slots"
        );
        var defaults = Copy(oracle["defaults"]);
        g.Accept(Frame("prof", defaults), 3);
        foreach (string slot in (JArray)oracle["slots"])
            Fit(g, slot, null, "Empty", true);
        // cg missing fit cannot erase an already accepted profile; other station metadata is irrelevant.
        var partial = Copy(oracle["profile"]);
        partial["t"] = "cg";
        partial.Remove("fit");
        g.Accept(partial, 4);
        Fit(g, "gun1", null, "Empty", true);
        var named = Copy(oracle["profile"]);
        named["fit"] = new JObject { ["mod"] = "wtune1" };
        g.Accept(
            new JObject
            {
                ["t"] = "pname",
                ["ok"] = false,
                ["prof"] = named,
            },
            5
        );
        Fit(g, "mod", null, "Empty", true);
        g.Accept(
            new JObject
            {
                ["t"] = "pname",
                ["ok"] = true,
                ["prof"] = named,
            },
            6
        );
        Fit(g, "mod", "wtune1", "Weapon Tuning Kit I", true);
        g.Accept(
            new JObject
            {
                ["t"] = "tutdone",
                ["ok"] = true,
                ["prof"] = defaults,
            },
            7
        );
        Fit(g, "mod", null, "Empty", true);
        g.Accept(new JObject { ["t"] = "left", ["prof"] = named }, 8);
        Fit(g, "mod", "wtune1", "Weapon Tuning Kit I", true);
        var missingWelcome = Copy(oracle["profile"]);
        missingWelcome.Remove("fit");
        g.Accept(Welcome(missingWelcome), 8.5);
        Yes(
            !g.Fitted.HasAcceptedProfile && g.Fitted.Get("tool") == null,
            "same-pilot welcome missing fit is UNKNOWN, no inherited gear"
        );
        // Same identity welcome is authoritative, no stale fit even without generation change.
        g.Accept(Welcome(defaults), 9);
        Fit(g, "mod", null, "Empty", true);
        // Actual disconnect reset boundary; reconnect to same pilot accepts new server metadata.
        g.Pump(10);
        Yes(!g.Fitted.HasAcceptedProfile, "disconnected identity cleared");
        g.Accept(Welcome(named), 11);
        Fit(g, "mod", "wtune1", "Weapon Tuning Kit I", true);
        g.Accept(Welcome(defaults, hash, "pilot-b"), 12);
        Yes(g.Fatal && !g.Fitted.HasAcceptedProfile, "different pilot refused and fit cleared");
        using var s2 = new Session("http://localhost:1/");
        var other = new Game(s2, "not-the-installed-catalog");
        other.Accept(Welcome(Copy(oracle["profile"])), 0);
        Fit(other, "gun1", "rpod1", "rpod1", false);
        using var s3 = new Session("http://localhost:1/");
        var differentServer = new Game(s3, hash);
        differentServer.Accept(Welcome(Copy(oracle["profile"]), "not-the-server-catalog"), 0);
        Fit(differentServer, "gun1", "rpod1", "rpod1", false);
        var bad = Copy(oracle["profile"]);
        bad["fit"]["gun1"] = true;
        Yes(Rejected(Frame("prof", bad), oracle), "malformed bool fit rejected");
        foreach (
            JToken badSlot in new JToken[] { new JArray("rig1"), new JValue(3), new JValue("") }
        )
        {
            bad = Copy(oracle["profile"]);
            bad["fit"]["tool"] = badSlot;
            Yes(
                Rejected(Frame("prof", bad), oracle),
                "malformed typed fit slot rejected " + badSlot.Type
            );
        }
        bad = Copy(oracle["profile"]);
        bad["fit"] = JValue.CreateNull();
        Yes(Rejected(Frame("prof", bad), oracle), "explicit null fit object rejected");
        bad = Copy(oracle["profile"]);
        bad["fit"]["gun2"] = new JObject();
        bad["t"] = "cg";
        Yes(Rejected(bad, oracle), "malformed cg consumed fit rejected");
        using var s4 = new Session("http://localhost:1/");
        var pumpGame = new Game(s4, hash);
        pumpGame.Pump(0); // initialize the actual Session generation before welcome
        pumpGame.Accept(Welcome(Copy(oracle["profile"])), 0);
        s4.Connected = true; // feed the real Session queue, without opening a socket
        bad = Copy(oracle["profile"]);
        bad["fit"]["tool"] = false;
        bad["t"] = "cg";
        s4.Incoming.Enqueue(new InboundFrame(s4.Generation, bad));
        pumpGame.Pump(15);
        Yes(
            pumpGame.Fatal
                && !pumpGame.Fitted.HasAcceptedProfile
                && pumpGame.ProtocolFault.StartsWith("cg"),
            "malformed queued fit fails closed and resets on real Pump"
        );
        Yes(
            typeof(IFittedFitView).GetMethod("AcceptProfileFit") == null,
            "consumer surface cannot author fit"
        );
        Console.WriteLine(
            "PASS " + n + " actual Core/netstandard source-derived fit ingress checks"
        );
    }
}
