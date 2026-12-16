using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Remote (and own ring/vent/teleport) skill visuals from accepted 'e' events: browser onEvent sk/emp/sc/vt/tp.
    // Own private NativeSkillBursts instance, independent from WorldView's own-skill renderer.
    public sealed class NativeSkillRemoteEffects : MonoBehaviour
    {
        public Game Game; public NativeApp App; // Game follows App.CurrentGame when App is set
        public WorldView View;
        readonly SkillRemoteEvents adapter = new SkillRemoteEvents();
        readonly System.Random random = new System.Random();
        NativeSkillBursts bursts;
        void Awake() { if (GetComponent<NativeAbilityRemoteStatus>() == null) gameObject.AddComponent<NativeAbilityRemoteStatus>(); }
        public int AcceptedCount { get; private set; }
        public NativeSkillBursts Bursts => bursts;

        // Call for every accepted event row of an "e" message (see report: Game.RemoteEventAccepted).
        public void Offer(JArray e)
        {
            if (App != null) Game = App.CurrentGame;
            if (Game == null || View == null) return;
            try
            {
                if (!adapter.TryBuild(Game, e, Time.realtimeSinceStartupAsDouble, out var ev)) return;
                PlayRemoteSound(ev);
                if (bursts == null) bursts = new NativeSkillBursts(random.NextDouble);
                var q = View.VisualQuality == NativeVisualQuality.Low ? SkillBurstPresentation.Quality.Low
                    : View.VisualQuality == NativeVisualQuality.Medium ? SkillBurstPresentation.Quality.Medium
                    : SkillBurstPresentation.Quality.High;
                bursts.BeginScope(ev.Generation, ev.WorldEpoch, ev.MatchId, ev.OwnSpawn, q);
                if (bursts.Accept(ev)) AcceptedCount++;
            }
            catch (Exception) { bursts?.Dispose(); bursts = null; } // optional visual never vetoes gameplay
        }
        new NativeSkillAudio audio;
        // Browser skillFx sfx(name, at): positional, 1-dist/700 attenuation, cutoff at <=.02 (NativeSkillAudio.Play does the math).
        void PlayRemoteSound(SkillBurstPresentation.AcceptedEvent ev)
        {
            var cam = View.FlightCamera;
            if (cam == null) return;
            bool muted = App != null ? App.EngineBusMuted : NativeAudioBus.BackgroundMuted;
            if (ev.Type == SkillBurstPresentation.Kind.VentPulse)
            {
                var voice = App != null ? App.CombatAudio : null;
                if (voice == null) return;
                try
                {
                    voice.SetBus(muted);
                    voice.Play(CombatSound.Boom,
                        ev.RemoteActor ? View.Relative(ev.Position) : (Vector3?)null,
                        cam.transform.position, AudioSettings.dspTime, muted, false);
                }
                catch (Exception) { }
                return;
            }
            string key = ev.Type == SkillBurstPresentation.Kind.Teleport ? "dash"
                : !ev.RemoteActor ? null
                : ev.Type == SkillBurstPresentation.Kind.Emp ? "emp"
                : ev.Type == SkillBurstPresentation.Kind.Scan ? "scan"
                : ev.Type == SkillBurstPresentation.Kind.Skill ? ev.Skill : null;
            if (key == null || !SourceSkillAudioCatalog.TrySound(key, out _)) return;
            try
            {
                if (audio == null)
                {
                    var go = new GameObject("Remote skill audio");
                    go.transform.SetParent(transform, false);
                    audio = go.AddComponent<NativeSkillAudio>();
                }
                var world = new SkillAudioWorld(Game.Generation, Game.WorldEpoch, Game.MatchMid);
                var actor = new SkillAudioActor(world, ev.ActorId, ev.ActorSpawn);
                Vector3? remotePosition = ev.RemoteActor
                    ? View.Relative(ev.Type == SkillBurstPresentation.Kind.Teleport ? ev.NewPosition : ev.Position)
                    : (Vector3?)null;
                audio.Play(key, actor, actor, world, !ev.RemoteActor, remotePosition,
                    cam.transform.position, Time.realtimeSinceStartupAsDouble, muted);
            }
            catch (Exception) { }
        }
        void LateUpdate()
        {
            if (bursts == null) return;
            try { bursts.Draw(View, Time.unscaledDeltaTime); }
            catch (Exception) { bursts?.Dispose(); bursts = null; }
        }
        public void SetBus(bool busMuted) { if (audio != null) audio.SetBus(busMuted); }
        public void Clear() { bursts?.Clear(); }
        void OnDestroy() { bursts?.Dispose(); bursts = null; }
    }
}
