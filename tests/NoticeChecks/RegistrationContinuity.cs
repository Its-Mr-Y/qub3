using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.NoticeAssist;
using Qub3.UnityClient;

// This test replays original JS writer output through installed Game + bridge.
// No production socket, JS game runtime or private account/ship data.
static class RegistrationContinuity
{
    static void Need(bool ok, string label) => Program.Need(ok, label);
    static SourceNoticeSnapshot Current(NativeSourceNoticeBridge bridge)
    {
        Need(bridge.TrySnapshot(out var snap), "registered same-life owner remains current");
        return snap;
    }
    public static void Run()
    {
        string file = Environment.GetEnvironmentVariable("QUB3_REGISTRATION_ORACLE");
        if (file == null || !File.Exists(file)) throw new Exception("Missing original registration oracle");
        var source = JObject.Parse(File.ReadAllText(file));
        var messages = (JArray)source["messages"];
        Need((bool)source["browserExistingOwnAddIgnored"], "browser duplicate add is a no-op");
        Need(messages.Count == 4 && (string)messages[0]["t"] == "match"
            && (string)messages[1]["t"] == "nw" && (string)messages[2]["t"] == "nw"
            && (string)messages[3]["t"] == "e", "original registration wire ordering");
        using var f = new Fixture();
        var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
        f.Game.WorldLoading += bridge.Retire;
        f.Game.MatchAccepted += () => bridge.Match(10);
        f.Game.OwnRegistrationAccepted += bridge.OwnRegistration;
        f.Game.NoticeAccepted += (text, loss, match, now) => bridge.Accepted(text, loss, match, now);
        foreach (JObject m in messages) f.Put((JObject)m.DeepClone());
        Need(f.Game.Predictor.Spawn == 1 && f.Game.Ships[f.Game.You].ScopeSpawn == 1,
            "authoritative own spawn unchanged by duplicate registration");
        Need(bridge.DiagnosticFacts().Current, "bridge remains bound after source same-life own add");
        f.Put(new JObject { ["t"]="note", ["msg"]="cargo hold full" });
        var deadline = Current(bridge).NoteUntilMilliseconds;
        Need(Current(bridge).BigText == "cargo hold full", "accepted warning after repeated own add");
        bridge.Frame(10.69);
        Need(Current(bridge).CenterBig == "", "deferred arrival not rescheduled earlier");
        bridge.Frame(10.7);
        Need(Current(bridge).CenterBig == "The Hub", "original one-shot arrival survives repeated own add");
        Need(Current(bridge).NoteUntilMilliseconds == deadline, "registration does not reset accepted warning");
        f.Put(new JObject { ["t"]="note", ["msg"]="cargo hold full" });
        Need(Current(bridge).NoteUntilMilliseconds > deadline,
            "same text after registration is another accepted publication");
        f.Self(1, 0); // actual admitted own m; no scope reset or arrival restart
        f.Events(new JArray("add", Fixture.Info(2, 11))); // synthetic known enemy for death test
        f.Events(new JArray("k", 2, 1));
        f.Snapshot(false);
        bridge.Frame(11);
        Need(bridge.DeathCenterAdmitted && Current(bridge).CenterBig == "Destroyed",
            "admitted death writer after repeated same-life own registration");
        bridge.Frame(11.05);
        Need(bridge.DeathCenterAdmitted && Current(bridge).CenterBig == "Destroyed",
            "repeated dead writer keeps scoped actor and center");
        f.Spawn(1, 3);
        f.Self(3, 0);
        bridge.Frame(11.1);
        Need(bridge.HasCurrentNotice && !bridge.DeathCenterAdmitted,
            "accepted new spawn retains match writer, clears death, not old arrival");
        RejectUnpublishedOrStale();
    }

    static void RejectUnpublishedOrStale()
    {
        // Game has a private admitted own actor; replacing the public dictionary alone
        // is not an accepted registration, even if ID and all typed scope fields match.
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            var prior = f.Game.Ships[f.Game.You];
            var clone = new RemoteShip { Id = prior.Id, ScopeGeneration = prior.ScopeGeneration,
                ScopeWorldEpoch = prior.ScopeWorldEpoch, ScopeMid = prior.ScopeMid,
                ScopeSpawn = prior.ScopeSpawn };
            f.Game.Ships[f.Game.You] = clone;
            bridge.OwnRegistration(prior, clone); // unpublished; must not follow public dictionary
            Need(!bridge.HasCurrentNotice && !bridge.DiagnosticFacts().ActorReferenceEqual,
                "unpublished identical identity cannot repair notice owner");
            bridge.Frame(10.1);
            Need(!bridge.DiagnosticFacts().Bound, "unpublished replacement retires on Frame");
            f.Game.Ships[f.Game.You] = prior; // A -> manual B -> A cannot reuse retired writer
            Need(!bridge.HasCurrentNotice, "observed stale owner ABA cannot resurrect retired notice");
            f.Game.Ships[f.Game.You] = clone;
            int accepted = 0;
            f.Game.OwnRegistrationAccepted += (_, __) => accepted++;
            f.Events(new JArray("add", Fixture.Info(1, 1)));
            Need(accepted == 0, "manual prior actor cannot authorize a later typed add");
            bridge.OwnRegistration(prior, f.Game.Ships[f.Game.You]);
            Need(!bridge.HasCurrentNotice && !bridge.DiagnosticFacts().Bound,
                "retired owner cannot be resurrected by later accepted dictionary state");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            var prior = f.Game.Ships[f.Game.You];
            var notices = (Qub3.Native.NoticeAssist.ScopedSourceNotices)typeof(NativeSourceNoticeBridge)
                .GetField("notices", System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.NonPublic).GetValue(bridge);
            notices.Retire();
            RemoteShip published = null;
            f.Game.OwnRegistrationAccepted += (_, next) => published = next;
            f.Events(new JArray("add", Fixture.Info(1, 1)));
            Need(published != null && !ReferenceEquals(published, prior),
                "fixture produced genuine accepted own add but scoped writer was already retired");
            bridge.OwnRegistration(prior, published);
            Need(bridge.DiagnosticFacts().Retired && !bridge.DiagnosticFacts().ActorReferenceEqual,
                "retired scoped state must not follow later same-life registration");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            var actor = f.Game.Ships[f.Game.You];
            var fabricatedPrior = new RemoteShip { Id = actor.Id,
                ScopeGeneration = actor.ScopeGeneration, ScopeWorldEpoch = actor.ScopeWorldEpoch,
                ScopeMid = actor.ScopeMid, ScopeSpawn = actor.ScopeSpawn };
            f.Events(new JArray("add", Fixture.Info(1, 1))); // genuine event; bridge is intentionally unsubscribed
            var accepted = f.Game.Ships[f.Game.You];
            bridge.OwnRegistration(fabricatedPrior, accepted);
            Need(!bridge.HasCurrentNotice, "published next cannot follow a forged prior reference");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            int publications = 0;
            f.Game.OwnRegistrationAccepted += (_, __) => publications++;
            var malformed = Fixture.Info(1, 1);
            malformed["sp"] = "1"; // coercible, but not typed authoritatively
            f.Events(new JArray("add", malformed));
            Need(publications == 0 && !bridge.HasCurrentNotice,
                "string spawn must not publish or retain a typed own actor");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            int publications = 0;
            f.Game.OwnRegistrationAccepted += (_, __) => publications++;
            var incomplete = Fixture.Info(1, 1);
            incomplete.Remove("sp");
            f.Events(new JArray("add", incomplete));
            Need(publications == 0 && !bridge.HasCurrentNotice,
                "missing spawn cannot be inferred from a same-id registration");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            int publications = 0;
            f.Game.OwnRegistrationAccepted += (_, __) => publications++;
            f.Events(new JArray("add", Fixture.Info(1, 3)));
            Need(publications == 0 && !bridge.HasCurrentNotice,
                "new-spawn add cannot promote a different predictor life");
        }
        using (var f = new Fixture())
        {
            int publications = 0;
            f.Game.OwnRegistrationAccepted += (_, __) => publications++;
            f.Game.Ships.Remove(f.Game.You);
            f.Events(new JArray("add", Fixture.Info(1, 1)));
            Need(publications == 0, "missing prior actor cannot publish registration");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            int publications = 0;
            f.Game.OwnRegistrationAccepted += (_, __) => publications++;
            f.Events(new JArray("k", 2, 1));
            Need(!f.Game.LocalAlive, "own kill creates contradictory life test");
            f.Events(new JArray("add", Fixture.Info(1, 1))); // stale alive=true, same spawn
            Need(publications == 0 && !bridge.HasCurrentNotice,
                "contradictory alive transition cannot retain scoped writer");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            int publications = 0;
            f.Game.OwnRegistrationAccepted += (_, __) => publications++;
            f.Match(1, true);
            f.Events(new JArray("add", Fixture.Info(1, 1)));
            Need(publications == 1 && !bridge.HasCurrentNotice,
                "new MID and world require a NEW match binding, not an old one");
            f.Session.Generation++;
            f.Game.Pump(12);
            Need(!bridge.HasCurrentNotice, "generation reset cannot restore old owner");
        }
        using (var f = new Fixture())
        {
            var bridge = new NativeSourceNoticeBridge(f.Game, () => false);
            bridge.Match(10);
            f.Game.OwnRegistrationAccepted += bridge.OwnRegistration;
            f.Session.Incoming.Enqueue(new InboundFrame(f.Session.Generation - 1,
                new JObject { ["t"]="e", ["e"]=new JArray(new JArray("add", Fixture.Info(1, 1))) }));
            f.Pump();
            Need(bridge.HasCurrentNotice, "stale transport add cannot change or retire current actor");
        }
    }
}
