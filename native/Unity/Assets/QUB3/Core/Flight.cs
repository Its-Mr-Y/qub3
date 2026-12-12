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
        public bool Boost,
            Brake,
            EngineOff,
            Stop;
        public int Flags => (Brake ? 64 : 0) | (EngineOff ? 128 : 0) | (Stop ? 512 : 0);

        public JArray Wire() =>
            new JArray(Seq, Yaw, Pitch, Roll, Strafe, Lift, Throttle, Boost, Flags);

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
                Stop = ((int)a[8] & 512) != 0,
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
            HandlingTurn = 1,
            HandlingBrake = 1,
            Throttle,
            Energy = 1,
            Cooldown;
        public bool Hub = true,
            Boosting,
            EngineOff;

        public FlightState Copy() => (FlightState)MemberwiseClone();

        public void Metadata(JObject f)
        {
            Speed = (double)f["speed"];
            Turn = (double)f["turn"];
            Radius = (double)f["radius"];
            Hub = (bool)f["hub"];
            Boosting = (bool)f["boosting"];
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
            Metadata((JObject)m["nativeFlight"]);
        }
    }

    public static class Flight
    {
        public const double Step = 1.0 / 60;

        // Port of shared.js fly(), deliberately limited to Hub, gear-up, no skills/winch.
        // Collision damage, cargo, inventory, fishing and combat are NEVER produced here.
        public static void Advance(FlightState s, Command c)
        {
            double dt = Step;
            s.Throttle = c.Throttle;
            s.Cooldown = Math.Max(0, s.Cooldown - dt);
            if (s.Hub)
            {
                s.Energy = 1;
                s.Cooldown = 0;
            }
            else if (s.Energy <= 0 && s.Cooldown == 0)
                s.Cooldown = .8;
            s.EngineOff = c.EngineOff;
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
                turn = s.Turn * (s.Boosting ? .85 : 1) * s.HandlingTurn;
            s.Angular +=
                (new V3(c.Pitch * turn, c.Yaw * turn, c.Roll * turn * 1.4) - s.Angular) * k;
            s.Rotation = (s.Rotation * Q4.EulerXYZ(s.Angular * dt)).Normalized;
            if (c.Brake)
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
            s.Boosting = c.Boost && s.Energy > .02 && s.Cooldown <= 0 && s.Throttle > 0;
            double spd = s.Speed * s.Throttle;
            if (s.Boosting)
            {
                spd = s.Speed * 1.65;
                if (!s.Hub)
                {
                    s.Energy = Math.Max(0, s.Energy - dt * .3);
                    if (s.Energy <= .02)
                    {
                        s.Energy = 0;
                        s.Cooldown = .8;
                    }
                }
            }
            else
                s.Energy = Math.Min(1, s.Energy + dt * .13);
            V3 forward = s.Rotation.Rotate(new V3(0, 0, -1));
            V3 target =
                forward * spd
                + s.Rotation.Rotate(new V3(1, 0, 0)) * (c.Strafe * s.Speed * .7)
                + s.Rotation.Rotate(new V3(0, 1, 0)) * (c.Lift * s.Speed * .7);
            if (c.Stop && s.Throttle == 0)
            {
                double v = s.Velocity.Dot(forward);
                if (Math.Abs(v) < 10)
                {
                    s.Velocity -= forward * v;
                    if (s.Velocity.Dot(s.Velocity) < 1e-16)
                        s.Velocity = new V3();
                }
            }
            s.Velocity += (target - s.Velocity) * (1 - Math.Exp(-dt * 3.2));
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
            Flight.Advance(State, c);
            World?.Collide(State);
            return c;
        }

        public bool Reconcile(JObject m)
        {
            int sp = (int)m["sp"];
            long ack = (long)m["ack"];
            if (sp < Spawn)
                return false;
            if (sp != Spawn)
            {
                Reset(sp);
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
                Flight.Advance(State, c);
                World?.Collide(State);
            }
            Correction = (State.Position - before).Length;
            return true;
        }
    }
}
