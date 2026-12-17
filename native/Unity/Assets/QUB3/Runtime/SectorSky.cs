using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Presentation only. Identity is supplied by the authoritative caller, never inferred here.
    // OriginalSky and OriginalVertexLit retain QUB3's unmanaged source display values.
    public sealed class SectorSky : MonoBehaviour
    {
        static readonly List<SectorSky> owners = new List<SectorSky>();
        static readonly string[] colorNames =
        {
            "_Qub3SunColor", "_Qub3HemiSky", "_Qub3HemiGround", "_Qub3Ambient", "_Qub3Fog",
        };
        const string DirectionName = "_Qub3SunDirection";
        static readonly Vector3 sunDirection = new Vector3(.6f, .7f, .4f).normalized;

        sealed class Globals
        {
            public Material Sky;
            public readonly Color[] Colors = new Color[colorNames.Length];
            public Vector4 Direction;

            public static Globals Capture()
            {
                var state = new Globals { Sky = RenderSettings.skybox };
                for (int i = 0; i < colorNames.Length; i++)
                    state.Colors[i] = Shader.GetGlobalColor(colorNames[i]);
                state.Direction = Shader.GetGlobalVector(DirectionName);
                return state;
            }

            public void Apply()
            {
                RenderSettings.skybox = Sky;
                for (int i = 0; i < colorNames.Length; i++)
                    Shader.SetGlobalColor(colorNames[i], Colors[i]);
                Shader.SetGlobalVector(DirectionName, Direction);
            }

            // Update only links to an owned state. External values captured between two
            // component builds remain intact, including when an older owner is removed.
            public void ReplaceMatching(Globals expected, Globals replacement)
            {
                if (Sky == expected.Sky) Sky = replacement.Sky;
                for (int i = 0; i < colorNames.Length; i++)
                    if (Colors[i].Equals(expected.Colors[i])) Colors[i] = replacement.Colors[i];
                if (Direction.Equals(expected.Direction)) Direction = replacement.Direction;
            }

            // Do not overwrite unrelated external owners that changed a global after Build.
            public void RestoreIfStillOwned(Globals expected)
            {
                if (RenderSettings.skybox == expected.Sky)
                    RenderSettings.skybox = Sky;
                for (int i = 0; i < colorNames.Length; i++)
                    if (Shader.GetGlobalColor(colorNames[i]).Equals(expected.Colors[i]))
                        Shader.SetGlobalColor(colorNames[i], Colors[i]);
                if (Shader.GetGlobalVector(DirectionName).Equals(expected.Direction))
                    Shader.SetGlobalVector(DirectionName, Direction);
            }
        }

        Globals prior, desired;
        Material material;
        // The Hub clock and its original texture remain the reference for menus and training.
        const double HubPeriod = 1800;
        double starPeriod = HubPeriod;
        static JObject worldSkies;

        static JObject StarProfile(string sector)
        {
            if (sector == "hub" || sector == "tut") return null;
            if (worldSkies == null)
            {
                var data = Resources.Load<TextAsset>("WorldSkies/profiles");
                if (!data) throw new InvalidOperationException("Missing sector star profiles");
                worldSkies = JObject.Parse(data.text);
            }
            var profile = worldSkies[sector] as JObject;
            if (profile == null || profile["period"]?.Type != JTokenType.Integer
                || (int)profile["period"] <= 0 || profile["panorama"]?.Type != JTokenType.Integer)
                throw new InvalidOperationException("Missing or invalid star profile for " + sector);
            return profile;
        }
        Light sunlight;
        public string Sector { get; private set; }
        public bool IsBuilt => material;
        public Material SkyMaterial => material;
        public Light Sunlight => sunlight;
        // Browser: independent feature bit, quality 96/144/192 units and 1024/2048 map.
        // Unity's shadow refresh/caster/cascade cost is NOT the browser 30/45/60Hz policy.
        public void ConfigureFlightShadows(bool enabled, NativeVisualQuality quality)
        {
            if (!sunlight) return;
            sunlight.shadows = enabled ? LightShadows.Soft : LightShadows.None;
            sunlight.shadowCustomResolution = quality == NativeVisualQuality.Low ? 1024 : quality >= NativeVisualQuality.Ultra ? 4096 : 2048;
            if (quality >= NativeVisualQuality.Ultra)
            {
                sunlight.shadowStrength = 0.88f;
                sunlight.shadowBias = 0.03f;
                sunlight.shadowNormalBias = 0.25f;
                sunlight.shadowResolution = UnityEngine.Rendering.LightShadowResolution.VeryHigh;
            }
            else
            {
                sunlight.shadowStrength = 1f;
                sunlight.shadowBias = .08f;
                sunlight.shadowNormalBias = .4f;
                sunlight.shadowResolution = UnityEngine.Rendering.LightShadowResolution.High;
            }
        }


        static JObject Look(string sector)
        {
            if (sector == "tut")
                return new JObject { ["panoramaResource"] = "stars", ["panoramaFile"] = "stars.jpg",
                    ["fog"] = "0a0e1c", ["sun"] = "ffe4c4", ["sunIntensity"] = 1.15 };
            return CurrentSectorResources.Sector(CurrentSectorResources.LoadCatalog(), sector);
        }

        // Warm the exact imported textures selected by SetSourceLook before the first gate
        // transition. The caller owns references only; these are borrowed Resources assets.
        internal static void PrewarmAssets(string sector, Action<UnityEngine.Object> retain)
        {
            var look = Look(sector);
            string resource = (string)look["panoramaResource"];
            string file = (string)look["panoramaFile"];
            if (string.IsNullOrEmpty(resource) || resource.IndexOf('/') >= 0
                || resource.IndexOf('\\') >= 0 || file != resource + ".jpg")
                throw new InvalidOperationException("Invalid source panorama resource: " + sector);
            var profile = StarProfile(sector);
            int skyId = (int?)profile?["panorama"] ?? 0;
            string backdrop = skyId != 0 ? "WorldSkies/sky-" + skyId
                : sector == "tut" ? "OriginalArt/stars" : CurrentSectorResources.Path(resource);
            string starPath = profile == null ? "OriginalArt/stars" : "WorldSkies/" + sector + "-stars";
            var panorama = Resources.Load<Texture2D>(backdrop);
            var stars = Resources.Load<Texture2D>(starPath);
            if (!panorama || !stars)
                throw new InvalidOperationException("Missing original panorama or stars: " + sector);
            retain?.Invoke(panorama);
            retain?.Invoke(stars);
            if (profile != null)
                retain?.Invoke(Resources.Load<TextAsset>("WorldSkies/profiles"));
        }

        static Color SourceColor(string hex)
        {
            if (hex == null || hex.Length != 6
                || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
                throw new InvalidOperationException("Invalid source sky color");
            // Do not use Color.linear: source explicitly disables color management.
            return new Color((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
        }

        public void Build(string sector) => SetSector(sector);

        public void SetSector(string sector) => SetSourceLook(sector, false);

        // Browser _partA.js sectorLook(null) uses the Hub *panorama* and
        // rotating star map, but its own warm fallback fog/sun/intensity.
        // This does not admit "arena" as a sector or change sector lighting.
        public void SetArena() => SetSourceLook("hub", true);

        void SetSourceLook(string sector, bool arena)
        {
            // Validate/load everything first. A failed request leaves the old sky intact.
            var look = Look(sector);
            string resource = (string)look["panoramaResource"];
            string file = (string)look["panoramaFile"];
            if (string.IsNullOrEmpty(resource) || resource.IndexOf('/') >= 0
                || resource.IndexOf('\\') >= 0 || file != resource + ".jpg")
                throw new InvalidOperationException("Invalid source panorama resource: " + sector);
            var profile = StarProfile(sector);
            int skyId = (int?)profile?["panorama"] ?? 0;
            var backdrop = skyId != 0 ? "WorldSkies/sky-" + skyId
                : sector == "tut" ? "OriginalArt/stars" : CurrentSectorResources.Path(resource);
            var panorama = Resources.Load<Texture2D>(backdrop);
            var stars = Resources.Load<Texture2D>(profile == null
                ? "OriginalArt/stars" : "WorldSkies/" + sector + "-stars");
            var shader = Shader.Find("QUB3/OriginalSky");
            if (!panorama || !stars || !shader)
                throw new InvalidOperationException("Missing original panorama, stars or sky shader: " + sector);
            if (panorama.wrapModeU != TextureWrapMode.Repeat) panorama.wrapModeU = TextureWrapMode.Repeat;
            if (panorama.wrapModeV != TextureWrapMode.Clamp) panorama.wrapModeV = TextureWrapMode.Clamp;
            if (stars.wrapModeU != TextureWrapMode.Repeat) stars.wrapModeU = TextureWrapMode.Repeat;
            if (stars.wrapModeV != TextureWrapMode.Clamp) stars.wrapModeV = TextureWrapMode.Clamp;
            Color fog = SourceColor((string)look["fog"]), sun = SourceColor((string)look["sun"]);
            float intensity = (float?)look["sunIntensity"] ?? float.NaN;
            if (arena)
            {
                fog = SourceColor("0a0e1c");
                sun = SourceColor("ffe4c4");
                intensity = 1.15f;
            }
            if (float.IsNaN(intensity) || float.IsInfinity(intensity) || intensity <= 0)
                throw new InvalidOperationException("Invalid source sun intensity: " + sector);

            bool fresh = !material;
            if (fresh)
            {
                material = new Material(shader) { name = "Original sector sky (owned)" };
                var lamp = new GameObject("Original sector sunlight (owned)");
                lamp.transform.SetParent(transform, false);
                sunlight = lamp.AddComponent<Light>();
                sunlight.type = LightType.Directional;
                sunlight.transform.rotation = Quaternion.LookRotation(-sunDirection, Vector3.up);
                sunlight.shadows = LightShadows.Soft;
                sunlight.shadowStrength = 1;
                sunlight.shadowBias = .08f;
                sunlight.shadowNormalBias = .4f;
                sunlight.shadowResolution = UnityEngine.Rendering.LightShadowResolution.High;
                prior = Globals.Capture();
                if (owners.Count > 0 && owners[owners.Count - 1].sunlight)
                    owners[owners.Count - 1].sunlight.enabled = false;
                owners.Add(this);
            }
            material.SetTexture("_MainTex", panorama);
            material.SetTexture("_StarMap", stars);
            starPeriod = (double?)profile?["period"] ?? HubPeriod;
            sunlight.color = sun;
            // Match Three's real light. OriginalVertexLit separately cancels PI in its BRDF.
            sunlight.intensity = intensity * Mathf.PI;
            Sector = arena ? "arena" : sector;
            var oldDesired = desired;
            desired = new Globals
            {
                Sky = material,
                Direction = new Vector4(sunDirection.x, sunDirection.y, sunDirection.z, 0),
            };
            desired.Colors[0] = sun * intensity;
            string hemiSkyHex = arena ? null : (string)look["hemiSky"];
            string hemiGroundHex = arena ? null : (string)look["hemiGround"];
            string ambientHex = arena ? null : (string)look["ambient"];
            desired.Colors[1] = SourceColor(string.IsNullOrEmpty(hemiSkyHex) ? "9cc0ff" : hemiSkyHex) * .8f;
            desired.Colors[2] = SourceColor(string.IsNullOrEmpty(hemiGroundHex) ? "3a2430" : hemiGroundHex) * .8f;
            desired.Colors[3] = SourceColor(string.IsNullOrEmpty(ambientHex) ? "30384a" : ambientHex) * .6f;
            desired.Colors[4] = fog;
            int ownerIndex = owners.IndexOf(this);
            if (ownerIndex < owners.Count - 1 && oldDesired != null)
                owners[ownerIndex + 1].prior.ReplaceMatching(oldDesired, desired);
            if (owners[owners.Count - 1] == this)
            {
                desired.Apply();
                sunlight.enabled = true;
            }
            Tick(Time.realtimeSinceStartupAsDouble);
        }

        public void Tick(double realtimeSeconds)
        {
            if (double.IsNaN(realtimeSeconds) || double.IsInfinity(realtimeSeconds))
                throw new ArgumentOutOfRangeException(nameof(realtimeSeconds));
            if (material)
            {
                double phase = ((realtimeSeconds % starPeriod) + starPeriod) % starPeriod;
                material.SetFloat("_Angle", (float)(phase / starPeriod * Math.PI * 2));
            }
        }

        // Sky rays and a directional light have no translation/parallax. The caller rebases
        // geometry/camera only; neither a panorama position nor a star sphere is introduced.
        public void Rebase(Vector3 unityOriginDelta) { }

        public void Clear()
        {
            int index = owners.IndexOf(this);
            if (index >= 0)
            {
                if (index == owners.Count - 1)
                {
                    prior.RestoreIfStillOwned(desired);
                }
                else
                {
                    // Older owner may disappear before its successor. Never restore its
                    // soon-to-be-destroyed material via a stale predecessor reference.
                    owners[index + 1].prior.ReplaceMatching(desired, prior);
                }
                owners.RemoveAt(index);
                if (owners.Count > 0)
                {
                    var top = owners[owners.Count - 1];
                    if (top.sunlight)
                        top.sunlight.enabled = RenderSettings.skybox == top.material;
                }
            }
            if (sunlight)
            {
                sunlight.enabled = false;
                OwnedUnityResources.Release(sunlight.gameObject);
            }
            // Resources textures are cached/shared and are never per-view-owned.
            OwnedUnityResources.Release(material);
            material = null;
            sunlight = null;
            prior = desired = null;
            Sector = null;
        }

        void OnDisable() => Clear();
        void OnDestroy() => Clear();
    }
}
