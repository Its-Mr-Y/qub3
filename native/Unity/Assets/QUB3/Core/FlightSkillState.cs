using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Local presentation-only clone of shared.skillState. Never feed this back to Node or HUD telemetry.
    public sealed class FlightSkillState
    {
        public string Hull; // own accepted loadout hull only; null disables slot 2 prediction
        public readonly double[] Cd = new double[3];
        public double Flare,
            Repair,
            Dash,
            Overcharge,
            Bulwark,
            Cloak,
            Siege,
            Ambush,
            Active,
            Tethered,
            Ram,
            Recall;
        public long TetherOwnerId; // 0 only when explicitly supplied by server/reset
        public bool OwnerKnown; // legacy missing sk[15] is not 0
        public V3? TetherOwnerPosition; // reserved for a scoped browser-order remote-owner pose binding
        public bool HasAcceptedState;
        public bool PullUnresolved =>
            Tethered > 0 && (!OwnerKnown || TetherOwnerId != 0) && !TetherOwnerPosition.HasValue;

        public FlightSkillState Copy()
        {
            return new FlightSkillState
            {
                Hull = Hull,
                Cd0 = Cd[0],
                Cd1 = Cd[1],
                Cd2 = Cd[2],
                Flare = Flare,
                Repair = Repair,
                Dash = Dash,
                Overcharge = Overcharge,
                Bulwark = Bulwark,
                Cloak = Cloak,
                Siege = Siege,
                Ambush = Ambush,
                Active = Active,
                Tethered = Tethered,
                Ram = Ram,
                Recall = Recall,
                TetherOwnerId = TetherOwnerId,
                OwnerKnown = OwnerKnown,
                TetherOwnerPosition = TetherOwnerPosition,
                HasAcceptedState = HasAcceptedState,
            };
        }

        // Object initializer keeps the cooldown array unique.
        public double Cd0
        {
            get => Cd[0];
            set => Cd[0] = value;
        }
        public double Cd1
        {
            get => Cd[1];
            set => Cd[1] = value;
        }
        public double Cd2
        {
            get => Cd[2];
            set => Cd[2] = value;
        }

        public void Accept(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return; // optional m.sk: preserve prior state
            if (!(token is JArray a) || a.Count < 8 || a.Count > 16)
                throw new InvalidOperationException("Invalid own skill state");
            var v = new double[a.Count];
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Type != JTokenType.Float && a[i].Type != JTokenType.Integer)
                    throw new InvalidOperationException("Nonnumeric own skill timer");
                v[i] = (double)a[i];
                if (
                    double.IsNaN(v[i])
                    || double.IsInfinity(v[i])
                    || v[i] < 0
                    || i == 15 && (v[i] > 9007199254740991d || v[i] != Math.Floor(v[i]))
                )
                    throw new InvalidOperationException("Invalid own skill timer");
            }
            for (int i = 0; i < 3; i++)
                Cd[i] = v[i];
            Flare = v[3];
            Repair = v[4];
            Dash = v[5];
            Overcharge = v[6];
            Bulwark = v[7];
            if (a.Count >= 11)
            {
                Cloak = v[8];
                Siege = v[9];
                Ambush = v[10];
            }
            if (a.Count >= 16)
            {
                Active = v[11];
                Tethered = v[12];
                Ram = v[13];
                Recall = v[14];
                TetherOwnerId = (long)v[15];
                OwnerKnown = true;
                TetherOwnerPosition = null; // no owner pose in m.sk
            }
            HasAcceptedState = true;
        }

        public string Use(int slot, bool alive)
        {
            if (!alive || Cd[slot] > 0)
                return null;
            string key =
                slot == 0 ? "flare"
                : slot == 1 ? "repair"
                : SkillPresentation.HullSkill.TryGetValue(Hull ?? "", out string name) ? name
                : null;
            if (key == null)
                return null;
            Cd[slot] = SkillPresentation.Catalog[key].Cooldown;
            switch (key)
            {
                case "flare":
                    Flare = 3;
                    break; // lock release belongs to Node
                case "repair":
                    Repair = 4;
                    break;
                case "dash":
                    Dash = 1;
                    break;
                case "overcharge":
                    Overcharge = 6;
                    break;
                case "bulwark":
                    Bulwark = 6;
                    break;
                case "cloak":
                    Cloak = 6;
                    break;
                case "siege":
                    Siege = 7;
                    break;
                case "tether":
                    Active = 4;
                    break; // server can immediately reject/shorten this
                case "phantom":
                    Active = 6;
                    break;
                case "wall":
                    Active = 6;
                    break;
                case "shift":
                    Active = 7;
                    break;
                case "scan":
                    Active = 5;
                    break;
                case "ram":
                    Ram = Active = 1.5;
                    break;
                case "recall":
                    if (Recall > 0)
                    {
                        if (Tethered > 0)
                        {
                            Cd[slot] = .3;
                            return null;
                        }
                        Recall = Active = 0; // NO speculative teleport: Node chooses pose
                    }
                    else
                    {
                        Recall = Active = 10;
                        Cd[slot] = .6;
                    }
                    break;
                // deploy/mines/emp/vent: server-owned outcome, cooldown alone is predictable
            }
            return key;
        }

        static void Dec(ref double t, double dt)
        {
            if (t > 0)
                t = Math.Max(0, t - dt);
        }

        public void Tick(double dt)
        {
            for (int i = 0; i < 3; i++)
                Dec(ref Cd[i], dt);
            Dec(ref Flare, dt);
            Dec(ref Repair, dt);
            Dec(ref Dash, dt);
            Dec(ref Overcharge, dt);
            Dec(ref Bulwark, dt);
            Dec(ref Cloak, dt);
            Dec(ref Siege, dt);
            Dec(ref Ambush, dt);
            Dec(ref Active, dt);
            Dec(ref Tethered, dt);
            Dec(ref Ram, dt);
            if (Recall > 0)
            {
                Recall -= dt;
                if (Recall <= 0)
                {
                    Recall = 0;
                    Cd[2] = Math.Max(Cd[2], 24);
                }
            }
        }
    }
}
