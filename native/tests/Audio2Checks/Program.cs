using System;
using System.IO;
// Source-wiring check (Unity types are not available to a console project): reverb, bg-mute OR and held-fire 'oh'.
class Audio2Checks
{
    static void Ok(bool b, string n) { if (!b) throw new Exception(n); Console.WriteLine("ok " + n); }
    static string R(string f) => File.ReadAllText(Path.Combine("../../Unity/Assets/QUB3/Runtime", f));
    static void Main()
    {
        foreach (var f in new[] { "CombatSfxVoice.cs", "NativeNoticeAudio.cs", "NativeSkillAudio.cs" })
        {
            var s = R(f);
            Ok(s.Contains("NativeAudioReverb.Add(child)"), f + " reverb");
            Ok(s.Contains("NativeAudioBus.BackgroundMuted"), f + " bg mute");
        }
        Ok(R("NativeAudioReverb.cs").Contains("AudioReverbFilter"), "reverb filter");
        var h = R("NativeWeaponHeatHud.cs");
        Ok(h.Contains("NativeAudioReverb.Add") && h.Contains("EngineBusMuted") && h.Contains("!hot1") && !h.Contains("nextOh"), "oh rising edge + reverb");
    }
}
