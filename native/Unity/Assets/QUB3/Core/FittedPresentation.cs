using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Read-only consumer surface. Only Game ingests server frames.
    public interface IFittedFitView
    {
        bool HasAcceptedProfile { get; }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        int AcceptedFitRevision { get; } // dev observer lease only, never a fit/input grant
#endif
        FittedPresentation.Item Get(string slot);
    }

    // A detached view of server profile.fit, not ship effect/stats or possession in cargo/vault.
    // Caller supplies a fingerprint-verified CRAFT id->(name,slot) dictionary only for labels.
    public sealed class FittedPresentation : IFittedFitView
    {
        internal static readonly string[] Slots = { "tool", "util", "mod", "gun1", "gun2" };

        public sealed class Item
        {
            public readonly string Id,
                Name;
            public readonly bool VerifiedCatalog;

            public Item(string id, string name, bool verified)
            {
                Id = id;
                Name = name;
                VerifiedCatalog = verified;
            }
        }

        public sealed class CraftLabel
        {
            public readonly string Name,
                Slot;

            public CraftLabel(string name, string slot)
            {
                Name = name;
                Slot = slot;
            }
        }

        readonly Dictionary<string, Item> equipped = new Dictionary<string, Item>(
            StringComparer.Ordinal
        );
        readonly HashSet<string> knownSlots = new HashSet<string>(StringComparer.Ordinal);
        public bool HasAcceptedProfile { get; private set; }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public int AcceptedFitRevision { get; private set; }
#endif

        internal void Reset()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            AcceptedFitRevision++;
#endif
            equipped.Clear();
            knownSlots.Clear();
            HasAcceptedProfile = false;
        }

        internal void AcceptProfileFit(
            IDictionary<string, string> serverFit,
            IReadOnlyDictionary<string, CraftLabel> fingerprintVerifiedCatalog
        )
        {
            if (serverFit == null)
                throw new ArgumentNullException(nameof(serverFit));
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            AcceptedFitRevision++;
#endif
            equipped.Clear();
            knownSlots.Clear();
            foreach (string slot in Slots)
            {
                if (!serverFit.TryGetValue(slot, out string id))
                    continue; // missing is UNKNOWN, not empty
                knownSlots.Add(slot);
                if (string.IsNullOrEmpty(id))
                    continue; // explicitly unequipped
                CraftLabel label = null;
                bool valid =
                    fingerprintVerifiedCatalog != null
                    && fingerprintVerifiedCatalog.TryGetValue(id, out label)
                    && label != null
                    && !string.IsNullOrWhiteSpace(label.Name)
                    && (
                        label.Slot == slot
                        || label.Slot == "gun" && (slot == "gun1" || slot == "gun2")
                    );
                equipped[slot] = new Item(id, valid ? label.Name : id, valid);
            }
            HasAcceptedProfile = true;
        }

        public Item Get(string slot)
        {
            if (Array.IndexOf(Slots, slot) < 0)
                throw new ArgumentException("Unknown fit slot", nameof(slot));
            if (!HasAcceptedProfile || !knownSlots.Contains(slot))
                return null; // unknown, not empty
            return equipped.TryGetValue(slot, out Item item) ? item : new Item(null, "Empty", true);
        }
    }
}
