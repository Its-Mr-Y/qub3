using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Presentation only. Sample the same 60 Hz ticks that actually moved the ship, not
    // velocity differences between renders (zero then a spike on fast displays). ACKs
    // and their pending-command replay change the baseline but never drive a spring.
    public sealed class DashboardMotion
    {
        public const double MaxTilt = 10, MaxHips = 7;
        public const double GripPitch = 9, GripYaw = 6, GripRoll = 9;
        public V3 Tilt => spring.Angle; // Unity camera axes, degrees
        public V3 Hips => hips.Angle;
        public V3 Grip { get; private set; }

        struct Spring
        {
            public V3 Angle;
            V3 rate;

            // Exact underdamped step for a held target. Limit the vector, not just
            // each axis: a diagonal shove must stay in the same mounting envelope.
            public void Step(V3 target, double frequency, double damping, double limit)
            {
                double decay = frequency * damping;
                double w = frequency * Math.Sqrt(1 - damping * damping);
                double fade = Math.Exp(-decay * Flight.Step);
                double c = Math.Cos(w * Flight.Step) * fade;
                double s = Math.Sin(w * Flight.Step) * fade / w;
                var offset = Angle - target;
                Angle = target + offset * (c + decay * s) + rate * s;
                rate = Limited(rate * (c - decay * s) - offset * (frequency * frequency * s), 95);
                if (Angle.Length > limit)
                {
                    var normal = Angle.Unit;
                    Angle = normal * limit;
                    rate -= normal * Math.Max(0, normal.Dot(rate));
                }
            }
        }

        Spring spring, hips;
        Predictor predictor;
        int generation, mid, ship, spawn;
        long epoch, sequence;
        string hull, figure;
        double lastFrame, lastTickFrame;
        V3 baselineVelocity, livePosition, liveVelocity;

        static V3 Limited(V3 v, double limit) => v.Length > limit ? v.Unit * limit : v;
        static double Unit(double v) => Math.Max(-1, Math.Min(1, v));
        public static V3 GripTarget(V3 turn) => new V3(-GripPitch * Unit(turn.X / 2), -GripYaw * Unit(turn.Y / 2),
            GripRoll * Unit((turn.Z + turn.Y) / 2.5));

        static bool Valid(FlightState s) => s != null && !s.Parked && s.Speed > 0 && s.Speed < 10000
            && s.Position.Length < 1e12 && s.Velocity.Length < 10000 && s.Angular.Length < 100
            && Math.Abs(s.Rotation.X * s.Rotation.X + s.Rotation.Y * s.Rotation.Y
                + s.Rotation.Z * s.Rotation.Z + s.Rotation.W * s.Rotation.W - 1) < .01;

        public void Frame(Predictor source, int generation, long epoch, int mid, int ship,
            string hull, string figure, double now)
        {
            if (source == null || !Valid(source.State) || double.IsInfinity(now) || double.IsNaN(now))
            {
                Stop();
                return;
            }
            if (predictor != source || this.generation != generation || this.epoch != epoch
                || this.mid != mid || this.ship != ship || spawn != source.Spawn
                || this.hull != hull || this.figure != figure || now < lastFrame || now - lastFrame > .2)
            {
                Stop();
                predictor = source;
                predictor.AcceptedBeforeReplay += Accepted;
                predictor.AfterCommandTick += Tick;
                this.generation = generation;
                this.epoch = epoch;
                this.mid = mid;
                this.ship = ship;
                spawn = source.Spawn;
                this.hull = hull;
                this.figure = figure;
                ResetPose(source.State);
                lastTickFrame = now;
            }
            if (sequence != source.Sequence) lastTickFrame = now;
            if (now - lastTickFrame > .2 || Jumped(source.State)) ResetPose(source.State);
            sequence = source.Sequence;
            lastFrame = now;
        }

        public void Stop()
        {
            if (predictor != null)
            {
                predictor.AfterCommandTick -= Tick;
                predictor.AcceptedBeforeReplay -= Accepted;
                predictor = null;
            }
            spring = hips = default;
            Grip = default;
        }

        void ResetPose(FlightState state)
        {
            spring = hips = default;
            Grip = default;
            livePosition = state.Position;
            liveVelocity = baselineVelocity = state.Velocity;
        }

        // Compare only final predicted poses, never the older pose at the start of a replay.
        bool Jumped(FlightState state) => (state.Position - livePosition).Length > 6 + liveVelocity.Length * Flight.Step
            || (state.Velocity - liveVelocity).Length > Math.Max(20, state.Speed * .4);

        void Accepted(JObject message, long ack, bool pending) => baselineVelocity = predictor.State.Velocity;

        void Tick(Command command, FlightState state, bool replay)
        {
            var delta = state.Velocity - baselineVelocity;
            baselineVelocity = state.Velocity;
            if (replay) return;
            if (!Valid(state) || spawn != predictor.Spawn || Jumped(state) || !(delta.Length < 10000))
            {
                ResetPose(state);
                return;
            }
            livePosition = state.Position;
            liveVelocity = state.Velocity;
            // Difference in inertial space first: turning while coasting is not a
            // translational shove. Then rotate into the ship's wire (-Z forward) frame.
            var q = state.Rotation.Normalized;
            var local = new Q4(-q.X, -q.Y, -q.Z, q.W).Rotate(delta) / (Flight.Step * Math.Max(40, state.Speed));
            var turn = state.Angular;
            Grip += (GripTarget(turn) - Grip) * (1 - Math.Exp(-14 * Flight.Step));
            if (figure == "none") return;

            // Boost and brake change the *actual* signed acceleration. No input or
            // boost flag contributes a permanent bias once cruise speed is reached.
            var load = Limited(new V3(local.Z * 3 - local.Y * .8 - turn.X * 1.1,
                0, local.X * 3 - turn.Y * 1.25 - turn.Z * .9), 8);
            switch (figure)
            {
                case "whale": spring.Step(load, 9, .48, MaxTilt); break;
                case "hub": spring.Step(load * .65, 20, .58, MaxTilt); break;
                case "hula":
                    spring.Step(load * .86, 12, .45, MaxTilt);
                    // A second, slower weight trails the torso; it has no idle oscillator.
                    hips.Step(new V3(0, 0, spring.Angle.Z * .85 + spring.Angle.X * .35), 8, .48, MaxHips);
                    break;
                default: spring.Step(load, 16, .36, MaxTilt); break;
            }
        }
    }
}
