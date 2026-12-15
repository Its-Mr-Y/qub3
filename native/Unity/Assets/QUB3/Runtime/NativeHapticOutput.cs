using System;
using Qub3.Native;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Only a local InputSystem motor adapter. No browser actuator, speaker or
    // device fidelity is inferred from a C# source check.
    public sealed class NativeHapticOutput : IDisposable
    {
        Gamepad active;
        double until;
        bool motorOn;
        int motorSpawn;

        public NativeHapticOutput() => InputSystem.onDeviceChange += DeviceChanged;

        void DeviceChanged(InputDevice device, InputDeviceChange change)
        {
            if (ReferenceEquals(active, device)
                && (change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected
                    || change == InputDeviceChange.Disabled))
                Stop();
        }

        public void Stop()
        {
            if (active != null)
            {
                try { active.ResetHaptics(); }
                catch (Exception) { /* Missing/removed motor cannot affect gameplay. */ }
            }
            motorOn = false;
            active = null;
            until = 0;
        }

        public void Frame(Game game, bool enabled, double now)
        {
            if (!enabled || game == null || game.Fatal || !game.Playing
                || !game.Session.Connected || game.Generation != game.Session.Generation)
            {
                Stop();
                game?.Haptics.DropPending();
                return;
            }
            var pad = Gamepad.current;
            if (pad == null || !pad.added)
            {
                Stop();
                game.Haptics.DropPending();
                return;
            }
            if (!ReferenceEquals(active, pad) || motorOn && motorSpawn != game.Haptics.OwnSpawn)
                Stop(); // Never leave a former controller or former ship spawn running.
            bool hasPulse = false;
            HapticPulse pulse = default;
            while (game.Haptics.TryTake(game.Generation, game.WorldEpoch, game.MatchMid, game.You,
                out HapticPulse next))
            {
                pulse = next;
                hasPulse = true;
            }
            if (!hasPulse)
            {
                if (motorOn && now >= until) Stop();
                return;
            }
            // Supersede any active pulse immediately with the newest accepted rumble, matching browser dual-rumble.
            try
            {
                pad.SetMotorSpeeds(pulse.Strong, pulse.Weak);
                active = pad;
                motorSpawn = game.Haptics.OwnSpawn;
                motorOn = true;
                until = now + pulse.DurationMs / 1000.0;
            }
            catch (Exception)
            {
                Stop();
                game.Haptics.DropPending();
            }
        }

        public void Dispose()
        {
            InputSystem.onDeviceChange -= DeviceChanged;
            Stop();
        }
    }
}
