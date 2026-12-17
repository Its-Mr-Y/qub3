using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Coordinator-only Editor entry point; does not regenerate exports or change import settings.
    public static class SectorSkyChecks
    {
        static readonly string[] globals =
        {
            "_Qub3SunColor", "_Qub3HemiSky", "_Qub3HemiGround", "_Qub3Ambient", "_Qub3Fog",
        };

        static void Require(bool value, string message)
        {
            if (!value) throw new Exception("Sector sky: " + message);
        }

        static Color Hex(string hex)
        {
            uint n = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return new Color((n >> 16) / 255f, ((n >> 8) & 255) / 255f, (n & 255) / 255f, 1);
        }

        static void Equal(Color actual, Color expected, string label)
        {
            Require(Mathf.Abs(actual.r - expected.r) < 1e-6f
                && Mathf.Abs(actual.g - expected.g) < 1e-6f
                && Mathf.Abs(actual.b - expected.b) < 1e-6f, label);
        }

        static Dictionary<string, JObject> ReadSource(string root, out JObject constants)
        {
            string source = File.ReadAllText(Path.Combine(root, "public/_partA.js"));
            var hemi = Regex.Match(source, @"new T\.HemisphereLight\(0x(?<sky>[a-f0-9]+),\s*0x(?<ground>[a-f0-9]+),\s*(?<i>[0-9.]+) \* LIGHT_SCALE\)");
            var ambient = Regex.Match(source, @"new T\.AmbientLight\(0x(?<color>[a-f0-9]+),\s*(?<i>[0-9.]+) \* LIGHT_SCALE\)");
            Require(hemi.Success && ambient.Success, "cannot read source hemisphere/ambient lights");
            constants = new JObject
            {
                ["hemiSky"] = hemi.Groups["sky"].Value,
                ["hemiGround"] = hemi.Groups["ground"].Value,
                ["hemiIntensity"] = float.Parse(hemi.Groups["i"].Value, CultureInfo.InvariantCulture),
                ["ambient"] = ambient.Groups["color"].Value,
                ["ambientIntensity"] = float.Parse(ambient.Groups["i"].Value, CultureInfo.InvariantCulture),
            };
            string panoramas = source.Substring(source.IndexOf("const PANORAMAS =", StringComparison.Ordinal));
            panoramas = panoramas.Substring(0, panoramas.IndexOf("};", StringComparison.Ordinal));
            string looks = source.Substring(source.IndexOf("function sectorLook(name)", StringComparison.Ordinal));
            looks = looks.Substring(0, looks.IndexOf("v = looks[name]", StringComparison.Ordinal));
            var entries = new Dictionary<string, JObject>();
            foreach (Match m in Regex.Matches(panoramas, "'(?<sector>[^']+)':\\s*'(?<file>[^']+)'"))
                entries.Add(m.Groups["sector"].Value, new JObject { ["file"] = m.Groups["file"].Value });
            foreach (Match m in Regex.Matches(looks,
                @"(?<sector>\w+):\s*\{\s*fog:\s*0x(?<fog>[a-f0-9]+),\s*sun:\s*0x(?<sun>[a-f0-9]+),\s*i:\s*(?<i>[0-9.]+)\s*\}"))
            {
                var entry = entries[m.Groups["sector"].Value];
                entry["fog"] = m.Groups["fog"].Value;
                entry["sun"] = m.Groups["sun"].Value;
                entry["intensity"] = float.Parse(m.Groups["i"].Value, CultureInfo.InvariantCulture);
            }
            Require(entries.Count == 4 && entries.Values.All(e => e["intensity"] != null),
                "cannot read all four actual original JS looks/panoramas");
            Require(source.Contains("const LIGHT_SCALE = Math.PI;")
                && source.Contains("new T.FogExp2(0x0a0e1c, 0.00052)")
                && source.Contains("sun.position.set(0.6, 0.7, -0.4)")
                && source.Contains("texture.colorSpace = T.NoColorSpace")
                && source.Contains("brightness: { value: 0.85 }")
                && source.Contains("performance.now() % 1800000"), "source sky constants changed");
            string shader = File.ReadAllText(Path.Combine(root,
                "native/Unity/Assets/Resources/Shaders/OriginalSky.shader"));
            Require(shader.Contains("float3(i.dir.x,i.dir.y,-i.dir.z)")
                && shader.Contains("normalize(float3(.2,1,.12))")
                && shader.Contains("p=d*c-cross(axis,d)*s+axis*dot(axis,d)*(1-c)")
                && shader.Contains("tex2D(_StarMap,stars).rgb*.85"),
                "existing shader handedness, inverse star rotation or brightness changed");
            string lit = File.ReadAllText(Path.Combine(root, "native/Unity/Assets/Resources/Shaders/VoxelLit.shader"));
            Require(lit.Contains("float fog=1-exp(-.00052*.00052*i.depth*i.depth)"),
                "original exponential-squared fog density missing");
            // Independently read the complete browser fallback, not the exported catalog.
            var fallback = Regex.Match(source, @"v = looks\[name\] \|\| \{ fog: 0x(?<fog>[a-f0-9]+), sun: 0x(?<sun>[a-f0-9]+), i: (?<i>[0-9.]+) \}");
            Require(fallback.Success && source.Contains("selectPanorama(PANORAMAS[name] || PANORAMAS.hub);"),
                "current source panorama/light fallback changed");
            foreach (string name in CurrentSectorResources.Names)
                if (!entries.ContainsKey(name)) entries.Add(name, new JObject {
                    ["file"] = entries["hub"]["file"].DeepClone(),
                    ["fog"] = fallback.Groups["fog"].Value, ["sun"] = fallback.Groups["sun"].Value,
                    ["intensity"] = float.Parse(fallback.Groups["i"].Value, CultureInfo.InvariantCulture),
                });
            Require(entries.Count == CurrentSectorResources.Names.Count, "current sector sky coverage");
            return entries;
        }

        static Texture2D Import(string path)
        {
            Require(SectorSkyImport.IsSkyTexture(path), "import scope omitted " + path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Require(importer && texture, "texture/import missing: " + path);
            Require(!importer.sRGBTexture
                && importer.textureCompression == TextureImporterCompression.Uncompressed
                && !importer.crunchedCompression
                && importer.npotScale == TextureImporterNPOTScale.None
                && importer.maxTextureSize == 4096
                && importer.mipmapEnabled
                && importer.filterMode == FilterMode.Trilinear
                && importer.wrapModeU == TextureWrapMode.Repeat
                && importer.wrapModeV == TextureWrapMode.Clamp,
                "stale sky import; reimport with scoped postprocessor: " + path);
            Require(!UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(texture.graphicsFormat),
                "decoded GPU texture is sRGB: " + path);
            return texture;
        }

        static SectorSky NewSky(List<GameObject> objects, string sector)
        {
            var owner = new GameObject("Sector sky check " + sector);
            objects.Add(owner);
            var sky = owner.AddComponent<SectorSky>();
            sky.Build(sector);
            return sky;
        }

        [MenuItem("QUB3/Checks/Sector sky and scoped imports")]
        public static void Run()
        {
            Require(!EditorApplication.isPlaying, "run in Edit mode");
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
            var source = ReadSource(root, out JObject constants);
            var textures = new List<Texture2D>();
            foreach (var entry in source.Values)
                textures.Add(Import("Assets/Resources/CurrentSectorsV325/" + (string)entry["file"]));
            textures.Add(Import("Assets/Resources/OriginalArt/stars.png"));
            var skyOverrides = new Dictionary<string, int>
            {
                ["foundry"] = 6, ["reach"] = 7, ["abyss"] = 8, ["strike"] = 9, ["quarry"] = 10
            };
            var periods = new Dictionary<string, int>
            {
                ["hub"] = 1800, ["haven"] = 2400, ["quarry"] = 4800, ["abyss"] = 3900,
                ["drift"] = 1320, ["foundry"] = 1440, ["reach"] = 4500, ["rim"] = 5400,
                ["gravlab"] = 3000, ["greenhouse"] = 7200, ["crucible"] = 1560, ["strike"] = 2700
            };
            foreach (int id in skyOverrides.Values) Import("Assets/Resources/WorldSkies/sky-" + id + ".jpg");
            foreach (string id in CurrentSectorResources.Names)
                if (id != "hub") Import("Assets/Resources/WorldSkies/" + id + "-stars.png");
            foreach (string sector in new[] { "hub", "haven", "drift", "rim" })
                Import("Assets/Resources/OriginalArt/" + sector + "-sky.jpg");
            Require(!SectorSkyImport.IsSkyTexture("Assets/Resources/OriginalSectors/not-a-sky.jpg")
                && !SectorSkyImport.IsSkyTexture("Assets/Other/hub-sky.jpg")
                && !SectorSkyImport.IsSkyTexture("Assets/Resources/OriginalArt/hub-sky.jpg.backup"),
                "postprocessor matches unrelated content");
            int baseline = Resources.FindObjectsOfTypeAll<Material>().Length;
            Material initialSky = RenderSettings.skybox;
            Color[] initialColors = globals.Select(Shader.GetGlobalColor).ToArray();
            Vector4 initialDirection = Shader.GetGlobalVector("_Qub3SunDirection");
            var objects = new List<GameObject>();
            Material outsider = null;
            var report = new JObject { ["passed"] = false, ["unity"] = Application.unityVersion };
            try
            {
                var sky = NewSky(objects, "hub");
                var uniqueMaterial = sky.SkyMaterial;
                foreach (var pair in source)
                {
                    sky.SetSector(pair.Key);
                    Require(sky.Sector == pair.Key && sky.SkyMaterial == uniqueMaterial,
                        "sector switch replaced owned material or lost identity");
                    string file = (string)pair.Value["file"];
                    string resource = skyOverrides.TryGetValue(pair.Key, out int skyId)
                        ? "WorldSkies/sky-" + skyId
                        : CurrentSectorResources.Path(Path.GetFileNameWithoutExtension(file));
                    string map = pair.Key == "hub" ? "OriginalArt/stars" : "WorldSkies/" + pair.Key + "-stars";
                    Require(uniqueMaterial.GetTexture("_StarMap") == Resources.Load<Texture2D>(map),
                        "wrong star map " + pair.Key);
                    sky.Tick(periods[pair.Key] * .25);
                    Require(Mathf.Abs(uniqueMaterial.GetFloat("_Angle") - Mathf.PI / 2) < 1e-6f,
                        "sector quarter turn " + pair.Key);
                    sky.Tick(periods[pair.Key]);
                    Require(uniqueMaterial.GetFloat("_Angle") == 0, "sector wrap " + pair.Key);
                    Require(sky.SkyMaterial.GetTexture("_MainTex") == Resources.Load<Texture2D>(resource),
                        "actual component selected wrong source panorama: " + pair.Key);
                    Equal(Shader.GetGlobalColor("_Qub3Fog"), Hex((string)pair.Value["fog"]), "fog " + pair.Key);
                    float intensity = (float)pair.Value["intensity"];
                    Equal(Shader.GetGlobalColor("_Qub3SunColor"), Hex((string)pair.Value["sun"]) * intensity,
                        "shader BRDF-cancelled sun " + pair.Key);
                    Equal(sky.Sunlight.color, Hex((string)pair.Value["sun"]), "directional color " + pair.Key);
                    Require(Mathf.Abs(sky.Sunlight.intensity - intensity * Mathf.PI) < 1e-6f,
                        "real directional intensity " + pair.Key);
                }
                Equal(Shader.GetGlobalColor("_Qub3HemiSky"), Hex((string)constants["hemiSky"]) * (float)constants["hemiIntensity"], "source hemisphere sky");
                Equal(Shader.GetGlobalColor("_Qub3HemiGround"), Hex((string)constants["hemiGround"]) * (float)constants["hemiIntensity"], "source hemisphere ground");
                Equal(Shader.GetGlobalColor("_Qub3Ambient"), Hex((string)constants["ambient"]) * (float)constants["ambientIntensity"], "source ambient");
                Require(Vector3.Dot(-sky.Sunlight.transform.forward, new Vector3(.6f,.7f,.4f).normalized) > .99999f,
                    "directional light handedness");
                sky.SetSector("hub");
                Require(uniqueMaterial.GetTexture("_StarMap") == Resources.Load<Texture2D>("OriginalArt/stars"),
                    "Hub did not restore original star map");
                sky.Tick(450);
                Require(Mathf.Abs(uniqueMaterial.GetFloat("_Angle") - Mathf.PI / 2) < 1e-6f, "star quarter turn");
                sky.Tick(1800);
                Require(uniqueMaterial.GetFloat("_Angle") == 0, "star 1800-second wrap");
                sky.Tick(1800d * 1000000 + 450);
                float angle = uniqueMaterial.GetFloat("_Angle");
                Quaternion rotation = sky.Sunlight.transform.rotation;
                sky.Rebase(new Vector3(10000000, -5000000, 30000000));
                Require(uniqueMaterial.GetFloat("_Angle") == angle && sky.Sunlight.transform.rotation == rotation,
                    "rebase introduced sky translation/rotation");
                string before = sky.Sector;
                foreach (string invalid in new[] { null, "", "Hub", "black-rim", "unknown" })
                {
                    bool threw = false;
                    try { sky.SetSector(invalid); } catch (ArgumentException) { threw = true; }
                    Require(threw && sky.Sector == before && sky.SkyMaterial == uniqueMaterial,
                        "unknown sector silently fell back or corrupted current sky");
                }
                sky.Clear();
                sky.Clear();
                Require(!uniqueMaterial && RenderSettings.skybox == initialSky, "material release/prior sky");
                Require(textures.All(t => t), "shared Resources texture destroyed by Clear");
                for (int cycle = 0; cycle < 4; cycle++)
                {
                    sky.Build("haven");
                    sky.Clear();
                    Require(Resources.FindObjectsOfTypeAll<Material>().Length == baseline,
                        "rebuild leaked material " + cycle);
                }
                // Remove oldest/middle before top, including a hidden owner's updated desired look.
                var a = NewSky(objects, "hub");
                var b = NewSky(objects, "haven");
                var c = NewSky(objects, "rim");
                var last = c.SkyMaterial;
                a.SetSector("drift");
                Require(RenderSettings.skybox == last && !a.Sunlight.enabled && !b.Sunlight.enabled,
                    "hidden owner overrode active sky/light");
                a.Clear();
                b.Clear();
                Require(RenderSettings.skybox == last, "out-of-order removal replaced top sky");
                c.Clear();
                Require(RenderSettings.skybox == initialSky, "rewired prior sky not restored");
                a.Build("hub");
                b.Build("rim");
                a.SetSector("drift");
                b.Clear();
                Require(RenderSettings.skybox == a.SkyMaterial && a.Sunlight.enabled, "active predecessor not resumed");
                Equal(Shader.GetGlobalColor("_Qub3Fog"), Hex((string)source["drift"]["fog"]), "updated predecessor fog");
                a.Clear();
                for (int i = 0; i < globals.Length; i++)
                    Require(Shader.GetGlobalColor(globals[i]).Equals(initialColors[i]), "prior global not restored: " + globals[i]);
                Require(Shader.GetGlobalVector("_Qub3SunDirection").Equals(initialDirection), "prior sun direction");
                a.Build("haven");
                outsider = new Material(Shader.Find("QUB3/OriginalSky"));
                RenderSettings.skybox = outsider;
                Color externalFog = new Color(.123f, .456f, .789f, 1);
                Shader.SetGlobalColor("_Qub3Fog", externalFog);
                a.Clear();
                Require(RenderSettings.skybox == outsider && Shader.GetGlobalColor("_Qub3Fog").Equals(externalFog),
                    "Clear clobbered external global owner");
                // Preserve an external state captured BETWEEN nested component builds too.
                a.Build("hub");
                RenderSettings.skybox = outsider;
                Shader.SetGlobalColor("_Qub3Fog", externalFog);
                b.Build("rim");
                a.SetSector("drift");
                a.Clear();
                b.Clear();
                Require(RenderSettings.skybox == outsider && Shader.GetGlobalColor("_Qub3Fog").Equals(externalFog),
                    "nested teardown clobbered captured external predecessor");
                Require(textures.All(t => t), "nested teardown destroyed shared textures");
                report["passed"] = true;
                report["source"] = "public/_partA.js (read directly; no generated golden refresh)";
                report["sectors"] = new JArray(source.Keys);
                report["checks"] = "source look/mapping; imports; rotation/rebase; invalid identity; 4 rebuilds; out-of-order and external ownership";
                Debug.Log("PASS sector sky: all world looks/imports, star clocks, rebase and global/resource ownership");
            }
            catch (Exception error)
            {
                report["error"] = error.ToString();
                throw;
            }
            finally
            {
                foreach (var owner in objects)
                    if (owner)
                    {
                        owner.GetComponent<SectorSky>().Clear();
                        UnityEngine.Object.DestroyImmediate(owner);
                    }
                RenderSettings.skybox = initialSky;
                for (int i = 0; i < globals.Length; i++) Shader.SetGlobalColor(globals[i], initialColors[i]);
                Shader.SetGlobalVector("_Qub3SunDirection", initialDirection);
                if (outsider) UnityEngine.Object.DestroyImmediate(outsider);
                Directory.CreateDirectory("Builds");
                File.WriteAllText("Builds/sector-sky-checks.json", report.ToString() + "\n");
            }
        }
    }
}
