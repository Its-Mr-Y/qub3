using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public struct Command
    {
        public long Seq;
        public double Yaw,
            Pitch,
            Roll,
            Strafe,
            Lift,
            Throttle;
        public bool FirePrimary,
            FireSecondary,
            FishingTool;
        // Three source slots only, set by Game.Step after admission.
        public int SkillMask;
        public bool MiningTool; // Explicit 1.7 tool32, never an outcome or fishing rig.
        public V3 FireAimPrimary,
            FireAimSecondary;
        public double FireTimeMs;
        public bool Boost,
            Brake,
            EngineOff,
            GearDown,
            Stop;
        public int Flags =>
            (FirePrimary ? 1 : 0)
            | (FireSecondary ? 2 : 0)
            | (SkillMask & 28)
            | ((FishingTool && FirePrimary && !FireSecondary)
                || (MiningTool && (FirePrimary || FireSecondary)) ? 32 : 0)
            | (Brake ? 64 : 0)
            | (EngineOff ? 128 : 0)
            | (GearDown ? 256 : 0)
            | (Stop ? 512 : 0);

        public JArray Wire()
        {
            var a = new JArray(Seq, Yaw, Pitch, Roll, Strafe, Lift, Throttle, Boost, Flags);
            if (FirePrimary || FireSecondary)
            {
                // Source server reads c[9] milliseconds and both slot aims at [10..15].
                // Even one active slot must include both vectors, in network (-Z forward) space.
                a.Add(FireTimeMs);
                foreach (double v in FireAimPrimary.Array())
                    a.Add(v);
                foreach (double v in FireAimSecondary.Array())
                    a.Add(v);
            }
            return a;
        }

        public static Command From(JArray a) =>
            new Command
            {
                Seq = (long)a[0],
                Yaw = (double)a[1],
                Pitch = (double)a[2],
                Roll = (double)a[3],
                Strafe = (double)a[4],
                Lift = (double)a[5],
                Throttle = (double)a[6],
                Boost = (bool)a[7],
                Brake = ((int)a[8] & 64) != 0,
                EngineOff = ((int)a[8] & 128) != 0,
                GearDown = ((int)a[8] & 256) != 0,
                Stop = ((int)a[8] & 512) != 0,
                FirePrimary = ((int)a[8] & 1) != 0,
                FireSecondary = ((int)a[8] & 2) != 0,
                SkillMask = (int)a[8] & 28,
                MiningTool = ((int)a[8] & 32) != 0,
                FireTimeMs = a.Count >= 16 ? (double)a[9] : 0,
                FireAimPrimary = a.Count >= 16 ? new V3((double)a[10], (double)a[11], (double)a[12]) : new V3(),
                FireAimSecondary = a.Count >= 16 ? new V3((double)a[13], (double)a[14], (double)a[15]) : new V3(),
            };
    }

    public sealed class FlightState
    {
        public V3 Position,
            Velocity,
            Angular;
        public Q4 Rotation = Q4.Identity;
        public double Speed,
            Turn,
            Radius,
            LandingHeight,
            HandlingTurn = 1,
            HandlingBrake = 1,
            Throttle,
            Energy = 1,
            Cooldown,
            Free;
        public bool Hub = true,
            Boosting,
            EngineOff,
            GearDown,
            Parked;

        public FlightSkillState Skill = new FlightSkillState();
        public FlightState Copy()
        {
            var copy = (FlightState)MemberwiseClone();
            copy.Skill = Skill.Copy();
            return copy;
        }

        public void Metadata(JObject f)
        {
            Speed = (double)f["speed"];
            Turn = (double)f["turn"];
            Radius = (double)f["radius"];
            LandingHeight = (double?)f["landingHeight"] ?? Radius;
            Hub = (bool)f["hub"];
            Boosting = (bool)f["boosting"];
            // Hub 1.2 snapshots omit this field. Sector 1.3 cannot silently guess a
            // transient entitlement; a missing value would corrupt replay under boost.
            Free = Hub
                ? (double?)f["free"] ?? 0
                : (double?)f["free"]
                    ?? throw new InvalidOperationException("Sector flight missing free");
            HandlingTurn = (double)f["handling"]["turn"];
            HandlingBrake = (double)f["handling"]["brake"];
        }

        public static V3 Vector(JToken a) => new V3((double)a[0], (double)a[1], (double)a[2]);

        public static Q4 Quaternion(JToken a) =>
            new Q4((double)a[0], (double)a[1], (double)a[2], (double)a[3]);

        public void Authoritative(JObject m)
        {
            Position = Vector(m["p"]);
            Velocity = Vector(m["v"]);
            Angular = Vector(m["av"]);
            Rotation = Quaternion(m["q"]);
            Energy = (double)m["be"];
            Cooldown = (double)m["bcd"];
            Throttle = (double)m["thr"];
            EngineOff = (bool)m["eo"];
            GearDown = (bool?)m["gd"] ?? false;
            Parked = ((int?)m["park"] ?? 0) > 0;
            Metadata((JObject)m["nativeFlight"]);
            Skill.Accept(m["sk"]); // only own accepted m.sk, never remote s.flags
            // m.sk has no owner pose. Future scoped byId interpolation binding must
            // follow browser frame order; never reuse a stale owner across reconciliation.
            Skill.TetherOwnerPosition = null;
        }
    }

    public static class Flight
    {
        public const double Step = 1.0 / 60;

        // Port of browser applyCmd -> shared.fly -> collision -> shared.skillTick.
        // Collision damage, cargo, inventory, fishing and combat are NEVER produced here.
        public static void Advance(FlightState s, Command c)
        {
            double dt = Step;
            // Browser applyCmd activates slots in ascending order before setting throttle
            // or flying. Collision (outside this method) precedes the timer tick.
            for (int i = 0; i < 3; i++)
                if ((c.SkillMask & (4 << i)) != 0) s.Skill.Use(i, true);
            s.Throttle = c.Throttle;
            s.Cooldown = Math.Max(0, s.Cooldown - dt);
            if (s.Hub)
            {
                s.Energy = 1;
                s.Cooldown = 0;
            }
            else if (s.Free <= 0 && s.Energy <= 0 && s.Cooldown == 0)
                s.Cooldown = .8;
            s.EngineOff = c.EngineOff;
            s.GearDown = c.GearDown;
            double radial = Math.Sqrt(s.Position.X * s.Position.X + s.Position.Z * s.Position.Z);
            bool aligned =
                1 - 2 * (s.Rotation.X * s.Rotation.X + s.Rotation.Z * s.Rotation.Z)
                >= Math.Cos(Math.PI / 12);
            if (
                s.Hub
                && s.GearDown
                && radial >= 460
                && radial <= 620
                && s.Position.Y >= 0
                && s.Position.Y < 37
                && aligned
                && s.Velocity.Dot(s.Velocity) < 144
            )
            {
                // Visual movement only. Server alone repairs hull, unloads cargo and authorizes services.
                s.Parked = true;
                s.Throttle = 0;
                s.Boosting = false;
                s.Velocity = s.Angular = new V3();
                V3 f = s.Rotation.Rotate(new V3(0, 0, -1));
                Q4 level = Q4.EulerXYZ(new V3(0, Math.Atan2(-f.X, -f.Z), 0));
                double settle = 1 - Math.Exp(-dt * 4);
                s.Rotation = Q4.Slerp(s.Rotation, level, settle);
                s.Position.Y += (s.LandingHeight - s.Position.Y) * settle;
                return;
            }
            if (s.Parked && !s.GearDown && !s.EngineOff)
            {
                s.Position.Y += 8;
                s.Velocity = new V3(0, 8, 0);
            }
            s.Parked = false;
            if (s.EngineOff)
            {
                s.Throttle = 0;
                s.Boosting = false;
                s.Angular *= Math.Exp(-dt * 6);
                s.Energy = Math.Min(1, s.Energy + dt * .13);
                s.Position += s.Velocity * dt;
                return;
            }
            double k = 1 - Math.Exp(-dt * 8),
                turn = s.Turn * (s.Boosting ? .85 : 1)
                    * (s.Skill.Siege > 0 ? .6 : 1) * (s.Skill.Ram > 0 ? .5 : 1)
                    * s.HandlingTurn;
            bool siege = s.Skill.Siege > 0, ram = s.Skill.Ram > 0,
                tethered = s.Skill.Tethered > 0;
            double sm = (siege ? .3 : 1) *
                (s.Skill.Active > 0 && s.Skill.Hull == "harpoon" ? .8 : 1);
            s.Angular +=
                (new V3(c.Pitch * turn, c.Yaw * turn, c.Roll * turn * 1.4) - s.Angular) * k;
            s.Rotation = (s.Rotation * Q4.EulerXYZ(s.Angular * dt)).Normalized;
            if (c.Brake && s.Skill.Dash <= 0 && !ram)
            {
                s.Throttle = 0;
                s.Boosting = false;
                s.Energy = Math.Min(1, s.Energy + dt * .13);
                double speed = s.Velocity.Length;
                if (speed > 0)
                {
                    double decel = s.Speed * .6 * s.HandlingBrake,
                        t = Math.Min(dt, speed / decel);
                    s.Position += s.Velocity * (t - .5 * decel * t * t / speed);
                    s.Velocity *= Math.Max(0, speed - decel * dt) / speed;
                }
                return;
            }
            s.Boosting = !c.Brake && !siege && !ram && !tethered &&
                (s.Skill.Dash > 0 || (c.Boost &&
                 (s.Free > 0 || (s.Energy > .02 && s.Cooldown <= 0)) && s.Throttle > 0));
            double spd = s.Speed * s.Throttle * sm;
            if (ram) spd = s.Speed * 2.2;
            else if (s.Skill.Dash > 0 && !tethered) spd = s.Speed * 2.6;
            else if (s.Boosting)
            {
                spd = s.Speed * 1.65;
                if (!s.Hub && s.Free <= 0)
                {
                    s.Energy = Math.Max(0, s.Energy - dt * .3);
                    if (s.Energy <= .02)
                    {
                        s.Energy = 0;
                        s.Cooldown = .8;
                    }
                }
            }
            else if (!ram && !(s.Skill.Dash > 0 && !tethered))
                s.Energy = Math.Min(1, s.Energy + dt * .13);
            if (tethered) spd = Math.Min(spd, s.Speed * .6);
            V3 forward = s.Rotation.Rotate(new V3(0, 0, -1));
            V3 target =
                forward * spd
                + s.Rotation.Rotate(new V3(1, 0, 0)) * (c.Strafe * s.Speed * .7 * sm)
                + s.Rotation.Rotate(new V3(0, 1, 0)) * (c.Lift * s.Speed * .7 * sm);
            // Exact pull requires the source's current owner position (not present in m.sk).
            // Missing owner is UNKNOWN; do not invent a zero-position pull.
            if (tethered && s.Skill.TetherOwnerPosition.HasValue)
            {
                V3 offset = s.Skill.TetherOwnerPosition.Value - s.Position;
                double length = offset.Length;
                if (length > 1) target += offset * (30 / length);
            }
            if (c.Stop && s.Throttle == 0 && !ram && !tethered &&
                s.Skill.Dash <= 0)
            {
                double v = s.Velocity.Dot(forward);
                if (Math.Abs(v) < 10)
                {
                    s.Velocity -= forward * v;
                    if (s.Velocity.Dot(s.Velocity) < 1e-16)
                        s.Velocity = new V3();
                }
            }
            s.Velocity += (target - s.Velocity) *
                (1 - Math.Exp(-dt * (c.Brake ? 9.6 : ram ? 5.12 : 3.2)));
            s.Position += s.Velocity * dt;
        }
    }

    public sealed class Predictor
    {
        public FlightState State = new FlightState();
        public World World;
        public readonly List<Command> Pending = new List<Command>();
        public long Sequence,
            LastAck;
        public int Spawn;
        public double Correction;
        // Presentation-only, injected by Game. Evaluated before EVERY forward/replayed
        // command, including the first command after Authoritative clears the pose.
        public Func<FlightSkillState, V3?> TetherOwnerPose;

        void BindTetherOwner()
        {
            State.Skill.TetherOwnerPosition = TetherOwnerPose?.Invoke(State.Skill);
        }

        public void Reset(int spawn)
        {
            Spawn = spawn;
            Sequence = LastAck = 0;
            Pending.Clear();
        }

        public Command Predict(Command c)
        {
            if (Pending.Count >= 120)
                throw new InvalidOperationException(
                    "Two seconds without input acknowledgement; reconnect required."
                );
            c.Seq = ++Sequence;
            Pending.Add(c);
            BindTetherOwner();
            Flight.Advance(State, c);
            World?.Collide(State);
            State.Skill.Tick(Flight.Step);
            State.Skill.TetherOwnerPosition = null; // do not reuse a prior frame's pose
            return c;
        }

        public bool Reconcile(JObject m)
        {
            int sp = (int)m["sp"];
            long ack = (long)m["ack"];
            if (sp < Spawn || ack < 0)
                return false;
            if (sp != Spawn)
            {
                Reset(sp);
                State.Skill = new FlightSkillState { Hull = State.Skill.Hull };
                Sequence = ack;
            }
            if (ack < LastAck || ack > Sequence)
                return false;
            var before = State.Position;
            State.Authoritative(m);
            LastAck = ack;
            Pending.RemoveAll(c => c.Seq <= ack);
            foreach (var c in Pending)
            {
                BindTetherOwner();
                Flight.Advance(State, c);
                World?.Collide(State);
                State.Skill.Tick(Flight.Step);
                State.Skill.TetherOwnerPosition = null;
            }
            Correction = (State.Position - before).Length;
            return true;
        }
    }
}
