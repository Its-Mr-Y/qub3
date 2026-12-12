using System;
using System.Collections.Generic;

namespace Qub3.UnityClient
{
    // Unity-free ownership policy used by the renderer; exercised independently with synthetic leases.
    public sealed class CreatureArtLifetime
    {
        sealed class Lease
        {
            public int Refs;
            public long LastUse;
        }

        readonly Dictionary<string, Lease> entries = new Dictionary<string, Lease>();
        readonly int capacity;
        long clock;

        public CreatureArtLifetime(int capacity)
        {
            if (capacity < 1)
                throw new ArgumentOutOfRangeException(nameof(capacity));
            this.capacity = capacity;
        }

        public int Count => entries.Count;
        public int ActiveCount
        {
            get
            {
                int sum = 0;
                foreach (var e in entries.Values)
                    sum += e.Refs;
                return sum;
            }
        }

        public string Victim(string key)
        {
            if (entries.ContainsKey(key) || entries.Count < capacity)
                return null;
            string victim = null;
            long oldest = long.MaxValue;
            foreach (var e in entries)
                if (e.Value.Refs == 0 && e.Value.LastUse < oldest)
                {
                    victim = e.Key;
                    oldest = e.Value.LastUse;
                }
            if (victim == null)
                throw new InvalidOperationException(
                    "All creature templates are in use; release an instance before loading another species"
                );
            return victim;
        }

        public void Register(string key)
        {
            if (key == null || entries.ContainsKey(key) || entries.Count >= capacity)
                throw new InvalidOperationException("Creature cache capacity exceeded");
            entries.Add(key, new Lease());
        }

        public void Retain(string key)
        {
            var e = entries[key];
            e.Refs++;
            e.LastUse = ++clock;
        }

        public void Release(string key)
        {
            if (!entries.TryGetValue(key, out var e))
                throw new InvalidOperationException("Unknown creature resource lease");
            if (e.Refs == 0)
                throw new InvalidOperationException("Creature resource double-release");
            e.Refs--;
        }

        public void Forget(string key)
        {
            if (entries[key].Refs != 0)
                throw new InvalidOperationException("Cannot evict a live creature template");
            entries.Remove(key);
        }

        public bool Inactive(string key) => entries[key].Refs == 0;
    }
}
