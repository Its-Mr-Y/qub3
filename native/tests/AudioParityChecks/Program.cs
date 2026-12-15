using System;
using System.Linq;
using Qub3.Native;
using Qub3.Native.AudioPreview;
class AudioParityChecks
{
    static void Ok(bool b, string n) { if (!b) throw new Exception(n); }
    static void Main()
    {
        Ok(SourceNoticeAudioCatalog.Parts.Length == Enum.GetValues(typeof(NoticeSound)).Length, "parts match enum");
        var splash = SourceNoticeAudioCatalog.Parts[(int)NoticeSound.Splash];
        Ok(splash.Length == 1 && splash[0].Wave == SoundWave.Noise && splash[0].Filter == SoundFilter.Bandpass
            && splash[0].From == 700 && splash[0].To == 250 && splash[0].Seconds == .35 && splash[0].Volume == .2 && splash[0].Q == 1.2, "splash params");
        var miss = SourceNoticeAudioCatalog.Parts[(int)NoticeSound.Missile][0];
        Ok(miss.Wave == SoundWave.Square && miss.From == 1700 && miss.Cutoff == 5000 && miss.Volume == .055, "missile params");
        foreach (NoticeSound s in Enum.GetValues(typeof(NoticeSound)))
        {
            var pcm = CombatSfxDsp.RenderParts(SourceNoticeAudioCatalog.Parts[(int)s], 8000);
            Ok(pcm.Length > 0 && pcm.All(x => !float.IsNaN(x) && !float.IsInfinity(x)), "pcm " + s);
        }
        Ok(SourceNoticeAudioCatalog.TrySound(NoticeCue.FishingSplash, out var a) && a == NoticeSound.Splash, "splash cue");
        Ok(SourceNoticeAudioCatalog.TrySound(NoticeCue.IncomingMissileWarning, out var b) && b == NoticeSound.Missile, "missile cue");
        var g = new SourceNoticeAudioGate(); var sc = new NoticeScope(1, 1, 1, 1); g.SetCurrent(sc);
        Ok(g.TryPlay(NoticeCue.IncomingMissileWarning, sc, 0, out _) && !g.TryPlay(NoticeCue.IncomingMissileWarning, sc, .15, out _)
            && g.TryPlay(NoticeCue.IncomingMissileWarning, sc, .17, out _), "missile cadence");
        Ok(g.TryPlay(NoticeCue.IncomingLockWarning, sc, 1, out _) && !g.TryPlay(NoticeCue.IncomingLockWarning, sc, 1.5, out _)
            && g.TryPlay(NoticeCue.IncomingLockWarning, sc, 1.56, out _), "lock warning cadence");
        Console.WriteLine("AudioParityChecks OK");
    }
}
