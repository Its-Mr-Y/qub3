using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Pure source-shaped G invite selector. The caller must pass ONLY admitted,
    // current-world human actors corroborated by fresh server Hub presence.
    // Node still verifies membership, availability, and the invitation request.
    public sealed class SocialAimPilot
    {
        public int Id;
        public V3 Position;
        public bool Human, Alive, Present, Scoped;
    }

    public static class NativeSocialAim
    {
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        static bool Finite(V3 v) => Finite(v.X) && Finite(v.Y) && Finite(v.Z);

        public static int Pick(V3 self, V3 forward, IEnumerable<SocialAimPilot> pilots)
        {
            if (pilots == null || !Finite(self) || !Finite(forward) || forward.Length < .999
                || forward.Length > 1.001) return 0;
            double best = 1e9;
            int id = 0;
            foreach (var pilot in pilots)
            {
                if (pilot == null || pilot.Id <= 0 || !pilot.Human || !pilot.Alive
                    || !pilot.Present || !pilot.Scoped || !Finite(pilot.Position)) continue;
                V3 displacement = pilot.Position - self;
                double distance = displacement.Length;
                if (!Finite(distance) || distance < 1) continue;
                double dot = displacement.Dot(forward) / distance;
                double angle = Math.Acos(Math.Max(-1, Math.Min(1, dot)));
                // Original _partB.js invitePilot: narrow cone within 600 m, else
                // nearest pilot within 120 m; strict score comparison preserves ties.
                double score = angle < .26 && distance < 600 ? angle * 1000 + distance * .1
                    : distance < 120 ? 1000 + distance : 1e9;
                if (score < best) { best = score; id = pilot.Id; }
            }
            return id;
        }
    }
}
