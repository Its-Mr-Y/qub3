using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Presentation-only threat state ported from browser hudDOM/G.lockedBy/G.missile/G.hitT.
    // Inputs are the accepted own 'm' fields lk (ids that have you locked) and my (own lock),
    // homing rockets already admitted by CombatPresentation, and accepted own 'dm' hits.
    public sealed class ThreatHud
    {
        public const double MissileRange = 450, HitSeconds = .15, FishingBiteShake = .15;
        readonly List<int> lockedBy = new List<int>();
        public IReadOnlyList<int> LockedBy => lockedBy;
        public int OwnLock { get; private set; }
        public bool Missile { get; private set; }
        public double HitUntil { get; private set; }
        public bool HitWeak { get; private set; }
        public long HitSerial { get; private set; }
        double pendingShake;

        public void Reset()
        {
            lockedBy.Clear(); OwnLock = 0; Missile = false; HitUntil = 0; HitWeak = false;
            pendingShake = 0;
        }

        // Optional wire fields: absent/malformed leaves the previous accepted fact unchanged,
        // exactly like G.lockedBy = m.lk || [] only replacing on a present array.
        public void AcceptSelf(JToken lk, JToken my)
        {
            if (lk is JArray arr)
            {
                lockedBy.Clear();
                foreach (var t in arr)
                    if (t.Type == JTokenType.Integer && (long)t > 0 && (long)t < int.MaxValue
                        && lockedBy.Count < 32) lockedBy.Add((int)(long)t);
            }
            if (my != null && my.Type == JTokenType.Integer && (long)my >= 0 && (long)my < int.MaxValue)
                OwnLock = (int)(long)my;
        }

        // G.missile: any rocket homing on you within 450 m, unless your flare is burning.
        public void Frame(CombatPresentation combat, V3 ownPosition, bool ownAlive, bool flareActive, int you)
        {
            Missile = false;
            if (!ownAlive || flareActive || combat == null) return;
            for (int i = 0; i < combat.BoltCount; i++)
            {
                var b = combat.GetBolt(i);
                if (b.Weapon == CombatWeapon.Rocket && b.Target == you && you > 0
                    && (b.Position - ownPosition).Length < MissileRange) { Missile = true; return; }
            }
        }

        public void OwnHit(bool weak, double now)
        {
            HitUntil = now + HitSeconds; HitWeak = weak; HitSerial++;
        }

        // After DamageNumbers.Accept: a new/updated own number means a credited own hit.
        public void AcceptDamageEvent(JArray e, DamageNumberPresentation numbers, int you, double now)
        {
            if (e == null || e.Count != 5 || e[0]?.Type != JTokenType.String || (string)e[0] != "dm"
                || e[1]?.Type != JTokenType.Integer || (long)e[1] != you || numbers == null || numbers.Count == 0) return;
            if (e[2]?.Type != JTokenType.Integer || e[4]?.Type != JTokenType.Integer) return;
            long targetId = (long)e[2], slot = (long)e[4];
            for (int i = numbers.Count - 1; i >= 0; i--)
            {
                var n = numbers.Get(i);
                if (n.TargetId != targetId || n.Slot != slot || Math.Abs(n.Born - now) > 1e-9) continue;
                OwnHit(n.Color == DamageNumberPresentation.WeakColor, now);
                return;
            }
        }

        public void RequestShake(double minimum)
        {
            if (!double.IsNaN(minimum) && minimum > pendingShake) pendingShake = Math.Min(1, minimum);
        }
        public double TakeShake() { double s = pendingShake; pendingShake = 0; return s; }

        public int LockCount => lockedBy.Count;
        // "" when quiet. missile wins over locks; tutorial suppresses everything.
        public string Warning(bool alive, bool tutorial) =>
            !alive || tutorial ? "" : Missile ? "MISSILE INCOMING"
            : lockedBy.Count > 1 ? "LOCKED ON ×" + lockedBy.Count
            : lockedBy.Count == 1 ? "LOCKED ON" : "";
        public bool ShowFrame(bool alive, bool tutorial) => alive && !tutorial && Missile;
        // Seconds between warning beeps (browser G.lwT).
        public double BeepInterval => Missile ? .16 : .55;
    }
}
