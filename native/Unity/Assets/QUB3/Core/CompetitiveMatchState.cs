using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Receive-only match UI state. Scores, rows, ratings and rewards are copied from Node,
    // never derived from kills, local simulation or the rank table.
    public sealed class CompetitiveMatchState
    {
        public sealed class Row
        {
            public readonly string Name;
            public readonly int Team, Kills, Assists, Deaths, Captures, Damage;
            public readonly bool Human, Own;
            public Row(JObject row, int you)
            {
                int id = Number(row["id"]), team = Number(row["team"]);
                if (team < 0 || team > 1) throw new FormatException("Match team");
                Own = id == you;
                Team = team;
                Name = Text(row["name"]);
                Human = RequiredBoolean(row["human"]);
                Kills = Number(row["k"]); Assists = Number(row["a"]);
                Deaths = Number(row["d"]); Captures = Number(row["c"]);
                Damage = Number(row["dmg"]);
            }
        }
        // Initial info(s) and latest same-MID snap().s rows; never estimated from
        // combat events. A missing/unknown row is withheld, not displayed as zero.
        public sealed class LiveRow
        {
            public readonly int Id, Team, Kills, Assists, Deaths, Captures;
            public readonly string Name;
            public readonly bool Human, Own, Alive;
            internal LiveRow(JObject ship, int you)
            {
                Id = Number(ship["id"]); Team = Number(ship["team"]);
                if (Team > 1) throw new FormatException("Live team");
                Name = Text(ship["name"]); Human = RequiredBoolean(ship["human"]);
                Own = Id == you; Alive = RequiredBoolean(ship["alive"]);
                Kills = Number(ship["k"]); Assists = Number(ship["a"]);
                Deaths = Number(ship["d"]); Captures = Number(ship["c"]);
            }
            internal LiveRow(LiveRow old, string name, bool human)
            {
                Id = old.Id; Team = old.Team; Own = old.Own;
                Name = name; Human = human; Alive = old.Alive;
                Kills = old.Kills; Assists = old.Assists;
                Deaths = old.Deaths; Captures = old.Captures;
            }
            internal LiveRow(LiveRow old, JArray snap)
            {
                if (snap.Count < 21 || Number(snap[0]) != old.Id) throw new FormatException("Live snapshot row");
                Id = old.Id; Team = old.Team; Name = old.Name; Human = old.Human; Own = old.Own;
                int flags = Number(snap[13]); Alive = (flags & 1) != 0;
                Kills = Number(snap[16]); Assists = Number(snap[17]);
                Deaths = Number(snap[18]); Captures = Number(snap[20]);
            }
        }
        public IReadOnlyList<LiveRow> LiveRows { get; private set; }
        // Only server dc ids are excluded; gh is a disconnected pilot whose
        // ship remains on the original browser scoreboard. Unknown dc ids may
        // precede their accepted add event in the original phantom() broadcast.
        readonly HashSet<int> decoyIds = new HashSet<int>();
        List<LiveRow> admitted;
        public bool RevealedDecoy(int id) => decoyIds.Contains(id);
        static int ActorId(JToken token)
        {
            if (token?.Type != JTokenType.Integer
                || !int.TryParse(token.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                || id <= 0 || id > 100000000)
                throw new FormatException("Match actor id");
            return id;
        }
        public bool RevealDecoys(JToken token, int generation, long epoch, int mid)
        {
            if (!Current(generation, epoch, mid) || Leaving) return false;
            if (!(token is JArray ids)) throw new FormatException("Decoy ids");
            var parsed = new List<int>();
            foreach (var item in ids)
            {
                int id = ActorId(item);
                if (id == You) throw new FormatException("Own actor cannot be a revealed decoy");
                parsed.Add(id);
            }
            foreach (int id in parsed) decoyIds.Add(id);
            return true;
        }
        public bool AddActor(JObject info, int generation, long epoch, int mid)
        {
            if (!Current(generation, epoch, mid) || Leaving) return false;
            if (info == null) throw new FormatException("Match add info");
            var row = new LiveRow(info, You);
            if (row.Id <= 0 || row.Id == You || admitted == null || row.Team > 1)
                throw new FormatException("Match added actor identity");
            if (admitted.Exists(other => other.Id == row.Id)) return false; // original add ignores existing id
            admitted.Add(row);
            var next = LiveRows == null ? new List<LiveRow>() : new List<LiveRow>(LiveRows);
            next.Add(row); LiveRows = next.AsReadOnly();
            return true;
        }
        public bool RemoveActor(JToken token, int generation, long epoch, int mid)
        {
            if (!Current(generation, epoch, mid) || Leaving) return false;
            int id = ActorId(token);
            if (id == You) return false; // never erase the accepted local pilot identity
            decoyIds.Remove(id); // an eventual reused id must not inherit old dc classification
            admitted?.RemoveAll(row => row.Id == id);
            if (LiveRows != null) LiveRows = new List<LiveRow>(FilterOut(LiveRows, id)).AsReadOnly();
            return true;
        }
        static IEnumerable<LiveRow> FilterOut(IReadOnlyList<LiveRow> rows, int id)
        {
            foreach (var row in rows) if (row.Id != id) yield return row;
        }
        public bool BotActor(JToken idToken, JToken nameToken, int generation, long epoch, int mid)
        {
            if (!Current(generation, epoch, mid) || Leaving) return false;
            int id = ActorId(idToken);
            if (id == You) return false;
            string name = Text(nameToken);
            if (admitted == null) return false;
            int i = admitted.FindIndex(row => row.Id == id);
            if (i < 0) return false;
            var update = new LiveRow(admitted[i], name, false);
            admitted[i] = update;
            if (LiveRows != null)
            {
                var next = new List<LiveRow>(LiveRows);
                int at = next.FindIndex(row => row.Id == id);
                if (at >= 0) { next[at] = update; LiveRows = next.AsReadOnly(); }
            }
            return true;
        }
        public sealed class Result
        {
            public readonly string Mode;
            public readonly double Outcome;
            public readonly int Delta, Credits, Rating, TotalCredits, Team, Score0, Score1;
            public readonly bool Practice, Skirmish, Forfeit;
            public readonly string Trial;
            public readonly IReadOnlyList<Row> Rows;
            internal Result(JObject m, string mode, int you, int team)
            {
                if ((string)m["mode"] != mode || !(m["rows"] is JArray rows) || rows.Count > 32)
                    throw new FormatException("Match result mode/rows");
                Mode = mode; Team = team;
                if (m["res"]?.Type != JTokenType.Integer && m["res"]?.Type != JTokenType.Float)
                    throw new FormatException("Match outcome type");
                Outcome = (double)m["res"];
                if (Outcome != 0 && Outcome != 0.5 && Outcome != 1) throw new FormatException("Match outcome");
                Delta = Signed(m["d"]); Credits = Number(m["cr"]);
                Practice = RequiredBoolean(m["practice"]); Skirmish = RequiredBoolean(m["skirmish"]);
                Forfeit = RequiredBoolean(m["forfeit"]);
                Trial = m["trial"] == null || m["trial"].Type == JTokenType.Null ? null : Text(m["trial"]);
                var sc = Scores(m["sc"]); Score0 = sc[0]; Score1 = sc[1];
                var prof = m["prof"] as JObject ?? throw new FormatException("Match profile");
                Rating = Number(mode == "solo" ? prof["solo"]?["rating"] : prof["rating"]);
                TotalCredits = Number(prof["credits"]);
                var resultRows = new List<Row>();
                bool own = false;
                foreach (JObject item in rows)
                {
                    var row = new Row(item, you);
                    if (row.Own) { if (own || row.Team != team) throw new FormatException("Own result row"); own = true; }
                    resultRows.Add(row);
                }
                if (!own) throw new FormatException("Missing own result row");
                Rows = resultRows.AsReadOnly();
            }
        }
        // Source _partB.js updBeacons/hudDOM: server bc() triples only. No local
        // capture, score or owner is computed from ship positions.
        public sealed class Beacon
        {
            public readonly int Owner, State;
            public readonly double Progress;
            internal Beacon(JArray row)
            {
                if (row == null || row.Count != 3) throw new FormatException("Beacon triple");
                Owner = Signed(row[0]);
                if (Owner < -1 || Owner > 1) throw new FormatException("Beacon owner");
                if (row[1]?.Type != JTokenType.Float && row[1]?.Type != JTokenType.Integer)
                    throw new FormatException("Beacon progress type");
                Progress = (double)row[1];
                if (double.IsNaN(Progress) || double.IsInfinity(Progress) || Progress < -1 || Progress > 1)
                    throw new FormatException("Beacon progress");
                State = Number(row[2]);
                if (State > 2) throw new FormatException("Beacon state");
            }
        }
        static IReadOnlyList<Beacon> ParseBeacons(JToken token, string mode)
        {
            if (token == null) return null; // Absent is unknown, never neutral.
            if (!(token is JArray list) || list.Count != (mode == "dom" ? 3 : 0))
                throw new FormatException("Beacon count");
            var parsed = new List<Beacon>(list.Count);
            foreach (var item in list)
                parsed.Add(new Beacon(item as JArray));
            return parsed.AsReadOnly();
        }
        public sealed class Offer
        {
            public readonly string Id, From, To;
            public readonly bool Incoming;
            // Server wall-clock expiry in ms (browser offer.expires); 0 when absent.
            public readonly long Expires;
            internal Offer(JObject o)
            {
                Id = Text(o["id"]); From = Text(o["from"]); To = Text(o["to"]);
                var ex = o["expires"];
                if (ex != null && (ex.Type == JTokenType.Integer || ex.Type == JTokenType.Float))
                {
                    double d = (double)ex;
                    if (!double.IsNaN(d) && !double.IsInfinity(d) && d > 0 && d < 1e15) Expires = (long)d;
                }
                if (Id.Length != 24 || !System.Text.RegularExpressions.Regex.IsMatch(Id, "^[0-9a-f]{24}$"))
                    throw new FormatException("Challenge id");
                Incoming = RequiredBoolean(o["incoming"]);
            }
        }
        public int Generation { get; private set; } = -1;
        public long Epoch { get; private set; }
        public int Mid { get; private set; } = -1;
        public int You { get; private set; }
        public int Team { get; private set; }
        public string Mode { get; private set; }
        public bool Queued { get; private set; }
        public string QueueMode { get; private set; }
        public int QueueCount { get; private set; }
        public int? QueueSeconds { get; private set; }
        public int Score0 { get; private set; }
        public int Score1 { get; private set; }
        public int Seconds { get; private set; }
        public bool SecondsKnown { get; private set; }
        public int Countdown { get; private set; }
        public int? Goal { get; private set; }
        public bool? Practice { get; private set; }
        public bool? Skirmish { get; private set; }
        public string Trial { get; private set; }
        public IReadOnlyList<Beacon> Beacons { get; private set; }
        public Offer Challenge { get; private set; }
        public Result Finished { get; private set; }
        // End receipts retain their source MID after the active MID is cleared.
        public int FinishedMid { get; private set; } = -1;
        public bool Leaving { get; private set; }
        public enum SourcePhase { Unknown, Active, Over, Finished }
        // Original startMatch writes G.over=null. Only a validated current 'over'
        // event changes this fact; Finished==null alone does not prove G.over.
        public SourcePhase Phase { get; private set; }
        public double? OverOutcome { get; private set; }
        public IReadOnlyList<ArenaTurretPresentation.Turret> Turrets { get; private set; }
        public double? TurretSourceMilliseconds { get; private set; }
        // Local command-flight state, NEVER an authoritative queue/offer/match fact.
        // Lobby and dueloffer have no wire request ID. Match only the current Hub
        // generation/world/MID and relevant response shape; never infer server state.
        public const double RequestWaitSeconds = 8;
        public string PendingAction { get; private set; }
        public string PendingMode { get; private set; }
        public int PendingPilot { get; private set; }
        public string PendingOfferId { get; private set; }
        public string PendingTargetName { get; private set; }
        public string PendingRequesterName { get; private set; }
        public int PendingRetries { get; private set; }
        double pendingSince;
        int pendingGeneration, pendingMid;
        long pendingEpoch;
        public bool PendingTimedOut(double now) => PendingAction != null
            && !double.IsNaN(now) && !double.IsInfinity(now)
            && now - pendingSince >= RequestWaitSeconds;
        public bool PendingScope(int generation, long epoch, int mid) => PendingAction != null
            && generation == pendingGeneration && epoch == pendingEpoch && mid == pendingMid;
        public bool CanRetryPending(int generation, long epoch, int mid, double now) =>
            PendingScope(generation, epoch, mid) && PendingRetries == 0 && PendingTimedOut(now);
        public bool MarkPending(string action, string mode, int pilot, string offerId,
            string targetName, string requesterName, int generation, long epoch, int mid,
            double now, bool retry = false)
        {
            if (double.IsNaN(now) || double.IsInfinity(now) || mid < 0) return false;
            if (retry)
            {
                if (!CanRetryPending(generation, epoch, mid, now)
                    || PendingAction != action || PendingMode != mode || PendingPilot != pilot
                    || PendingOfferId != offerId || PendingTargetName != targetName
                    || PendingRequesterName != requesterName) return false;
                PendingRetries++;
                pendingSince = now;
                return true;
            }
            if (PendingAction != null) return false;
            PendingAction = action; PendingMode = mode; PendingPilot = pilot;
            PendingOfferId = offerId; PendingTargetName = targetName;
            PendingRequesterName = requesterName;
            pendingGeneration = generation; pendingEpoch = epoch; pendingMid = mid;
            pendingSince = now; PendingRetries = 0;
            return true;
        }
        void ClearPending()
        {
            PendingAction = PendingMode = PendingOfferId = PendingTargetName = PendingRequesterName = null;
            PendingPilot = PendingRetries = 0;
            pendingGeneration = pendingMid = -1; pendingEpoch = 0; pendingSince = 0;
        }
        public void AcknowledgeLobby(JObject reply, int generation, long epoch, int mid)
        {
            if (!PendingScope(generation, epoch, mid)) return;
            if (PendingAction == "queue" && Queued && QueueMode == PendingMode)
                ClearPending();
            else if (PendingAction == "cancel" && reply["cancel"]?.Type == JTokenType.Boolean
                && (bool)reply["cancel"] && !Queued) ClearPending();
        }
        public void AcknowledgeDuel(JObject reply, Offer before,
            int generation, long epoch, int mid)
        {
            if (!PendingScope(generation, epoch, mid)) return;
            if (PendingAction == "duelchallenge" && Challenge != null && !Challenge.Incoming
                && Challenge.To == PendingTargetName && Challenge.From == PendingRequesterName)
                ClearPending();
            else if ((PendingAction == "duelcancel"
                || PendingAction == "duelaccept" && !string.IsNullOrEmpty((string)reply["msg"]))
                && (before == null || before.Id == PendingOfferId) && Challenge == null
                && (reply["offer"] == null || reply["offer"].Type == JTokenType.Null))
                ClearPending();
        }
        public void RefusePending(string message, int generation, long epoch, int mid)
        {
            if (!PendingScope(generation, epoch, mid) || message == null) return;
            bool refused = (PendingAction == "queue" || PendingAction == "practice")
                && message == "Choose a pilot name first."
                || PendingAction == "queue" &&
                (message == "Leave your party to search for ranked 1v1."
                 || message == "Your party leader starts matches."
                 || message == "Everyone in the party has to be out of matches first."
                 || message == "Ranked takes parties of up to 5.")
                || PendingAction == "practice" &&
                (message == "Your party leader starts matches."
                 || message == "Practice takes parties of up to 5.")
                || PendingAction == "duelchallenge" &&
                (message == "Duels need two free pilots in the Hub. Cancel your search or pending challenge first."
                 || message == "That pilot is no longer available."
                 || message == "Wait a moment before challenging again.");
            if (refused) ClearPending();
        }
        public bool InMatch => Mid >= 0 && Mode != null && Finished == null;
        public static bool Arena(string mode) => mode == "tdm" || mode == "dom" || mode == "solo" || mode == "duel";
        public void Reset(int generation)
        {
            Generation = generation; Epoch = 0; Mid = FinishedMid = -1; Mode = QueueMode = null;
            Queued = false; Challenge = null; Finished = null; Leaving = false;
            QueueCount = Score0 = Score1 = Seconds = Countdown = 0; QueueSeconds = null;
            Goal = null; Practice = Skirmish = null; Trial = null; Beacons = null; SecondsKnown = false; LiveRows = null;
            Phase = SourcePhase.Unknown; OverOutcome = null; Turrets = null; TurretSourceMilliseconds = null;

            admitted = null; decoyIds.Clear();
            ClearPending();

        }
        public void Begin(JObject match, int generation, long epoch, int mid, int you)
        {
            string mode = (string)match["mode"];
            if (!Arena(mode) || !(match["ships"] is JArray ships)) throw new FormatException("Match admission");
            int? team = null;
            foreach (JObject ship in ships)
                if (Number(ship["id"]) == you)
                {
                    if (team.HasValue) throw new FormatException("Duplicate own match ship");
                    team = Number(ship["team"]);
                }
            if (!team.HasValue || team < 0 || team > 1) throw new FormatException("Own match team");
            if (ships.Count > 32) throw new FormatException("Live row count");
            List<LiveRow> live = null;
            // Old/minimal admission recordings have no complete info(s) statistics.
            // Withhold their rows rather than inventing zeroes or an AI label.
            bool hasLive = true;
            foreach (JObject ship in ships)
                if (ship["name"] == null || ship["human"] == null || ship["alive"] == null
                    || ship["k"] == null || ship["a"] == null || ship["d"] == null || ship["c"] == null)
                    hasLive = false;
            if (hasLive)
            {
                live = new List<LiveRow>();
                var ids = new HashSet<int>();
                foreach (JObject ship in ships)
                {
                    var row = new LiveRow(ship, you);
                    if (!ids.Add(row.Id) || row.Own && row.Team != team) throw new FormatException("Live row identity");
                    live.Add(row);
                }
            }
            var beacons = ParseBeacons(match["bc"], mode);
            int? goal = match["goal"] == null ? (int?)null : Number(match["goal"]);
            bool? practice = match["practice"] == null ? (bool?)null : RequiredBoolean(match["practice"]);
            bool? skirmish = match["skirmish"] == null ? (bool?)null : RequiredBoolean(match["skirmish"]);
            string trial = match["trial"]?.Type == JTokenType.Null ? null
                : match["trial"] == null ? null : Text(match["trial"]);
            int? startSeconds = match["time"] == null ? (int?)null : Number(match["time"]);
            var scores = Scores(match["sc"]);
            int countdown = CountdownSeconds(match["cd"]);
            Generation = generation; Epoch = epoch; Mid = mid; FinishedMid = -1; You = you; Team = team.Value; Mode = mode;
            Score0 = scores[0]; Score1 = scores[1]; Countdown = countdown;
            Seconds = startSeconds ?? 0; SecondsKnown = startSeconds.HasValue; Goal = goal; Practice = practice; Skirmish = skirmish; Trial = trial; Beacons = beacons;
            admitted = live == null ? new List<LiveRow>() : new List<LiveRow>(live); decoyIds.Clear();
            LiveRows = live?.AsReadOnly();
            Queued = false; QueueMode = null; QueueSeconds = null; Challenge = null; Finished = null; Leaving = false;
            ClearPending();
            Phase = SourcePhase.Active; OverOutcome = null; Turrets = Array.Empty<ArenaTurretPresentation.Turret>(); TurretSourceMilliseconds = null;
        }
        public bool Current(int generation, long epoch, int mid) =>
            InMatch && Generation == generation && Epoch == epoch && Mid == mid;
        public void Snapshot(JObject m, int generation, long epoch, IReadOnlyDictionary<int, RemoteShip> ships = null)
        {
            if (!Current(generation, epoch, Number(m["mid"])) || Leaving) return;
            var score = Scores(m["sc"]);
            int seconds = Number(m["tm"]);
            int countdown = CountdownSeconds(m["cd"]);
            var beacons = ParseBeacons(m["bc"], Mode);
            // Source ts is Date.now(), not the frame receipt clock. Out-of-order
            // presentation cannot resurrect an older turret/owner pose.
            double? sourceTime = null;
            IReadOnlyList<ArenaTurretPresentation.Turret> turrets = null;
            if (m["ts"] != null)
            {
                if (m["ts"].Type != JTokenType.Integer && m["ts"].Type != JTokenType.Float)
                    throw new FormatException("Turret source clock");
                sourceTime = (double)m["ts"];
                if (double.IsNaN(sourceTime.Value) || double.IsInfinity(sourceTime.Value)
                    || sourceTime.Value < 0) throw new FormatException("Turret source clock");
                if (TurretSourceMilliseconds.HasValue && sourceTime < TurretSourceMilliseconds)
                    return;
                turrets = ArenaTurretPresentation.Snapshot(m["tu"], ships, generation, epoch, Mid);
            }
            else if (m["tu"] != null) throw new FormatException("Unclocked turret snapshot");
            IReadOnlyList<LiveRow> live = null;
            // The ordinary original server always emits s. If absent, no current
            // scoreboard rows are asserted; the score/timer remain valid receipts.
            if (m["s"] != null)
            {
                if (!(m["s"] is JArray rows) || rows.Count > 32)
                    throw new FormatException("Live snapshot rows");
                var previous = new Dictionary<int, LiveRow>();
                if (admitted != null)
                    foreach (var row in admitted) previous.Add(row.Id, row);
                var updates = new Dictionary<int, LiveRow>();
                var seen = new HashSet<int>();
                foreach (var item in rows)
                {
                    if (!(item is JArray snap) || snap.Count < 21) throw new FormatException("Live snapshot row");
                    int id = ActorId(snap[0]);
                    if (!seen.Add(id)) throw new FormatException("Duplicate live row");
                    // Unknown actor rows are withheld until a scoped add, never
                    // guessed from a name, kill, team or match score.
                    if (previous.TryGetValue(id, out var old)) updates.Add(id, new LiveRow(old, snap));
                }
                var next = new List<LiveRow>();
                if (admitted != null)
                    for (int i = 0; i < admitted.Count; i++)
                    {
                        if (!updates.TryGetValue(admitted[i].Id, out var update)) continue;
                        admitted[i] = update;
                        next.Add(update); // original scoreboard order is admitted order, not snap row order
                    }
                live = next.AsReadOnly();
            }
            Score0 = score[0]; Score1 = score[1]; Seconds = seconds; Countdown = countdown;
            LiveRows = live; SecondsKnown = true; Beacons = beacons; // Missing does not reuse a stale objective.
            Turrets = turrets; TurretSourceMilliseconds = sourceTime;

        }
        public bool End(JObject m, int generation, long epoch)
        {
            if (!Current(generation, epoch, Number(m["mid"]))) return false;
            var result = new Result(m, Mode, You, Team);
            ClearPending();
            Finished = result; FinishedMid = Mid; Mid = -1; Challenge = null; Queued = false; Leaving = false; Beacons = null; LiveRows = null; SecondsKnown = false; admitted = null; decoyIds.Clear();
            Phase = SourcePhase.Finished; OverOutcome = null; Turrets = null; TurretSourceMilliseconds = null;
            return true;
        }
        public void Event(JArray e, int generation, long epoch, int mid,
            IReadOnlyDictionary<int, RemoteShip> ships)
        {
            if (!Current(generation, epoch, mid) || Leaving || e == null || e.Count == 0) return;
            string kind = (string)e[0];
            if (kind == "over")
            {
                if (e.Count != 2 || e[1]?.Type != JTokenType.Float && e[1]?.Type != JTokenType.Integer)
                    throw new FormatException("Match over event");
                double value = (double)e[1];
                if (value != 0 && value != .5 && value != 1) throw new FormatException("Match over result");
                if (Phase != SourcePhase.Active) return; // never rewrite an accepted over
                Phase = SourcePhase.Over; OverOutcome = value;
            }
            else if (kind == "tu" || kind == "tx")
                Turrets = ArenaTurretPresentation.Event(e, Turrets, ships, generation, epoch, mid);
        }
        public void Lobby(JObject m) => LobbyCore(m, false);
        internal bool LobbyFromSoloResult(JObject m) => LobbyCore(m, true);
        bool LobbyCore(JObject m, bool fromSoloResult)
        {
            int n = Number(m["n"]);
            bool cancel = Boolean(m["cancel"], false);
            string mode = (string)m["mode"];
            if (mode != null && mode != "tdm" && mode != "dom" && mode != "any" && mode != "solo")
                throw new FormatException("Queue mode");
            int? seconds = m["in"] == null || m["in"].Type == JTokenType.Null ? (int?)null : Number(m["in"]);
            if (fromSoloResult)
            {
                if (InMatch || Finished?.Mode != "solo" || cancel || n <= 0 || mode != "solo") return false;
                Finished = null; FinishedMid = -1; Mode = null;
                Queued = true; QueueCount = n; QueueSeconds = seconds; QueueMode = mode;
                return true;
            }
            if (InMatch || Finished != null) return false;
            Queued = !cancel && n > 0;
            QueueCount = Queued ? n : 0; QueueSeconds = Queued ? seconds : null;
            QueueMode = Queued ? mode : null;
            return true;
        }
        // Browser dueloffer handler calls notice(m.msg); exposed so the UI can surface it.
        public string DuelMessage { get; private set; }
        public int DuelMessageSerial { get; private set; }
        public void Duel(JObject m)
        {
            if (m["msg"]?.Type == JTokenType.String && ((string)m["msg"]).Length > 0 && ((string)m["msg"]).Length <= 200)
            { DuelMessage = (string)m["msg"]; DuelMessageSerial++; }
            if (m["offer"] == null || m["offer"].Type == JTokenType.Null) { Challenge = null; return; }
            if (InMatch || Finished != null) return;
            Challenge = new Offer(m["offer"] as JObject ?? throw new FormatException("Challenge"));
        }
        public void RequestLeave() { if (InMatch) Leaving = true; }
        public void Abandon() { ClearPending(); Mid = FinishedMid = -1; Mode = null; Challenge = null; Queued = false; Finished = null; Leaving = false; Beacons = null; Goal = null; Practice = Skirmish = null; Trial = null; SecondsKnown = false; LiveRows = null; admitted = null; decoyIds.Clear(); Phase = SourcePhase.Unknown; OverOutcome = null; Turrets = null; TurretSourceMilliseconds = null; }
        static int CountdownSeconds(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer))
                throw new FormatException("Countdown");
            double cd = (double)token;
            if (double.IsNaN(cd) || double.IsInfinity(cd) || cd < 0 || cd > 1000000)
                throw new FormatException("Countdown");
            return (int)Math.Ceiling(cd);
        }
        static int[] Scores(JToken token)
        {
            if (!(token is JArray a) || a.Count != 2) throw new FormatException("Match scores");
            return new[] { Number(a[0]), Number(a[1]) };
        }
        static int Signed(JToken t)
        {
            if (t == null || t.Type != JTokenType.Integer) throw new FormatException("Match integer");
            return (int)t;
        }
        static int Number(JToken t) { int v = Signed(t); if (v < 0 || v > 100000000) throw new FormatException("Match number"); return v; }
        static string Text(JToken t)
        {
            if (t?.Type != JTokenType.String || ((string)t).Length > 128) throw new FormatException("Match text");
            return (string)t;
        }
        // These fields are always emitted by original info(s), finish() and dueloffer.
        // Missing is unknown, never an invented "AI", "unranked" or outgoing challenge.
        static bool RequiredBoolean(JToken t)
        {
            if (t?.Type != JTokenType.Boolean) throw new FormatException("Match boolean missing");
            return (bool)t;
        }
        static bool Boolean(JToken t, bool absent = false)
        {
            if (t == null) return absent;
            if (t.Type != JTokenType.Boolean) throw new FormatException("Match boolean");
            return (bool)t;
        }
    }
}
