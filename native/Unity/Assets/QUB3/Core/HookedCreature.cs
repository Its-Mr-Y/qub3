using System;

namespace Qub3.Native
{
    // Facts supplied by the caller's already-admitted source frame, NOT a wire parser.
    public enum HookedCreaturePhase { Other, Reel }
    public enum CreaturePullKind { Absent, Null, Number, OtherNonNumber }

    public readonly struct CreaturePull
    {
        public CreaturePullKind Kind { get; }
        public double Number { get; }
        private CreaturePull(CreaturePullKind kind, double number) { Kind = kind; Number = number; }
        public static CreaturePull Absent => default;
        public static CreaturePull Null => new CreaturePull(CreaturePullKind.Null, 0);
        public static CreaturePull OtherNonNumber => new CreaturePull(CreaturePullKind.OtherNonNumber, 0);
        public static CreaturePull FromNumber(double value) => new CreaturePull(CreaturePullKind.Number, value);
        public bool IsFiniteNumber => Kind == CreaturePullKind.Number && HookedCreatureState.Finite(Number);
    }

    public readonly struct HookedCreatureKnownFrame
    {
        public bool IsLocal { get; }
        public HookedCreaturePhase Phase { get; }
        public string SpeciesId { get; }
        public CreaturePull Pull { get; }
        public V3 BobPosition { get; }
        public HookedCreatureKnownFrame(bool isLocal, HookedCreaturePhase phase, string speciesId,
            CreaturePull pull, V3 bobPosition)
        { IsLocal = isLocal; Phase = phase; SpeciesId = speciesId; Pull = pull; BobPosition = bobPosition; }
    }

    // One boundary owner per state. Clear only this instance (including its child objects),
    // never shared meshes/materials/cache. TryCreate must return true ONLY after actual creation;
    // false must leave no partial resource. Exceptions are not interpreted as availability facts.
    public interface IHookedCreatureResources
    {
        void Clear();
        bool TryCreate(string speciesId, double sourceScale);
    }

    public readonly struct HookedCreaturePose
    {
        public string SpeciesId { get; }
        public double Age { get; }
        public double Pull { get; }
        public double Scale { get; }
        public V3 Position { get; }
        public V3 SourceEulerXYZ { get; }
        public Q4 SourceOrientation { get; }
        internal HookedCreaturePose(string id, double age, double pull, double scale, V3 position, V3 euler)
        { SpeciesId = id; Age = age; Pull = pull; Scale = scale; Position = position;
          SourceEulerXYZ = euler; SourceOrientation = Q4.EulerXYZ(euler); }
    }

    // No clock, hidden/distance gate, scene, input, parser, catch or authority ownership.
    public sealed class HookedCreatureState
    {
        public string CreatureId { get; private set; }
        public bool HasCreature => CreatureId != null;
        // Source clear intentionally does not reset this. Reset ONLY on successful creation.
        public double CreatureAge { get; private set; }
        // Source has no creatureAge property until first actual creation.
        public bool HasCreatureAge { get; private set; }

        public void Retire(IHookedCreatureResources resources)
        {
            if (resources == null) throw new ArgumentNullException(nameof(resources));
            if (!HasCreature) return;
            resources.Clear();
            CreatureId = null;
        }

        public HookedCreaturePose? Tick(HookedCreatureKnownFrame frame, double dt, IHookedCreatureResources resources)
        {
            if (resources == null) throw new ArgumentNullException(nameof(resources));
            if (!Finite(dt)) throw new ArgumentOutOfRangeException(nameof(dt), "Known finite dt required; zero and negative are permitted.");
            if (!frame.IsLocal || frame.Phase != HookedCreaturePhase.Reel ||
                !HookedCreatureCatalog.TryGet(frame.SpeciesId, out var species))
            { Retire(resources); return null; }

            // Explicit bounded numeric domain, no invented clamping or default dt. Reject an
            // unsupported pose before effects; invalid input is NOT a remote/clear fact.
            double age = (CreatureId == species.Id ? CreatureAge : 0) + dt;
            var pose = Calculate(species, age, frame.Pull, frame.BobPosition);
            if (CreatureId != species.Id)
            {
                Retire(resources); // Always clear old BEFORE trying the replacement factory.
                if (!resources.TryCreate(species.Id, species.Scale)) return null;
                CreatureId = species.Id;
                CreatureAge = 0;
                HasCreatureAge = true;
            }
            CreatureAge += dt;
            return pose;
        }

        internal static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        static double RequireFinite(double x)
        { if (!Finite(x)) throw new ArgumentOutOfRangeException("frame", "Finite pose intermediates required."); return x; }
        static HookedCreaturePose Calculate(HookedCreatureSpecies species, double age, CreaturePull supplied, V3 bob)
        {
            RequireFinite(age); RequireFinite(bob.X); RequireFinite(bob.Y); RequireFinite(bob.Z);
            double pull = supplied.IsFiniteNumber ? supplied.Number : HookedCreatureCatalog.FishPull(species.Id, age);
            RequireFinite(pull);
            double x = Math.Sin(RequireFinite(age * 5)) * .12;
            double y = RequireFinite(Math.Sin(RequireFinite(age * RequireFinite(3 + RequireFinite(pull * 5)))) * RequireFinite(.12 + RequireFinite(pull * .25)));
            double z = Math.Sin(RequireFinite(age * 4)) * .12;
            return new HookedCreaturePose(species.Id, age, pull, species.Scale, bob, new V3(x, y, z));
        }
    }
}
