using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Qub3.Native;

sealed class Session { public int RequestedMinor = 12, Generation = 1; public bool Connected = true; }
sealed class Social { public bool Supported = true; }
sealed class Edits { public bool Ready = true; public int FieldCount, MatchId = 41; public long WorldEpoch = 1; }
sealed class World
{
    public bool Ready = true, StrictSector = true, AllowTutorial;
    public int DeclaredBodyCount = 37, Mid = 41;
    public List<int> Bodies = Enumerable.Range(0,37).ToList();
    public Edits Edits = new Edits();
}
sealed class View { public bool VisualReady = true; public int InitialGeometryCompleted = 37, InitialGeometryTotal = 37; }
sealed class App { public bool FlightControlsReady = true; public View View = new View(); }
sealed class Tutorial { public bool Active = true; public int Step = 0; }
sealed class Game
{
    public Session Session = new Session(); public Social Social = new Social(); public World World = new World(); public Tutorial Tutorial = new Tutorial();
    public bool TutorialSupported = true, RaceSupported = true, SalvageSupported = true,
        CompetitiveSupported = true, MiningSupported = true, FishingSupported = true,
        Welcomed = true, Playing = true, LocalAlive = true, PrivateOwn = true;
    public bool Fatal; public string Sector = "hub";
    public int Generation = 1, MatchMid = 41, Spawn = 1;
    public long WorldEpoch = 1;
    public int OwnGeneration = 1, OwnMid = 41, OwnSpawn = 1;
    public long OwnEpoch = 1;
}
sealed class RuntimeWorldReady
{
    readonly App app = new App();
    bool Own(Game g) => g.PrivateOwn && NativeTutorialSmokeGuard.ExactScope(g.Generation,
        g.Session.Generation, g.MatchMid, g.World.Edits.MatchId, g.WorldEpoch,
        g.World.Edits.WorldEpoch, g.Spawn, g.OwnGeneration, g.OwnMid, g.OwnEpoch,
        g.OwnSpawn, g.World.Edits.Ready, false);
    // SOURCE_WORLDREADY_METHOD inserted verbatim by source test runner (NOT a fake golden).
__WORLDREADY_FROM_ACTUAL_SOURCE__
    public bool Probe(Game g) => WorldReady(g);
    public bool HubProbe(Game g) => Hub(g);
    public bool TutProbe(Game g) => Tut(g);
}
static class RuntimeWorldReadyChecks
{
    static int count;
    static void Check(bool ok, string label)
    { if (!ok) throw new Exception("FAIL " + label); Console.WriteLine("PASS " + label); count++; }
    static void Main(string[] args)
    {
        using var data = JsonDocument.Parse(File.ReadAllText(args[0]));
        var evidence = data.RootElement.GetProperty("evidence");
        int hubBodies = evidence.GetProperty("hubDeclaredBodies").GetInt32();
        Check(evidence.GetProperty("originalGeneratedAsteroids").GetInt32() == 0
            && evidence.GetProperty("originalGeneratedHulks").GetInt32() == 2
            && hubBodies > 0, "original-source-zero-asteroids-positive-bodies-and-hulks");
        var g = new Game(); g.World.DeclaredBodyCount = hubBodies;
        g.World.Bodies = Enumerable.Range(0,hubBodies).ToList();
        var view = new RuntimeWorldReady();
        Check(view.HubProbe(g), "faithful-original-hub-zero-field-admitted");
        g.OwnMid++; Check(!view.HubProbe(g), "wrong-own-mid-refused"); g.OwnMid--;
        g.World.StrictSector = false; Check(!view.HubProbe(g), "non-strict-world-refused"); g.World.StrictSector = true;
        g.World.Ready = false; Check(!view.HubProbe(g), "partial-world-no-end-refused"); g.World.Ready = true;
        g.World.DeclaredBodyCount++; Check(!view.HubProbe(g), "wrong-declared-body-count-refused"); g.World.DeclaredBodyCount--;
        g.World.Edits.Ready = false; Check(!view.HubProbe(g), "unpublished-edits-refused"); g.World.Edits.Ready = true;
        g.World.Edits.MatchId++; Check(!view.HubProbe(g), "wrong-edits-mid-refused"); g.World.Edits.MatchId--;
        g.World.Edits.WorldEpoch++; Check(!view.HubProbe(g), "wrong-edits-epoch-refused"); g.World.Edits.WorldEpoch--;
        g.OwnSpawn++; Check(!view.HubProbe(g), "wrong-own-spawn-refused"); g.OwnSpawn--;
        g.Session.Generation++; Check(!view.HubProbe(g), "stale-session-generation-refused"); g.Session.Generation--;
        g.PrivateOwn = false; Check(!view.HubProbe(g), "detached-private-actor-refused"); g.PrivateOwn = true;
        g.World.AllowTutorial = true; Check(!view.HubProbe(g), "tutorial-world-cannot-be-hub");
        g.Sector = "tut"; g.World.Mid = g.MatchMid = g.World.Edits.MatchId = g.OwnMid = 42;
        g.World.DeclaredBodyCount = 0; g.World.Bodies = new List<int>();
        Check(view.TutProbe(g) && !view.HubProbe(g), "faithful-original-empty-tutorial-zero-field-admitted-not-hub");
        g.World.Mid = 41; Check(!view.TutProbe(g), "tutorial-wrong-world-mid-refused");
        Console.WriteLine("compiled actual Runtime predicate " + count + " PASS");
    }
}
