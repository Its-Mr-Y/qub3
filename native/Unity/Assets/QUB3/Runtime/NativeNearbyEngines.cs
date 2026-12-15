using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Host must explicitly call Sync after current Game.Pump and before/at its frame draw.
    // No network, authority, camera or local EngineAudio ownership lives here.
    public sealed class NativeNearbyEngines : MonoBehaviour
    {
        const string Pref = "qub3.native.soundtrack.";
        readonly AudioSource[] sources = new AudioSource[NearbyEngineAudioPolicy.VoiceLimit];
        readonly NativeNearbyEngineVoice[] voices = new NativeNearbyEngineVoice[NearbyEngineAudioPolicy.VoiceLimit];
        readonly AudioClip[] clips = new AudioClip[NearbyEngineAudioPolicy.VoiceLimit];
        readonly int[] ids = new int[NearbyEngineAudioPolicy.VoiceLimit];
        readonly int[] generations = new int[NearbyEngineAudioPolicy.VoiceLimit];
        readonly double[] retiredAt = new double[NearbyEngineAudioPolicy.VoiceLimit];
        readonly NearbyEngineTarget[] targets = new NearbyEngineTarget[NearbyEngineAudioPolicy.VoiceLimit];
        readonly bool[] used = new bool[NearbyEngineAudioPolicy.VoiceLimit];
        readonly List<NearbyEngineCandidate> candidates = new List<NearbyEngineCandidate>(32);
        Game scope;
        int scopeGeneration, scopeMid, scopeSpawn;
        long scopeEpoch;
        volatile bool rebuildPending;
        bool ready;
        double busGain = double.NaN;

        void Awake()
        {
            for (int i = 0; i < sources.Length; i++)
            {
                ids[i] = -1;
                var child = new GameObject("QUB3 nearby engine " + i);
                child.transform.SetParent(transform, false);
                voices[i] = child.AddComponent<NativeNearbyEngineVoice>();
                sources[i] = child.AddComponent<AudioSource>();
                sources[i].playOnAwake = false;
                sources[i].spatialBlend = 0;
                sources[i].volume = 1;
                sources[i].loop = true;
            }
            Rebuild();
            AudioSettings.OnAudioConfigurationChanged += Changed;
        }

        void Changed(bool deviceChanged)
        {
            // The callback can arrive off the main thread; Unity clips rebuild in Update.
            rebuildPending = true;
        }

        void Update()
        {
            if (!rebuildPending) return;
            rebuildPending = false;
            Rebuild();
        }

        void Rebuild()
        {
            ready = false;
            StopAll();
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000 || rate > 384000) rate = 48000;
            for (int i = 0; i < sources.Length; i++)
            {
                var old = clips[i];
                clips[i] = AudioClip.Create("QUB3 nearby carrier " + i, rate, 1, rate, false);
                voices[i].SetSampleRate(rate);
                sources[i].clip = clips[i];
                if (old != null) Destroy(old);
            }
            ready = true;
        }

        static double Volume(string key, float fallback)
        {
            float value = PlayerPrefs.GetFloat(Pref + key, fallback);
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp01(value);
        }

        // Safe to invoke during settings/focus/pause even before a game is ready.
        public void ApplyMix(bool busMuted)
        {
            double next = busMuted ? 0 : Volume("master", .8f) * Volume("eng", 1);
            if (next == busGain) return;
            busGain = next;
            PublishStates();
        }

        void PublishStates()
        {
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] >= 0)
                    voices[i].Publish(new NearbyEngineVoiceState(
                        targetsForSlot[i].FrequencyHz, targetsForSlot[i].FilterHz,
                        retiredAt[i] >= 0 ? 0 : targetsForSlot[i].Gain,
                        targetsForSlot[i].Pan, busGain, generations[i], retiredAt[i] >= 0));
        }

        readonly NearbyEngineTarget[] targetsForSlot = new NearbyEngineTarget[NearbyEngineAudioPolicy.VoiceLimit];

        // Game.TryRemotePose gates session/generation/world/MID/spawn and known velocity;
        // latest snapshot flags are checked independently, not guessed from a stale pose.
        public void Sync(Game game, double localSeconds, V3 localPosition, Q4 localRotation, bool busMuted)
        {
            if (!ready || rebuildPending || game == null || !game.Playing || !game.Session.Connected
                || !game.World.Ready || game.Generation != game.Session.Generation
                || game.Fatal || game.MatchMid < 0)
            {
                RetireAll();
                return;
            }
            if (!ReferenceEquals(scope, game) || scopeGeneration != game.Generation
                || scopeEpoch != game.WorldEpoch || scopeMid != game.MatchMid
                || scopeSpawn != game.Predictor.Spawn)
            {
                RetireAll();
                scope = game;
                scopeGeneration = game.Generation;
                scopeEpoch = game.WorldEpoch;
                scopeMid = game.MatchMid;
                scopeSpawn = game.Predictor.Spawn;
            }
            candidates.Clear();
            foreach (var pair in game.Ships)
            {
                var ship = pair.Value;
                if (ship == null || pair.Key == game.You || ship.Hidden || !ship.SnapshotFlags.HasValue)
                    continue;
                if (!game.TryRemotePose(pair.Key, localSeconds, out RemoteSample pose)
                    || pose == null || !pose.Velocity.HasValue) continue;
                candidates.Add(new NearbyEngineCandidate(pair.Key, pose.P, pose.Velocity.Value,
                    ship.SnapshotFlags, true));
            }
            int count = NearbyEngineAudioPolicy.Select(candidates, game.You,
                localPosition, localRotation, targets);
            // Slot assignment retains existing id/oscillator phase across frames, rather than
            // relying on sorting order; evictions use the eight-voice bound (no hidden ninth).
            Array.Clear(used, 0, used.Length);
            for (int i = 0; i < count; i++)
            {
                var target = targets[i];
                int slot = -1;
                for (int j = 0; j < ids.Length; j++)
                    if (ids[j] == target.Id) { slot = j; break; }
                if (slot < 0)
                {
                    for (int j = 0; j < ids.Length; j++)
                        if (!used[j] && ids[j] < 0) { slot = j; break; }
                    if (slot < 0)
                        for (int j = 0; j < ids.Length; j++)
                            if (!used[j]) { slot = j; break; }
                    if (slot < 0) throw new InvalidOperationException("Eight target slots overflowed");
                    Release(slot);
                    ids[slot] = target.Id;
                    generations[slot]++;
                    sources[slot].Play();
                }
                used[slot] = true;
                retiredAt[slot] = -1;
                targetsForSlot[slot] = target;
            }
            for (int j = 0; j < ids.Length; j++)
            {
                if (ids[j] < 0 || used[j]) continue;
                if (retiredAt[j] < 0) retiredAt[j] = localSeconds;
                if (localSeconds - retiredAt[j] >= .12) Release(j);
            }
            ApplyMix(busMuted);
            PublishStates(); // target movement changes even when master/engine mix does not.
        }

        void Release(int slot)
        {
            voices[slot]?.Silence();
            sources[slot]?.Stop();
            ids[slot] = -1;
            retiredAt[slot] = -1;
            targetsForSlot[slot] = default(NearbyEngineTarget);
        }

        // Call on old-session/sector/logout/scene teardown, not merely when next frame arrives.
        public void RetireAll()
        {
            for (int i = 0; i < ids.Length; i++) Release(i);
            candidates.Clear();
            scope = null;
        }

        void StopAll()
        {
            for (int i = 0; i < ids.Length; i++) Release(i);
            scope = null;
        }

        void OnDisable() => StopAll();

        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged -= Changed;
            StopAll();
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) Destroy(clips[i]);
        }
    }
}
