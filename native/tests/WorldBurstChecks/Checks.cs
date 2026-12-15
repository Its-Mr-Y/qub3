// Sector turret rows parse from a tu snapshot/event, and the one-shot event bursts fill the particle/flash pool.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static void Need(bool ok, string label) { if (!ok) throw new Exception(label); }

    static void Main()
    {
        var owner = new RemoteShip { Id = 7, Team = 1, ScopeSpawn = 2, ScopeGeneration = 3, ScopeWorldEpoch = 4, ScopeMid = 0 };
        var ships = new Dictionary<int, RemoteShip> { { 7, owner } };
        var rows = ArenaTurretPresentation.Snapshot(JArray.Parse("[[9, 1, 2, 3, 1, 1, 20, 7]]"), ships, 3, 4, 0);
        Need(rows.Count == 1 && rows[0].Id == 9 && ArenaTurretPresentation.CurrentOwner(rows[0], ships, 3, 4, 0), "sector row");
        rows = ArenaTurretPresentation.Event(JArray.Parse("['tx', 9, 1]"), rows, ships, 3, 4, 0);
        Need(rows.Count == 0, "tx removes");
        rows = ArenaTurretPresentation.Event(JArray.Parse("['tu', 10, 7, 1, 2, 3]"), rows, ships, 3, 4, 0);
        Need(rows.Count == 1 && rows[0].Team == 1, "tu adds with owner team");

        // Black Rim is FFA: server.js gives each pilot team 100 + id, and turrets inherit it.
        owner.Team = 107;
        rows = ArenaTurretPresentation.Snapshot(JArray.Parse("[[11, 1, 2, 3, 107, 1, 20, 7]]"), ships, 3, 4, 0);
        Need(rows.Count == 1 && rows[0].Team == 107, "free-for-all turret team");

        var fx = new SourceDeathParticlePolicy();
        var random = new Random(1);
        fx.AddSparks(new V3(1, 2, 3), 14, 8, 30, .3, .7, .4, .9, new[] { 0xffd27a, 0x8f949c }, 1.2, random.NextDouble);
        Need(fx.ParticleCount == 0, "unbound pool stays empty");
        fx.Bind(3, 4, 0);
        fx.AddSparks(new V3(1, 2, 3), 14, 8, 30, .3, .7, .4, .9, new[] { 0xffd27a, 0x8f949c }, 1.2, random.NextDouble);
        fx.AddFlash(new V3(1, 2, 3), 14, 0xffb060, .45, SourceDeathParticlePolicy.Quality.High, random.NextDouble);
        Need(fx.ParticleCount == 14 && fx.FlashCount == 1, "turret burst");
        for (int i = 0; i < 14; i++)
        {
            var p = fx.GetParticle(i);
            double speed = p.Velocity.Length;
            Need(speed >= 7.99 && speed <= 30.01 && p.Life >= .3 && p.Life <= .7 && p.Max == p.Life && p.Size >= .4 && p.Size <= .9, "spark ranges");
        }
        fx.Tick(1);
        Need(fx.ParticleCount == 0, "sparks expire");
        Console.WriteLine("World burst checks passed");
    }
}
