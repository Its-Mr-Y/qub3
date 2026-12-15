using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Browser onEvent sk/emp/sc/vt/tp -> SkillBurstPresentation.AcceptedEvent adapter.
    // Receive-only: reads accepted Game facts, never mutates actors or sends anything.
    public sealed class SkillRemoteEvents
    {
        public const double EmpRadius = 180, ScanRadius = 650, VentRadius = 120;
        long ordinal;
        // shared.js HULLS[*].r (visual ship radius used by skillFx flash sizes).
        static double HullRadius(string hull)
        {
            switch (hull)
            {
                case "interceptor": return 3.1; case "recon": return 3.3; case "fighter": return 3.8;
                case "engineer": return 4.2; case "lancer": return 4.6; case "frigate": return 5.2;
                case "harpoon": return 4.0; case "mirage": return 3.3; case "aegis": return 4.9;
                case "prism": return 3.7; case "sapper": return 4.2; case "breaker": return 3.9;
                case "breacher": return 4.7; case "anchor": return 3.4; case "oracle": return 3.8;
                case "furnace": return 4.4; default: return 3.8;
            }
        }
        // Scope mid for BeginScope (haven has no match id): same mapping both sides.
        public static int ScopeMid(Game game) => Math.Max(0, game.MatchMid);
        public static int ScopeSpawn(Game game) => Math.Max(0, game.Predictor.Spawn);

        public bool TryBuild(Game game, JArray e, double now, out SkillBurstPresentation.AcceptedEvent ev)
        {
            ev = null;
            if (game == null || e == null || e.Count < 2 || e[0].Type != JTokenType.String
                || e[1].Type != JTokenType.Integer || !game.Playing || !game.World.Ready) return false;
            string kind = (string)e[0];
            SkillBurstPresentation.Kind type;
            switch (kind)
            {
                case "sk": type = SkillBurstPresentation.Kind.Skill; break;
                case "emp": type = SkillBurstPresentation.Kind.Emp; break;
                case "sc": type = SkillBurstPresentation.Kind.Scan; break;
                case "vt": type = SkillBurstPresentation.Kind.VentPulse; break;
                case "tp": type = SkillBurstPresentation.Kind.Teleport; break;
                default: return false;
            }
            int id = (int)e[1];
            bool own = id == game.You;
            // Browser renders 'sk' only for remote actors; own sk comes from the optimistic own path.
            if (type == SkillBurstPresentation.Kind.Skill && (own || e.Count < 3 || e[2].Type != JTokenType.String)) return false;
            V3 pos; V3 vel = new V3(0, 0, 0); Q4 rot = new Q4(0, 0, 0, 1); int spawn; string hull; bool alive = true;
            if (own)
            {
                pos = game.Predictor.State.Position; vel = game.Predictor.State.Velocity;
                rot = game.Predictor.State.Rotation; spawn = game.Predictor.Spawn;
                hull = game.Predictor.State.Skill.Hull;
            }
            else
            {
                if (!game.Ships.TryGetValue(id, out var ship) || ship.Hidden || ship.ScopeSpawn < 0) return false;
                var s = ship.Pose(now);
                if (s == null) return false;
                pos = s.P; rot = s.Q; alive = s.Alive; if (s.Velocity.HasValue) vel = s.Velocity.Value;
                spawn = ship.ScopeSpawn; hull = ship.Hull;
            }
            if (!alive) return false;
            ev = new SkillBurstPresentation.AcceptedEvent
            {
                Type = type, Skill = type == SkillBurstPresentation.Kind.Skill ? (string)e[2] : null,
                Generation = game.Generation, WorldEpoch = game.WorldEpoch, MatchId = ScopeMid(game),
                OwnSpawn = ScopeSpawn(game), ActorId = id, ActorSpawn = spawn, CurrentActorSpawn = spawn,
                EventId = ++ordinal, VisualAdmission = true, RemoteActor = !own, Alive = true,
                Position = pos, Velocity = vel, Rotation = rot, Radius = HullRadius(hull),
            };
            if (type == SkillBurstPresentation.Kind.VentPulse)
                ev.Strength = e.Count > 2 && (e[2].Type == JTokenType.Float || e[2].Type == JTokenType.Integer) ? (double)e[2] : 0;
            if (type == SkillBurstPresentation.Kind.Teleport)
            {
                if (e.Count < 5) { ev = null; return false; }
                try { ev.NewPosition = new V3((double)e[2], (double)e[3], (double)e[4]); }
                catch (Exception) { ev = null; return false; }
            }
            return true;
        }
    }
}
