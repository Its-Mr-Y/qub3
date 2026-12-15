using System;
using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Optional read-only local audio. NO subscriptions to unvalidated wire events:
    // the owner supplies an admitted typed cue and its current game-life witness.
    public sealed class NativeNoticeAudio : MonoBehaviour
    {
        const int Pool = 8;
        const string Pref = "qub3.native.soundtrack.";
        readonly SourceNoticeAudioGate gate = new SourceNoticeAudioGate();
        readonly AudioSource[] voices = new AudioSource[Pool];
        readonly AudioClip[] clips = new AudioClip[SourceNoticeAudioCatalog.Parts.Length];
        readonly float[] proximity = new float[Pool];
        int cursor;
        bool ready, muted, hasScope;
        NoticeScope current;
        volatile bool rebuildPending;
        float master = .8f, effects = 1;

        void Awake()
        {
            for (int i = 0; i < voices.Length; i++)
            {
                var child = new GameObject("QUB3 notice voice");
                child.transform.SetParent(transform, false);
                var voice = child.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                NativeAudioReverb.Add(child);
                voice.spatialBlend = 0; // source uses camera-distance amplitude, no panning.
                voices[i] = voice;
            }
            SafeRebuild();
            AudioSettings.OnAudioConfigurationChanged += Changed;
        }

        void Changed(bool deviceChanged) { ready = false; rebuildPending = true; }
        void Update() { if (rebuildPending) { rebuildPending = false; SafeRebuild(); } }

        void SafeRebuild()
        {
            try { Rebuild(); }
            catch (Exception e) when (!(e is OutOfMemoryException))
            { ready = false; Retire(); } // optional clip failure cannot block match/world
        }

        void Rebuild()
        {
            ready = false;
            Retire();
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000 || rate > 384000) rate = 48000;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) Destroy(clips[i]);
                var pcm = CombatSfxDsp.RenderParts(SourceNoticeAudioCatalog.Parts[i], rate);
                var clip = AudioClip.Create("QUB3 notice " + (NoticeSound)i, pcm.Length, 1, rate, false);
                clip.SetData(pcm, 0);
                clips[i] = clip;
            }
            ready = true;
        }

        public void Retire()
        {
            gate.Retire();
            hasScope = false;
            foreach (var voice in voices)
                if (voice != null) { voice.Stop(); voice.clip = null; }
            cursor = 0;
        }

        // Call on every accepted generation/world/match/spawn transition and on
        // teardown. A mismatching queued/delayed cue is refused, never replayed.
        public void SetCurrent(NoticeScope scope)
        {
            if (!scope.Valid) { if (hasScope) Retire(); return; }
            if (hasScope && current.Equals(scope)) return;
            Retire();
            current = scope; hasScope = true; gate.SetCurrent(scope);
        }

        public void SetBus(bool busMuted)
        {
            float m = PlayerPrefs.GetFloat(Pref + "master", .8f);
            float fx = PlayerPrefs.GetFloat(Pref + "sfx", 1f);
            m = float.IsNaN(m) || float.IsInfinity(m) ? .8f : Mathf.Clamp01(m);
            fx = float.IsNaN(fx) || float.IsInfinity(fx) ? 1 : Mathf.Clamp01(fx);
            if (master == m && effects == fx && muted == busMuted) return;
            master = m; effects = fx; muted = busMuted;
            for (int i = 0; i < voices.Length; i++)
                if (voices[i] != null) voices[i].volume = muted ? 0 : master * effects * proximity[i];
        }

        public bool Play(NoticeCue cue, NoticeScope issued, NoticeScope currentScope,
            Vector3? position, Vector3 camera, double seconds, bool busMuted, float range = 700)
        {
            busMuted |= NativeAudioBus.BackgroundMuted;
            SetCurrent(currentScope);
            if (!ready || busMuted || !hasScope || !current.Equals(issued)
                || float.IsNaN(range) || float.IsInfinity(range) || range <= 0) return false;
            float near = position.HasValue ? Mathf.Clamp01(1 - Vector3.Distance(position.Value, camera) / range) : 1;
            if (float.IsNaN(near) || float.IsInfinity(near) || near <= .02f) return false;
            if (!gate.TryPlay(cue, issued, seconds, out var sound)) return false;
            int idx = (int)sound;
            var voice = voices[cursor];
            if (voice == null || idx < 0 || idx >= clips.Length || clips[idx] == null) return false;
            SetBus(busMuted);
            int i = cursor;
            cursor = (cursor + 1) % voices.Length;
            voice.Stop(); // oldest bounded voice; source WebAudio graph is unbounded.
            ApplyReverb(voice, idx);
            voice.clip = clips[idx];
            proximity[i] = near;
            voice.volume = master * effects * near;
            voice.Play();
            return true; // starts a source, not proof of audibility on physical speakers.
        }

        // Only an admitted fishing callback may supply this direct typed sound;
        // ordinary NoticeCue routes and their scope/volume/debounce remain unchanged.
        public bool PlaySound(NoticeSound sound, NoticeScope issued, NoticeScope currentScope,
            double receiveSeconds, bool busMuted)
        {
            busMuted |= NativeAudioBus.BackgroundMuted;
            SetCurrent(currentScope);
            if (!ready || busMuted || !hasScope || !current.Equals(issued)
                || !gate.TryPlaySound(sound, issued, receiveSeconds)) return false;
            int idx = (int)sound;
            var voice = voices[cursor];
            if (voice == null || idx < 0 || idx >= clips.Length || clips[idx] == null) return false;
            SetBus(busMuted);
            int i = cursor;
            cursor = (cursor + 1) % voices.Length;
            voice.Stop();
            ApplyReverb(voice, idx);
            voice.clip = clips[idx];
            proximity[i] = 1;
            voice.volume = master * effects;
            voice.Play();
            return true;
        }

        // One-line hook for fishing splash (public fact): own splash is unattenuated
        // (position null), remote splash uses camera distance like source sfx('splash', b).
        public bool PlaySplash(NoticeScope issued, NoticeScope currentScope, Vector3? position,
            Vector3 camera, double seconds, bool busMuted)
            => Play(NoticeCue.FishingSplash, issued, currentScope, position, camera, seconds, busMuted);

        // Source sfx(G.missile ? 'missile' : 'lockw') for an admitted incoming lock.
        public bool PlayIncomingWarning(bool missile, NoticeScope issued, NoticeScope currentScope,
            double seconds, bool busMuted)
            => Play(missile ? NoticeCue.IncomingMissileWarning : NoticeCue.IncomingLockWarning,
                issued, currentScope, null, Vector3.zero, seconds, busMuted);

        static void ApplyReverb(AudioSource voice, int soundIndex)
        {
            var reverb = voice.GetComponent<AudioReverbFilter>();
            if (reverb == null) return;
            bool wet = false;
            foreach (var part in SourceNoticeAudioCatalog.Parts[soundIndex])
                if (part.Send > 0) { wet = true; break; }
            reverb.enabled = wet;
        }

        void OnDisable() => Retire();
        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged -= Changed;
            Retire();
            foreach (var clip in clips) if (clip != null) Destroy(clip);
        }
    }
}
