using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Sustained ability particles for REMOTE ships. Browser _partB.js emits siege (fl&256), repair (fl&64) and
    // bulwark (fl&16) status cubes for every ship from snapshot flags; WorldView only feeds own-ship timers
    // (remote timers were passed as absent). Own private NativeStatusParticles pool; self-attached by
    // NativeSkillRemoteEffects. Never touches gameplay.
    public sealed class NativeAbilityRemoteStatus : MonoBehaviour
    {
        NativeSkillRemoteEffects host;
        NativeStatusParticles pool;
        public int ActiveCount => pool?.ActiveCount ?? 0;

        public static int RemoteFlagSeconds(int flags, int bit) => (flags & bit) != 0 ? 1 : 0;

        void Awake() { host = GetComponent<NativeSkillRemoteEffects>(); }

        void LateUpdate()
        {
            if (host == null || host.View == null) return;
            var game = host.App != null ? host.App.CurrentGame : host.Game;
            var view = host.View;
            if (game == null || !view.FlightCamera) return;
            try
            {
                if (pool == null) pool = new NativeStatusParticles();
                double dt = ShipFxRules.BrowserFrameSeconds(Time.unscaledDeltaTime);
                double now = Time.realtimeSinceStartupAsDouble;
                bool low = view.VisualQuality == NativeVisualQuality.Low;
                pool.BeginFrame(dt);
                foreach (var pair in game.Ships)
                {
                    var info = pair.Value;
                    if (pair.Key == game.You) continue;
                    if (!info.SnapshotFlags.HasValue || !game.TryRemotePose(pair.Key, now, out var pose) || pose == null)
                    { pool.Hide(pair.Key); continue; }
                    int fl = info.SnapshotFlags.Value;
                    double? siege = (fl & 256) != 0 ? 1 : (double?)null;
                    double? repair = (fl & 64) != 0 ? 1 : (double?)null;
                    double? bulwark = (fl & 16) != 0 ? 1 : (double?)null;
                    var last = info.Samples.Count > 0 ? info.Samples[info.Samples.Count - 1] : null;
                    double radius = 4;
                    var hull = info.Loadout?["hull"]?.ToString();
                    if (hull != null && OriginalArt.Catalog["hulls"][hull] != null)
                        radius = (double)OriginalArt.Catalog["hulls"][hull]["r"];
                    pool.Offer(pair.Key, info, game.Generation, game.WorldEpoch, game.MatchMid, info.ScopeSpawn,
                        hull ?? "", 0, pose.Alive, true, radius, null, pose.P, last?.Velocity, low,
                        siege, repair, bulwark);
                }
                pool.EndFrame(view);
            }
            catch (Exception) { pool?.Dispose(); pool = null; }
        }
        void OnDestroy() { pool?.Dispose(); pool = null; }
    }
}
