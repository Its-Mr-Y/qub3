using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native.FishingPolicy;
using Qub3.Native.ProposedFishing;

namespace Qub3.Native
{
    // Received display facts only. Never predicts bite, fish species, catch, inventory or server outcomes.
    // Game alone calls this after accepting the current socket/match/world/spawn lifecycle.
    public sealed class NativeFishingState
    {
        // Host-only mode discriminator. No rig in opt-in1.6 is neither a gun
        // nor a mining authorization. Mining1.7 must use its OWN tool context.
        public static Command ModeCommand(Command command, bool fishingMode, bool admitted)
        {
            if (!fishingMode) return command; // ordinary guns remain completely untouched
            command.FishingTool = admitted;
            command.FireSecondary = false;
            if (!admitted) command.FirePrimary = false;
            return command;
        }

        // Game.Step-only second gate: fit/world/life can disappear after Host sampled.
        public static Command AdmitRequestedTool(Command command, bool admitted)
        {
            bool requestedFishing = command.FishingTool;
            if (!requestedFishing) return command; // no fishing request means normal weapon input
            command.FishingTool = admitted;
            command.FireSecondary = false;
            if (!admitted) command.FirePrimary = false;
            return command;
        }

        public sealed class Line
        {
            public readonly int ShipId;
            public readonly object Owner;
            public readonly RopeState Rope;
            internal Line(int id, object owner, RopeState rope) { ShipId = id; Owner = owner; Rope = rope; }
        }
        // Synchronous receive-only presentation facts, never gameplay or protocol authority.
        // Optional subscribers cannot invalidate an already accepted domain packet.
        public readonly struct PhaseFact
        {
            public readonly bool BeforeKnown, AfterKnown;
            public readonly FishingPhase? Before, After;
            public readonly string Reason;
            public PhaseFact(bool beforeKnown, FishingPhase? before, bool afterKnown,
                FishingPhase? after, string reason)
            { BeforeKnown = beforeKnown; Before = before; AfterKnown = afterKnown; After = after; Reason = reason; }
        }
        public readonly struct CatchFact
        {
            public readonly string Species, Rarity;
            public readonly int Count;
            public readonly bool Junk;
            public CatchFact(string species, string rarity, int count, bool junk)
            { Species = species; Rarity = rarity; Count = count; Junk = junk; }
        }
        public readonly struct PublicFact
        {
            public readonly bool Splash, Strong, SameLineOwner, AdmittedActor;
            public readonly int ActorId;
            public readonly object Actor;
            public readonly V3? Hook;
            public readonly string Species;
            public readonly V3 Point;
            public PublicFact(int id, object actor, V3? hook, bool strong, bool sameOwner)
            { Splash = true; ActorId = id; Actor = actor; AdmittedActor = actor != null;
              Hook = hook; Strong = strong; SameLineOwner = sameOwner; Species = null; Point = default; }
            public PublicFact(int id, string species, V3 point)
            { Splash = false; ActorId = id; Actor = null; AdmittedActor = false;
              Hook = null; Strong = false; SameLineOwner = false; Species = species; Point = point; }
        }
        public event Action<PhaseFact> PhaseAccepted;
        public event Action<CatchFact> CatchAccepted;
        public event Action<PublicFact> PublicAccepted;
        static void Present<T>(Action<T> listener, T fact)
        {
            if (listener == null) return;
            foreach (Action<T> callback in listener.GetInvocationList())
                try { callback(fact); } catch (Exception e) when (!(e is OutOfMemoryException)) { /* optional presentation */ }
        }
        readonly Dictionary<int, Line> lines = new Dictionary<int, Line>();
        readonly List<int> shipOrder = new List<int>();
        // Last accepted per-species receipt sequence; the server increments flog[id] on each catch.
        readonly Dictionary<string, int> catchCounts = new Dictionary<string, int>();
        public readonly FishingPhasePolicy Phase = new FishingPhasePolicy();
        public IEnumerable<Line> Lines
        {
            get { foreach (int id in shipOrder) if (lines.TryGetValue(id, out var line)) yield return line; }
        }
        // Accepted active visual lines only; a private phase alone does not allocate a scene.
        public bool HasLines => lines.Count != 0;
        public Line LocalLine(int id) => lines.TryGetValue(id, out var line) ? line : null;
        public IEnumerable<int> ShipIdsInOrder => shipOrder.AsReadOnly();
        public JObject LastCatch { get; private set; }
        public int? OfferedTag { get; private set; }
        public int? PocketTag { get; private set; }
        public int? TrailTag { get; private set; }
        public V3? Pocket { get; private set; }
        public JArray Trail { get; private set; }
        public double TrailSpeed { get; private set; }
        public int TrailSerial { get; private set; } // bumps per received trail so views can restart playback
        public readonly Dictionary<int, JObject> Marks = new Dictionary<int, JObject>();
        /// <summary>match.peachSites (Haven only): Puff is the dust position, Rock/Support the host voxel.</summary>
        public readonly List<PeachSite> PeachSites = new List<PeachSite>();
        public struct PeachSite { public int Rock, Support; public V3 Puff, Aim; }
        public bool CatchCardPending { get; private set; }
        // Browser centerMsg(title, detail, seconds) / bigNote facts from accepted phase ends, misses and catches.
        // Presentation only (NativeFishingHUD draws it); NoticeSeq increments for every new notice.
        public int NoticeSeq { get; private set; }
        public string NoticeTitle { get; private set; }
        public string NoticeDetail { get; private set; }
        public double NoticeSeconds { get; private set; }
        public string BigNote { get; private set; }
        void PostNotice(string title, string detail, double seconds, string bigNote = null)
        {
            NoticeTitle = title ?? ""; NoticeDetail = detail ?? ""; NoticeSeconds = seconds;
            BigNote = bigNote; NoticeSeq++;
        }
        // Receipt-only witness retained through trail -> pocket -> mark, including one-Pump sequences.
        public int? RetiredCatchTag { get; private set; }
        public void AcknowledgeCard() { CatchCardPending = false; }
        public void ClearOfferedTag() => OfferedTag = null;
        public void Reset()
        {
            lines.Clear(); shipOrder.Clear(); catchCounts.Clear(); Phase.Reset(); LastCatch = null; NoticeSeq = 0; NoticeTitle = NoticeDetail = BigNote = null;
            OfferedTag = PocketTag = TrailTag = RetiredCatchTag = null; Pocket = null; Trail = null; Marks.Clear(); PeachSites.Clear(); CatchCardPending = false;
        }
        static int Id(JToken t)
        {
            if (t == null || t.Type != JTokenType.Integer || (long)t < 0 || (long)t > int.MaxValue)
                throw new FormatException("Invalid fishing identity");
            return (int)t;
        }
        static double Number(JToken t)
        {
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float))
                throw new FormatException("Missing fishing number");
            double n = (double)t;
            if (double.IsNaN(n) || double.IsInfinity(n) || Math.Abs(n) > 10000000)
                throw new FormatException("Invalid fishing number");
            return n;
        }
        static V3 Point(JToken t)
        {
            if (!(t is JArray a) || a.Count != 3) throw new FormatException("Invalid fishing point");
            return new V3(Number(a[0]), Number(a[1]), Number(a[2]));
        }
        static V3[] Path(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null; // known absent path, not a fabricated bend
            if (!(t is JArray a) || a.Count < 2 || a.Count > 96) throw new FormatException("Invalid fishing path");
            var path = new V3[a.Count];
            for (int i = 0; i < a.Count; i++) path[i] = Point(a[i]);
            return path;
        }
        static bool TryEffectNumber(JToken t, out double value)
        {
            value = 0;
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return false;
            value = (double)t;
            return !double.IsNaN(value) && !double.IsInfinity(value) && Math.Abs(value) <= 10000000;
        }
        static bool Flag(JToken t) => t?.Type == JTokenType.Boolean && (bool)t;
        public void Begin(JObject match, IReadOnlyDictionary<int, RemoteShip> ships)
        {
            Reset();
            foreach (JObject ship in (JArray)match["ships"])
                shipOrder.Add(Id(ship["id"])); // original G.ships order; never dictionary insertion guess
            if (match["lines"] != null && match["lines"].Type != JTokenType.Null)
            {
                if (!(match["lines"] is JArray rows) || rows.Count > 128) throw new FormatException("Invalid initial fishing lines");
                foreach (JToken token in rows)
                {
                    if (!(token is JArray row) || row.Count != 5) throw new FormatException("Invalid initial fishing line");
                    int id = Id(row[0]);
                    if (ships.TryGetValue(id, out var owner)) SetLine(id, owner, Point(new JArray(row[1], row[2], row[3])), Path(row[4]), true);
                }
            }
            if (match["peachSites"] is JArray sites)
            {
                // Advisory HUD data only; a malformed row is skipped, never fatal to the match.
                foreach (JToken token in sites)
                {
                    try
                    {
                        if (!(token is JObject site)) continue;
                        var puff = Point(site["puff"]);
                        var aim = site["aim"] != null && site["aim"].Type != JTokenType.Null
                            ? Point(site["aim"]) : puff;
                        PeachSites.Add(new PeachSite { Rock = Id(site["rock"]), Support = Id(site["support"]), Puff = puff, Aim = aim });
                    }
                    catch (FormatException) { }
                }
            }
            if (match["peachMarks"] is JArray marks)
            {
                foreach (JObject mark in marks) Mark(mark);
            }
            else if (match["peachMarks"] != null && match["peachMarks"].Type != JTokenType.Null)
                throw new FormatException("Invalid marks");
            Phase.BeginKnownEnded(); // authoritative initial match has no private phase; lines remain visuals.
        }
        public void AddShip(int id)
        {
            if (!shipOrder.Contains(id)) shipOrder.Add(id);
            lines.Remove(id);
        }
        public void RemoveShip(int id)
        {
            shipOrder.Remove(id); lines.Remove(id);
        }
        void SetLine(int id, RemoteShip actor, V3 hook, V3[] path, bool settled = false)
        {
            if (lines.TryGetValue(id, out var previous) && ReferenceEquals(previous.Owner, actor))
                KnownRopePresentation.UpdateTarget(previous.Rope, hook, path);
            else lines[id] = new Line(id, actor, KnownRopePresentation.Create(hook, path, settled));
        }
        // fl/fb/fc are broadcast visuals, NOT private bites or loot. The original fl update
        // only replaces a path when >1 points, retaining prior routing on absent path.
        public void Event(JArray e, IReadOnlyDictionary<int, RemoteShip> ships)
        {
            if (e.Count < 2) throw new FormatException("Short fishing event");
            string kind = (string)e[0]; int id = Id(e[1]);
            if (kind == "fb")
            {
                if (e.Count != 3) throw new FormatException("Invalid fishing splash");
                int strong = Id(e[2]); // Existing domain acceptance precedes the typed visual.
                ships.TryGetValue(id, out var splashActor);
                lines.TryGetValue(id, out var line);
                bool same = splashActor != null && line != null && ReferenceEquals(splashActor, line.Owner);
                // Capture the exact previous hook BEFORE any later fl/fc clears the line.
                Present(PublicAccepted, new PublicFact(id, splashActor, same ? line.Rope.Target : (V3?)null,
                    strong != 0, same));
                return;
            }
            if (kind == "fc")
            {
                if (e.Count != 6) throw new FormatException("Invalid public catch");
                lines.Remove(id); // Keep original domain behavior even if visual facts are unavailable.
                if (e[2]?.Type == JTokenType.String && FishingCatalog.FishById.ContainsKey((string)e[2])
                    && TryEffectNumber(e[3], out double x) && TryEffectNumber(e[4], out double y)
                    && TryEffectNumber(e[5], out double z))
                    Present(PublicAccepted, new PublicFact(id, (string)e[2], new V3(x, y, z)));
                return;
            }
            if (kind == "rem") { RemoveShip(id); return; }
            if (kind != "fl") throw new FormatException("Unknown fishing event");
            if (e.Count == 2) { lines.Remove(id); return; }
            if (e.Count != 6) throw new FormatException("Invalid fishing line event");
            var point = new V3(Number(e[2]), Number(e[3]), Number(e[4]));
            var path = Path(e[5]);
            if (ships.TryGetValue(id, out var actor)) SetLine(id, actor, point, path);
        }
        public void State(JObject m, double nowMs, int localId, RemoteShip own)
        {
            JToken ph = m["ph"];
            if (ph == null) throw new FormatException("Missing private fishing phase");
            if (m["why"] != null && m["why"].Type != JTokenType.Null
                && (m["why"].Type != JTokenType.String || ((string)m["why"]).Length > 32))
                throw new FormatException("Invalid fishing reason");
            var packet = new FishingPhasePacket { Reason = (string)m["why"] };
            if (ph.Type == JTokenType.Null) packet.Phase = FishingPhase.Ended;
            else switch ((string)ph)
            {
                case "wait": packet.Phase = FishingPhase.Wait; break;
                case "bite": packet.Phase = FishingPhase.Bite; break;
                case "reel": packet.Phase = FishingPhase.Reel; break;
                case "retrieve": packet.Phase = FishingPhase.Retrieve; break;
                default: throw new FormatException("Invalid private fishing phase");
            }
            if (packet.Phase != FishingPhase.Ended)
            {
                // Source miss overwrites absent metrics with unknown but keeps the previous rope path.
                if (packet.Reason == "miss")
                {
                    if (packet.Phase != FishingPhase.Wait || Phase.Snapshot?.Phase != FishingPhase.Wait)
                        throw new FormatException("Miss without a waiting line");
                    packet = new FishingPhasePacket
                    {
                        Phase = FishingPhase.Wait, Reason = "miss", Hook = Point(m["b"]),
                        Gas = Flag(m["gas"]), Drag = Flag(m["drag"]),
                        Snag = Flag(m["snag"]), Tracked = Flag(m["tracked"]),
                        FirstCatchHelp = Flag(m["firstCatchHelp"])
                        // Original Object.assign writes absent tn/pg/p/len as undefined;
                        // only the existing RopeState.path persists across fishLine's update.
                    };
                }
                else
                {
                    foreach (string field in new[] { "gas", "drag", "snag", "tracked", "firstCatchHelp" })
                        if (m[field]?.Type != JTokenType.Boolean) throw new FormatException("Invalid fishing flag: " + field);
                    if (m["id"] != null && m["id"].Type != JTokenType.Null && m["id"].Type != JTokenType.String
                        || m["r"] != null && m["r"].Type != JTokenType.Null && m["r"].Type != JTokenType.String)
                        throw new FormatException("Invalid fishing species or rarity");
                    packet.Hook = Point(m["b"]); packet.Id = (string)m["id"]; packet.Rarity = (string)m["r"];
                    if (packet.Phase == FishingPhase.Reel
                        && (packet.Id == null || !FishingCatalog.FishById.TryGetValue(packet.Id, out var fish)
                            || fish.Rarity != packet.Rarity))
                        throw new FormatException("Unknown reel species or rarity");
                    packet.Tension = Number(m["tn"]); packet.Progress = Number(m["pg"]);
                    packet.Pull = Number(m["p"]); packet.Length = Number(m["len"]);
                    packet.WindowSeconds = packet.Phase == FishingPhase.Bite ? Number(m["w"]) : (double?)null;
                    packet.Gas = Flag(m["gas"]); packet.Drag = Flag(m["drag"]);
                    packet.Snag = Flag(m["snag"]); packet.Tracked = Flag(m["tracked"]);
                    packet.FirstCatchHelp = Flag(m["firstCatchHelp"]);
                    Path(m["line"]); // validate before accepting phase
                }
            }
            bool beforeKnown = Phase.Known;
            FishingPhase? before = Phase.Snapshot?.Phase;
            if (!Phase.TryAccept(packet, nowMs, out var transition, out var error))
                throw new FormatException("Invalid fishing phase: " + error);
            if (packet.Phase == FishingPhase.Ended) lines.Remove(localId);
            else if (packet.Hook.HasValue)
                SetLine(localId, own, packet.Hook.Value, Path(m["line"]));
            if (transition.ClearPeachOffer) OfferedTag = null;
            if (transition.Notice != null)
                PostNotice(transition.Notice.Title, transition.Notice.Detail, transition.Notice.Seconds);
            Present(PhaseAccepted, new PhaseFact(beforeKnown, before, Phase.Known,
                Phase.Snapshot?.Phase, packet.Reason));
        }
        public void Catch(JObject m, int localId)
        {
            if (m["id"]?.Type != JTokenType.String) throw new FormatException("Missing catch species");
            string id = (string)m["id"];
            if (id == null || !FishingCatalog.FishById.ContainsKey(id)) throw new FormatException("Unknown catch species");
            Id(m["xp"]); Id(m["lvl"]); int count = Id(m["n"]);
            if (count == 0) throw new FormatException("Invalid catch count");
            if (m["kept"]?.Type != JTokenType.Boolean || m["junk"]?.Type != JTokenType.Boolean
                || m["first"]?.Type != JTokenType.Boolean) throw new FormatException("Invalid catch receipt flags");
            int? tag = m["tag"] == null || m["tag"].Type == JTokenType.Null ? (int?)null : Id(m["tag"]);
            if (tag.HasValue && tag.Value == 0) throw new FormatException("Invalid catch tag");
            // Retransmitted or out-of-order private receipts are not a second catch/card.
            // Do not infer a catch from a broadcast fc or the current reel phase.
            if (catchCounts.TryGetValue(id, out int previous) && count <= previous) return;
            catchCounts[id] = count;
            LastCatch = (JObject)m.DeepClone(); CatchCardPending = true;
            {
                var fish = FishingCatalog.FishById[id];
                string rar = char.ToUpperInvariant(fish.Rarity[0]) + fish.Rarity.Substring(1);
                bool kept = (bool)m["kept"], junkCatch = (bool)m["junk"];
                int lvl = Id(m["lvl"]);
                string outcome = kept ? " · in your hold" : junkCatch ? " · not worth keeping"
                    : tag.HasValue ? " · hold full, ready to tag" : " · hold full, you let it go";
                PostNotice(fish.Name, rar + " · +" + Id(m["xp"]) + " Fishing XP" + outcome
                    + (lvl > 0 ? " · Fishing level " + lvl + "!" : ""), 3.2,
                    !kept && !junkCatch && !tag.HasValue ? "Cargo hold full" : null);
            }
            lines.Remove(localId); Phase.BeginKnownEnded();
            OfferedTag = id == "haven_peachskip" ? tag : null;
            Trail = null; TrailTag = null; Pocket = null; PocketTag = null; RetiredCatchTag = null;
            Present(CatchAccepted, new CatchFact(id, FishingCatalog.FishById[id].Rarity, count, (bool)m["junk"]));
        }
        public void TrailReceived(JObject m)
        {
            int tag = Id(m["tag"]);
            var path = m["path"] as JArray;
            if (path == null || path.Count < 2 || path.Count > 96) throw new FormatException("Invalid trail");
            foreach (JToken p in path) Point(p);
            if (Number(m["speed"]) <= 0) throw new FormatException("Invalid trail speed");
            Trail = (JArray)path.DeepClone(); TrailTag = tag; TrailSpeed = Number(m["speed"]); TrailSerial++;
            // Original peachTrailStart dismisses the current fish card on a received
            // trail. Only the matching private catch may retire this card; an unrelated
            // trail must not erase a newer catch, even if pocket/mark arrive in one Pump.
            if (LastCatch?["tag"]?.Type == JTokenType.Integer && (int)LastCatch["tag"] == tag)
                RetiredCatchTag = tag;
            OfferedTag = null; PocketTag = null; Pocket = null;
        }
        public void PocketReceived(JObject m)
        {
            int tag = Id(m["tag"]);
            if (Trail == null || TrailTag != tag) throw new FormatException("Pocket without matching trail");
            var pocket = Point(m["p"]); Pocket = pocket; PocketTag = tag; Trail = null; TrailTag = null;
        }
        public void Mark(JObject m)
        {
            int rock = Id(m["rock"]); Id(m["support"]); Point(m["p"]);
            if (Marks.Count >= 128 && !Marks.ContainsKey(rock)) throw new FormatException("Too many fishing marks");
            Marks[rock] = (JObject)m.DeepClone();
            if (Pocket.HasValue && (Point(m["p"]) - Pocket.Value).Length < 1) { Pocket = null; PocketTag = null; }
        }
    }
}
