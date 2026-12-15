using System;
using System.Collections.Generic;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Atmospheric neon advertisement billboards and blinking aviation/navigation
    // beacons mounted around the Hub station exterior, inner rim, and spire tips.
    // Positioned clear of the [460..620] docking ring corridor and landing deck.
    internal sealed class NativeHubNeonSigns : IDisposable
    {
        enum IconKind
        {
            FuelDrop,
            Bolt,
            Cross,
            Mug,
            Wrench,
            Battery,
            Can,
            Crystal,
            Gear,
            Spark
        }

        struct SignSpec
        {
            public string Headline;
            public string Tagline;
            public string PrimaryHex;
            public string AccentHex;
            public IconKind Icon;
            public float Radius;
            public float Height;
            public float AngleDeg;
            public float Width;
            public float SignHeight;
            public float AnchorRadius;
            public float FlickerSeed;
        }

        struct SignRuntime
        {
            public Material FaceMaterial;
            public Material HaloMaterial;
            public Color BaseHaloColor;
            public float Phase;
            public float Seed;
        }

        enum BeaconPattern
        {
            DoubleStrobe,
            SlowWarning,
            ApproachPulse
        }

        struct BeaconSpec
        {
            public Vector3 Position;
            public string ColorHex;
            public float CoreSize;
            public float HaloSize;
            public float Rate;
            public float Phase;
            public BeaconPattern Pattern;
            public float MastHeight;
            public bool MastDown;
        }

        struct BeaconRuntime
        {
            public Material CoreMaterial;
            public Material HaloMaterial;
            public Transform HaloTransform;
            public Color LitColor;
            public Color DimColor;
            public float BaseHaloSize;
            public float Rate;
            public float Phase;
            public BeaconPattern Pattern;
        }

        const int TexW = 256, TexH = 112;

        static readonly SignSpec[] Signs =
        {
            // 6 Outer-Rim billboards (r = 646, outside HUB_DOCK.outer = 620)
            new SignSpec
            {
                Headline = "ION FUEL", Tagline = "HIGH OCTANE",
                PrimaryHex = "#22f4ff", AccentHex = "#5c9cff",
                Icon = IconKind.FuelDrop, Radius = 646f, Height = 24f, AngleDeg = 0f,
                Width = 54f, SignHeight = 22f, AnchorRadius = 620f, FlickerSeed = 1.1f
            },
            new SignSpec
            {
                Headline = "VOLT COLA", Tagline = "ZERO-G FIZZ",
                PrimaryHex = "#ff2bd6", AccentHex = "#3cf2ff",
                Icon = IconKind.Bolt, Radius = 646f, Height = 24f, AngleDeg = 60f,
                Width = 54f, SignHeight = 22f, AnchorRadius = 620f, FlickerSeed = 2.7f
            },
            new SignSpec
            {
                Headline = "HULL PATCH", Tagline = "FAST SEAL",
                PrimaryHex = "#ffb82e", AccentHex = "#ff6842",
                Icon = IconKind.Cross, Radius = 646f, Height = 24f, AngleDeg = 120f,
                Width = 54f, SignHeight = 22f, AnchorRadius = 620f, FlickerSeed = 3.9f
            },
            new SignSpec
            {
                Headline = "NITRO BREW", Tagline = "STAY AWAKE",
                PrimaryHex = "#52ff6a", AccentHex = "#d8ff4a",
                Icon = IconKind.Mug, Radius = 646f, Height = 24f, AngleDeg = 180f,
                Width = 54f, SignHeight = 22f, AnchorRadius = 620f, FlickerSeed = 5.3f
            },
            new SignSpec
            {
                Headline = "FIX-IT KIT", Tagline = "DOCK REPAIR",
                PrimaryHex = "#ff6238", AccentHex = "#ffd24c",
                Icon = IconKind.Wrench, Radius = 646f, Height = 24f, AngleDeg = 240f,
                Width = 54f, SignHeight = 22f, AnchorRadius = 620f, FlickerSeed = 6.8f
            },
            new SignSpec
            {
                Headline = "HYPER CELL", Tagline = "MAX CHARGE",
                PrimaryHex = "#b55cff", AccentHex = "#4ce8ff",
                Icon = IconKind.Battery, Radius = 646f, Height = 24f, AngleDeg = 300f,
                Width = 54f, SignHeight = 22f, AnchorRadius = 620f, FlickerSeed = 8.4f
            },
            // 4 Inner-Rim billboards (r = 436, inside HUB_DOCK.inner = 460)
            new SignSpec
            {
                Headline = "FLUX DRINK", Tagline = "ICE COLD",
                PrimaryHex = "#00ffbf", AccentHex = "#ff4cd2",
                Icon = IconKind.Can, Radius = 436f, Height = 26f, AngleDeg = 45f,
                Width = 46f, SignHeight = 19f, AnchorRadius = 460f, FlickerSeed = 9.7f
            },
            new SignSpec
            {
                Headline = "CRYO FUEL", Tagline = "DEEP RANGE",
                PrimaryHex = "#4ce0ff", AccentHex = "#e0fbff",
                Icon = IconKind.Crystal, Radius = 436f, Height = 26f, AngleDeg = 135f,
                Width = 46f, SignHeight = 19f, AnchorRadius = 460f, FlickerSeed = 11.2f
            },
            new SignSpec
            {
                Headline = "AUTO REPAIR", Tagline = "BAY SERVICE",
                PrimaryHex = "#ffd23f", AccentHex = "#ff7c38",
                Icon = IconKind.Gear, Radius = 436f, Height = 26f, AngleDeg = 225f,
                Width = 46f, SignHeight = 19f, AnchorRadius = 460f, FlickerSeed = 12.9f
            },
            new SignSpec
            {
                Headline = "SPARK SODA", Tagline = "PURE STATIC",
                PrimaryHex = "#ff3e8a", AccentHex = "#78ff62",
                Icon = IconKind.Spark, Radius = 436f, Height = 26f, AngleDeg = 315f,
                Width = 46f, SignHeight = 19f, AnchorRadius = 460f, FlickerSeed = 14.5f
            }
        };

        readonly GameObject owner;
        readonly List<Material> ownedMaterials = new List<Material>();
        readonly List<Texture2D> ownedTextures = new List<Texture2D>();
        readonly List<SignRuntime> signRuntimes = new List<SignRuntime>();
        readonly List<BeaconRuntime> beaconRuntimes = new List<BeaconRuntime>();
        bool disposed;

        public NativeHubNeonSigns(Transform hubRoot)
        {
            owner = new GameObject("Hub neon signs and beacons");
            owner.transform.SetParent(hubRoot, false);
            try
            {
                var frameMat = MakeLitMaterial("#162230", 0.72f, 0.42f);
                var strutMat = MakeLitMaterial("#243546", 0.65f, 0.50f);
                var spriteShader = Shader.Find("Sprites/Default");
                var haloShader = Shader.Find("QUB3/CreatureHalo");
                var beaconCoreShader = Shader.Find("QUB3/FishingBasic");
                var glowShader = OriginalArt.Glow.shader;

                var radialHaloTex = BuildRadialHaloTexture(64);
                ownedTextures.Add(radialHaloTex);

                for (int i = 0; i < Signs.Length; i++)
                    BuildSign(Signs[i], frameMat, strutMat, spriteShader, haloShader, glowShader, radialHaloTex);

                var beacons = BuildBeaconSpecs();
                for (int i = 0; i < beacons.Count; i++)
                    BuildBeacon(beacons[i], i, strutMat, beaconCoreShader, haloShader, radialHaloTex);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Tick(float seconds, Camera camera)
        {
            if (disposed || !owner) return;

            for (int i = 0; i < signRuntimes.Count; i++)
            {
                var s = signRuntimes[i];
                float wave = 0.95f + 0.05f * Mathf.Sin(seconds * 2.1f + s.Phase);
                // Subtle occasional neon tube micro-flicker on select signs
                float flicker = 1f;
                float slot = Mathf.Floor(seconds * 14f + s.Seed * 7f);
                float h = Mathf.Abs(Mathf.Sin(slot * 12.9898f + s.Seed * 78.233f) * 43758.5453f);
                h -= Mathf.Floor(h);
                if (h > 0.985f) flicker = 0.62f;
                float intensity = wave * flicker;
                if (s.FaceMaterial)
                    s.FaceMaterial.color = new Color(intensity, intensity, intensity, 1f);
                if (s.HaloMaterial)
                {
                    var c = s.BaseHaloColor;
                    s.HaloMaterial.color = new Color(c.r, c.g, c.b, c.a * intensity);
                }
            }

            Quaternion camRot = camera ? camera.transform.rotation : Quaternion.identity;
            bool hasCam = camera != null;

            for (int i = 0; i < beaconRuntimes.Count; i++)
            {
                var b = beaconRuntimes[i];
                float pulse = EvaluateBeacon(seconds, b.Rate, b.Phase, b.Pattern);
                if (b.CoreMaterial)
                    b.CoreMaterial.color = Color.Lerp(b.DimColor, b.LitColor, pulse);
                if (b.HaloMaterial)
                    b.HaloMaterial.color = new Color(
                        b.LitColor.r, b.LitColor.g, b.LitColor.b,
                        Mathf.Lerp(0.06f, 0.85f, pulse));
                if (b.HaloTransform)
                {
                    float scale = b.BaseHaloSize * Mathf.Lerp(0.45f, 1.35f, pulse);
                    b.HaloTransform.localScale = new Vector3(scale, scale, 1f);
                    if (hasCam) b.HaloTransform.rotation = camRot;
                }
            }
        }

        static float EvaluateBeacon(float seconds, float rate, float phase, BeaconPattern pattern)
        {
            float t = (seconds * rate + phase) % 1f;
            if (t < 0f) t += 1f;
            switch (pattern)
            {
                case BeaconPattern.DoubleStrobe:
                    if (t < 0.08f) return Mathf.Sin(t / 0.08f * Mathf.PI);
                    if (t >= 0.15f && t < 0.23f) return Mathf.Sin((t - 0.15f) / 0.08f * Mathf.PI);
                    return 0.04f;
                case BeaconPattern.SlowWarning:
                    if (t < 0.22f) return Mathf.Sin(t / 0.22f * Mathf.PI);
                    return 0.05f;
                default: // ApproachPulse
                    float s = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f);
                    return 0.12f + 0.88f * s * s;
            }
        }

        static List<BeaconSpec> BuildBeaconSpecs()
        {
            var list = new List<BeaconSpec>(20);
            // 8 Outer-rim aviation beacons (staggered between billboards)
            for (int i = 0; i < 8; i++)
            {
                float a = (22.5f + i * 45f) * Mathf.Deg2Rad;
                bool isRed = (i % 2) == 0;
                list.Add(new BeaconSpec
                {
                    Position = new Vector3(623f * Mathf.Sin(a), 14f, -623f * Mathf.Cos(a)),
                    ColorHex = isRed ? "#ff2438" : "#ffaa1d",
                    CoreSize = 2.4f,
                    HaloSize = 20f,
                    Rate = 0.55f,
                    Phase = i * 0.125f,
                    Pattern = BeaconPattern.DoubleStrobe,
                    MastHeight = 13f,
                    MastDown = true
                });
            }
            // 4 Inner-rim approach beacons (between inner billboards)
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f) * Mathf.Deg2Rad;
                list.Add(new BeaconSpec
                {
                    Position = new Vector3(457f * Mathf.Sin(a), 12f, -457f * Mathf.Cos(a)),
                    ColorHex = "#6af4ff",
                    CoreSize = 2.0f,
                    HaloSize = 16f,
                    Rate = 0.70f,
                    Phase = i * 0.25f,
                    Pattern = BeaconPattern.ApproachPulse,
                    MastHeight = 11f,
                    MastDown = true
                });
            }
            // 4 Underside pylon warning beacons (below HUB_PARTS light caps at y = -54)
            for (int i = 0; i < 4; i++)
            {
                float a = (i * 90f) * Mathf.Deg2Rad;
                list.Add(new BeaconSpec
                {
                    Position = new Vector3(604f * Mathf.Sin(a), -59f, -604f * Mathf.Cos(a)),
                    ColorHex = "#ff2438",
                    CoreSize = 2.6f,
                    HaloSize = 22f,
                    Rate = 0.42f,
                    Phase = i * 0.25f + 0.1f,
                    Pattern = BeaconPattern.SlowWarning,
                    MastHeight = 4f,
                    MastDown = false
                });
            }
            // 2 Upper spire tip long-range strobes (above central spindle top at y = 1000)
            list.Add(new BeaconSpec
            {
                Position = new Vector3(0f, 1009f, 0f),
                ColorHex = "#ff2438",
                CoreSize = 3.8f,
                HaloSize = 36f,
                Rate = 0.48f,
                Phase = 0f,
                Pattern = BeaconPattern.DoubleStrobe,
                MastHeight = 12f,
                MastDown = true
            });
            list.Add(new BeaconSpec
            {
                Position = new Vector3(0f, 1024f, 0f),
                ColorHex = "#d8f8ff",
                CoreSize = 3.2f,
                HaloSize = 32f,
                Rate = 0.48f,
                Phase = 0.5f,
                Pattern = BeaconPattern.DoubleStrobe,
                MastHeight = 15f,
                MastDown = true
            });
            // 2 Lower spire tip long-range strobes (below central spindle bottom at y = -500)
            list.Add(new BeaconSpec
            {
                Position = new Vector3(0f, -509f, 0f),
                ColorHex = "#ff2438",
                CoreSize = 3.8f,
                HaloSize = 36f,
                Rate = 0.48f,
                Phase = 0.25f,
                Pattern = BeaconPattern.DoubleStrobe,
                MastHeight = 12f,
                MastDown = false
            });
            list.Add(new BeaconSpec
            {
                Position = new Vector3(0f, -524f, 0f),
                ColorHex = "#ffaa1d",
                CoreSize = 3.2f,
                HaloSize = 30f,
                Rate = 0.48f,
                Phase = 0.75f,
                Pattern = BeaconPattern.DoubleStrobe,
                MastHeight = 15f,
                MastDown = false
            });
            return list;
        }

        void BuildSign(
            SignSpec spec,
            Material frameMat,
            Material strutMat,
            Shader spriteShader,
            Shader haloShader,
            Shader glowShader,
            Texture2D radialHaloTex)
        {
            float rad = spec.AngleDeg * Mathf.Deg2Rad;
            Vector3 outward = new Vector3(Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
            Vector3 pos = outward * spec.Radius + new Vector3(0f, spec.Height, 0f);

            var signGo = new GameObject("NeonSign_" + spec.Headline);
            signGo.transform.SetParent(owner.transform, false);
            signGo.transform.localPosition = pos;
            // Local -Z points outward; local +Z points inward.
            signGo.transform.localRotation = Quaternion.LookRotation(-outward, Vector3.up);

            Color primary = OriginalArt.ColorOf(spec.PrimaryHex);
            Color accent = OriginalArt.ColorOf(spec.AccentHex);

            // Dark metallic backing box
            CreatePart(signGo.transform, "Backing", Vector3.zero,
                new Vector3(spec.Width + 1.4f, spec.SignHeight + 1.4f, 0.8f), frameMat, PrimitiveType.Cube);

            // Static-color glowing neon trim bars around frame (picked up by SelectiveBloom!)
            if (glowShader)
            {
                var trimMat = new Material(glowShader) { color = primary };
                ownedMaterials.Add(trimMat);
                float hw = spec.Width * 0.5f + 0.9f;
                float hh = spec.SignHeight * 0.5f + 0.9f;
                CreatePart(signGo.transform, "TrimTop", new Vector3(0f, hh, 0f),
                    new Vector3(spec.Width + 2.2f, 0.55f, 1.05f), trimMat, PrimitiveType.Cube);
                CreatePart(signGo.transform, "TrimBottom", new Vector3(0f, -hh, 0f),
                    new Vector3(spec.Width + 2.2f, 0.55f, 1.05f), trimMat, PrimitiveType.Cube);
                CreatePart(signGo.transform, "TrimLeft", new Vector3(-hw, 0f, 0f),
                    new Vector3(0.55f, spec.SignHeight + 2.2f, 1.05f), trimMat, PrimitiveType.Cube);
                CreatePart(signGo.transform, "TrimRight", new Vector3(hw, 0f, 0f),
                    new Vector3(0.55f, spec.SignHeight + 2.2f, 1.05f), trimMat, PrimitiveType.Cube);
            }

            // Procedural neon signboard texture (double-sided quads so readable from both sides)
            var tex = BuildSignTexture(spec.Headline, spec.Tagline, primary, accent, spec.Icon);
            ownedTextures.Add(tex);
            Material faceMat = null;
            if (spriteShader)
            {
                faceMat = new Material(spriteShader) { mainTexture = tex, color = Color.white };
                ownedMaterials.Add(faceMat);
                var front = CreatePart(signGo.transform, "FaceOutward", new Vector3(0f, 0f, -0.48f),
                    new Vector3(spec.Width, spec.SignHeight, 1f), faceMat, PrimitiveType.Quad);
                front.localRotation = Quaternion.identity;
                var back = CreatePart(signGo.transform, "FaceInward", new Vector3(0f, 0f, 0.48f),
                    new Vector3(spec.Width, spec.SignHeight, 1f), faceMat, PrimitiveType.Quad);
                back.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            // Soft additive neon ambient glow behind/around sign
            Material haloMat = null;
            Color baseHaloColor = new Color(primary.r, primary.g, primary.b, 0.20f);
            if (haloShader)
            {
                haloMat = new Material(haloShader) { mainTexture = radialHaloTex, color = baseHaloColor };
                ownedMaterials.Add(haloMat);
                var haloOut = CreatePart(signGo.transform, "GlowOutward", new Vector3(0f, 0f, -0.65f),
                    new Vector3(spec.Width * 1.45f, spec.SignHeight * 1.65f, 1f), haloMat, PrimitiveType.Quad);
                haloOut.localRotation = Quaternion.identity;
                var haloIn = CreatePart(signGo.transform, "GlowInward", new Vector3(0f, 0f, 0.65f),
                    new Vector3(spec.Width * 1.45f, spec.SignHeight * 1.65f, 1f), haloMat, PrimitiveType.Quad);
                haloIn.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            // Cantilever mounting struts connecting bottom of billboard back to the Hub rim
            float radialDelta = spec.Radius - spec.AnchorRadius; // positive for outer rim, negative for inner rim
            Vector3 anchorLocal = new Vector3(0f, -spec.Height - 2f, radialDelta);
            float strutSpanX = spec.Width * 0.34f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 topPt = new Vector3(side * strutSpanX, -spec.SignHeight * 0.5f - 0.4f, 0f);
                Vector3 botPt = new Vector3(side * strutSpanX, anchorLocal.y, anchorLocal.z);
                Vector3 diff = botPt - topPt;
                float len = diff.magnitude;
                var strut = CreatePart(signGo.transform, "Strut", (topPt + botPt) * 0.5f,
                    new Vector3(1.1f, len, 1.1f), strutMat, PrimitiveType.Cube);
                if (len > 0.001f)
                    strut.localRotation = Quaternion.FromToRotation(Vector3.up, diff / len);
            }

            signRuntimes.Add(new SignRuntime
            {
                FaceMaterial = faceMat,
                HaloMaterial = haloMat,
                BaseHaloColor = baseHaloColor,
                Phase = spec.FlickerSeed * 1.3f,
                Seed = spec.FlickerSeed
            });
        }

        void BuildBeacon(
            BeaconSpec spec,
            int index,
            Material strutMat,
            Shader coreShader,
            Shader haloShader,
            Texture2D radialHaloTex)
        {
            var go = new GameObject("HubBeacon_" + index);
            go.transform.SetParent(owner.transform, false);
            go.transform.localPosition = spec.Position;

            if (spec.MastHeight > 0.1f)
            {
                float dir = spec.MastDown ? -1f : 1f;
                CreatePart(go.transform, "Mast", new Vector3(0f, dir * spec.MastHeight * 0.5f, 0f),
                    new Vector3(0.75f, spec.MastHeight, 0.75f), strutMat, PrimitiveType.Cube);
            }

            Color lit = OriginalArt.ColorOf(spec.ColorHex);
            Color dim = lit * 0.16f;
            dim.a = 1f;

            Material coreMat = null;
            if (coreShader)
            {
                coreMat = new Material(coreShader) { color = lit };
                ownedMaterials.Add(coreMat);
                CreatePart(go.transform, "Core", Vector3.zero,
                    Vector3.one * spec.CoreSize, coreMat, PrimitiveType.Sphere);
            }

            Material haloMat = null;
            Transform haloTransform = null;
            if (haloShader)
            {
                haloMat = new Material(haloShader) { mainTexture = radialHaloTex, color = lit };
                ownedMaterials.Add(haloMat);
                haloTransform = CreatePart(go.transform, "Halo", Vector3.zero,
                    new Vector3(spec.HaloSize, spec.HaloSize, 1f), haloMat, PrimitiveType.Quad);
            }

            beaconRuntimes.Add(new BeaconRuntime
            {
                CoreMaterial = coreMat,
                HaloMaterial = haloMat,
                HaloTransform = haloTransform,
                LitColor = lit,
                DimColor = dim,
                BaseHaloSize = spec.HaloSize,
                Rate = spec.Rate,
                Phase = spec.Phase,
                Pattern = spec.Pattern
            });
        }

        Material MakeLitMaterial(string hex, float metal, float rough)
        {
            var m = new Material(OriginalArt.Lit);
            m.color = OriginalArt.ColorOf(hex);
            m.SetFloat("_Metalness", metal);
            m.SetFloat("_Roughness", rough);
            ownedMaterials.Add(m);
            return m;
        }

        static Transform CreatePart(
            Transform parent,
            string name,
            Vector3 localPos,
            Vector3 localScale,
            Material material,
            PrimitiveType primitive)
        {
            var obj = GameObject.CreatePrimitive(primitive);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPos;
            obj.transform.localScale = localScale;
            var collider = obj.GetComponent<Collider>();
            if (collider) { collider.enabled = false; OwnedUnityResources.Release(collider); }
            var renderer = obj.GetComponent<MeshRenderer>();
            if (renderer)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return obj.transform;
        }

        static Texture2D BuildRadialHaloTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "HubBeaconRadialHalo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    // Hot core + smooth exponential falloff
                    float glow = Mathf.Pow(a, 2.2f) * 0.85f + Mathf.Pow(a, 6f) * 0.55f;
                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(glow * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        static Texture2D BuildSignTexture(
            string headline,
            string tagline,
            Color primary,
            Color accent,
            IconKind icon)
        {
            var tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, true)
            {
                name = "HubNeonSign_" + headline,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
                mipMapBias = -0.6f
            };
            var buf = new Color[TexW * TexH];

            // 1. Dark cyber-industrial background with subtle gradient + scanlines
            Color bgTop = new Color(0.035f, 0.055f, 0.11f, 1f);
            Color bgBot = new Color(0.02f, 0.025f, 0.06f, 1f);
            for (int y = 0; y < TexH; y++)
            {
                float t = y / (float)(TexH - 1);
                Color rowCol = Color.Lerp(bgBot, bgTop, t);
                if ((y & 3) == 0) rowCol *= 0.82f;
                rowCol.a = 1f;
                int rowOff = y * TexW;
                for (int x = 0; x < TexW; x++)
                    buf[rowOff + x] = rowCol;
            }

            // 2. Outer glowing neon border + soft bleed
            DrawGlowRect(buf, 5, 5, TexW - 10, TexH - 10, 3, primary, 5);
            // Subtle inner accent corner ticks
            FillRectAdd(buf, 12, TexH - 15, 18, 2, accent * 0.65f);
            FillRectAdd(buf, TexW - 30, 13, 18, 2, accent * 0.65f);

            // 3. Left emblem badge + icon
            DrawGlowRect(buf, 16, 22, 46, 68, 2, accent, 3);
            DrawIcon(buf, icon, 21, 30, 36, 52, primary, accent);

            // 4. Headline (bold glowing neon text)
            int textLeft = 72;
            int availW = TexW - textLeft - 14;
            int headScale = headline.Length <= 9 ? 4 : 3;
            int headW = MeasureText(headline, headScale);
            int headX = textLeft + Mathf.Max(0, (availW - headW) / 2);
            int headTopY = TexH - 22;
            DrawNeonText(buf, headline, headX, headTopY, headScale, primary, true);

            // 5. Glowing horizontal divider bar
            int divY = 44;
            FillRectAdd(buf, textLeft + 4, divY, availW - 8, 2, accent * 0.85f);
            FillRectAdd(buf, textLeft + 4, divY - 1, availW - 8, 4, accent * 0.25f);

            // 6. Subtitle tagline
            int tagScale = 2;
            int tagW = MeasureText(tagline, tagScale);
            int tagX = textLeft + Mathf.Max(0, (availW - tagW) / 2);
            int tagTopY = 35;
            DrawNeonText(buf, tagline, tagX, tagTopY, tagScale, accent, false);

            var outPixels = new Color32[buf.Length];
            for (int i = 0; i < buf.Length; i++)
            {
                var c = buf[i];
                outPixels[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                    255);
            }
            tex.SetPixels32(outPixels);
            tex.Apply(true, false);
            return tex;
        }

        static void AddPixel(Color[] buf, int x, int y, Color add)
        {
            if (x < 0 || x >= TexW || y < 0 || y >= TexH) return;
            int idx = y * TexW + x;
            var c = buf[idx];
            buf[idx] = new Color(
                Mathf.Min(1f, c.r + add.r),
                Mathf.Min(1f, c.g + add.g),
                Mathf.Min(1f, c.b + add.b),
                1f);
        }

        static void FillRectAdd(Color[] buf, int x, int y, int w, int h, Color add)
        {
            int x0 = Mathf.Max(0, x), y0 = Mathf.Max(0, y);
            int x1 = Mathf.Min(TexW, x + w), y1 = Mathf.Min(TexH, y + h);
            for (int py = y0; py < y1; py++)
            {
                int row = py * TexW;
                for (int px = x0; px < x1; px++)
                {
                    var c = buf[row + px];
                    buf[row + px] = new Color(
                        Mathf.Min(1f, c.r + add.r),
                        Mathf.Min(1f, c.g + add.g),
                        Mathf.Min(1f, c.b + add.b),
                        1f);
                }
            }
        }

        static void DrawGlowRect(Color[] buf, int x, int y, int w, int h, int thickness, Color col, int glowRadius)
        {
            // Soft outer glow
            for (int r = glowRadius; r >= 1; r--)
            {
                float falloff = (1f - r / (float)(glowRadius + 1)) * 0.22f;
                Color g = col * falloff;
                FillRectAdd(buf, x - r, y - r, w + r * 2, thickness + r * 2, g);
                FillRectAdd(buf, x - r, y + h - thickness - r, w + r * 2, thickness + r * 2, g);
                FillRectAdd(buf, x - r, y, thickness + r * 2, h, g);
                FillRectAdd(buf, x + w - thickness - r, y, thickness + r * 2, h, g);
            }
            // Bright neon tube core (slightly white-hot center)
            Color core = Color.Lerp(col, Color.white, 0.35f);
            FillRectAdd(buf, x, y, w, thickness, core);
            FillRectAdd(buf, x, y + h - thickness, w, thickness, core);
            FillRectAdd(buf, x, y, thickness, h, core);
            FillRectAdd(buf, x + w - thickness, y, thickness, h, core);
        }

        static void DrawIcon(Color[] buf, IconKind icon, int x, int y, int w, int h, Color primary, Color accent)
        {
            Color hot = Color.Lerp(primary, Color.white, 0.3f);
            Color glow = primary * 0.35f;
            int cx = x + w / 2;
            int cy = y + h / 2;
            switch (icon)
            {
                case IconKind.FuelDrop:
                    // Droplet silhouette
                    for (int dy = -16; dy <= 18; dy++)
                    {
                        float t = (dy + 16f) / 34f; // 0 bottom, 1 top
                        int halfW = t < 0.45f
                            ? Mathf.RoundToInt(11f * Mathf.Sin(t / 0.45f * Mathf.PI * 0.5f))
                            : Mathf.RoundToInt(11f * (1f - (t - 0.45f) / 0.55f));
                        FillRectAdd(buf, cx - halfW - 2, cy + dy, (halfW + 2) * 2, 1, glow);
                        FillRectAdd(buf, cx - halfW, cy + dy, halfW * 2, 1, hot);
                    }
                    break;
                case IconKind.Bolt:
                    // Lightning bolt
                    for (int i = 0; i < 16; i++)
                        FillRectAdd(buf, cx - 2 + (15 - i) / 2, cy + 2 + i, 8, 2, hot);
                    FillRectAdd(buf, cx - 8, cy, 18, 4, accent);
                    for (int i = 0; i < 16; i++)
                        FillRectAdd(buf, cx - 6 + (15 - i) / 2, cy - 16 + i, 8, 2, hot);
                    break;
                case IconKind.Cross:
                    // Repair cross
                    FillRectAdd(buf, cx - 14, cy - 6, 28, 12, glow);
                    FillRectAdd(buf, cx - 6, cy - 14, 12, 28, glow);
                    FillRectAdd(buf, cx - 12, cy - 4, 24, 8, hot);
                    FillRectAdd(buf, cx - 4, cy - 12, 8, 24, hot);
                    break;
                case IconKind.Mug:
                    // Energy mug + steam
                    FillRectAdd(buf, cx - 10, cy - 14, 18, 22, hot);
                    FillRectAdd(buf, cx + 8, cy - 8, 5, 10, accent);
                    FillRectAdd(buf, cx - 6, cy + 11, 3, 7, accent);
                    FillRectAdd(buf, cx + 1, cy + 12, 3, 8, accent);
                    break;
                case IconKind.Wrench:
                    // Diagonal wrench bar + jaw
                    for (int i = -14; i <= 14; i++)
                        FillRectAdd(buf, cx + i - 3, cy + i - 3, 6, 6, hot);
                    FillRectAdd(buf, cx + 6, cy + 8, 10, 10, accent);
                    FillRectAdd(buf, cx - 14, cy - 16, 10, 10, accent);
                    break;
                case IconKind.Battery:
                    // Power cell with 3 glowing charge bars
                    DrawGlowRect(buf, cx - 11, cy - 16, 22, 30, 2, primary, 2);
                    FillRectAdd(buf, cx - 5, cy + 14, 10, 4, primary);
                    FillRectAdd(buf, cx - 7, cy - 11, 14, 5, accent);
                    FillRectAdd(buf, cx - 7, cy - 3, 14, 5, accent);
                    FillRectAdd(buf, cx - 7, cy + 5, 14, 5, hot);
                    break;
                case IconKind.Can:
                    // Soda can with diagonal stripe
                    DrawGlowRect(buf, cx - 10, cy - 16, 20, 32, 2, primary, 2);
                    FillRectAdd(buf, cx - 8, cy - 4, 16, 8, accent);
                    FillRectAdd(buf, cx - 6, cy + 16, 12, 2, hot);
                    break;
                case IconKind.Crystal:
                    // Cryo diamond
                    for (int dy = -16; dy <= 16; dy++)
                    {
                        int hw = 13 - Mathf.Abs(dy) * 13 / 17;
                        FillRectAdd(buf, cx - hw, cy + dy, hw * 2 + 1, 1, Mathf.Abs(dy) < 5 ? accent : hot);
                    }
                    break;
                case IconKind.Gear:
                    // Industrial gear ring + spokes
                    DrawGlowRect(buf, cx - 10, cy - 10, 20, 20, 4, hot, 2);
                    FillRectAdd(buf, cx - 3, cy - 16, 6, 32, accent);
                    FillRectAdd(buf, cx - 16, cy - 3, 32, 6, accent);
                    break;
                case IconKind.Spark:
                    // 4-point neon star/spark
                    for (int d = -16; d <= 16; d++)
                    {
                        int t = Mathf.Max(1, (16 - Mathf.Abs(d)) / 3);
                        FillRectAdd(buf, cx - t, cy + d, t * 2, 1, hot);
                        FillRectAdd(buf, cx + d, cy - t, 1, t * 2, hot);
                    }
                    FillRectAdd(buf, cx - 4, cy - 4, 8, 8, accent);
                    break;
            }
        }

        static int MeasureText(string text, int scale)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return text.Length * 6 * scale - scale;
        }

        static void DrawNeonText(Color[] buf, string text, int startX, int topY, int scale, Color col, bool strongGlow)
        {
            Color core = Color.Lerp(col, Color.white, strongGlow ? 0.42f : 0.28f);
            Color glow = col * (strongGlow ? 0.30f : 0.20f);
            int pad = strongGlow ? 2 : 1;
            int cursorX = startX;
            for (int i = 0; i < text.Length; i++)
            {
                byte[] rows = Glyph(text[i]);
                if (rows != null)
                {
                    for (int r = 0; r < 7; r++)
                    {
                        byte bits = rows[r];
                        int py = topY - (r + 1) * scale;
                        for (int c = 0; c < 5; c++)
                        {
                            if ((bits & (1 << (4 - c))) == 0) continue;
                            int px = cursorX + c * scale;
                            FillRectAdd(buf, px - pad, py - pad, scale + pad * 2, scale + pad * 2, glow);
                            FillRectAdd(buf, px, py, scale, scale, core);
                        }
                    }
                }
                cursorX += 6 * scale;
            }
        }

        static byte[] Glyph(char ch)
        {
            switch (char.ToUpperInvariant(ch))
            {
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'G': return new byte[] { 0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'J': return new byte[] { 0x07, 0x02, 0x02, 0x02, 0x12, 0x12, 0x0C };
                case 'K': return new byte[] { 0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11 };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'M': return new byte[] { 0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11 };
                case 'N': return new byte[] { 0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11 };
                case 'O': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'P': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10 };
                case 'Q': return new byte[] { 0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'S': return new byte[] { 0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case 'V': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04 };
                case 'W': return new byte[] { 0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11 };
                case 'X': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11 };
                case 'Y': return new byte[] { 0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04 };
                case 'Z': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F };
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F };
                case '3': return new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x0E, 0x10, 0x1E, 0x11, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x01, 0x0E };
                case '-': return new byte[] { 0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00 };
                case '&': return new byte[] { 0x0C, 0x12, 0x14, 0x08, 0x15, 0x12, 0x0D };
                case '+': return new byte[] { 0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00 };
                case '!': return new byte[] { 0x04, 0x04, 0x04, 0x04, 0x04, 0x00, 0x04 };
                default: return null;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (owner)
            {
                owner.SetActive(false);
                OwnedUnityResources.Release(owner);
            }
            for (int i = 0; i < ownedMaterials.Count; i++)
                if (ownedMaterials[i]) OwnedUnityResources.Release(ownedMaterials[i]);
            ownedMaterials.Clear();
            for (int i = 0; i < ownedTextures.Count; i++)
                if (ownedTextures[i]) OwnedUnityResources.Release(ownedTextures[i]);
            ownedTextures.Clear();
            signRuntimes.Clear();
            beaconRuntimes.Clear();
        }
    }
}
