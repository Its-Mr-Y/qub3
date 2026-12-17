using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // No public reference to the mutable storage escapes. A read-only interface over
    // a List/HashSet is NOT sufficient: callers could cast it back and alter a lease.
    public sealed class Body
    {
        World owner;
        bool published;
        int id, sourceId, tint;
        string kind, sourceKind;
        V3 position, half;
        double radius;
        SectorVoxelEdits.Field field;
        readonly List<int> voxels = new List<int>();
        readonly HashSet<(int, int, int)> solid = new HashSet<(int, int, int)>();
        readonly ReadOnlyCollection<int> voxelView;
        readonly ReadOnlySolid solidView;
        public Body() { voxelView = voxels.AsReadOnly(); solidView = new ReadOnlySolid(solid); }
        void Changed() { owner?.RotatePublication(); }
        public int Id { get => id; set { Changed(); id = value; } }
        public string Kind { get => kind; set { Changed(); kind = value; } }
        public string SourceKind { get => sourceKind; set { Changed(); sourceKind = value; } }
        public int SourceId { get => sourceId; set { Changed(); sourceId = value; } }
        public int Tint { get => tint; set { Changed(); tint = value; } }
        public V3 Position { get => position; set { Changed(); position = value; } }
        internal void SetDynamicHubPosition(V3 value) { position = value; }
        public V3 Half { get => half; set { Changed(); half = value; } }
        public double Radius { get => radius; set { Changed(); radius = value; } }
        public SectorVoxelEdits.Field Field { get => field; internal set { Changed(); field = value; } }
        VoxelGravity.MassProperties gravityMass;
        internal VoxelGravity.MassProperties GravityMass(string sector)
        {
            if (Field != null) return Field.GravityMass;
            if (gravityMass == null) gravityMass = new VoxelGravity.MassProperties(voxelView, sector, SourceId, SourceKind == "hulk");
            return gravityMass;
        }
        public IReadOnlyCollection<int> Mined => Field?.Mined ?? Array.Empty<int>();
        public bool IsMined(int index) => Field != null && Field.IsRemoved(index);
        public ReadOnlyCollection<int> Voxels => voxelView;
        public ReadOnlySolid Solid => solidView;
        internal bool OwnsSolid(SectorVoxelEdits.Field field) => field != null && field.UsesSolid(solid);
        internal SectorVoxelEdits.Field RegisterField(SectorVoxelEdits edits, long epoch, int mid)
        {
            if (published || owner == null || !ReferenceEquals(edits, owner.Edits)
                || !owner.StrictSector || owner.Ready)
                throw new InvalidOperationException("Only owner world assembly may attach voxel occupancy");
            return edits.RegisterField(epoch, mid, SourceId, Id, voxelView, solid, owner.Sector);
        }
        // Explicit standalone fixture construction; never an alias to published
        // occupancy and never permitted on a strict parser-owned world.
        public bool SetFixtureSolid((int, int, int) cell, bool occupied)
        {
            if (owner != null && owner.StrictSector)
                throw new InvalidOperationException("Strict collision state requires authoritative vx/vr");
            Changed();
            return occupied ? solid.Add(cell) : solid.Remove(cell);
        }
        internal void Attach(World world)
        {
            if (owner != null || published || world == null)
                throw new InvalidOperationException("Voxel body owner cannot be replaced");
            owner = world;
        }
        internal void Publish() { published = true; }
        internal bool OwnedBy(World world) => published && ReferenceEquals(owner, world);

        // Once published the authored stream is immutable. Edits affect only the
        // private occupancy backing via SectorVoxelEdits.Field.SetRemoved.
        public void Add(JArray a, int offset)
        {
            if (published) { Changed(); throw new InvalidOperationException("Published authored voxels are immutable"); }
            if (offset != voxels.Count || a.Count % 4 != 0)
                throw new InvalidOperationException("Noncontiguous world chunk");
            var values = new int[a.Count];
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Type != JTokenType.Integer)
                    throw new InvalidOperationException("Noninteger world cell");
                values[i] = (int)a[i];
            }
            if (SourceKind == "asteroid" || SourceKind == "hulk")
            {
                var cells = new HashSet<(int, int, int)>();
                int maxMaterial = SourceKind == "hulk" ? 4 : 3;
                for (int i = 0; i < values.Length; i += 4)
                {
                    var cell = (values[i], values[i + 1], values[i + 2]);
                    if (cell.Item1 < -128 || cell.Item1 > 127
                        || cell.Item2 < -128 || cell.Item2 > 127
                        || cell.Item3 < -128 || cell.Item3 > 127
                        || values[i + 3] < 0 || values[i + 3] > maxMaterial
                        || solid.Contains(cell) || !cells.Add(cell))
                        throw new InvalidOperationException("Invalid or duplicate authored voxel cell");
                }
            }
            Changed();
            voxels.AddRange(values);
            for (int i = 0; i < values.Length; i += 4)
                solid.Add((values[i], values[i + 1], values[i + 2]));
        }

        public sealed class ReadOnlySolid : IReadOnlyCollection<(int, int, int)>
        {
            readonly HashSet<(int, int, int)> values;
            internal ReadOnlySolid(HashSet<(int, int, int)> values) { this.values = values; }
            public int Count => values.Count;
            public bool Contains((int, int, int) cell) => values.Contains(cell);
            public IEnumerator<(int, int, int)> GetEnumerator() => values.GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }

    public sealed class World
    {
        readonly List<Body> bodies = new List<Body>();
        readonly ReadOnlyCollection<Body> bodyView;
        public World() { bodyView = bodies.AsReadOnly(); }
        public ReadOnlyCollection<Body> Bodies => bodyView;
        public void SyncHubDiscs(double hubTimeSeconds)
        {
            if (Sector != "hub") return;
            int baseIdx = bodies.FindIndex(b => b != null && b.Kind == "box");
            if (baseIdx < 0) return;
            if (bodies.Count >= baseIdx + 30)
            {
                for (int i = 0; i < CockpitDockGuidance.DiscCount; i++)
                {
                    CockpitDockGuidance.DiscPosition(i, hubTimeSeconds, out double x, out double y, out double z);
                    var deck = bodies[baseIdx + 12 + i * 3];
                    var spire = bodies[baseIdx + 12 + i * 3 + 1];
                    var pylon = bodies[baseIdx + 12 + i * 3 + 2];
                    if (deck != null && deck.Kind == "box") deck.SetDynamicHubPosition(new V3(x, y - 13.0, z));
                    if (spire != null && spire.Kind == "box") spire.SetDynamicHubPosition(new V3(x, y + 42.0, z));
                    if (pylon != null && pylon.Kind == "box") pylon.SetDynamicHubPosition(new V3(x, y - 58.0, z));
                }
                return;
            }
            if (bodies.Count < baseIdx + 24) return;
            for (int i = 0; i < CockpitDockGuidance.DiscCount; i++)
            {
                CockpitDockGuidance.DiscPosition(i, hubTimeSeconds, out double x, out double y, out double z);
                var deck = bodies[baseIdx + 12 + i * 2];
                var spire = bodies[baseIdx + 12 + i * 2 + 1];
                if (deck != null && deck.Kind == "box") deck.SetDynamicHubPosition(new V3(x, y - 13.0, z));
                if (spire != null && spire.Kind == "box") spire.SetDynamicHubPosition(new V3(x, y + 42.0, z));
            }
        }
        internal void RotatePublication() { ChangeWitness = new object(); }
        // Non-strict, unattested render fixtures only. Never eligible for a fast lease.
        public void AddFixtureBody(Body body)
        {
            if (StrictSector || begun) throw new InvalidOperationException("Only standalone fixtures may append bodies");
            bodies.Add(body ?? throw new ArgumentNullException(nameof(body)));
            RotatePublication();
        }
        internal bool OwnedPublication => StrictSector && Ready && ownedPublication
            && bodies.TrueForAll(b => b != null && b.OwnedBy(this));
        bool ownedPublication;
        object sealedWorldWitness, sealedEditWitness;
        internal bool HasValidatedOwnedPublication => OwnedPublication
            && ReferenceEquals(sealedWorldWitness, ChangeWitness)
            && ReferenceEquals(sealedEditWitness, Edits.ChangeWitness);
        void SealOwnedPublication()
        {
            sealedWorldWitness = sealedEditWitness = null;
            // One COMPLETE, synchronous publication validation. Parser RegisterField
            // already checked every coordinate, ore, source ordinal and solid identity;
            // bridge additionally checks all body order, packed bytes and occupancy.
            if (OwnedPublication && Qub3.Native.Proposed.MiningAdapter.ProposedMiningWorldBridge
                .TryCapture(this, out _, out _))
            {
                sealedWorldWitness = ChangeWitness;
                sealedEditWitness = Edits.ChangeWitness;
            }
        }
        public JArray Gates = new JArray();
        // Gates is the accepted static publication. Moving consumers sample this
        // frame's resolved pose without rewriting the wire tree or world witness.
        public bool HasGateOrbit => gateEpoch != 0;
        public V3 GardenGatePosition { get; private set; }
        public double GardenGateYaw { get; private set; }
        double gateEpoch, gateStamp, gateLocal, gateEstimate;
        const double OrbitMaxMs = 8640000000000000;

        public V3 GatePosition(string to, V3 fallback) =>
            to == "greenhouse" && HasGateOrbit ? GardenGatePosition : fallback;

        static bool OrbitStamp(JToken token, out double ms)
        {
            ms = token?.Type == JTokenType.Integer ? (double)token : 0;
            return ms > 0 && ms <= OrbitMaxMs;
        }

        public bool ObserveGateOrbit(JObject message, double now)
        {
            if (Sector != "hub" || message?["mid"]?.Type != JTokenType.Integer || (double)message["mid"] != Mid
                || !OrbitStamp(message["epoch"], out double epoch) || !OrbitStamp(message["ts"], out double stamp)
                || epoch - stamp > 10000 || double.IsNaN(now) || double.IsInfinity(now)) return false;
            if (!HasGateOrbit)
            {
                bool found = false;
                foreach (var gate in Gates) if ((string)gate["to"] == "greenhouse") { found = true; break; }
                if (!found) return false;
                gateEpoch = epoch;
                gateEstimate = stamp;
            }
            else
            {
                if (epoch != gateEpoch || stamp <= gateStamp || now < gateLocal) return false;
                double dt = (now - gateLocal) * 1000;
                double predicted = gateEstimate + dt;
                gateEstimate = predicted + Math.Max(-.1 * dt, Math.Min(.1 * dt, stamp - predicted));
            }
            gateStamp = stamp;
            gateLocal = now;
            AdvanceGateOrbit(now);
            return true;
        }

        public void AdvanceGateOrbit(double now)
        {
            if (!HasGateOrbit) return;
            GardenGatePosition = GreenhouseOrbit(gateEpoch, gateEstimate + Math.Max(0, now - gateLocal) * 1000,
                out double yaw);
            GardenGateYaw = yaw;
        }

        // Orbit v1, kept in lockstep with shared.js via cross-runtime tests.
        public static V3 GreenhouseOrbit(double epoch, double now, out double yaw)
        {
            double elapsed = epoch > 0 && epoch <= OrbitMaxMs && Math.Truncate(epoch) == epoch
                && !double.IsInfinity(now) && now <= OrbitMaxMs ? Math.Max(0, now - epoch) : 0;
            double run = elapsed < 20000 ? elapsed * elapsed / 40000 : elapsed - 10000;
            yaw = (run % 1800000) / 1800000 * (2 * Math.PI);
            double u = Math.Min(1, elapsed / 90000);
            return new V3(1860 * Math.Sin(yaw), 220 + 440 * u * u * (3 - 2 * u), 1860 * Math.Cos(yaw));
        }

        public SourceRace.Course RaceCourse;
        public bool RaceExpected;
        bool ready;
        public bool Ready { get => ready; set { RotatePublication(); ready = value; } }
        double bound = 3300, voxelSize = 1.5, torusRadius = 81, torusTube = 13;
        int mid;
        string sector;
        bool strictSector;
        public double Bound { get => bound; set { RotatePublication(); bound = value; } }
        public double VoxelSize { get => voxelSize; set { RotatePublication(); voxelSize = value; } }
        public double TorusRadius { get => torusRadius; set { RotatePublication(); torusRadius = value; } }
        public double TorusTube { get => torusTube; set { RotatePublication(); torusTube = value; } }
        public int Mid { get => mid; set { RotatePublication(); mid = value; } }
        public string Sector { get => sector; set { RotatePublication(); sector = value; } }
        public bool StrictSector { get => strictSector; set { RotatePublication(); strictSector = value; } }
        public bool GravityEnabled;
        public double GravityScale;
        public bool CompetitiveArena;
        // Granted only by an accepted 1.12 lesson match; never a sector default.
        public bool AllowTutorial;
        bool begun;
        long downloadVoxelIntegersReceived;
        int downloadVoxelIntegersExpected = -1;
        public long DownloadVoxelIntegersReceived => downloadVoxelIntegersReceived;
        // -1 means undeclared, not an invented zero-size download.
        public int DownloadVoxelIntegersExpected => downloadVoxelIntegersExpected;
        // Accepted strict begin declaration, not the observed Bodies.Count.
        int declaredBodyCount = -1;
        public int DeclaredBodyCount => declaredBodyCount;
        // Conservative same-thread read/epoch-attempt identity; not a mutation counter.
        public object ChangeWitness { get; private set; } = new object();
        // Only successfully accepted parser operations and changed World.Mine
        // advance this token. Rejected attempts still rotate ChangeWitness,
        // but cannot authorize rebuilding a poisoned fishing scene.
        internal object WriterWitness { get; private set; } = new object();
        public JArray Clouds = new JArray();

        readonly SectorWorldBudget budget = new SectorWorldBudget();
        public readonly SectorVoxelEdits Edits = new SectorVoxelEdits();
        long epoch;
        int expectedMid = -1;

        public void BeginSectorEpoch(long worldEpoch, int matchId)
        {
            if (!StrictSector) return;
            ChangeWitness = new object();
            declaredBodyCount = -1;
            if (expectedMid >= 0) Edits.Clear();
            budget.Reset();
            Edits.Begin(worldEpoch, matchId);
            epoch = worldEpoch;
            expectedMid = matchId;
        }

        // True only on an actual change after world publication. Before end, queue
        // initial match.mined and interleaved vx/vr, atomically applied at Complete.
        public bool Mine(int fieldId, int index, bool removed)
        {
            if (!StrictSector) return false;
            bool sealedBefore = HasValidatedOwnedPublication;
            var result = Edits.Apply(epoch, expectedMid, fieldId, index, removed);
            // A validated owned edit touched only Field.SetRemoved's private backing.
            // Keep new frames eligible; old leases retain the old witness (non-ABA).
            if (result == SectorVoxelEdits.EditResult.Changed)
            {
                WriterWitness = new object();
                if (sealedBefore) sealedEditWitness = Edits.ChangeWitness;
            }
            return result == SectorVoxelEdits.EditResult.Changed;
        }

        static double FiniteNumber(JToken value)
        {
            if (value == null || (value.Type != JTokenType.Float && value.Type != JTokenType.Integer))
                throw new InvalidOperationException("Invalid world coordinate");
            double number = (double)value;
            if (double.IsNaN(number) || double.IsInfinity(number) || Math.Abs(number) > 10000000)
                throw new InvalidOperationException("Unbounded world coordinate");
            return number;
        }

        static void Position(JToken p)
        {
            if (!(p is JArray xyz) || xyz.Count != 3)
                throw new InvalidOperationException("Invalid world position");
            foreach (var n in xyz) FiniteNumber(n);
        }

        static bool SectorName(string name) => name == "hub" || name == "greenhouse" || name == "quarry" || name == "haven" || name == "abyss" || name == "drift" || name == "foundry" || name == "reach" || name == "rim" || name == "crucible" || name == "strike" || name == "gravlab";

        static int Integer(JToken value)
        {
            if (value == null || value.Type != JTokenType.Integer)
                throw new InvalidOperationException("Noninteger world identity");
            return (int)value;
        }

        public void Read(JObject m)
        {
            // Rejected reads can leave partial assembly/budget work: invalidate
            // conservatively without changing existing validation/exception order.
            ChangeWitness = new object();
            if (m != null && m["begin"] != null
                && (m["begin"].Type != JTokenType.Boolean || (bool)m["begin"]))
                declaredBodyCount = -1;
            if (StrictSector)
            {
                Integer(m["mid"]);
                int operations = ((bool?)m["begin"] == true ? 1 : 0)
                    + (m["body"] is JObject ? 1 : 0) + (m["vox"] is JArray ? 1 : 0)
                    + ((bool?)m["end"] == true ? 1 : 0);
                if (operations != 1) throw new InvalidOperationException("Ambiguous world frame");
                if (m["vox"] is JArray) { Integer(m["id"]); Integer(m["offset"]); }
            }
            if ((bool?)m["begin"] == true)
            {
                if (begun && !Ready) throw new InvalidOperationException("Duplicate world begin");
                bool lesson = StrictSector && AllowTutorial && (string)m["mode"] == "tut"
                    && (bool?)m["tutorial"] == true && m["sector"] == null;
                if (StrictSector && (!lesson && m["sector"] == null || !(m["clouds"] is JArray)))
                    throw new InvalidOperationException("Missing sector world identity/clouds");
                if (StrictSector)
                {
                    if (expectedMid < 0 || (int)m["mid"] != expectedMid)
                        throw new InvalidOperationException("Unmatched sector world begin");
                    if (!(m["gates"] is JArray gates) || gates.Count > 16)
                        throw new InvalidOperationException("World gate limit");
                    if (lesson && (gates.Count != 0 || ((JArray)m["clouds"]).Count != 0
                        || Integer(m["bodyCount"]) != 0 || Integer(m["voxelIntegers"]) != 0
                        || FiniteNumber(m["bound"]) != 1000
                        || FiniteNumber(m["torus"]?["R"]) != 81 || FiniteNumber(m["torus"]?["r"]) != 13))
                        throw new InvalidOperationException("Invalid empty tutorial arena");
                    bool greenhouse = (string)m["sector"] == "greenhouse";
                    if (greenhouse && (FiniteNumber(m["bound"]) != 750 || gates.Count != 1
                        || ((JArray)m["clouds"]).Count != 0 || Integer(m["bodyCount"]) != 0
                        || Integer(m["voxelIntegers"]) != 0 || m["raceCourse"] != null))
                        throw new InvalidOperationException("Invalid private greenhouse world");
                    foreach (JObject gate in gates)
                    {
                        string to = (string)gate["to"];
                        if (!SectorName(to)) throw new InvalidOperationException("Unknown gate destination");
                        Position(gate["p"]);
                        if (greenhouse && (to != "hub" || (FlightState.Vector(gate["p"]) - new V3(0, 0, -360)).Length > .001)
                            || to == "greenhouse" && (string)m["sector"] != "hub")
                            throw new InvalidOperationException("Invalid greenhouse gate");
                    }
                    foreach (JObject cloud in (JArray)m["clouds"])
                    {
                        Integer(cloud["id"]);
                        if ((string)cloud["kind"] != "gas" || (int?)cloud["id"] == null || (int?)cloud["id"] < 0 || (int?)cloud["id"] > 31)
                            throw new InvalidOperationException("Invalid cloud source");
                        Position(cloud["p"]);
                        if (FiniteNumber(cloud["r"]) <= 0) throw new InvalidOperationException("Invalid cloud radius");
                    }
                    if (FiniteNumber(m["bound"]) <= 0 || FiniteNumber(m["voxelSize"]) != 1.5)
                        throw new InvalidOperationException("Invalid world scale");
                    if (FiniteNumber(m["torus"]?["R"]) <= 0 || FiniteNumber(m["torus"]?["r"]) <= 0)
                        throw new InvalidOperationException("Invalid world torus");
                    if (Integer(m["bodyCount"]) < 0 || Integer(m["voxelIntegers"]) < 0)
                        throw new InvalidOperationException("Missing declared sector world counts");
                    budget.Begin((int)m["mid"], gates.Count, ((JArray)m["clouds"]).Count,
                        Encoding.UTF8.GetByteCount(m.ToString(Formatting.None)),
                        Integer(m["bodyCount"]), Integer(m["voxelIntegers"]));
                }
                downloadVoxelIntegersReceived = 0;
                downloadVoxelIntegersExpected = StrictSector && m["voxelIntegers"] != null
                    ? Integer(m["voxelIntegers"]) : -1;
                Ready = false;
                begun = true;
                bodies.Clear();
                ownedPublication = false;
                Mid = (int)m["mid"];
                Sector = (string)m["sector"] ?? (string)m["mode"] ?? "hub";
                GravityEnabled = (bool?)m["gravity"] == true;
                GravityScale = m["gravityScale"] == null ? (GravityEnabled ? 1 : 0) : FiniteNumber(m["gravityScale"]);
                if (GravityScale < 0 || !GravityEnabled && GravityScale != 0)
                    throw new InvalidOperationException("Invalid sector gravity scale");
                // Generic standalone collision fixtures are not a native capability grant.
                // Game enforces Hub/negotiated-sector modes for ALL live sessions.
                if (StrictSector && (!SectorName(Sector)
                    && !(CompetitiveArena && CompetitiveMatchState.Arena(Sector))
                    && !(lesson && Sector == "tut")
                    || (m["mode"] != null && (string)m["mode"] != Sector)))
                    throw new InvalidOperationException("Invalid sector identity");
                if (StrictSector && AllowTutorial && Sector == "tut"
                    && (!lesson || Bodies.Count != 0 || m["raceCourse"] != null))
                    throw new InvalidOperationException("Invalid tutorial world identity");
                Clouds = m["clouds"] as JArray ?? new JArray();
                if (Clouds.Count > 32) throw new InvalidOperationException("World cloud limit");
                Bound = (double)m["bound"];
                VoxelSize = (double)m["voxelSize"];
                TorusRadius = (double)m["torus"]["R"];
                TorusTube = (double)m["torus"]["r"];
                Gates = (JArray)m["gates"];
                RaceCourse = RaceExpected ? SourceRace.ReadCourse(m["raceCourse"], Sector, Bound) : null;
                if (StrictSector) declaredBodyCount = Integer(m["bodyCount"]);
                WriterWitness = new object();
                return;
            }
            if (!begun || Ready)
                throw new InvalidOperationException("World chunk outside begin/end");
            if ((int)m["mid"] != Mid)
                throw new InvalidOperationException("World match mismatch");
            if (m["body"] is JObject b)
            {
                if (StrictSector)
                {
                    Integer(b["id"]);
                    if ((string)b["kind"] == "voxels")
                    {
                        Integer(b["sourceId"]);
                        if (Integer(b["voxelIntegers"]) <= 0)
                            throw new InvalidOperationException("Missing declared body voxel count");
                        if ((string)b["sourceKind"] == "asteroid") Integer(b["tint"]);
                        if (bodies.Exists(x => x.Kind == "voxels"
                            && x.SourceKind == (string)b["sourceKind"] && x.SourceId == (int)b["sourceId"]))
                            throw new InvalidOperationException("Duplicate world source identity");
                    }
                }
                if (StrictSector && !((string)b["kind"] == "voxels" || (string)b["kind"] == "sphere"
                    || (string)b["kind"] == "box" || (string)b["kind"] == "halo"
                    || (string)b["kind"] == "core" || (string)b["kind"] == "ring"))
                    throw new InvalidOperationException("Unknown sector body kind");
                if (StrictSector && (int)b["id"] != Bodies.Count)
                    throw new InvalidOperationException("Nonsequential sector body");
                if (StrictSector && (string)b["kind"] == "voxels"
                    && ((string)b["sourceKind"] != "asteroid" && (string)b["sourceKind"] != "hulk"
                        || (int?)b["sourceId"] == null || (int?)b["sourceId"] < 0
                        || (string)b["sourceKind"] == "asteroid"
                            && ((int?)b["tint"] == null || (int?)b["tint"] < 0 || (int?)b["tint"] > 3)))
                    throw new InvalidOperationException("Missing sector body source/material");
                if (StrictSector)
                {
                    Position(b["p"]);
                    if (FiniteNumber(b["r"]) < 0) throw new InvalidOperationException("Invalid body radius");
                    if (b["half"] is JArray) Position(b["half"]);
                    budget.AddBody(Mid, (int)b["id"], (string)b["kind"] == "voxels",
                        b["voxelIntegers"] == null ? -1 : Integer(b["voxelIntegers"]),
                        Encoding.UTF8.GetByteCount(m.ToString(Formatting.None)));
                }
                if (Bodies.Count >= 512)
                    throw new InvalidOperationException("World body limit");
                bodies.Add(
                    new Body
                    {
                        Id = (int)b["id"],
                        Kind = (string)b["kind"],
                        SourceKind = (string)b["sourceKind"],
                        SourceId = (int?)b["sourceId"] ?? -1,
                        Tint = (int?)b["tint"] ?? 0,
                        Position = FlightState.Vector(b["p"]),
                        Radius = (double)b["r"],
                        Half = b["half"] == null ? new V3() : FlightState.Vector(b["half"]),
                    }
                );
                bodies[bodies.Count - 1].Attach(this);
            }
            if (m["vox"] is JArray v)
            {
                var target = bodies.Find(x => x.Id == (int)m["id"]);
                if (target == null || target.Voxels.Count + v.Count > 2000000
                    || StrictSector && v.Count > 4096)
                    throw new InvalidOperationException("World voxel limit");
                if (StrictSector) budget.AddChunk(Mid, (int)m["id"], (int)m["offset"], v.Count);
                target.Add(v, (int)m["offset"]);
                downloadVoxelIntegersReceived += v.Count;
            }
            if ((bool?)m["end"] == true)
            {
                if (StrictSector)
                {
                    budget.End(Mid);
                    foreach (var body in Bodies)
                        if (body.SourceKind == "asteroid")
                            body.Field = body.RegisterField(Edits, epoch, Mid);
                    if (!Edits.Complete(epoch, Mid))
                        throw new InvalidOperationException("Stale voxel world completion");
                }
                foreach (var body in bodies) body.Publish();
                ownedPublication = StrictSector;
                Ready = true;
                if (StrictSector) SealOwnedPublication();
            }
            // A parser operation has completed without throwing, including the full
            // publication validation at end. A failed chunk never grants permission.
            if (m["body"] is JObject || m["vox"] is JArray
                || (bool?)m["end"] == true && (!StrictSector || HasValidatedOwnedPublication))
                WriterWitness = new object();
        }

        static double Clamp(double x, double a, double b) => Math.Max(a, Math.Min(b, x));

        static void Bump(FlightState s, V3 n, double depth)
        {
            s.Position += n * depth;
            double vn = s.Velocity.Dot(n);
            if (vn < 0)
            {
                s.Velocity -= n * (vn * 1.5);
                if (-vn > 25) s.HardHits++; // browser collide() onCrash threshold
            }
        }

        public static double RevolvedDistance(V3 p, bool core, out V3 normal)
        {
            double r = Math.Sqrt(p.X * p.X + p.Z * p.Z);
            double[][] v = core
                ? new[]
                {
                    new[] { 0.0, -500 },
                    new[] { 18.0, -500 },
                    new[] { 230.0, 250 },
                    new[] { 18.0, 1000 },
                    new[] { 0.0, 1000 },
                }
                : new[]
                {
                    new[] { 460.0, -24 },
                    new[] { 620.0, -24 },
                    new[] { 620.0, 0 },
                    new[] { 460.0, 0 },
                };
            double best = double.PositiveInfinity,
                nr = 0,
                ny = 1;
            bool inside = false;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            {
                var a = v[j];
                var b = v[i];
                double dx = b[0] - a[0],
                    dy = b[1] - a[1],
                    t = Clamp(((r - a[0]) * dx + (p.Y - a[1]) * dy) / (dx * dx + dy * dy), 0, 1),
                    x = r - a[0] - t * dx,
                    y = p.Y - a[1] - t * dy,
                    d = Math.Sqrt(x * x + y * y);
                if (d < best && !(core && a[0] == 0 && b[0] == 0))
                {
                    best = d;
                    nr = x;
                    ny = y;
                }
                if (
                    (a[1] > p.Y) != (b[1] > p.Y)
                    && r < (b[0] - a[0]) * (p.Y - a[1]) / (b[1] - a[1]) + a[0]
                )
                    inside = !inside;
            }
            if (core)
                inside = p.Y >= -500 && p.Y <= 1000 && r < 230 - Math.Abs(p.Y - 250) * 212 / 750;
            double sign = inside ? -1 : 1,
                len = Math.Sqrt(nr * nr + ny * ny);
            if (len == 0)
                len = 1;
            normal = new V3(
                r > 0 ? sign * nr / len * p.X / r : sign * nr / len,
                sign * ny / len,
                r > 0 ? sign * nr / len * p.Z / r : 0
            );
            return best * sign;
        }

        void VoxelPush(FlightState s, Body b)
        {
            double rv = s.Radius / VoxelSize;
            for (int it = 0; it < 3; it++)
            {
                V3 p = (s.Position - b.Position) / VoxelSize,
                    n = new V3();
                double best = 0;
                for (int x = (int)Math.Floor(p.X - rv - .5); x <= Math.Ceiling(p.X + rv + .5); x++)
                for (int y = (int)Math.Floor(p.Y - rv - .5); y <= Math.Ceiling(p.Y + rv + .5); y++)
                for (int z = (int)Math.Floor(p.Z - rv - .5); z <= Math.Ceiling(p.Z + rv + .5); z++)
                {
                    if (!b.Solid.Contains((x, y, z)))
                        continue;
                    V3 d =
                        p
                        - new V3(
                            Clamp(p.X, x - .5, x + .5),
                            Clamp(p.Y, y - .5, y + .5),
                            Clamp(p.Z, z - .5, z + .5)
                        );
                    double l = d.Length;
                    if (l * l >= rv * rv)
                        continue;
                    double pen;
                    V3 normal;
                    if (l > 1e-6)
                    {
                        normal = d / l;
                        pen = rv - l;
                    }
                    else
                    {
                        V3 e = p - new V3(x, y, z);
                        double ax = Math.Abs(e.X),
                            ay = Math.Abs(e.Y),
                            az = Math.Abs(e.Z);
                        normal =
                            ax >= ay && ax >= az ? new V3(e.X < 0 ? -1 : 1, 0, 0)
                            : ay >= az ? new V3(0, e.Y < 0 ? -1 : 1, 0)
                            : new V3(0, 0, e.Z < 0 ? -1 : 1);
                        pen = rv + .5 - Math.Max(ax, Math.Max(ay, az));
                    }
                    if (pen > best)
                    {
                        best = pen;
                        n = normal;
                    }
                }
                if (best == 0)
                    return;
                Bump(s, n, best * VoxelSize);
            }
        }

        public void Collide(FlightState s)
        {
            if (!Ready)
                return;
            foreach (var b in Bodies)
            {
                V3 delta = s.Position - b.Position;
                double margin = b.Radius + s.Radius;
                if (delta.Dot(delta) >= margin * margin)
                    continue;
                if (b.Kind == "voxels")
                {
                    VoxelPush(s, b);
                    continue;
                }
                if (b.Kind == "core" || b.Kind == "ring")
                {
                    double d = RevolvedDistance(s.Position, b.Kind == "core", out V3 n);
                    double radius =
                        b.Kind == "ring" && s.Parked && s.GearDown && n.Y > .99
                            ? Math.Min(s.Radius, s.LandingHeight)
                            : s.Radius;
                    if (d < radius)
                        Bump(s, n, radius - d);
                    continue;
                }
                if (b.Kind == "halo")
                {
                    Torus(s, 330, 6, 550);
                    continue;
                }
                if (b.Kind == "box")
                {
                    // Hub orbiting docking discs (r=190m) & underside reactor pylons (r=60m, halfY=33m) use exact circular cylinder collision
                    bool isHubDisc = s.Hub && b.Half.Y <= 20.0 && Math.Abs(b.Half.X - b.Half.Z) < 1.0 && b.Half.X >= 150.0;
                    bool isHubPylon = s.Hub && b.Half.Y >= 25.0 && b.Half.Y <= 40.0 && Math.Abs(b.Half.X - b.Half.Z) < 1.0 && b.Half.X >= 45.0 && b.Half.X <= 80.0;
                    if (isHubDisc || isHubPylon)
                    {
                        if (isHubDisc && s.Parked && s.GearDown) continue;
                        double horiz = Math.Sqrt(delta.X * delta.X + delta.Z * delta.Z);
                        double cylR = b.Half.X;
                        double clampedH = Math.Min(horiz, cylR);
                        double cx = horiz > 1e-6 ? delta.X / horiz * clampedH : 0.0;
                        double cz = horiz > 1e-6 ? delta.Z / horiz * clampedH : 0.0;
                        double cy = Clamp(delta.Y, -b.Half.Y, b.Half.Y);
                        V3 dc = new V3(delta.X - cx, delta.Y - cy, delta.Z - cz);
                        double dl = dc.Length;
                        if (dl >= s.Radius) continue;
                        if (dl > 1e-6)
                        {
                            Bump(s, dc / dl, s.Radius - dl);
                            continue;
                        }
                        double penY = b.Half.Y - Math.Abs(delta.Y);
                        double penR = cylR - horiz;
                        if (penY <= penR)
                            Bump(s, new V3(0, delta.Y >= 0 ? 1 : -1, 0), penY + s.Radius);
                        else
                            Bump(s, horiz > 1e-6 ? new V3(delta.X / horiz, 0, delta.Z / horiz) : new V3(1, 0, 0), penR + s.Radius);
                        continue;
                    }
                    V3 p = delta,
                        d =
                            p
                            - new V3(
                                Clamp(p.X, -b.Half.X, b.Half.X),
                                Clamp(p.Y, -b.Half.Y, b.Half.Y),
                                Clamp(p.Z, -b.Half.Z, b.Half.Z)
                            );
                    double l = d.Length;
                    if (l >= s.Radius)
                        continue;
                    if (l > 1e-6)
                    {
                        V3 n = d / l;
                        double radius =
                            s.Hub && s.Parked && s.GearDown && n.Y > .99
                                ? Math.Min(s.Radius, s.LandingHeight)
                                : s.Radius;
                        if (l < radius)
                            Bump(s, n, radius - l);
                        continue;
                    }
                    double x = b.Half.X - Math.Abs(p.X),
                        y = b.Half.Y - Math.Abs(p.Y),
                        z = b.Half.Z - Math.Abs(p.Z);
                    if (x <= y && x <= z)
                        Bump(s, new V3(p.X < 0 ? -1 : 1, 0, 0), x + s.Radius);
                    else if (y <= z)
                        Bump(s, new V3(0, p.Y < 0 ? -1 : 1, 0), y + s.Radius);
                    else
                        Bump(s, new V3(0, 0, p.Z < 0 ? -1 : 1), z + s.Radius);
                    continue;
                }
                double len = delta.Length;
                if (len == 0)
                    len = 1;
                Bump(s, delta / len, margin - len);
            }
            // The private berth has a clear approach through the origin, not an arena ring.
            if (Sector != "greenhouse") Torus(s, TorusRadius, TorusTube, 0);
            double L = s.Position.Length;
            if (L > Bound)
            {
                s.Velocity -= s.Position / L * ((L - Bound) * .08);
                if (L > Bound + 150)
                    s.Position *= (Bound + 150) / L;
            }
        }

        static void Torus(FlightState s, double r, double tube, double y)
        {
            V3 p = s.Position;
            double rad = Math.Sqrt(p.X * p.X + p.Z * p.Z);
            if (rad == 0)
                rad = 1e-6;
            double qx = rad - r,
                qy = p.Y - y,
                d = Math.Sqrt(qx * qx + qy * qy);
            if (d == 0)
                d = 1e-6;
            double margin = tube + s.Radius;
            if (d < margin)
                Bump(s, new V3(p.X / rad * qx / d, qy / d, p.Z / rad * qx / d), margin - d);
        }
    }
}
