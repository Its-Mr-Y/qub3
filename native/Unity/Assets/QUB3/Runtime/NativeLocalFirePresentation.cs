using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Subscribes BEFORE Pump/Step. Does not feed Game, commands, collision or wire.
    public sealed class NativeLocalFirePresentation : IDisposable
    {
        struct MediumFlashEntry
        {
            public double Born, Mx, My, Mz;
            public bool Allow;
        }
        readonly LocalFirePresentation shots = new LocalFirePresentation();
        readonly MediumFlashEntry[] mediumFlashes = new MediumFlashEntry[64];
        int mediumFlashNext, mediumFlashCount;
        bool mediumFlashToggle;
        Game subscribed;
        public int BornBolts => shots.BoltCount;
        public int LiveBeams => shots.BeamCount;
        public bool SuppressesReceivedEcho => shots.EchoSuppressionEnabled;
        public void Bind(Game game)
        {
            if (ReferenceEquals(game, subscribed)) return;
            Clear();
            subscribed = game;
            if (game != null) game.OwnGunCommandAccepted += Accepted;
        }
        bool TryGetMediumFlash(LocalFirePresentation.Bolt b, out bool allow)
        {
            for (int i = 0; i < mediumFlashCount; i++)
            {
                var e = mediumFlashes[i];
                if (e.Born == b.Born && e.Mx == b.Muzzle.X && e.My == b.Muzzle.Y && e.Mz == b.Muzzle.Z)
                {
                    allow = e.Allow;
                    return true;
                }
            }
            allow = false;
            return false;
        }
        void Accepted(Game.OwnGunCommandVisual record)
        {
            // A command witness is usable only synchronously, before the next ACK/replay.
            if (record == null || !record.Current(subscribed)) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (shots.Accept(subscribed, record, now) <= 0) return;
            int start = Math.Max(0, shots.BoltCount - 2);
            for (int i = start; i < shots.BoltCount; i++)
            {
                var b = shots.GetBolt(i);
                if (b.Born != now || TryGetMediumFlash(b, out _)) continue;
                mediumFlashToggle = !mediumFlashToggle;
                mediumFlashes[mediumFlashNext] = new MediumFlashEntry
                {
                    Born = b.Born,
                    Mx = b.Muzzle.X,
                    My = b.Muzzle.Y,
                    Mz = b.Muzzle.Z,
                    Allow = mediumFlashToggle,
                };
                mediumFlashNext = (mediumFlashNext + 1) & 63;
                if (mediumFlashCount < 64) mediumFlashCount++;
            }
        }
        public void Sync(Game game, double now) => shots.Sync(game, now);
        public void Draw(Game game, V3 visualPosition, double now, WorldView view,
            CombatView combat, NativeVisualQuality quality)
        {
            if (!ReferenceEquals(game, subscribed)) { shots.Clear(); return; }
            shots.Sync(game, now);
            int team = game.Ships.TryGetValue(game.You, out var mine) ? mine.Team : -1;
            shots.Step(id => game.HomingTargetPose(id, now), now, combat?.Contacts, game.You, team,
                b => combat.OwnImpact(b.Pos, b.Color,
                    b.Weapon == "rocket" ? 10 : 0, b.Weapon == "rocket")); // shared.js WEAPONS.rocket.splash
            if (!game.Playing || !game.LocalAlive || !game.World.Ready || combat == null) return;
            for (int i = 0; i < shots.BoltCount; i++)
            {
                var b = shots.GetBolt(i);
                double age = Math.Max(0, now - b.Born);
                V3 pos = b.Pos; // closed-form ballistic, or stepped when an own rocket homes; no predicted collision.
                if (SourceProjectileVisualPolicy.Finite(pos))
                    combat.DrawOwnBolt(view.Relative(pos), WorldView.Position(b.Integrated ? b.Vel : b.Velocity), b.Weapon);
                // Original shotFx flashes the muzzle for .08s; on Medium allow size >= 4 or alternating 50% of smaller flashes.
                double flashLife = .08;
                double flashSize = b.Size * 5;
                if (age < flashLife && (quality >= NativeVisualQuality.High
                    || (quality == NativeVisualQuality.Low && flashSize >= 4)
                    || (quality == NativeVisualQuality.Medium && (flashSize >= 4
                        || (TryGetMediumFlash(b, out bool allowMedium) && allowMedium)))))
                    combat.DrawOwnFlash(view.Relative(b.Muzzle), b.Weapon,
                        (float)(flashSize * (quality == NativeVisualQuality.Low ? .75 : 1)),
                        (float)(1 - age / flashLife));
            }
            for (int slot = 0; slot < 2; slot++)
            {
                if (shots.BeamCount == 0) break;
                LocalFirePresentation.Beam b;
                try { b = shots.GetBeam(slot); }
                catch (ArgumentOutOfRangeException) { continue; }
                var q = game.Predictor.State.Rotation;
                V3 muzzle = visualPosition + q.Rotate(b.LocalMuzzle);
                V3 direction = q.Rotate(b.LocalAim);
                double remain = b.Deadline - now;
                if (!SourceProjectileVisualPolicy.Finite(muzzle) || !SourceProjectileVisualPolicy.Finite(direction)
                    || remain <= 0 || direction.Length < .9 || direction.Length > 1.1) continue;
                // Only the parser-owned current world may shorten the illustrative
                // local beam. An unknown/incomplete world hides it; no guessed hit,
                // damage, echo correlation, wire or received effect is produced.
                var clip = OwnBeamWorldClip.Evaluate(game.World, muzzle, direction,
                    SourceProjectileVisualPolicy.LaserRange);
                if (!clip.MayDraw) continue;
                double length = combat.Contacts.Beam(muzzle, direction, clip.Length, game.You, team, out bool hit);
                V3 end = muzzle + direction * length;
                if (!SourceProjectileVisualPolicy.Finite(end)) continue;
                if (b.Fresh)
                {
                    shots.ShownBeam(slot);
                    combat.BeamImpact(end, length, hit, b.Color);
                }
                int sides = b.SideOffset > 0 ? 2 : 1;
                for (int side = 0; side < sides; side++)
                {
                    V3 start = muzzle + (sides == 2
                        ? q.Rotate(new V3((side == 0 ? -1 : 1) * b.SideOffset, 0, 0))
                        : new V3());
                    combat.DrawOwnBeam(view.Relative(start), view.Relative(end),
                        (float)Math.Min(1, remain / (SourceProjectileVisualPolicy.BeamTtl * .4)),
                        (float)(.85 + .15 * Math.Sin(now * 55 + game.You * 2 + b.Slot)));
                }
            }
        }
        public void Clear()
        {
            if (subscribed != null) subscribed.OwnGunCommandAccepted -= Accepted;
            subscribed = null;
            shots.Clear();
            mediumFlashNext = 0;
            mediumFlashCount = 0;
            mediumFlashToggle = false;
        }
        public void Dispose() => Clear();
    }
}
