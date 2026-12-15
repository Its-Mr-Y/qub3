using System;
using Qub3.Native.AudioPreview;

namespace Qub3.Native
{
    // _partB.js SFX entries (source voice/noise and sfx). SoundPart is the same dry
    // WebAudio approximation as CombatSfxDsp; this catalog owns NO game outcomes.
    public enum NoticeSound { Hit, Weak, Hurt, Ui, Step, Cap, Lost, Ready, Locked, LockWarning, Missile, Splash }
    public enum NoticeCue {
        OwnProjectileHit, OwnProjectileWeak, AcceptedOwnHurt,
        RaceGo, RaceGate, RaceEnd, RaceOff, BeaconCaptured, BeaconLost,
        AcceptedLevel, TargetLockAcquired, IncomingLockWarning, CooldownBecameReady,
        LocalViewChanged, LocalToolModeChanged, TutorialAdvanced, HackOpened,
        IncomingMissileWarning, FishingSplash
    }
    public readonly struct NoticeScope : IEquatable<NoticeScope>
    {
        public readonly int Generation, MatchMid, Spawn;
        public readonly long WorldEpoch;
        public NoticeScope(int generation, long worldEpoch, int matchMid, int spawn)
        { Generation = generation; WorldEpoch = worldEpoch; MatchMid = matchMid; Spawn = spawn; }
        public bool Valid => Generation > 0 && WorldEpoch >= 0 && MatchMid >= 0 && Spawn >= 0;
        public bool Equals(NoticeScope other) => Generation == other.Generation && WorldEpoch == other.WorldEpoch
            && MatchMid == other.MatchMid && Spawn == other.Spawn;
        public override bool Equals(object obj) => obj is NoticeScope s && Equals(s);
        public override int GetHashCode() => (Generation * 397) ^ WorldEpoch.GetHashCode() ^ (MatchMid * 31) ^ Spawn;
    }

    public static class SourceNoticeAudioCatalog
    {
        public static readonly SoundPart[][] Parts = {
            new[] { new SoundPart(SoundWave.Triangle, SoundFilter.None, 1500, 1900, .05, .05, send: 0) },
            new[] { new SoundPart(SoundWave.Triangle, SoundFilter.None, 600, 480, .06, .04, send: 0) },
            new[] { new SoundPart(SoundWave.Noise, SoundFilter.Lowpass, 800, 200, .15, .2, send: 0) },
            new[] { new SoundPart(SoundWave.Sine, SoundFilter.None, 900, 900, .03, .03, send: 0) },
            new[] { new SoundPart(SoundWave.Sine, SoundFilter.None, 700, 700, .08, .06),
                    new SoundPart(SoundWave.Sine, SoundFilter.None, 1050, 1050, .12, .06, delay: .07) },
            new[] { new SoundPart(SoundWave.Sine, SoundFilter.None, 523, 523, .6, .07, send: .5),
                    new SoundPart(SoundWave.Sine, SoundFilter.None, 659, 659, .6, .07, delay: .07, send: .5),
                    new SoundPart(SoundWave.Sine, SoundFilter.None, 784, 784, .6, .07, delay: .14, send: .5) },
            new[] { new SoundPart(SoundWave.Sine, SoundFilter.None, 392, 392, .5, .06, send: .5),
                    new SoundPart(SoundWave.Sine, SoundFilter.None, 330, 330, .5, .06, delay: .08, send: .5),
                    new SoundPart(SoundWave.Sine, SoundFilter.None, 262, 262, .5, .06, delay: .16, send: .5) },
            new[] { new SoundPart(SoundWave.Sine, SoundFilter.None, 880, 1320, .08, .025) },
            new[] { new SoundPart(SoundWave.Sine, SoundFilter.None, 1400, 1400, .09, .045),
                    new SoundPart(SoundWave.Sine, SoundFilter.None, 1870, 1870, .09, .04, delay: .09) },
            new[] { new SoundPart(SoundWave.Square, SoundFilter.Lowpass, 1150, 1150, .07, .04, cutoff: 4000) },
            // _partB.js missile warning (square 1700 Hz, ff 5000) and splash (bandpass noise 700->250, q 1.2).
            new[] { new SoundPart(SoundWave.Square, SoundFilter.Lowpass, 1700, 1700, .05, .055, cutoff: 5000) },
            new[] { new SoundPart(SoundWave.Noise, SoundFilter.Bandpass, 700, 250, .35, .2, q: 1.2) }
        };
        // Fixed callsite mapping. Never synthesize an accepted event from a guessed
        // cooldown, raw packet, projected damage number or untrusted target label.
        public static bool TrySound(NoticeCue cue, out NoticeSound sound)
        {
            switch (cue) {
                case NoticeCue.OwnProjectileHit: sound = NoticeSound.Hit; return true;
                case NoticeCue.OwnProjectileWeak: sound = NoticeSound.Weak; return true;
                case NoticeCue.AcceptedOwnHurt: sound = NoticeSound.Hurt; return true;
                case NoticeCue.RaceGo: case NoticeCue.LocalViewChanged:
                case NoticeCue.LocalToolModeChanged: case NoticeCue.TutorialAdvanced:
                case NoticeCue.HackOpened: sound = NoticeSound.Step; return true;
                case NoticeCue.RaceGate: sound = NoticeSound.Ui; return true;
                case NoticeCue.RaceEnd: case NoticeCue.BeaconCaptured: sound = NoticeSound.Cap; return true;
                case NoticeCue.RaceOff: case NoticeCue.BeaconLost: sound = NoticeSound.Lost; return true;
                case NoticeCue.CooldownBecameReady: sound = NoticeSound.Ready; return true;
                case NoticeCue.AcceptedLevel: case NoticeCue.TargetLockAcquired:
                    sound = NoticeSound.Locked; return true;
                case NoticeCue.IncomingLockWarning: sound = NoticeSound.LockWarning; return true;
                case NoticeCue.IncomingMissileWarning: sound = NoticeSound.Missile; return true;
                case NoticeCue.FishingSplash: sound = NoticeSound.Splash; return true;
                default: sound = default; return false;
            }
        }
    }

    // A *current*, typed, already-admitted callsite may play once; a stale or
    // unknown scope cannot enqueue sound to run after a reconnect or respawn.
    public sealed class SourceNoticeAudioGate
    {
        readonly double[] last = new double[SourceNoticeAudioCatalog.Parts.Length];
        NoticeScope active;
        bool hasScope;
        public void Retire()
        {
            hasScope = false;
            for (int i = 0; i < last.Length; i++) last[i] = double.NegativeInfinity;
        }
        public void SetCurrent(NoticeScope scope)
        {
            if (!scope.Valid) { if (hasScope) Retire(); return; }
            if (hasScope && active.Equals(scope)) return;
            Retire(); active = scope; hasScope = true;
        }
        // Direct admitted sound for accepted fishing callbacks. No pretend race gate,
        // level or target-lock semantics. Shares the same per-sound debounce array.
        public bool TryPlaySound(NoticeSound sound, NoticeScope issued, double seconds)
        {
            if (!hasScope || !active.Equals(issued) || !issued.Valid
                || (uint)sound >= (uint)last.Length || double.IsNaN(seconds)
                || double.IsInfinity(seconds) || seconds < 0) return false;
            int i = (int)sound;
            if (seconds - last[i] < .035) return false;
            last[i] = seconds;
            return true;
        }
        public bool TryPlay(NoticeCue cue, NoticeScope issued, double seconds, out NoticeSound sound)
        {
            sound = default;
            if (!hasScope || !active.Equals(issued) || !issued.Valid
                || double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0
                || !SourceNoticeAudioCatalog.TrySound(cue, out sound)) return false;
            int i = (int)sound;
            double spacing = cue == NoticeCue.IncomingLockWarning ? .55
                : cue == NoticeCue.IncomingMissileWarning ? .16 : .035;
            if (seconds - last[i] < spacing) return false;
            last[i] = seconds;
            return true;
        }
    }
}
