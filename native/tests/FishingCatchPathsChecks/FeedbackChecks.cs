using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;

// Production fishing state, actual synchronous callbacks, no Test-only parser.
static class FeedbackChecks
{
    static int checks;
    static void Check(bool value, string name)
    { checks++; if (!value) throw new Exception("Fishing feedback: " + name); }
    static JObject Phase(string phase, string reason = null)
    {
        var p = new JObject { ["ph"] = phase == null ? JValue.CreateNull() : new JValue(phase) };
        if (reason != null) p["why"] = reason;
        if (phase == null) return p;
        p["b"] = new JArray(1, 2, 3); p["line"] = new JArray(new JArray(0, 0, 0), new JArray(1, 2, 3));
        foreach (var key in new[] { "gas", "drag", "snag", "tracked", "firstCatchHelp" }) p[key] = false;
        foreach (var key in new[] { "tn", "pg", "p", "len" }) p[key] = 1;
        if (phase == "bite") p["w"] = .5;
        if (phase == "reel") { p["id"] = "haven_peachskip"; p["r"] = "common"; }
        return p;
    }
    public static void Run()
    {
        var actor = new RemoteShip { Id = 1 };
        var actors = new Dictionary<int, RemoteShip> { [1] = actor };
        var fish = new NativeFishingState();
        fish.Begin(JObject.Parse("{\"ships\":[{\"id\":1}],\"lines\":[]}"), actors);
        var phases = new List<NativeFishingState.PhaseFact>();
        var catches = new List<NativeFishingState.CatchFact>();
        var events = new List<NativeFishingState.PublicFact>();
        fish.PhaseAccepted += phases.Add; fish.CatchAccepted += catches.Add; fish.PublicAccepted += events.Add;
        fish.State(Phase("wait"), 1000, 1, actor);
        Check(phases.Count == 1 && phases[0].BeforeKnown && !phases[0].Before.HasValue
            && phases[0].After == FishingPhase.Wait && ReferenceEquals(fish.LocalLine(1).Owner, actor), "known ended to accepted cast");
        fish.State(Phase("wait"), 1010, 1, actor);
        Check(phases.Count == 2 && phases[1].Before == FishingPhase.Wait && phases[1].After == FishingPhase.Wait, "repeated wait facts no new cast");
        var invalid = Phase("bite"); invalid["b"] = new JArray(1, 2);
        try { fish.State(invalid, 1020, 1, actor); throw new Exception("invalid state accepted"); }
        catch (FormatException) { }
        Check(phases.Count == 2, "failed validator emits no callback");
        fish.State(Phase("bite"), 1030, 1, actor);
        Check(phases[2].Before == FishingPhase.Wait && phases[2].After == FishingPhase.Bite, "accepted bite transition");
        fish.State(Phase(null, "snap"), 1040, 1, actor);
        fish.State(Phase(null, "snap"), 1050, 1, actor);
        Check(phases.Count == 5 && phases[3].Before == FishingPhase.Bite && !phases[3].After.HasValue
            && !phases[4].Before.HasValue && phases[4].Reason == "snap", "repeated ended snap source callback");
        fish.Event(new JArray("fl", 1, 1, 2, 3, JValue.CreateNull()), actors);
        fish.Event(new JArray("fb", 1, 0), actors);
        Check(events.Count == 1 && events[0].Splash && events[0].Hook.HasValue
            && events[0].Hook.Value.X == 1 && events[0].SameLineOwner
            && ReferenceEquals(events[0].Actor, actor), "pre-clear hook with exact actor reference");
        actors[1] = new RemoteShip { Id = 1 };
        fish.Event(new JArray("fb", 1, 1), actors);
        Check(events.Count == 2 && !events[1].Hook.HasValue && !events[1].SameLineOwner,
            "replaced actor does not inherit old line");
        fish.Event(new JArray("fc", 1, "unknown", 1, 2, 3), actors);
        fish.Event(new JArray("fc", 1, "haven_peachskip", "NaN", 2, 3), actors);
        Check(events.Count == 2 && fish.LocalLine(1) == null, "bad public palette/coordinates never emit or change removal rules");
        fish.Event(new JArray("fc", 1, "haven_peachskip", 7, 8, -9), actors);
        Check(events.Count == 3 && !events[2].Splash && events[2].Species == "haven_peachskip"
            && events[2].Point.Z == -9 && fish.LastCatch == null && !fish.CatchCardPending,
            "public exact species/point is not private loot");
        var receipt = JObject.Parse("{\"id\":\"haven_peachskip\",\"xp\":20,\"lvl\":0,\"n\":1,\"kept\":true,\"junk\":false,\"first\":true}");
        fish.Catch(receipt, 1); fish.Catch(receipt, 1);
        Check(catches.Count == 1 && catches[0].Count == 1 && catches[0].Rarity == "common"
            && fish.CatchCardPending, "new private count only once");
        fish.AcknowledgeCard(); fish.Catch(receipt, 1);
        Check(catches.Count == 1 && !fish.CatchCardPending, "replayed receipt cannot replay audio/card");
        fish.Reset(); fish.Catch(receipt, 1);
        Check(catches.Count == 2, "new admitted life may reuse first count");
        var audioLife = new FishingAudioScope(1, 2, 3, 4);
        var audio = new SourceFishingAudioEdges();
        FishingAudioStateFact ToAudio(NativeFishingState.PhaseFact f) =>
            new FishingAudioStateFact(audioLife, f.BeforeKnown,
                f.Before.HasValue ? (FishingAudioPhase?)(FishingAudioPhase)f.Before.Value : null,
                f.AfterKnown, f.After.HasValue ? (FishingAudioPhase?)(FishingAudioPhase)f.After.Value : null,
                f.Reason);
        Check(audio.TryPhase(ToAudio(phases[0]), audioLife, out var firstCue)
            && firstCue == FishingAudioCue.Cast, "accepted first wait casts");
        Check(!audio.TryPhase(ToAudio(phases[1]), audioLife, out _), "accepted repeated wait is silent");
        Check(audio.TryPhase(ToAudio(phases[2]), audioLife, out var biteCue)
            && biteCue == FishingAudioCue.Bite, "accepted bite entry only");
        Check(audio.TryPhase(ToAudio(phases[3]), audioLife, out var snapCue)
            && snapCue == FishingAudioCue.Snap && audio.TryPhase(ToAudio(phases[4]), audioLife, out snapCue)
            && snapCue == FishingAudioCue.Snap, "source repeats ended snap; voice 35ms debounce");
        Check(audio.TryCatch(new FishingAudioCatchFact(audioLife, "haven_peachskip", 1,
                catches[0].Rarity, catches[0].Junk), audioLife, out var kill)
            && kill == FishingAudioCue.Kill, "accepted private ordinary catch uses combat kill");
        Check(!audio.TryCatch(new FishingAudioCatchFact(audioLife, "haven_peachskip", 1,
            "common", false), audioLife, out _), "private duplicate count refuses second kill");
        Check(!audio.TryPhase(ToAudio(phases[0]), new FishingAudioScope(2, 2, 3, 4), out _),
            "generation change rejects stale phase");
        var gate = new SourceNoticeAudioGate();
        var life = new NoticeScope(1, 2, 3, 4);
        gate.SetCurrent(life);
        Check(gate.TryPlaySound(NoticeSound.Locked, life, 1), "direct admitted locked");
        Check(!gate.TryPlaySound(NoticeSound.Locked, life, 1.01), "same 35ms debounce");
        Check(!gate.TryPlaySound(NoticeSound.Cap, new NoticeScope(1, 3, 3, 4), 2), "stale notice epoch");
        gate.Retire(); Check(!gate.TryPlaySound(NoticeSound.Ui, life, 2), "retired notice gate");
        Console.WriteLine("PASS " + checks + " actual fishing accepted-feedback and direct notice checks");
    }
}
