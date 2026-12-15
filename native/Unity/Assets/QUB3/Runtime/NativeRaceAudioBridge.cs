using System;
using Qub3.Native;
using Qub3.Native.NoticeAssist;
using UnityEngine;

namespace Qub3.UnityClient
{
    // One optional owned component per accepted race life. Reuse the reviewed
    // notice voice/catalog/debounce; never introduce another oscillator/DSP bus.
    public sealed class NativeRaceAudioBridge : MonoBehaviour
    {
        NativeNoticeAudio voice;
        bool focused, paused;
        bool BusMuted => PlayerPrefs.GetInt("qub3.native.soundtrack.bgMute", 1) != 0
            && (!focused || paused || !Application.isFocused);
        public bool Muted => BusMuted;

        void Awake()
        {
            focused = Application.isFocused;
            voice = gameObject.AddComponent<NativeNoticeAudio>();
            voice.SetBus(BusMuted);
        }
        void Update() { if (voice != null) voice.SetBus(BusMuted); }
        void OnApplicationFocus(bool focus)
        {
            focused = focus;
            if (voice != null) voice.SetBus(BusMuted);
        }
        void OnApplicationPause(bool pause)
        {
            paused = pause;
            if (voice != null) voice.SetBus(BusMuted);
        }

        public bool Play(Game.AcceptedRaceCue fact, NoticeScope scope)
        {
            if (!isActiveAndEnabled || voice == null || fact == null || !scope.Valid || BusMuted) return false;
            NoticeCue cue;
            switch (fact.Transition.Kind)
            {
                case SourceRace.AcceptedKind.Go: cue = NoticeCue.RaceGo; break;
                case SourceRace.AcceptedKind.Gate: cue = NoticeCue.RaceGate; break;
                case SourceRace.AcceptedKind.End: cue = NoticeCue.RaceEnd; break;
                case SourceRace.AcceptedKind.Off: cue = NoticeCue.RaceOff; break;
                default: return false;
            }
            // Source race sfx has no world position; native camera is immaterial.
            // Play only returns voice-start acceptance, never physical speaker proof.
            return voice.Play(cue, scope, scope, null, Vector3.zero,
                AudioSettings.dspTime, BusMuted);
        }

        public void Retire() { if (voice != null) voice.Retire(); }
        void OnDisable() => Retire();
        void OnDestroy() => Retire(); // bridge owner destroys this *entire* child
    }
}
