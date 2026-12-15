using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    // One-shot world bursts for accepted 'e' rows (browser onEvent / turRem). Cosmetic only.
    // Owns a private copy of the death particle/flash renderer, so nothing shared is disturbed.
    public sealed class NativeWorldEventBursts : MonoBehaviour
    {
        NativeApp app;
        Game heard;
        NativeDeathParticles effects;
        readonly System.Random random = new System.Random();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null && host.GetComponent<NativeWorldEventBursts>() == null)
                host.gameObject.AddComponent<NativeWorldEventBursts>();
        }

        void Awake() { app = GetComponent<NativeApp>(); }

        void Listen(Game game)
        {
            if (ReferenceEquals(heard, game)) return;
            if (heard != null) { heard.RemoteEventAccepted -= OnEvent; heard.Predictor.HardImpact -= OnHardImpact; }
            heard = game;
            if (heard != null) { heard.RemoteEventAccepted += OnEvent; heard.Predictor.HardImpact += OnHardImpact; }
        }

        // applyCmd's collide callback (live prediction only): shake and six sparks per hard bounce.
        void OnHardImpact(int hits)
        {
            var game = heard;
            if (game == null || app == null || app.View == null || !game.Playing) return;
            game.Threat.RequestShake(.4 * hits); // browser adds to the current shake; this sets a floor
            Bind(game);
            effects.Policy.AddSparks(game.Predictor.State.Position, 6 * hits, 6, 22, .5, .5, .4, .4,
                new[] { 0xffe0a0 }, 1, random.NextDouble);
        }

        bool Bind(Game game)
        {
            if (effects == null) effects = new NativeDeathParticles();
            // Clears live effects on any session, sector or match change.
            effects.Bind(game.Generation, game.WorldEpoch, Math.Max(0, game.MatchMid));
            return true;
        }

        void LateUpdate()
        {
            var game = app != null ? app.CurrentGame : null;
            Listen(game);
            if (effects == null) return;
            try
            {
                if (game == null || !game.Playing || app.View == null) { effects.Clear(); return; }
                Bind(game);
                effects.Draw(app.View, app.View.FlightCamera, Time.unscaledDeltaTime);
            }
            catch (Exception) { effects.Dispose(); effects = null; }
        }

        SourceDeathParticlePolicy.Quality Quality =>
            app == null || app.View == null ? SourceDeathParticlePolicy.Quality.High
            : app.View.VisualQuality == NativeVisualQuality.Low ? SourceDeathParticlePolicy.Quality.Low
            : app.View.VisualQuality == NativeVisualQuality.Medium ? SourceDeathParticlePolicy.Quality.Medium
            : SourceDeathParticlePolicy.Quality.High;

        void Flash(V3 at, double size, int color, double life) =>
            effects.Policy.AddFlash(at, size, color, life, Quality, random.NextDouble);

        // Positional source sfx; CombatSfxVoice applies the 700 m falloff and background mute.
        void Sound(CombatSound sound, V3 at, bool own = false)
        {
            if (app == null || app.View == null) return;
            var voice = app.CombatAudio;
            var camera = app.View.FlightCamera;
            if (voice != null && camera)
                voice.Play(sound, own ? (Vector3?)null : app.View.Relative(at), camera.transform.position, AudioSettings.dspTime, app != null && app.EngineBusMuted, false);
        }

        void OnEvent(JArray e)
        {
            var game = heard;
            if (game == null || app == null || app.View == null || !game.Playing || !game.World.Ready
                || e == null || e.Count < 2 || e[0]?.Type != JTokenType.String) return;
            try
            {
                switch ((string)e[0])
                {
                    case "tx": if (Bind(game)) TurretDestroyed(game, e); break;
                    case "gx": if (Bind(game)) DecoyPopped(e); break;
                    case "rm": if (Bind(game)) RamHit(game, e); break;
                    case "bm": if (Bind(game)) Collision(game, e); break;
                }
            }
            catch (Exception) { } // cosmetic only; never break packet handling
        }

        // turRem(id, boom): only a destroyed turret bursts, an expired one just disappears.
        // Raised before the state drops the row, so its server position is still known.
        void TurretDestroyed(Game game, JArray e)
        {
            if (e.Count != 3 || (int)e[2] == 0 || game.Turrets == null) return;
            int id = (int)e[1];
            foreach (var turret in game.Turrets)
            {
                if (turret.Id != id || !ArenaTurretPresentation.CurrentOwner(turret, game)) continue;
                Flash(turret.Position, 14, 0xffb060, .45);
                effects.Policy.AddSparks(turret.Position, 14, 8, 30, .3, .7, .4, .9,
                    new[] { 0xffd27a, 0x8f949c }, 1.2, random.NextDouble);
                Sound(CombatSound.Boom, turret.Position);
                return;
            }
        }

        static V3 Point(JArray e, int start) => new V3((double)e[start], (double)e[start + 1], (double)e[start + 2]);

        // ['gx', ghostId, x, y, z]: a Mirage decoy bursts.
        void DecoyPopped(JArray e)
        {
            if (e.Count != 5) return;
            V3 at = Point(e, 2);
            Flash(at, 9, 0x9fd8ff, .35);
            effects.Policy.AddSparks(at, 14, 6, 22, .3, .6, .4, .8, new[] { 0x9fd8ff }, 1.2, random.NextDouble);
            Sound(CombatSound.Pop, at);
        }

        // ['rm', rammerId, targetId]: flash and boom on the rammed ship.
        void RamHit(Game game, JArray e)
        {
            if (e.Count != 3) return;
            int target = (int)e[2];
            V3 at;
            bool own = target == game.You;
            if (own) at = game.Predictor.State.Position;
            else
            {
                if (!game.Ships.TryGetValue(target, out var ship) || ship.Hidden) return;
                var pose = ship.Pose(Time.realtimeSinceStartupAsDouble);
                if (pose == null) return;
                at = pose.P;
            }
            Flash(at, 14, 0xffb060, .4);
            Sound(CombatSound.Boom, at, own);
        }

        // ['bm', x, y, z, closingSpeed, shipA, shipB]: sparks for everyone, shake and pop only for the two ships.
        void Collision(Game game, JArray e)
        {
            if (e.Count != 7) return;
            V3 at = Point(e, 1);
            bool big = (double)e[4] > 25;
            effects.Policy.AddSparks(at, big ? 14 : 6, 8, 30, .25, .6, .4, .9,
                new[] { 0xffe0a0, 0xffffff }, 1, random.NextDouble);
            if ((int)e[5] != game.You && (int)e[6] != game.You) return;
            game.Threat.RequestShake(big ? .6 : .25); // browser adds to the current shake; this sets a floor
            Sound(CombatSound.Pop, at);
        }

        void OnDestroy()
        {
            Listen(null);
            effects?.Dispose();
            effects = null;
        }
    }
}
