using System;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // _partB.js buildBeacons/updBeacons/FX. Static positions from shared.js;
    // all ownership/progress/contested facts must come from current Node bc().
    // No trigger, collider, local capture or score writer exists in this view.
    public sealed class ArenaBeaconView : IDisposable
    {
        readonly GameObject root;
        readonly GameObject[] beacons = new GameObject[3];
        readonly Transform[] rings = new Transform[3], cores = new Transform[3], glows = new Transform[3];
        readonly Renderer[,] renderers = new Renderer[3, 4];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Material alphaMaterial, coreMaterial, glowMaterial;
        readonly Mesh sphere, torus, cube, quad;
        double elapsed;
        bool disposed, active;

        static Color ColorOf(string source)
        {
            if (!ColorUtility.TryParseHtmlString(source, out var color))
                throw new InvalidOperationException("Invalid source beacon palette");
            return color;
        }

        static Mesh Surface(int major, int minor, float radius, float tube, bool sphere)
        {
            // Original sphere: 32 x 16, radius 70. Original torus: 64 x 6,
            // radius 70, tube .8. Positions are Unity X/Z-flipped source units.
            var positions = new Vector3[(major + 1) * (minor + 1)];
            var uv = new Vector2[positions.Length];
            var triangles = new int[major * minor * 6];
            for (int a = 0; a <= major; a++)
                for (int b = 0; b <= minor; b++)
                {
                    double u = a * 2 * Math.PI / major, v = b * (sphere ? Math.PI : 2 * Math.PI) / minor;
                    int k = a * (minor + 1) + b;
                    positions[k] = sphere
                        ? new Vector3((float)(radius * Math.Sin(v) * Math.Cos(u)),
                            (float)(radius * Math.Cos(v)), (float)(radius * Math.Sin(v) * Math.Sin(u)))
                        : new Vector3((float)((radius + tube * Math.Cos(v)) * Math.Cos(u)),
                            (float)(tube * Math.Sin(v)), (float)((radius + tube * Math.Cos(v)) * Math.Sin(u)));
                    uv[k] = new Vector2((float)a / major, (float)b / minor);
                }
            int n = 0;
            for (int a = 0; a < major; a++)
                for (int b = 0; b < minor; b++)
                {
                    int i = a * (minor + 1) + b, j = i + minor + 1;
                    triangles[n++] = i; triangles[n++] = i + 1; triangles[n++] = j;
                    triangles[n++] = j; triangles[n++] = i + 1; triangles[n++] = j + 1;
                }
            var mesh = new Mesh { name = sphere ? "Original beacon sphere" : "Original beacon torus" };
            var colors = new Color[positions.Length];
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            mesh.vertices = positions; mesh.colors = colors; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh Cube()
        {
            var mesh = new Mesh { name = "Original beacon core" };
            mesh.vertices = new[]
            {
                new Vector3(-2,-2,-2), new Vector3(-2,-2,2), new Vector3(-2,2,-2), new Vector3(-2,2,2),
                new Vector3(2,-2,-2), new Vector3(2,-2,2), new Vector3(2,2,-2), new Vector3(2,2,2),
            };
            // Clockwise outward faces for opaque Cull Back core material.
            mesh.triangles = new[]
            {
                0,1,2, 1,3,2, 4,6,5, 5,6,7, 0,4,1, 1,4,5,
                2,3,6, 3,7,6, 0,2,4, 2,6,4, 1,5,3, 3,5,7,
            };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white,
                Color.white, Color.white, Color.white, Color.white };
            mesh.RecalculateBounds(); return mesh;
        }

        static Mesh GlowQuad()
        {
            var mesh = new Mesh { name = "Original beacon glow sprite" };
            mesh.vertices = new[] { new Vector3(-20,-20), new Vector3(20,-20), new Vector3(-20,20), new Vector3(20,20) };
            mesh.uv = new[] { new Vector2(0,0), new Vector2(1,0), new Vector2(0,1), new Vector2(1,1) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0,2,1, 1,2,3 };
            mesh.RecalculateBounds(); return mesh;
        }

        Renderer Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        public ArenaBeaconView(Transform parent)
        {
            root = new GameObject("Original domination beacons (noncolliding)");
            root.SetActive(false);
            try
            {
                root.transform.SetParent(parent, false);
                var alphaShader = Shader.Find("QUB3/FishingLine");
                var coreShader = Shader.Find("QUB3/FishingBasic");
                var glowShader = Shader.Find("QUB3/ShipFxAdditive");
                if (!alphaShader || !coreShader || !glowShader)
                    throw new InvalidOperationException("Missing shipping beacon shader");
                alphaMaterial = new Material(alphaShader) { name = "Original arena beacon alpha (owned)" };
                coreMaterial = new Material(coreShader) { name = "Original arena beacon core (owned)" };
                glowMaterial = new Material(glowShader) { name = "Original arena beacon glow (owned)" };
                glowMaterial.SetFloat("_Radial", 1f);
                sphere = Surface(32, 16, 70, 0, true);
                torus = Surface(64, 6, 70, .8f, false);
                cube = Cube();
                quad = GlowQuad();
                for (int i = 0; i < 3; i++)
                {
                    beacons[i] = new GameObject("Beacon " + ArenaPresentation.Names[i]);
                    beacons[i].transform.SetParent(root.transform, false);
                    renderers[i, 0] = Part(beacons[i].transform, "Capture zone", sphere, alphaMaterial);
                    renderers[i, 1] = Part(beacons[i].transform, "Capture ring", torus, alphaMaterial);
                    renderers[i, 2] = Part(beacons[i].transform, "Capture core", cube, coreMaterial);
                    renderers[i, 3] = Part(beacons[i].transform, "Capture glow", quad, glowMaterial);
                    rings[i] = renderers[i, 1].transform;
                    cores[i] = renderers[i, 2].transform;
                    glows[i] = renderers[i, 3].transform;
                    beacons[i].SetActive(false); // Never flash an unaccepted neutral beacon.
                }
                root.SetActive(true);
            }
            catch { Dispose(); throw; }
        }

        public void Tick(Game game, Vector3 origin, Camera camera, double dt)
        {
            if (disposed || !root) return;
            var state = game?.Matches;
            bool admitted = game != null && game.Generation == game.Session.Generation
                && ArenaPresentation.CanShow(state, game.Generation, game.WorldEpoch,
                    game.MatchMid, game.Sector, game.Session.Connected, game.Playing,
                    game.World.Ready, false) && state.Mode == "dom"
                && state.Beacons != null && state.Beacons.Count == 3;
            if (active != admitted)
            {
                active = admitted;
                for (int i = 0; i < 3; i++) beacons[i].SetActive(admitted);
            }
            if (!admitted) return;
            elapsed += Math.Max(0, Math.Min(.1, dt)); // browser RAF frame presentation only
            for (int i = 0; i < 3; i++)
            {
                var b = state.Beacons[i];
                beacons[i].transform.position = WorldView.Position(ArenaPresentation.Positions[i]) - origin;
                var color = ColorOf(ArenaPresentation.Look(b, state.Team));
                float pulse = b.State == 2 ? .5f + .5f * (float)Math.Sin(elapsed * 5) : 0;
                for (int j = 0; j < 4; j++)
                {
                    block.Clear();
                    if (j == 0)
                        block.SetColor("_Color", new Color(color.r, color.g, color.b, .05f + pulse * .1f));
                    else if (j == 1)
                        block.SetColor("_Color", new Color(color.r, color.g, color.b, .5f + pulse * .45f));
                    else if (j == 2)
                        block.SetColor("_Color", color);
                    else
                        block.SetColor("_Tint", color);
                    renderers[i, j].SetPropertyBlock(block);
                }
                rings[i].localRotation = Quaternion.Euler(0, (float)(elapsed * .3 * Mathf.Rad2Deg), 0);
                cores[i].localRotation = Quaternion.Euler((float)(elapsed * .6 * Mathf.Rad2Deg),
                    (float)(elapsed * Mathf.Rad2Deg), 0);
                glows[i].localScale = Vector3.one * (1 + pulse * .25f);
                if (camera) glows[i].rotation = camera.transform.rotation;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root) root.SetActive(false);
            OwnedUnityResources.Release(root);
            OwnedUnityResources.Release(sphere);
            OwnedUnityResources.Release(torus);
            OwnedUnityResources.Release(cube);
            OwnedUnityResources.Release(quad);
            OwnedUnityResources.Release(alphaMaterial);
            OwnedUnityResources.Release(coreMaterial);
            OwnedUnityResources.Release(glowMaterial);
        }
    }
}
