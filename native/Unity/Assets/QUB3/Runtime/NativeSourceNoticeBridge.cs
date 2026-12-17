#nullable enable
using System;
using System.Collections.Generic;
using Qub3.Native;
using Qub3.Native.ArrivalAssist;
using Qub3.Native.NoticeAssist;

namespace Qub3.UnityClient
{
    // Accepted-publication and frame scheduler. No wire, respawn, inventory or outcome authority.
    // A match owns a non-reusing world/actor/spawn witness; an old deferred callback cannot
    // write into the next match or respawn, even if its sector string happens to agree.
    public sealed class NativeSourceNoticeBridge
    {
        readonly Game game;
        readonly Func<bool> stationOpen;
        ScopedSourceNotices? notices;
        readonly SourceNoticeState menuNotices = new SourceNoticeState(
            new SourceNoticeSnapshot("", "", 0, "", 0, null, ""));
        bool stationNoteOwned, menuNoteOwned;
        ProposedSourceNoticeView? view;
        readonly List<PendingArrival> arrivals = new List<PendingArrival>();
        readonly List<Game.AcceptedRaceCue> racePending = new List<Game.AcceptedRaceCue>();
        NativeRaceAudioBridge? raceAudio;
        bool raceSubscribed, raceOverflowed;
        int raceSpawn = -1;
        long raceQueuedOrdinal, raceDeliveredOrdinal;
        const int RaceQueueCap = 64; // bounded one-Pump accepted events, never a replay log
        World? world;
        RemoteShip? actor;
        int generation, mid, spawn;
        long epoch;
        bool hasHudClock;
        double lastHudSeconds;
        bool overPresented, deathCenterAdmitted;
        string? lastArenaNote;
        public bool DeathCenterAdmitted => deathCenterAdmitted && Current();
        public bool HasCurrentNotice => Current();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Pure fact comparison: never invoke scoped TrySnapshot (which can retire an owner).
        public NativeNoticeBridgeFacts DiagnosticFacts()
        {
            var live = game.Ships.TryGetValue(game.You, out var ship) ? ship : null;
            var snapshot = notices?.DiagnosticSnapshot;
            return new NativeNoticeBridgeFacts(
                notices != null, notices?.IsRetired ?? false, generation, mid, epoch, spawn,
                actor?.ScopeSpawn ?? -1, game.Session.Connected, !game.Fatal,
                game.Generation == generation, game.Session.Generation == generation,
                game.MatchMid == mid, game.WorldEpoch == epoch,
                world != null && ReferenceEquals(game.World, world),
                actor != null && game.You == actor.Id,
                actor != null && actor.ScopeGeneration == generation && actor.ScopeMid == mid
                    && actor.ScopeWorldEpoch == epoch,
                actor != null && ReferenceEquals(live, actor),
                deathCenterAdmitted,
                snapshot != null && snapshot.CenterBig.Length != 0,
                snapshot != null && snapshot.CenterBig == "Destroyed");
        }
        public bool DiagnosticCenterLabelSubmitted => view?.DiagnosticCenterLabelSubmitted ?? false;
#endif
        public string? MenuNotice => menuNoteOwned && game.Welcomed && game.Session.Connected && !game.Fatal
            ? menuNotices.Snapshot.MenuText : null;
        public string? StationNotice => Current() && stationNoteOwned && notices!.TrySnapshot(out var snap)
            ? snap!.StationText : null;

        sealed class PendingArrival
        {
            public ScopedSourceArrival Callback = null!;
            public string CallbackSector = "";
            public double DueMilliseconds;
        }

        public NativeSourceNoticeBridge(Game game, Func<bool> stationOpen)
        {
            this.game = game ?? throw new ArgumentNullException(nameof(game));
            this.stationOpen = stationOpen ?? throw new ArgumentNullException(nameof(stationOpen));
        }

        bool Current() => notices != null && !notices.IsRetired && game.Session.Connected
            && !game.Fatal && game.Generation == generation
            && game.Session.Generation == generation && game.WorldEpoch == epoch
            && ReferenceEquals(game.World, world) && game.MatchMid == mid
            && (!CompetitiveMatchState.Arena(game.Sector) || (!game.Matches.Leaving
                && game.Matches.Current(generation, epoch, mid)))
            && actor != null && game.You == actor.Id
            && actor.ScopeGeneration == generation && actor.ScopeWorldEpoch == epoch
            && actor.ScopeMid == mid
            && game.Ships.TryGetValue(game.You, out var live) && ReferenceEquals(live, actor);

        // The original sector enter queues an own add before sendStart, then broadcasts
        // it AFTER the match/world transfer. Browser onEvent ignores an already-known id.
        // Keep the existing scoped notice/arrival state only for that accepted same-life
        // replacement; never follow the dictionary on Frame or repair a retired owner.
        public void OwnRegistration(RemoteShip prior, RemoteShip next)
        {
            if (notices == null || notices.IsRetired || actor == null
                || !ReferenceEquals(actor, prior) || ReferenceEquals(prior, next)
                || !game.Session.Connected || game.Fatal || game.Generation != generation
                || game.Session.Generation != generation || game.MatchMid != mid
                || game.WorldEpoch != epoch || !ReferenceEquals(game.World, world)
                || game.You != prior.Id || game.You != next.Id
                || prior.ScopeGeneration != generation || next.ScopeGeneration != generation
                || prior.ScopeWorldEpoch != epoch || next.ScopeWorldEpoch != epoch
                || prior.ScopeMid != mid || next.ScopeMid != mid
                || prior.ScopeSpawn < 0 || prior.ScopeSpawn != next.ScopeSpawn
                || prior.ScopeSpawn != game.Predictor.Spawn
                || !game.IsAdmittedOwnActor(next)) return;
            actor = next; // preserve the existing writer state, deadlines and due arrival
            RetireRace(); // no old-actor cue crosses even a same-spawn replacement
        }

        // Source center slots persist across respawn; only the delayed callback is
        // pinned to the scheduling spawn, so it cannot cross an accepted new ship life.
        bool ArrivalCurrent() => Current() && game.Predictor.Spawn == spawn
            && actor != null && actor.ScopeSpawn == spawn;

        void RetireRace()
        {
            racePending.Clear();
            raceQueuedOrdinal = raceDeliveredOrdinal = 0;
            raceSpawn = -1;
            if (raceAudio != null)
            {
                raceAudio.Retire();
                var child = raceAudio.gameObject;
                raceAudio = null;
                child.SetActive(false); // stop voices synchronously, Destroy is deferred
                UnityEngine.Object.Destroy(child);
            }
        }

        public void Retire()
        {
            if (raceSubscribed)
            { game.RaceTransitionAccepted -= RaceAccepted; raceSubscribed = false; }
            RetireRace();
            raceOverflowed = false;
            notices?.Retire();
            foreach (var a in arrivals) a.Callback.Retire();
            arrivals.Clear();
            notices = null;
            view = null;
            world = null;
            actor = null;
            hasHudClock = overPresented = deathCenterAdmitted = stationNoteOwned = false;
            lastArenaNote = null;
        }

        public void Match(double frameSeconds)
        {
            Retire();
            // Seed only the NEW native match's own presentation slots; never import
            // previous match DOM text/deadlines as if they were known current facts.
            if (!game.Session.Connected || game.Fatal || game.MatchMid < 0
                || !game.Ships.TryGetValue(game.You, out var own)) return;
            generation = game.Generation;
            epoch = game.WorldEpoch;
            world = game.World;
            mid = game.MatchMid;
            actor = own;
            spawn = game.Predictor.Spawn;
            if (own.ScopeSpawn != spawn) { Retire(); return; }
            notices = new ScopedSourceNotices(
                new SourceNoticeSnapshot("", "", 0, "", 0, null, ""),
                SourceDeathCenterCache.Undefined, Current);
            view = new ProposedSourceNoticeView(notices);
            game.RaceTransitionAccepted += RaceAccepted;
            raceSubscribed = true;
            lastArenaNote = game.Note;
            // Original begin's sector-text truthiness is known for these four shipped
            // sectors. Plan once per accepted match, not on each OnGUI or snapshot.
            string? text = ArrivalText(game.Sector);
            if (game.Sector != "hub" && text == null) return;
            var plan = SourceArrivalMessage.Plan(SourceArrivalKnown<SourceArrivalRequestFacts>.Known(
                new SourceArrivalRequestFacts(game.Sector, text != null)));
            if (plan.Status == SourceArrivalPlanStatus.CallbackRequested)
                arrivals.Add(new PendingArrival {
                    Callback = new ScopedSourceArrival(plan.Callback!, ArrivalCurrent),
                    CallbackSector = game.Sector,
                    DueMilliseconds = frameSeconds * 1000 + plan.Callback!.DelayMilliseconds
                });
        }

        // Native arrival text, including the range's protection/respawn guidance.
        // Read again at delivery; plan does not capture metadata.
        static string? ArrivalText(string sector)
        {
            switch (sector)
            {
                case "hub": return "The Hub. Unload, refit, pick a gate.";
                case "greenhouse": return "Fly towards the lit centre to dock. Use J to tend the four pods or return to the Hub.";
                case "gravlab": return "Practice Alpha / Beta (Lv 1). Gate: 320 m drone protection. Respawn after 12 s, delayed while pilots are nearby. No PvP, loot or XP.";
                case "quarry": return "Haven. Rich T1–T3 veins, zero hostiles.";
                case "haven": return "Solara Belt. Easy patrols, warm light.";
                case "abyss": return "Velvet Abyss. Lush clouds, soft signals.";
                case "drift": return "The Drift. Keep a little room to turn.";
                case "foundry": return "The Foundry. Dense ore, hotter guns.";
                case "reach": return "Shattered Reach. Mind the hulks.";
                case "rim": return "Black Rim. PvE · Watch for Hunters. You keep your cargo on death.";
                default: return null;
            }
        }

        public SourceNoticeRoute? Accepted(string message, bool loss, bool match, double frameSeconds)
        {
            bool arenaMatch = !loss && Current() && CompetitiveMatchState.Arena(game.Sector)
                && !string.Equals(message, "The match hit a server error and was closed.", StringComparison.Ordinal);
            if (!match && !arenaMatch)
            {
                // The fresh native session starts with known empty menu DOM text. A
                // pre-welcome or disconnected note has no accepted screen owner.
                if (!game.Welcomed || !game.Session.Connected || game.Fatal) return null;
                var menuRoute = menuNotices.RouteKnownNote(message,
                    new SourceNoticeRouteContext(SourceNoticeGameState.Other, SourceNoticeFact.No,
                        loss ? SourceNoticeFact.Yes : SourceNoticeFact.No), frameSeconds * 1000);
                if (menuRoute == SourceNoticeRoute.Menu) menuNoteOwned = true;
                return menuRoute;
            }
            if (!Current()) return null;
            if (arenaMatch) lastArenaNote = message;
            var route = notices!.RouteKnownNote(message,
                new SourceNoticeRouteContext(SourceNoticeGameState.Match,
                    stationOpen() ? SourceNoticeFact.Yes : SourceNoticeFact.No,
                    loss ? SourceNoticeFact.Yes : SourceNoticeFact.No), frameSeconds * 1000);
            if (route == SourceNoticeRoute.Station) stationNoteOwned = true;
            // Big note beats station; don't show the duplicated generic Station.Note.
            if (route == SourceNoticeRoute.BigNote && stationOpen()) stationNoteOwned = true;
            // Loss intent has no native receipt owner; don't manufacture one here.
            return route;
        }

        bool RaceCurrent(Game.AcceptedRaceCue? cue = null)
        {
            if (!Current() || actor == null || !game.RaceSupported || !game.Playing
                || !game.World.Ready || !game.World.StrictSector
                || game.World.RaceCourse == null || !ReferenceEquals(game.World.RaceCourse, game.Race.Track)
                || !game.IsAdmittedOwnActor(actor)) return false;
            return cue == null || cue.Current(game)
                && ReferenceEquals(cue.World, world) && ReferenceEquals(cue.Actor, actor)
                && cue.Generation == generation && cue.Epoch == epoch && cue.Mid == mid
                && cue.Spawn == game.Predictor.Spawn && ReferenceEquals(cue.Transition.Course, game.Race.Track);
        }

        // Reject a muted callback at RECEIVE time as well as at the later drain:
        // unmuting before Frame must never resurrect a silent old callback.
        bool RaceBusMuted => UnityEngine.PlayerPrefs.GetInt("qub3.native.soundtrack.bgMute", 1) != 0
            && (!UnityEngine.Application.isFocused || raceAudio?.Muted == true);

        // Called only by Game's successful Core transition publication. Stage
        // immutable facts; audio may be rendered only after the whole Pump.
        void RaceAccepted(Game.AcceptedRaceCue cue)
        {
            if (raceOverflowed || !RaceCurrent(cue)) return;
            if (RaceBusMuted) { RetireRace(); return; }
            if (raceSpawn != cue.Spawn) RetireRace();
            raceSpawn = cue.Spawn;
            if (cue.Transition.Ordinal <= raceQueuedOrdinal) return;
            if (racePending.Count == RaceQueueCap)
            { RetireRace(); raceOverflowed = true; return; } // drop ENTIRE saturated Pump
            raceQueuedOrdinal = cue.Transition.Ordinal;
            racePending.Add(cue);
        }

        void DrainRace()
        {
            if (raceSpawn >= 0 && (!RaceCurrent() || raceSpawn != game.Predictor.Spawn))
            { RetireRace(); return; }
            if (racePending.Count == 0) return;
            foreach (var cue in racePending)
            {
                if (!RaceCurrent(cue)) { RetireRace(); return; }
                if (cue.Transition.Ordinal <= raceDeliveredOrdinal) continue;
                raceDeliveredOrdinal = cue.Transition.Ordinal; // at-most-once even if audio fails
                try
                {
                    if (raceAudio == null)
                    {
                        var host = UnityEngine.Object.FindFirstObjectByType<NativeApp>();
                        if (host == null || !ReferenceEquals(host.CurrentGame, game)) continue;
                        var child = new UnityEngine.GameObject("QUB3 accepted race notice audio");
                        child.transform.SetParent(host.transform, false);
                        try { raceAudio = child.AddComponent<NativeRaceAudioBridge>(); }
                        catch (Exception e) when (!(e is OutOfMemoryException))
                        { child.SetActive(false); UnityEngine.Object.Destroy(child); continue; }
                    }
                    raceAudio.Play(cue, new NoticeScope(cue.Generation, cue.Epoch, cue.Mid, cue.Spawn));
                }
                catch (Exception e) when (!(e is OutOfMemoryException))
                { RetireRace(); return; } // optional audio cannot affect notice or gameplay
            }
            racePending.Clear();
        }

        void CueSound(NoticeSound sound, double seconds)
        {
            try
            {
                var host = UnityEngine.Object.FindFirstObjectByType<NativeApp>();
                if (host == null) return;
                var audio = host.GetComponent<NativeNoticeAudio>() ?? host.gameObject.AddComponent<NativeNoticeAudio>();
                var scope = new NoticeScope(generation, epoch, mid, game.Predictor.Spawn);
                audio.PlaySound(sound, scope, scope, seconds, RaceBusMuted);
            }
            catch (Exception e) when (!(e is OutOfMemoryException)) { } // optional audio
        }

        public void Frame(double nowSeconds)
        {
            if (!Current()) { Retire(); return; }
            DrainRace(); // exactly once post-Pump, never from OnGUI or LastMessage
            raceOverflowed = false; // one saturated Pump never leaks a later partial cue
            if (CompetitiveMatchState.Arena(game.Sector))
            {
                string? note = game.Note;
                if (!string.Equals(note, lastArenaNote, StringComparison.Ordinal))
                {
                    lastArenaNote = note;
                    if (!string.IsNullOrEmpty(note))
                        notices!.RouteKnownNote(note,
                            new SourceNoticeRouteContext(SourceNoticeGameState.Match,
                                stationOpen() ? SourceNoticeFact.Yes : SourceNoticeFact.No,
                                SourceNoticeFact.No), nowSeconds * 1000);
                }
            }
            // Browser centerMsg for kill confirm and beacon events.
            while (game.Death.TryTakeCue(out var cue))
            {
                notices!.CenterMessage(cue.Big, cue.Small, cue.Seconds);
                if (cue.Sound != 0) CueSound(cue.Sound > 0 ? NoticeSound.Cap : NoticeSound.Lost, nowSeconds);
            }
            double nowMilliseconds = nowSeconds * 1000;
            // Due time is absolute milliseconds; a hidden/menu HUD does not defer the
            // browser's callback. A missing owner or callback fact never becomes blank text.
            for (int i = arrivals.Count - 1; i >= 0; --i)
            {
                var pending = arrivals[i];
                if (nowMilliseconds < pending.DueMilliseconds) continue;
                string sector = game.Sector;
                ScopedArrivalDispatchResult result;
                if (sector != pending.CallbackSector)
                    result = pending.Callback.DispatchDue(SourceArrivalKnown<string?>.Known(sector));
                else if (sector == "hub")
                {
                    var host = UnityEngine.Object.FindFirstObjectByType<NativeApp>();
                    result = pending.Callback.DispatchDue(SourceArrivalKnown<string?>.Known(sector),
                        currentKeyLabels: SourceArrivalKnown<SourceArrivalKeyLabels>.Known(
                            new SourceArrivalKeyLabels(
                                host != null ? host.CockpitKey("engine") : "Y",
                                host != null ? host.CockpitKey("gear") : "N",
                                host != null ? host.CockpitKey("chat") : "Enter")));
                }
                else
                {
                    string? text = ArrivalText(sector);
                    string? name = SectorNavigation.SectorName(sector);
                    if (text == null || name == null) continue; // unknown metadata: withhold
                    result = pending.Callback.DispatchDue(SourceArrivalKnown<string?>.Known(sector),
                        SourceArrivalKnown<SourceArrivalMetadata>.Known(new SourceArrivalMetadata(name, text)));
                }
                if (result.Status == ScopedArrivalDispatchStatus.AwaitingKnownFacts) continue;
                arrivals.RemoveAt(i);
                if (result.Status == ScopedArrivalDispatchStatus.CenterMessage && Current())
                {
                    var m = result.Message!;
                    notices!.CenterMessage(m.Heading, m.Detail, m.DurationSeconds);
                }
            }
            if (!overPresented && CompetitiveMatchState.Arena(game.Sector)
                && game.Matches.Phase == CompetitiveMatchState.SourcePhase.Over
                && game.Matches.OverOutcome.HasValue)
            {
                // Original onEvent('over'): this is the actual accepted server result,
                // not a timer/score guess. End retires Current() before any later draw.
                double own = game.Matches.Team == 1 ? 1 - game.Matches.OverOutcome.Value
                    : game.Matches.OverOutcome.Value;
                notices!.CenterMessage(own == 1 ? "Victory" : own == 0 ? "Defeat" : "Draw", "Match over", 3);
                overPresented = true;
            }
            // Source hudDOM runs once per admitted rendered frame; Layout/Repaint are
            // draw-only. P's presence is NOT native LocalAlive (dead P still exists).
            // While loading, omit HUD invocation; do not let hidden GUI ticks consume time.
            if (!game.Playing || !game.World.Ready || !game.Death.HasShip) return;
            double dt = hasHudClock ? Math.Min(.05, nowSeconds - lastHudSeconds) : .016;
            if (dt == 0) dt = .016; // source RAF zero-raw fallback
            if (dt < 0 || double.IsNaN(dt) || double.IsInfinity(dt)) return;
            hasHudClock = true;
            lastHudSeconds = nowSeconds;
            var hud = new SourceNoticeHudContext(SourceNoticeGameState.Match, SourceNoticeFact.Yes);
            var death = game.Death;
            deathCenterAdmitted = false;
            if (death.Alive)
            {
                notices!.HudTickWithDeath(hud, nowMilliseconds, dt,
                    new SourceDeathHudFacts(SourceNoticeFact.Yes, SourceNoticeFact.Unknown,
                        SourceNoticeFact.Unknown, default, default), out _);
            }
            else if (death.HasCountdown && death.KillerFactKnown)
            {
                // startMatch writes G.over=null at accepted begin. Only an accepted
                // arena over event can change it; Finished==null proves nothing.
                var over = CompetitiveMatchState.Arena(game.Sector)
                    ? game.Matches.Phase == CompetitiveMatchState.SourcePhase.Active
                        ? SourceNoticeFact.Yes : game.Matches.Phase == CompetitiveMatchState.SourcePhase.Over
                            ? SourceNoticeFact.No : SourceNoticeFact.Unknown
                    : SourceNoticeFact.Yes;
                if (over == SourceNoticeFact.Unknown) { notices!.HudTick(hud, nowMilliseconds, dt); return; }
                var effect = notices!.HudTickWithDeath(hud, nowMilliseconds, dt,
                    new SourceDeathHudFacts(SourceNoticeFact.No, over,
                        death.Killer == null ? SourceNoticeFact.No : SourceNoticeFact.Yes,
                        death.Killer == null ? default : SourceDeathName.Known(death.Killer),
                        SourceRespawnValue.Known(death.Seconds)), out _);
                // Over!=null evaluates the branch only to clear _d; that is not
                // a rendered death center. Ownership requires the 0.2s writer.
                deathCenterAdmitted = effect.HasValue && effect.Value.Admitted
                    && effect.Value.RefreshDeathTimer;
            }
            else notices!.HudTick(hud, nowMilliseconds, dt); // death facts unknown: prefix only
        }

        public void Draw(bool visible, float width, float height)
        {
            if (visible && Current()) view?.DrawKnown(true, width, height);
        }

        // Only actual source race publications from the current sector actor may occupy
        // the existing center slot; arenas keep their separate match result UI.
        public void RaceMessage(SourceRace.Message message)
        {
            if (message != null && Current() && game.RaceSupported
                && ReferenceEquals(game.World.RaceCourse, game.Race.Track)
                && game.World.RaceCourse != null)
                notices!.CenterMessage(message.Heading, message.Detail, message.Seconds);
        }

        // Browser centerMsg for the player's own gear, engine, view and tool toggles.
        // Same Current() gate and center slot as RaceMessage; no new notice owner.
        public void ControlMessage(string big, string? small, double durationSeconds)
        {
            if (Current()) notices!.CenterMessage(big, small, durationSeconds);
        }

        // Browser sfx('step') for view and tool-mode changes, through the same cue path.
        public void ControlStep(double seconds)
        {
            if (Current()) CueSound(NoticeSound.Step, seconds);
        }

        public bool TrySnapshot(out SourceNoticeSnapshot snapshot)
        {
            snapshot = null!;
            return Current() && notices!.TrySnapshot(out snapshot!);
        }
    }
}
