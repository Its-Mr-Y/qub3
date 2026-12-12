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
        World? world;
        RemoteShip? actor;
        int generation, mid, spawn;
        long epoch;
        bool hasHudClock;
        double lastHudSeconds;
        bool deathCenterAdmitted;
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
        }

        // Source center slots persist across respawn; only the delayed callback is
        // pinned to the scheduling spawn, so it cannot cross an accepted new ship life.
        bool ArrivalCurrent() => Current() && game.Predictor.Spawn == spawn
            && actor != null && actor.ScopeSpawn == spawn;

        public void Retire()
        {
            notices?.Retire();
            foreach (var a in arrivals) a.Callback.Retire();
            arrivals.Clear();
            notices = null;
            view = null;
            world = null;
            actor = null;
            hasHudClock = deathCenterAdmitted = stationNoteOwned = false;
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

        // Raw shared.js SECTOR_TEXT arrival strings, not SectorNavigation's already
        // stripped hint. Read again at delivery; plan does not capture metadata.
        static string? ArrivalText(string sector)
        {
            switch (sector)
            {
                case "hub": return "The Hub. Unload, refit, pick a gate.";
                case "haven": return "Haven. Plenty of rock, nobody shooting.";
                case "drift": return "The Drift. Keep a little room to turn.";
                case "rim": return "Black Rim. Check what you brought.";
                default: return null;
            }
        }

        public SourceNoticeRoute? Accepted(string message, bool loss, bool match, double frameSeconds)
        {
            if (!match)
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

        public void Frame(double nowSeconds)
        {
            if (!Current()) { Retire(); return; }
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
                    result = pending.Callback.DispatchDue(SourceArrivalKnown<string?>.Known(sector),
                        currentKeyLabels: SourceArrivalKnown<SourceArrivalKeyLabels>.Known(
                            new SourceArrivalKeyLabels("Y", "N", "Enter")));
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
                // Source startMatch sets G.over=null. Native only admits sector matches,
                // never result modes; do not substitute a falsy/absent wire field.
                var effect = notices!.HudTickWithDeath(hud, nowMilliseconds, dt,
                    new SourceDeathHudFacts(SourceNoticeFact.No, SourceNoticeFact.Yes,
                        death.Killer == null ? SourceNoticeFact.No : SourceNoticeFact.Yes,
                        death.Killer == null ? default : SourceDeathName.Known(death.Killer),
                        SourceRespawnValue.Known(death.Seconds)), out _);
                deathCenterAdmitted = effect.HasValue && effect.Value.Admitted;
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

        public bool TrySnapshot(out SourceNoticeSnapshot snapshot)
        {
            snapshot = null!;
            return Current() && notices!.TrySnapshot(out snapshot!);
        }
    }
}
