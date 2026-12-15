// Controlled presentation ports around VERBATIM NativeApp scope/callback methods.
// No Unity/player, socket, received-event validator, physical input or GPU claim.
using System;
namespace AcceptedEffectsLifecycle
{
    enum NativeVisualQuality { Low, Medium, High }
    enum ContactQuality { Low, Medium, High }
    sealed class Session { public bool Connected = true; public int Generation = 1; }
    sealed class Edits { public bool Ready = true; public long WorldEpoch = 8; public int MatchId = 3; }
    sealed class World { public bool StrictSector = true, Ready = true; public Edits Edits = new Edits(); }
    sealed class Predictor { public int Spawn = 1; }
    sealed class Game
    {
        public Session Session;
        public bool Fatal = false, Playing = true, LocalAlive = true;
        public int Generation = 1, MatchMid = 3;
        public long WorldEpoch = 8;
        public World World = new World();
        public Predictor Predictor = new Predictor();
        public sealed class AcceptedProjectileBlast
        { public object WorldIdentity, Point = new object(); public double Radius = 2; public int Generation = 1, Mid = 3; public long Epoch = 8; }
    }
    sealed class Model { public NativeVisualQuality VisualQuality = NativeVisualQuality.High; }
    sealed class Settings { public Model Model = new Model(); }
    sealed class ContactPort
    {
        public int Active;
        public bool ThrowOnce;
        public void Clear() { Active = 0; }
        public void Blast(object point, double radius, double now, ContactQuality quality)
        { if (ThrowOnce) { ThrowOnce = false; throw new InvalidOperationException("controlled optional presentation failure"); } Active++; }
    }
    sealed class ContactViewPort { public void Dispose() { } }
    sealed class MiningHarvestCut { public object WorldIdentity; }
    sealed class HarvestPort
    {
        public int Active;
        public bool ThrowOnce;
        public void Retire() { Active = 0; }
        public void Accept(MiningHarvestCut cut, Game game, bool low, double now, bool muted)
        { if (ThrowOnce) { ThrowOnce = false; throw new InvalidOperationException("controlled optional audio failure"); } Active++; }
    }
    static class Time { public static double realtimeSinceStartupAsDouble => 12; }
    static class AudioSettings { public static double dspTime => 12; }
    partial class Probe
    {
        Game game;
        Session session;
        bool hostFailed = false, nativeMiningRequested = true, EngineBusMuted = false;
        Settings settings = new Settings();
        HarvestPort harvestFeedback = new HarvestPort();
        readonly ContactPort contacts = new ContactPort();
        ContactViewPort contactView = new ContactViewPort();
        int checks;
        Probe() { session = new Session(); game = new Game { Session = session }; }
        void Check(bool ok, string name) { checks++; if (!ok) throw new Exception(name); }
        void Blast() { OnProjectileBlastAccepted(new Game.AcceptedProjectileBlast { WorldIdentity = game.World, Generation = game.Generation, Mid = game.MatchMid, Epoch = game.WorldEpoch }); }
        void Cut() { OnMiningHarvestAccepted(new MiningHarvestCut { WorldIdentity = game.World }); }
        void Run()
        {
            Cut(); Blast(); SyncAcceptedEffects();
            Check(harvestFeedback.Active == 1 && contacts.Active == 1,
                "fresh accepted effects must survive FIRST post-Pump scope bind");
            SyncAcceptedEffects();
            Check(harvestFeedback.Active == 1 && contacts.Active == 1, "same scope preserves current effects");
            game.World = new World(); Blast(); SyncAcceptedEffects();
            Check(harvestFeedback.Active == 0 && contacts.Active == 1,
                "new world retires old effects BEFORE accepting its first blast");
            OnProjectileBlastAccepted(new Game.AcceptedProjectileBlast { WorldIdentity = new World() });
            Check(contacts.Active == 1, "foreign world cannot add or erase current blast");
            OnProjectileBlastAccepted(new Game.AcceptedProjectileBlast { WorldIdentity = game.World, Mid = 99 });
            Check(contacts.Active == 1, "wrong MID cannot add a blast");
            game.Predictor.Spawn++; Cut(); Blast(); SyncAcceptedEffects();
            Check(harvestFeedback.Active == 1 && contacts.Active == 1, "new life retires old then retains fresh effects");
            game.World = new World(); SyncAcceptedEffects();
            Check(harvestFeedback.Active == 0 && contacts.Active == 0, "world transition without callback retires immediately");
            Cut(); Blast(); game.LocalAlive = false; SyncAcceptedEffects();
            Check(harvestFeedback.Active == 0 && contacts.Active == 0, "death retires this receive frame");
            game.LocalAlive = true; Cut(); Blast(); session.Generation++; SyncAcceptedEffects();
            Check(harvestFeedback.Active == 0 && contacts.Active == 0, "session generation retires this frame");
            game.Generation = session.Generation; game.WorldEpoch = game.World.Edits.WorldEpoch;
            game.MatchMid = game.World.Edits.MatchId; game.Predictor.Spawn = 1;
            SyncAcceptedEffects();
            contacts.ThrowOnce = true; Blast();
            Check(contacts.Active == 0 && contactView == null, "optional contact failure is isolated");
            harvestFeedback.ThrowOnce = true; Cut();
            Check(harvestFeedback == null, "optional harvest failure is isolated");
            Console.WriteLine("PASS " + checks + " compiled VERBATIM NativeApp presentation-lifecycle checks; controlled ports, no Unity/player/admission claim");
        }
        static void Main() { new Probe().Run(); }
    }
}
