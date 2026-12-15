// Hard rock/ring bumps are reported from live prediction only, once, and only above 25 closing speed.
using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static void Need(bool ok, string label) { if (!ok) throw new Exception(label); }

    static int Run(double speed, out FlightState state)
    {
        var world = new World { TorusRadius = 100, TorusTube = 6, Bound = 5000 };
        world.Ready = true;
        var predictor = new Predictor { World = world };
        int hits = 0;
        predictor.HardImpact += n => hits += n;
        predictor.State = new FlightState { Radius = 3, Hub = true, Position = new V3(109.5, 0, 0), Velocity = new V3(-speed, 0, 0) };
        for (int i = 0; i < 20; i++) predictor.Predict(new Command());
        state = predictor.State;
        return hits;
    }

    static void Main()
    {
        Need(Run(100, out var fast) == 1 && fast.Velocity.X > 0, "fast ram reports once and bounces");
        Need(Run(20, out _) == 0, "slow touch is quiet");
        // Reconcile replay goes through World.Collide without raising HardImpact.
        var world = new World { TorusRadius = 100, TorusTube = 6, Bound = 5000 };
        world.Ready = true;
        var replayer = new Predictor { World = world };
        int count = 0;
        replayer.HardImpact += n => count += n;
        replayer.State = new FlightState { Radius = 3, Hub = true, Position = new V3(200, 0, 0) };
        replayer.Predict(new Command());
        var ack = JObject.Parse(@"{sp:0,ack:0,p:[109.5,0,0],v:[-100,0,0],av:[0,0,0],q:[0,0,0,1],be:1,bcd:0,thr:0,eo:false,
            nativeFlight:{speed:100,turn:1,radius:3,hub:true,boosting:false,handling:{turn:1,brake:1}}}");
        Need(replayer.Reconcile(ack) && replayer.State.Velocity.X > 0 && count == 0, "replay bounces quietly");
        Console.WriteLine("RockBumpChecks passed");
    }
}
