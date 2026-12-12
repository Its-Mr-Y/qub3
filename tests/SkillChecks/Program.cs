using System;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int n;

    static void Check(bool value, string reason)
    {
        if (!value)
            throw new Exception(reason);
        n++;
    }

    static void Set(Game game, string name, bool value) =>
        typeof(Game)
            .GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .SetValue(game, value);

    static void Main()
    {
        var s = new Session("http://127.0.0.1:18080", 5);
        var g = new Game(s);
        var e = g.SkillEdges;
        var scope = g.SkillScope;
        e.Observe(scope, true, 0, 0); // eligible baseline
        e.Observe(scope, true, 0, 1);
        e.Observe(scope, true, 0, 1);
        e.Observe(scope, true, 0, 6);
        Check(e.Pending == 7, "per-slot coalescing");
        g.Step(default);
        Check(e.Pending == 7 && g.Predictor.Sequence == 0, "not playing early return");
        g.Playing = true;
        g.Step(default);
        Check(e.Pending == 7 && g.Predictor.Sequence == 0, "not connected early return");
        s.Connected = true;
        g.Step(default);
        Check(e.Pending == 7 && g.Predictor.Sequence == 0, "not alive early return");
        Set(g, "LocalAlive", true);
        Set(g, "SkillRequestsSupported", true);
        g.Step(default);
        Check(e.Pending == 0 && g.Predictor.Sequence == 1, "drain at actual admitted step");
        Check(
            g.Predictor.Pending[0].Flags == 28 && (int)g.Predictor.Pending[0].Wire()[8] == 28,
            "3 bits in one sequenced command"
        );
        e.Observe(scope, true, 0, 0);
        g.Flush();
        Check(e.Pending == 0 && g.Predictor.Pending[0].Flags == 28, "Flush not a new edge");
        g.Step(default);
        Check(
            g.Predictor.Sequence == 2 && g.Predictor.Pending[1].Flags == 0,
            "catchup batch second command has zero edge"
        );
        // Skill-only command must retain 9-element shape; combined fire retains both aims.
        Check(g.Predictor.Pending[0].Wire().Count == 9, "no invented skill payload");
        var combined = new Command
        {
            SkillMask = 28,
            FirePrimary = true,
            FireTimeMs = 321,
            FireAimPrimary = new V3(1, 2, 3),
            FireAimSecondary = new V3(4, 5, 6),
        };
        Check(
            combined.Wire().Count == 16
                && (int)combined.Wire()[8] == 29
                && (double)combined.Wire()[15] == 6,
            "fire tail preserved"
        );
        // Permission transitions, held buttons, distinct match/spawn/epoch and pending reset.
        e.Observe(scope, true, 1, 1);
        Check(e.Pending == 1, "fresh edge independent of display cooldown");
        e.Observe(scope, false, 1, 0);
        Check(e.Pending == 0, "overlay clears pending");
        e.Observe(scope, true, 1, 1);
        Check(e.Pending == 0, "opening/closing cannot carry held press");
        e.Observe(scope, true, 0, 0);
        e.Observe(scope, true, 1, 0);
        Check(e.Pending == 1, "release then press");
        var other = new SkillRequestEdges.Scope(
            scope.Generation,
            scope.Epoch + 1,
            scope.Mid,
            scope.Actor,
            scope.Spawn
        );
        Check(e.Consume(other) == 0 && e.Pending == 0, "world epoch invalidates pending");
        e.Observe(scope, true, 0, 0);
        e.Observe(scope, true, 0, 4);
        g.Predictor.Reset(2);
        g.Step(default);
        Check(
            g.Predictor.Pending[0].Flags == 0 && e.Pending == 0,
            "spawn change cannot transfer edge"
        );
        e.Observe(g.SkillScope, true, 0, 0);
        e.Observe(g.SkillScope, true, 0, 2);
        Set(g, "SkillRequestsSupported", false);
        g.Step(new Command { SkillMask = 28 });
        Check(g.Predictor.Pending[1].Flags == 0, "unnegotiated forged command bits masked");
        e.Clear();
        Check(e.Pending == 0, "generation/life reset clears pending");
        var skills = new SkillPresentation();
        skills.Reset("anchor", true);
        Check(skills.Get(2).State == "UNKNOWN", "match-only skill unknown");
        var sk = new double[16];
        sk[2] = .4;
        sk[11] = 3.5;
        sk[14] = 3.5;
        skills.AcceptSelfSkillState(sk);
        skills.AcceptSnapshot(true, 1 | 128 | 32, 0, 0); // remote flags cannot override own m.sk
        Check(
            skills.Get(2).State == "ACTIVE" && skills.Get(2).Remaining == .4,
            "recall active window has server cooldown independent of own remote flags"
        );
        Check(
            !skills.Get(2).EligibleForFutureRequest && skills.Get(2).Fill > 0,
            "READY advisory never gates second recall press"
        );
        skills.Destroyed();
        Check(skills.Get(2).State == "DESTROYED", "m cannot revive known-dead card");
        skills.Spawn();
        Check(skills.Get(2).State == "UNKNOWN", "new life unknown until received m.sk");
        var fit = new FittedPresentation();
        fit.AcceptProfileFit(
            new System.Collections.Generic.Dictionary<string, string>
            {
                { "tool", null },
                { "gun1", "unmatched-id" },
            },
            null
        );
        Check(
            fit.Get("mod") == null
                && fit.Get("tool").Name == "Empty"
                && !fit.Get("gun1").VerifiedCatalog,
            "missing fit unknown, explicit null empty, raw unmatched ID unverified"
        );
        var ownerMethod = typeof(Game).GetMethod(
            "OwnedTurretSeconds",
            BindingFlags.NonPublic | BindingFlags.Instance
        );
        var turrets = JArray.Parse("[[1,0,0,0,107,1,9,0],[2,0,0,0,107,1,7,0]]");
        Check(
            (double)ownerMethod.Invoke(g, new object[] { turrets }) == 7,
            "complete turret snapshot uses LAST own row, not maximum"
        );
        Check(
            (double)ownerMethod.Invoke(g, new object[] { null }) == 0,
            "complete absent turret list resets owned timer"
        );
        var reader = typeof(Game).GetMethod(
            "ReadSelfSkills",
            BindingFlags.NonPublic | BindingFlags.Static
        );
        var invalid = new JArray(0, 0, 0, 0, 0, 0, 0, "1");
        bool denied = false;
        try
        {
            reader.Invoke(null, new object[] { invalid });
        }
        catch (TargetInvocationException ex)
        {
            denied = ex.InnerException is InvalidOperationException;
        }
        Check(denied, "numeric string cannot become accepted skill seconds");
        s.Dispose();
        Console.WriteLine(
            "PASS " + n + " actual Core/edge/serialization pure assertions; no socket/Unity runtime"
        );
    }
}
