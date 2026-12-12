using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Social8Main
{
    static int checks;
    static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception(why); }
    static void Reject(Action run, string why)
    {
        bool rejected = false;
        try { run(); } catch (FormatException) { rejected = true; }
        Check(rejected, why);
    }
    static JObject Obj(string json) => JObject.Parse(json);
    static void Main(string[] args)
    {
        var oracle = JObject.Parse(File.ReadAllText(args[0]));
        Check((string)oracle["source"] == "executed server.js partyCode/partyState/handle social", "source executed");
        using (var seven = new Session("http://127.0.0.1:19182", 6))
            Check(seven.RequestedMinor == 6, "1.6 unchanged");
        using (var mining = new Session("http://127.0.0.1:19182", 7))
            Check(mining.RequestedMinor == 7, "real mining 1.7 request retained");
        using (var s = new Session("http://127.0.0.1:19182", 8))
        {
            s.Generation = 2; s.Connected = true;
            var g = new Game(s, VerifiedFitCatalog.Hash);
            var welcome = (JObject)((JArray)JObject.Parse(File.ReadAllText(args[1]))["frames"])
                .First(x => (string)x["message"]?["t"] == "welcome")["message"].DeepClone();
            welcome["pid"] = "alpha";
            welcome["protocol"] = Obj("{\"name\":\"qub3-native\",\"major\":1,\"minor\":8,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\",\"sector-social\"]}");
            welcome["protocol"]["catalogHash"] = VerifiedFitCatalog.Hash;
            Check(Session.SocialWelcome(welcome) && !Session.FishingWelcome(welcome), "1.8 exact features; never accepted as 1.6");
            foreach (var feature in (JArray)welcome["protocol"]["features"])
            {
                var bad = (JObject)welcome.DeepClone();
                ((JArray)bad["protocol"]["features"]).First(x => (string)x == (string)feature).Remove();
                Check(!Session.SocialWelcome(bad), "Session rejects missing exact " + feature);
            }
            foreach (int minor in new[] { 6, 7, 9 })
            {
                var wrong = (JObject)welcome.DeepClone(); wrong["protocol"]["minor"] = minor;
                Check(!Session.SocialWelcome(wrong), "wrong 1." + minor + " welcome cannot grant social");
            }
            var wrongModeration = (JObject)welcome.DeepClone(); wrongModeration["chatDisabled"] = "false";
            Check(!Session.SocialWelcome(wrongModeration), "wrong moderation variant cannot grant social");
            var miningWelcome = (JObject)welcome.DeepClone();
            miningWelcome["protocol"]["minor"] = 7;
            ((JArray)miningWelcome["protocol"]["features"]).First(x => (string)x == "sector-social").Remove();
            Check(Session.MiningWelcome(miningWelcome) && !Session.SocialWelcome(miningWelcome),
                "exact7 mining enabled without invented social8");
            using (var minedSession = new Session("http://127.0.0.1:19182", 7))
            {
                minedSession.Generation = 1; minedSession.Connected = true;
                var minedGame = new Game(minedSession, VerifiedFitCatalog.Hash);
                minedSession.Incoming.Enqueue(new InboundFrame(1, miningWelcome)); minedGame.Pump(1);
                Check(minedGame.MiningSupported && minedGame.FishingSupported && !minedGame.Social.Supported
                    && !minedGame.Fatal && !minedGame.SendSocial("pcreate"),
                    "Game7 true mining without social command authority");
                var noMining7 = (JObject)miningWelcome.DeepClone();
                ((JArray)noMining7["protocol"]["features"]).First(x => (string)x == "mining-intent").Remove();
                Check(!Session.MiningWelcome(noMining7), "Game7 false mining flag is rejected");
            }
            s.Incoming.Enqueue(new InboundFrame(1, Obj("{\"t\":\"party\",\"code\":null}"))); // stale
            s.Incoming.Enqueue(new InboundFrame(2, welcome)); g.Pump(1);
            Check(g.Social.Supported && g.MiningSupported && g.FishingSupported && !g.Fatal && !g.Social.ChatDisabled, "actual Game accepts exact 1.8 social+mining+fishing welcome");
            Check(!g.SendSocial("chat", "pre-match") && !g.SendSocial("pinvite", pilotId: 2), "no pre-match chat/invite");
            Check(g.SendSocial("pcreate") && !g.SendSocial("ready") && !g.SendSocial("queue"), "only original party commands");
            var beta = new NativeSocial(); beta.Negotiate(true, new JValue(false), "beta");
            var alpha = g.Social;
            bool sawChat = false, sawInvite = false, sawParty = false, sawLeave = false;
            int deliveries = 0;
            foreach (var delivered in (JArray)oracle["received"])
            {
                var frame = (JObject)delivered["message"];
                var model = (string)delivered["to"] == "Alpha" ? alpha : beta;
                model.Accept(frame, 10 + deliveries * .01);
                deliveries++;
                switch ((string)frame["t"])
                {
                    case "chat":
                        sawChat = true;
                        Check(model.Lines[model.Lines.Count - 1].Text == (string)frame["msg"]
                            && model.Lines[model.Lines.Count - 1].From == (string)frame["from"], "plain source text/order");
                        break;
                    case "pinv":
                        sawInvite = true;
                        Check(model.InvitationCode == (string)frame["code"] && model.InvitationFrom == "Alpha", "source invite"); break;
                    case "party":
                        if (frame["code"].Type == JTokenType.Null)
                        { sawLeave = true; Check(model.Code == null && model.Members.Count == 0, "authoritative leave"); }
                        else
                        { sawParty = true; Check(model.Code == (string)frame["code"] && model.Members.Count == ((JArray)frame["members"]).Count,
                            "authoritative party membership"); }
                        break;
                }
            }
            Check(sawChat && sawInvite && sawParty && sawLeave && deliveries >= 12, "all original cases");
            Check(alpha.Code == (string)oracle["code"] && beta.Code == null, "party leader after leave");
            beta.Expire(50); Check(beta.InvitationCode == null && beta.Lines.Count == 0, "original expiry caps");
            for (int i = 0; i < 12; i++) alpha.Accept(Obj("{\"t\":\"chat\",\"from\":\"Pilot\",\"id\":1,\"msg\":\"x\",\"bot\":1}"), 60 + i);
            Check(alpha.Lines.Count == 8 && alpha.Lines[0].Bot, "8 lines and original integer bot variant");
            var browser = (JArray)oracle["browserPlainLines"];
            Check(browser.Count == 8 && (string)browser[7] == "<pilot>&:  literal <b>& </b>",
                "source-executed browser text nodes preserve literal markup and cap");
            alpha.Accept(Obj("{\"t\":\"hubpilots\",\"pilots\":[{\"id\":12,\"name\":\"Beta\",\"available\":true}]}"), 80);
            Check(!alpha.Command("pinvite", null, 11, true, "hub", out _)
                && alpha.Command("pinvite", null, 12, true, "hub", out var inviteWire)
                && (int)inviteWire["id"] == 12, "only server presence is inviteable");
            Check(!alpha.Command("chat", "", 0, true, "hub", out _)
                && alpha.Command("chat", "  " + new string('a', 160), 0, true, "hub", out var textWire)
                && ((string)textWire["msg"]).Length == 140, "source outbound cap");
            Reject(() => alpha.Accept(Obj("{\"t\":\"party\",\"code\":\"ABCDE\",\"max\":10,\"lead\":true,\"members\":[]}"), 90), "empty party");
            Reject(() => alpha.Accept(Obj("{\"t\":\"chat\",\"from\":\"a\",\"id\":true,\"msg\":\"x\"}"), 90), "wrong chat id variant");
            Reject(() => alpha.Accept(Obj("{\"t\":\"pinv\",\"from\":\"a\",\"code\":\"BAD!X\"}"), 90), "wrong invite code");
            var wrongOwner = (JObject)oracle["received"][0]["message"].DeepClone();
            wrongOwner["members"][0]["pid"] = "forged";
            Reject(() => alpha.Accept(wrongOwner, 90), "party cannot omit own pilot");
            wrongOwner["members"][0]["pid"] = "alpha";
            wrongOwner["lead"] = false;
            Reject(() => alpha.Accept(wrongOwner, 90), "leader flag must match own member");
            Check(alpha.Code == (string)oracle["code"], "malformed frame cannot replace party");
            // Fail closed through ACTUAL Game.Pump on current-generation malformed frame.
            s.Incoming.Enqueue(new InboundFrame(1, Obj("{\"t\":\"party\",\"code\":null}")));
            g.Pump(100); Check(g.Social.Code != null, "stale party leave discarded");
            s.Incoming.Enqueue(new InboundFrame(2, Obj("{\"t\":\"party\",\"code\":\"BAD!X\"}")));
            g.Pump(101); Check(g.Fatal && !g.Social.Supported && g.Social.Code == null, "current-generation malformed party closes session");
        }
        using (var s = new Session("http://127.0.0.1:19182", 8))
        {
            s.Generation = 2; s.Connected = true;
            var g = new Game(s);
            // A generation change invalidates all accepted party/chat facts before later envelopes.
            var w = Obj("{\"t\":\"welcome\",\"pid\":\"alpha\",\"chatDisabled\":true,\"protocol\":{\"name\":\"qub3-native\",\"major\":1,\"minor\":8,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\",\"sector-social\"]},\"prof\":{\"callsign\":\"Alpha\"}}");
            s.Incoming.Enqueue(new InboundFrame(2, w)); g.Pump(1);
            Check(g.Social.Supported && g.Social.ChatDisabled && !g.SendSocial("chat", "no"), "moderation flag from welcome");
            s.Incoming.Enqueue(new InboundFrame(2, (JObject)oracle["received"][0]["message"].DeepClone()));
            g.Pump(2); Check(g.Social.Code == (string)oracle["code"], "server party while not playing");
            s.Generation = 3;
            s.Incoming.Enqueue(new InboundFrame(2, Obj("{\"t\":\"party\",\"code\":null}")));
            g.Pump(3); Check(!g.Social.Supported && g.Social.Code == null, "generation reset discards party");
        }
        // A numeric high minor or missing exact feature is not a social permission.
        foreach (var removed in new[] { "sector-social", "mining-intent", "fishing-intent" })
        {
            using (var s = new Session("http://127.0.0.1:19182", 8))
            {
                s.Generation = 1; s.Connected = true;
                var g = new Game(s, VerifiedFitCatalog.Hash);
                var w = Obj("{\"t\":\"welcome\",\"pid\":\"p\",\"chatDisabled\":false,\"protocol\":{\"name\":\"qub3-native\",\"major\":1,\"minor\":8,\"features\":[\"hub-flight\",\"account-cookie\",\"world-chunks\",\"ack-replay\",\"hub-docking\",\"hub-services\",\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\",\"mining-intent\",\"sector-social\"]},\"prof\":{\"callsign\":\"Pilot\"}}");
                var features = (JArray)w["protocol"]["features"]; features.First(x => (string)x == removed).Remove();
                s.Incoming.Enqueue(new InboundFrame(1, w)); g.Pump(1);
                Check(g.Fatal && !g.Social.Supported && !g.SendSocial("pcreate"), "missing " + removed + " fails closed: fatal=" + g.Fatal + ", social=" + g.Social.Supported + ", note=" + g.Note + ", fault=" + g.ProtocolFault);
            }
        }
        Console.WriteLine("social8 actual installed-all-Core checks: " + checks);
    }
}
