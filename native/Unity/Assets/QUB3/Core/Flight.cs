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
        public V3 Gravity;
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
            GravityCarry,
            GearDown,
            Parked;
        public int DockDiscIndex = -1;
        public double DockOffsetX, DockOffsetZ;
        public int HardHits; // hard bounces found by World.Collide; presentation only

        public FlightSkillState Skill = new FlightSkillState();
        public FlightState Copy()
        {
            var copy = (FlightState)MemberwiseClone();
            copy.Skill = Skill.Copy();
            return copy;
        }

        public void Metadata(JObject f)
        {
            Gravity = f["gravity"] is JArray ? Vector(f["gravity"]) : new V3();
            GravityCarry = (bool?)f["gravityCarry"] ?? false;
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

    // Immutable observation of the actual successful Use branch, BEFORE fly/throttle.
    public readonly struct SkillUseFeedback
    {
        public readonly long Sequence;
        public readonly int Slot;
        public readonly string Key;
        public readonly V3 Velocity;
        public readonly Q4 Rotation;
        public readonly double Radius;
        internal readonly object Receipt;
        internal SkillUseFeedback(Command command,int slot,string key,FlightState state)
        { Sequence=command.Seq; Slot=slot; Key=key; Velocity=state.Velocity;
          Rotation=state.Rotation; Radius=state.Radius; Receipt=new object(); }
    }

    public static class Flight
    {
        public const double Step = 1.0 / 60;

        // Port of browser applyCmd -> shared.fly -> collision -> shared.skillTick.
        // Collision damage, cargo, inventory, fishing and combat are NEVER produced here.
        public static void Advance(FlightState s,Command c) => Advance(s,c,null,null,0);
        public static void Advance(FlightState s, Command c, Action<SkillUseFeedback> success)
            => Advance(s, c, success, null, 0);
        public static void Advance(FlightState s, Command c, Action<SkillUseFeedback> success,
            V3? winchLoad, double winchArm, V3 gravity = default(V3), bool gravityEnabled = false)
        {
            double dt = Step;
            // Browser applyCmd activates slots in ascending order before setting throttle
            // or flying. Collision (outside this method) precedes the timer tick.
            for (int i = 0; i < 3; i++)
                if ((c.SkillMask & (4 << i)) != 0)
                {
                    string key=s.Skill.Use(i,true);
                    if (key!=null)
                        try { success?.Invoke(new SkillUseFeedback(c,i,key,s)); }
                        catch (Exception) { /* optional feedback never vetoes flight */ }
                }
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
            s.Gravity = gravity;
            s.Velocity += gravity * dt;
            // Mirror shared.fly on both forward prediction and authoritative replay.
            if (!gravityEnabled || s.Hub || winchLoad.HasValue || s.Skill.Siege > 0 ||
                s.Skill.Ram > 0 || s.Skill.Tethered > 0 || s.Skill.Dash > 0)
                s.GravityCarry = false;
            else if (s.EngineOff && s.Velocity.Dot(s.Velocity) > s.Speed * s.Speed && s.Velocity.Dot(gravity) > 0)
                s.GravityCarry = true;
            else if (!s.EngineOff && (c.Brake || c.Stop || s.Throttle < 0)) s.GravityCarry = false;
            if (winchLoad.HasValue)
            {
                V3 pull = winchLoad.Value;
                s.Velocity += pull * (dt * 4 * s.HandlingBrake);
                if (winchArm != 0)
                {
                    Q4 norm = s.Rotation.Normalized;
                    V3 localPull = new Q4(-norm.X, -norm.Y, -norm.Z, norm.W).Rotate(pull);
                    s.Rotation = (s.Rotation * Q4.EulerXYZ(new V3(0,
                        -winchArm * localPull.Z * dt * .85 * s.HandlingTurn,
                        winchArm * localPull.Y * dt * .85 * s.HandlingTurn))).Normalized;
                }
            }
            bool aligned =
                1 - 2 * (s.Rotation.X * s.Rotation.X + s.Rotation.Z * s.Rotation.Z)
                >= Math.Cos(Math.PI / 4);
            int dockDiscIdx = -1;
            double discX = 0, dockDeckY = 0, discZ = 0, dvx = 0, dvy = 0, dvz = 0;
            bool inDockZone = false;
            if (s.Hub)
            {
                if (s.Parked && s.DockDiscIndex >= 0 && s.DockDiscIndex < CockpitDockGuidance.DiscCount)
                {
                    dockDiscIdx = s.DockDiscIndex;
                    CockpitDockGuidance.DiscPosition(dockDiscIdx, CockpitDockGuidance.HubClockSeconds, out discX, out dockDeckY, out discZ);
                    CockpitDockGuidance.DiscVelocity(dockDiscIdx, CockpitDockGuidance.HubClockSeconds, out dvx, out dvy, out dvz);
                    inDockZone = true;
                }
                else
                {
                    inDockZone = CockpitDockGuidance.TryFindDockDeck(
                        s.Position.X, s.Position.Y, s.Position.Z,
                        out dockDiscIdx, out discX, out dockDeckY, out discZ, out dvx, out dvy, out dvz);
                }
            }
            double rvx = s.Velocity.X - dvx, rvy = s.Velocity.Y - dvy, rvz = s.Velocity.Z - dvz;
            double relSpeedSq = rvx * rvx + rvy * rvy + rvz * rvz;
            if (
                inDockZone
                && s.GearDown
                && aligned
                && (s.Parked || relSpeedSq < 2025)
            )
            {
                // Visual movement only. Server alone repairs hull, unloads cargo and authorizes services.
                if (!s.Parked || s.DockDiscIndex != dockDiscIdx)
                {
                    s.DockDiscIndex = dockDiscIdx;
                    double ox = s.Position.X - discX, oz = s.Position.Z - discZ;
                    double orad = Math.Sqrt(ox * ox + oz * oz);
                    double maxR = CockpitDockGuidance.Outer - 6.0;
                    if (orad > maxR && orad > 1e-6)
                    {
                        ox = ox / orad * maxR;
                        oz = oz / orad * maxR;
                    }
                    s.DockOffsetX = ox;
                    s.DockOffsetZ = oz;
                }
                s.Parked = true;
                s.Throttle = 0;
                s.Boosting = false;
                s.Velocity = new V3(dvx, dvy, dvz);
                s.Angular = new V3();
                V3 f = s.Rotation.Rotate(new V3(0, 0, -1));
                Q4 level = Q4.EulerXYZ(new V3(0, Math.Atan2(-f.X, -f.Z), 0));
                double settle = 1 - Math.Exp(-dt * 4);
                s.Rotation = Q4.Slerp(s.Rotation, level, settle);
                s.Position.X = discX + s.DockOffsetX;
                s.Position.Z = discZ + s.DockOffsetZ;
                s.Position.Y += (dockDeckY + s.LandingHeight - s.Position.Y) * settle;
                return;
            }
            if (s.Parked && !s.GearDown && !s.EngineOff)
            {
                s.Position.Y += 8;
                s.Velocity = new V3(dvx, dvy + 8, dvz);
            }
            s.Parked = false;
            s.DockDiscIndex = -1;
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
                s.Skill.Dash <= 0 && !winchLoad.HasValue)
            {
                double v = s.Velocity.Dot(forward);
                if (Math.Abs(v) < 10)
                {
                    s.Velocity -= forward * v;
                    if (s.Velocity.Dot(s.Velocity) < 1e-16)
                        s.Velocity = new V3();
                }
            }
            double response = 1 - Math.Exp(-dt * (c.Brake ? 9.6 : ram ? 5.12 : 3.2));
            if (s.GravityCarry)
            {
                double speed = s.Velocity.Length;
                if (speed < 10 || s.Velocity.Dot(target) >= s.Velocity.Dot(s.Velocity)) s.GravityCarry = false;
                else
                {
                    if (target.Dot(target) > 0)
                    {
                        V3 turned = s.Velocity + (target - s.Velocity) * response;
                        s.Velocity = turned * (speed / turned.Length);
                    }
                    s.Position += s.Velocity * dt;
                    return;
                }
            }
            s.Velocity += (target - s.Velocity) * response;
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
        public V3? WinchLoad;
        public double WinchArm;
        // Presentation-only, injected by Game. Evaluated before EVERY forward/replayed
        // command, including the first command after Authoritative clears the pose.
        public Func<FlightSkillState, V3?> TetherOwnerPose;
        // Observation only. Called on an accepted pose/ACK BEFORE pending replay,
        // and after Flight + collision + skill tick for each committed/replayed command.
        // Optional observers cannot veto prediction, alter wire/sequence, or make a
        // rejected ACK authoritative. Never install an observer that mutates State.
        public Action<JObject, long, bool> AcceptedBeforeReplay;
        public Action<Command, FlightState, bool> AfterCommandTick;
        public Action<SkillUseFeedback,bool> SkillSucceeded;
        // Hard bounce count from a live predicted command only, never from reconcile replay.
        public Action<int> HardImpact;
        object currentSkillReceipt;
        bool currentSkillReplay;
        public bool SkillObservationCurrent(SkillUseFeedback feedback,bool replay) => currentSkillReceipt!=null
            && ReferenceEquals(currentSkillReceipt,feedback.Receipt) && replay==currentSkillReplay;
        void AdvanceCommand(Command command,bool replay)
        {
            // Keep sending/acking commands, but never fly out of a server-locked berth
            // on a pending input replay. Only the return action can release this dock.
            if (State.Parked && World?.Sector == "greenhouse") return;
            Flight.Advance(State,command,feedback =>
            {
                currentSkillReceipt=feedback.Receipt; currentSkillReplay=replay;
                try { SkillSucceeded?.Invoke(feedback,replay); }
                catch (Exception) { /* optional feedback never vetoes command/ACK/replay admission */ }
                finally { currentSkillReceipt=null; }
            }, WinchLoad, WinchArm, VoxelGravity.At(State.Position, World),
                World != null && World.Ready && World.GravityEnabled);
        }
        void ObserveTick(Command c, bool replay)
        {
            try { AfterCommandTick?.Invoke(c, State, replay); }
            catch (Exception) { /* visual observation must not change flight admission */ }
        }

        void BindTetherOwner()
        {
            State.Skill.TetherOwnerPosition = TetherOwnerPose?.Invoke(State.Skill);
        }

        public void Reset(int spawn)
        {
            Spawn = spawn;
            Sequence = LastAck = 0;
            WinchLoad = null;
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
            AdvanceCommand(c, false);
            State.HardHits = 0;
            World?.Collide(State);
            if (State.HardHits > 0)
            {
                try { HardImpact?.Invoke(State.HardHits); }
                catch (Exception) { /* cosmetic only */ }
            }
            State.Skill.Tick(Flight.Step);
            State.Skill.TetherOwnerPosition = null; // do not reuse a prior frame's pose
            ObserveTick(c, false);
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
            WinchLoad = ReadWinchLoad(m["winchLoad"]);
            LastAck = ack;
            Pending.RemoveAll(c => c.Seq <= ack);
            try { AcceptedBeforeReplay?.Invoke(m, ack, Pending.Count != 0); }
            catch (Exception) { /* optional presentation cannot invalidate an ACK */ }
            foreach (var c in Pending)
            {
                BindTetherOwner();
                AdvanceCommand(c, true);
                World?.Collide(State);
                State.Skill.Tick(Flight.Step);
                State.Skill.TetherOwnerPosition = null;
                ObserveTick(c, true);
            }
            Correction = (State.Position - before).Length;
            return true;
        }

        static V3? ReadWinchLoad(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            if (!(token is JArray a) || a.Count != 3) return null;
            for (int i = 0; i < 3; i++)
                if (a[i].Type != JTokenType.Float && a[i].Type != JTokenType.Integer) return null;
            double x = (double)a[0], y = (double)a[1], z = (double)a[2];
            if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)
                || double.IsNaN(z) || double.IsInfinity(z)) return null;
            return new V3(x, y, z);
        }
    }
}
