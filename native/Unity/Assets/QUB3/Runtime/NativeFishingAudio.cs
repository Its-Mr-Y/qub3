using System;
using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Optional, presentation-only audio. Receives typed facts only AFTER the host's
    // existing Core Game.Pump/NativeFishingState admission; never reads raw packets.
    public sealed class NativeFishingAudio : MonoBehaviour
    {
        const int Pool = 6;
        const string Pref = "qub3.native.soundtrack.";
        readonly SourceFishingAudioEdges edges = new SourceFishingAudioEdges();
        readonly AudioSource[] voices = new AudioSource[Pool];
        readonly AudioClip[] clips = new AudioClip[SourceFishingAudioCatalog.LocalParts.Length];
        readonly double[] lastPlayed = new double[SourceFishingAudioCatalog.LocalParts.Length];
        FishingAudioScope current;
        bool hasScope, ready, muted;
        volatile bool rebuildPending;
        float master = .8f, effects = 1;
        int cursor;

        // Host/notice owner maps these four typed common sounds to its existing
        // NoticeSound.Locked/Ui/Cap and CombatSound.Kill, with the *same* scope.
        // This component has no fake NoticeCue or dependency on the absent leaf.
        public event Action<FishingSharedSound, FishingAudioScope> SharedSoundRequested;

        void Awake()
        {
            for (int i = 0; i < voices.Length; i++)
            {
                var child = new GameObject("QUB3 fishing voice " + i);
                child.transform.SetParent(transform, false);
                var source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                NativeAudioReverb.Add(child);
                source.spatialBlend = 0; // private self cue, never a guessed remote position
                voices[i] = source;
            }
            SafeRebuild();
            AudioSettings.OnAudioConfigurationChanged += Changed;
        }

        void Changed(bool deviceChanged)
        {
            ready = false;
            rebuildPending = true; // only main Update may create/destroy Unity clips
        }

        void Update()
        {
            if (!rebuildPending) return;
            rebuildPending = false;
            SafeRebuild();
        }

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
                var old = clips[i];
                float[] pcm = CombatSfxDsp.RenderParts(SourceFishingAudioCatalog.LocalParts[i], rate);
                var clip = AudioClip.Create("QUB3 fishing " + (FishingAudioCue)i, pcm.Length, 1, rate, false);
                clip.SetData(pcm, 0);
                clips[i] = clip;
                if (old != null) Destroy(old);
            }
            ready = true;
        }

        public void Retire()
        {
            edges.Retire();
            hasScope = false;
            foreach (var voice in voices)
                if (voice != null) { voice.Stop(); voice.clip = null; }
            for (int i = 0; i < lastPlayed.Length; i++) lastPlayed[i] = double.NegativeInfinity;
            cursor = 0;
        }

        // Required at every accepted session/generation/world/MID/spawn transition.
        public void SetCurrent(FishingAudioScope scope)
        {
            if (!scope.Valid) { if (hasScope) Retire(); return; }
            if (hasScope && current.Equals(scope)) return;
            Retire();
            current = scope;
            hasScope = true;
            edges.SetCurrent(scope);
        }

        public void SetBus(bool busMuted)
        {
            float m = PlayerPrefs.GetFloat(Pref + "master", .8f);
            float fx = PlayerPrefs.GetFloat(Pref + "sfx", 1f);
            m = float.IsNaN(m) || float.IsInfinity(m) ? .8f : Mathf.Clamp01(m);
            fx = float.IsNaN(fx) || float.IsInfinity(fx) ? 1f : Mathf.Clamp01(fx);
            if (master == m && effects == fx && muted == busMuted) return;
            master = m;
            effects = fx;
            muted = busMuted;
            foreach (var voice in voices)
                if (voice != null) voice.volume = muted ? 0 : master * effects;
        }

        public bool AcceptedPhase(FishingAudioStateFact fact, FishingAudioScope currentScope,
            double seconds, bool busMuted)
        {
            SetCurrent(currentScope);
            if (!hasScope || !current.Equals(fact.Issued)
                || !edges.TryPhase(fact, currentScope, out var cue)) return false;
            return Dispatch(cue, fact.Issued, seconds, busMuted);
        }

        public bool AcceptedCatch(FishingAudioCatchFact fact, FishingAudioScope currentScope,
            double seconds, bool busMuted)
        {
            SetCurrent(currentScope);
            if (!hasScope || !current.Equals(fact.Issued)
                || !edges.TryCatch(fact, currentScope, out var cue)) return false;
            return Dispatch(cue, fact.Issued, seconds, busMuted);
        }

        bool Dispatch(FishingAudioCue cue, FishingAudioScope issued, double seconds, bool busMuted)
        {
            busMuted |= NativeAudioBus.BackgroundMuted;
            SetBus(busMuted);
            if (busMuted || !ready || double.IsNaN(seconds) || double.IsInfinity(seconds)
                || seconds < 0 || !hasScope || !current.Equals(issued)) return false;
            if (SourceFishingAudioCatalog.TryShared(cue, out var shared))
            {
                if (SharedSoundRequested == null) return false; // no fake fallback clip
                SharedSoundRequested.Invoke(shared, issued);
                return true; // callback requested, not proof shared bus actually played
            }
            if (!SourceFishingAudioCatalog.TryLocal(cue, out int clip)) return false;
            if (seconds - lastPlayed[clip] < .035) return false; // browser per-key debounce
            if (clip < 0 || clip >= clips.Length || clips[clip] == null) return false;
            var voice = voices[cursor];
            if (voice == null) return false;
            cursor = (cursor + 1) % voices.Length;
            voice.Stop();
            voice.clip = clips[clip];
            voice.volume = master * effects;
            lastPlayed[clip] = seconds;
            voice.Play(); // returns void; not audio callback or physical output proof
            return true;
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
