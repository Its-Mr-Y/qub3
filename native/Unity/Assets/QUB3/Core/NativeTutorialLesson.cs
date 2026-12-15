using System;

namespace Qub3.Native
{
    // The browser's five local lesson prompts are NOT server completion authority.
    // Node accepts tutdone in a live tutorial after TUT.min=0; this local progress
    // is a pilot-facing readout, never written to the profile or used as a reward.
    public sealed class NativeTutorialLesson
    {
        public int Step { get; private set; } = -1;
        public bool Finishing { get; private set; }
        public bool AcceptedDone { get; private set; }
        public bool Active => Step >= 0;
        public bool Complete => Step == 4;
        public V3 Marker { get; private set; }
        double cooldownFloor;
        bool brakeHeld;

        public static readonly string[] Titles = {
            "Take your first flight", "Stop where you want", "Take down a drone",
            "Use your ship skill", "Ready for your first outing" };
        public static readonly string[] Instructions = {
            "Accelerate and steer through the glowing ring. You cannot take damage here.",
            "Hold brake until you come to a complete stop. Accelerate again to move.",
            "Aim at a training drone and fire your primary weapon. Destroy one drone.",
            "Use your ship's skill. Watch the accepted cooldown; release fire if heat builds.",
            "The Hub is your home. Mine in Haven and make your first fishing rig, or try an arena match." };

        public void Reset() { Step = -1; Finishing = AcceptedDone = brakeHeld = false; cooldownFloor = 0; Marker = new V3(); }
        public void Begin(V3 position, Q4 rotation)
        {
            Reset();
            Step = 0;
            Marker = position + rotation.Rotate(new V3(0, 0, -1)) * 160;
        }
        public void ObserveBrake(bool held) { brakeHeld = held; }
        // Original client runs tutUpdate on its locally simulated P after the countdown.
        // Native only advances the readout on admitted own motion; no locally fabricated completion.
        public void Motion(V3 position, V3 velocity, bool alive, bool countdownOver)
        {
            if (!Active || !alive || !countdownOver) return;
            if (Step == 0 && (position - Marker).Length < 35) Step = 1;
            else if (Step == 1 && brakeHeld && velocity.Length < 2) Step = 2;
        }
        public void Kill(bool ownKiller, bool droneVictim)
        {
            if (Active && Step == 2 && ownKiller && droneVictim) Step = 3;
        }
        public void Cooldown(double? accepted)
        {
            if (Step != 3 || !accepted.HasValue) return;
            if (accepted.Value > cooldownFloor + .5) Step = 4;
            else cooldownFloor = Math.Min(cooldownFloor, accepted.Value);
        }
        public bool RequestFinish()
        {
            if (!Complete || Finishing) return false;
            Finishing = true;
            return true;
        }
        public void Response(bool ok)
        {
            if (!Finishing) return;
            if (ok) AcceptedDone = true;
            else Finishing = false;
        }
    }
}
