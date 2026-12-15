using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class P
{
    static int fail;
    static void Ok(bool c, string n) { Console.WriteLine((c ? "ok   " : "FAIL ") + n); if (!c) fail++; }
    static SkillBurstPresentation.AcceptedEvent Ev(SkillBurstPresentation.Kind k, string skill, long id, bool remote) =>
        new SkillBurstPresentation.AcceptedEvent {
            Type = k, Skill = skill, Generation = 1, WorldEpoch = 2, MatchId = 0, OwnSpawn = 0, ActorId = 7,
            ActorSpawn = 3, CurrentActorSpawn = 3, EventId = id, VisualAdmission = true, RemoteActor = remote,
            Alive = true, Position = new V3(1, 2, 3), Velocity = new V3(0, 0, 5), Rotation = new Q4(0, 0, 0, 1),
            Radius = 3.8, NewPosition = new V3(10, 0, 0), Strength = .5 };
    static int Main()
    {
        var rng = new Random(1);
        var m = new SkillBurstPresentation(rng.NextDouble);
        m.BeginScope(1, 2, 0, 0, SkillBurstPresentation.Quality.High);
        Ok(m.Accept(Ev(SkillBurstPresentation.Kind.Skill, "dash", 1, true)) && m.ParticleCount > 0 && m.FlashCount == 1, "remote dash flash+particles");
        Ok(!m.Accept(Ev(SkillBurstPresentation.Kind.Skill, "dash", 2, false)), "own sk refused (own path owns it)");
        Ok(m.Accept(Ev(SkillBurstPresentation.Kind.Emp, null, 3, true)) && m.RingCount == 1, "emp ring");
        Ok(m.Accept(Ev(SkillBurstPresentation.Kind.Scan, null, 4, true)) && m.RingCount == 2, "scan ring");
        Ok(m.Accept(Ev(SkillBurstPresentation.Kind.VentPulse, null, 5, true)) && m.RingCount == 3, "vent pulse");
        int f = m.FlashCount;
        Ok(m.Accept(Ev(SkillBurstPresentation.Kind.Teleport, null, 6, true)) && m.FlashCount == f + 2, "teleport two flashes");
        Ok(!m.Accept(Ev(SkillBurstPresentation.Kind.Skill, "dash", 6, true)), "duplicate event id refused");
        // Adapter guards: null/malformed never throws, never builds.
        var a = new SkillRemoteEvents();
        Ok(!a.TryBuild(null, new JArray("sk", 1, "dash"), 0, out _), "null game");
        m.Tick(10);
        Ok(m.ParticleCount == 0 && m.FlashCount == 0 && m.RingCount == 0, "effects expire");
        Console.WriteLine(fail == 0 ? "ALL PASS" : "FAILURES " + fail);
        return fail;
    }
}
