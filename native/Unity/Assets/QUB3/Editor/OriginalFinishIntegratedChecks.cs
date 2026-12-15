// Editor-only: compare the actual default-on WorldView-owned derived mesh with
// independently cloned, cached OriginalArt source meshes. The existing pinned
// SectorActorChecks.CheckGeometry runs unchanged on the original/off path.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    internal static class OriginalFinishIntegratedChecks
    {
        static void Require(bool ok, string why)
        {
            if (!ok) throw new Exception("Original finish integration: " + why);
        }
        static void Reject(Action test, string why)
        {
            try { test(); }
            catch (Exception e)
            {
                Require(e.Message.Contains("Original finish integration: " + why),
                    "negative failed for wrong reason: " + e.Message);
                return;
            }
            throw new Exception("Original finish integration: negative accepted: " + why);
        }
        static MeshFilter Body(GameObject model)
        {
            foreach (Transform child in model.transform)
                if (child.name.EndsWith(" body", StringComparison.Ordinal))
                    return child.GetComponent<MeshFilter>();
            throw new Exception("Original finish integration: missing original body child");
        }
        static void Same(Vector3 a, Vector3 b, string what) => Require(a.Equals(b), what);
        static void Same(Color a, Color b, string what) => Require(a.Equals(b), what);
        static void Float(float a, float b, string what) => Require(a == b, what);
        static V3 Source(Vector3 a) => new V3(a.x, a.y, -a.z);
        // Full source-template snapshot captured BEFORE the first enhanced draw:
        // two post-draw clones alone could agree even if their shared template
        // had been overwritten. Positions/normals/colours/order/material are
        // compared by value to this pre-binding baseline, not a mesh marker.
        internal sealed class SourceSnapshot
        {
            readonly Mesh mesh;
            readonly Vector3[] vertices, normals;
            readonly Color[] colors;
            readonly int[] triangles;
            readonly Bounds bounds;
            readonly Material material;
            internal SourceSnapshot(JObject loadout, int stage, string team)
            {
                var model = OriginalArt.Ship(loadout, stage, null, OriginalArt.ColorOf(team));
                try
                {
                    var body = Body(model);
                    mesh = body.sharedMesh;
                    material = body.GetComponent<MeshRenderer>().sharedMaterial;
                    Require(mesh && material == OriginalArt.Lit && mesh.subMeshCount == 1,
                        "pre-draw original template source");
                    vertices = mesh.vertices; normals = mesh.normals; colors = mesh.colors;
                    triangles = mesh.GetTriangles(0); bounds = mesh.bounds;
                }
                finally { UnityEngine.Object.DestroyImmediate(model); }
            }
            internal void Verify()
            {
                Require(mesh && material == OriginalArt.Lit && mesh.subMeshCount == 1,
                    "source template identity/material unchanged");
                var v = mesh.vertices; var n = mesh.normals; var c = mesh.colors;
                var t = mesh.GetTriangles(0);
                Require(v.Length == vertices.Length && n.Length == normals.Length
                    && c.Length == colors.Length && t.Length == triangles.Length,
                    "source template layout unchanged");
                for (int i = 0; i < v.Length; i++)
                {
                    Same(v[i], vertices[i], "source template position " + i);
                    Same(n[i], normals[i], "source template normal " + i);
                    Same(c[i], colors[i], "source template colour " + i);
                }
                for (int i = 0; i < t.Length; i++) Require(t[i] == triangles[i],
                    "source template winding " + i);
                Same(mesh.bounds.center, bounds.center, "source template bounds center");
                Same(mesh.bounds.size, bounds.size, "source template bounds size");
            }
        }
        internal static SourceSnapshot Capture(JObject expected, int stage) =>
            new SourceSnapshot((JObject)expected["lo"], stage, (string)expected["teamColor"]);
        static void Compare(Mesh actual, Mesh original, JObject loadout, int stage)
        {
            Require(actual && original && actual != original, "private mesh identity");
            var catalog = OriginalArt.Catalog;
            string hull = (string)loadout["hull"];
            Require(OriginalVoxelCavity.TryCells(catalog, hull, stage, out var cells), "original voxel occupancy");
            int paint = (int?)loadout["paint"] ?? 0, trim = (int?)loadout["trim"] ?? 6;
            Require(OriginalFinishSurfacePolicy.TryPaint(catalog, paint, out _)
                && OriginalFinishSurfacePolicy.TryPaint(catalog, trim, out _), "source paints");
            bool custom = catalog["paints"][paint] is JArray p && p.Count > 2 && p[2]?.Type == JTokenType.String
                || catalog["paints"][trim] is JArray t && t.Count > 2 && t[2]?.Type == JTokenType.String;
            bool trimCustom = catalog["paints"][trim] is JArray tr && tr.Count > 2 && tr[2]?.Type == JTokenType.String;
            int groups = custom ? 4 : 3;
            Require(original.subMeshCount == 1 && actual.subMeshCount == groups, "source finish submesh groups");
            var ov = original.vertices; var av = actual.vertices;
            var on = original.normals; var an = actual.normals;
            var oc = original.colors; var ac = actual.colors;
            var ao = actual.uv2;
            var sourceTris = original.GetTriangles(0);
            Require(ov.Length > 0 && ov.Length % 6 == 0 && on.Length == ov.Length
                && oc.Length == ov.Length && sourceTris.Length == ov.Length, "source face layout");
            Require(av.Length == ov.Length && an.Length == ov.Length && ac.Length == ov.Length
                && ao.Length == ov.Length, "derived face layout");
            var grouped = new int[groups][]; var offsets = new int[groups];
            for (int g = 0; g < groups; g++) grouped[g] = actual.GetTriangles(g);
            double voxel = (double)catalog["voxelSize"];
            for (int f = 0; f < ov.Length; f += 6)
            {
                // Derive each expected material group from the *source voxel*
                // occupancy, never from an untrusted derived-mesh label or marker.
                var normal = Source(on[f]);
                int nx = (int)Math.Round(normal.X), ny = (int)Math.Round(normal.Y), nz = (int)Math.Round(normal.Z);
                Require(Math.Abs(nx) + Math.Abs(ny) + Math.Abs(nz) == 1, "source face normal");
                V3 center = new V3();
                for (int j = 0; j < 6; j++) center += Source(ov[f + j]);
                center = center / 6;
                int x = (int)Math.Round(center.X / voxel + .5 - nx * .5),
                    y = (int)Math.Round(center.Y / voxel + .5 - ny * .5),
                    z = (int)Math.Round(center.Z / voxel + .5 - nz * .5);
                Require(cells.TryGetValue((x,y,z), out var cell)
                    && !cells.ContainsKey((x+nx,y+ny,z+nz)), "source face occupancy");
                int group = OriginalFinishSurfacePolicy.Group(cell.Shade, custom, trimCustom);
                Require(group >= 0 && group < groups, "source shade group");
                int ux = nx != 0 ? 0 : 1, uy = nx != 0 ? 1 : 0, uz = 0;
                int wx = ny * uz - nz * uy, wy = nz * ux - nx * uz, wz = nx * uy - ny * ux;
                for (int j = 0; j < 6; j++)
                {
                    int i = f + j;
                    Same(av[i], ov[i], "source vertex position " + i);
                    Same(an[i], on[i], "source vertex normal " + i);
                    var color = oc[i];
                    if (group == 1) color = new Color(color.r * .6f + .52f * .4f,
                        color.g * .6f + .58f * .4f, color.b * .6f + .64f * .4f, color.a);
                    Same(ac[i], color, "source vertex color " + i);
                    V3 v = Source(ov[i]);
                    double dx = v.X / voxel + .5 - x - nx * .5,
                        dy = v.Y / voxel + .5 - y - ny * .5,
                        dz = v.Z / voxel + .5 - z - nz * .5;
                    int a = dx * ux + dy * uy + dz * uz >= 0 ? 1 : -1,
                        b = dx * wx + dy * wy + dz * wz >= 0 ? 1 : -1;
                    double cavity = OriginalVoxelCavity.Corner(cells, x,y,z,nx,ny,nz,ux,uy,uz,wx,wy,wz,a,b);
                    Float(ao[i].x, (float)cavity, "source cavity " + i);
                    Float(ao[i].y, 0, "source cavity Y " + i);
                    Require(offsets[group] < grouped[group].Length
                        && sourceTris[i] == grouped[group][offsets[group]++],
                        "triangle winding/group coverage " + i);
                }
            }
            int total = 0;
            for (int g = 0; g < groups; g++)
            {
                Require(offsets[g] == grouped[g].Length, "triangle coverage nonduplicate group " + g);
                total += offsets[g];
            }
            Require(total == sourceTris.Length && actual.triangles.Length == total,
                "triangle coverage complete");
            Same(actual.bounds.center, original.bounds.center, "source bounds center");
            Same(actual.bounds.size, original.bounds.size, "source bounds size");
        }
        static void Style(Material material, OriginalFinishSurfacePolicy.Surface policy, bool detail, Texture env)
        {
            Require(material && material.shader && material.shader.name == "QUB3/OriginalEnhancedFinish",
                "enhanced finish shader bound");
            Float(material.GetFloat("_Metalness"), (float)policy.Metalness, "metalness policy");
            Float(material.GetFloat("_Roughness"), (float)policy.Roughness, "roughness policy");
            Float(material.GetFloat("_Clearcoat"), (float)policy.Clearcoat, "clearcoat policy");
            Float(material.GetFloat("_CoatRoughness"), (float)policy.CoatRoughness, "coat roughness policy");
            Float(material.GetFloat("_EnvIntensity"),
                (float)(policy.Environment * OriginalFinishSurfacePolicy.SceneEnvironmentIntensity), "environment policy");
            Float(material.GetFloat("_GrainScale"), (float)policy.Grain, "grain policy");
            Float(material.GetFloat("_Detail"), detail ? 1 : 0, "actual material detail consumer");
            Require(material.GetTexture("_Environment") == env, "shared finish environment");
        }
        // Retire intentionally clears Mesh but retains the old component on the
        // SAME model. A later detail rebuild adds a new owner; GetComponent
        // returns the stale first marker. Only one LIVE claim for the bound
        // body is allowed; cleared markers do not authorize/skips geometry.
        internal static OwnedOriginalFinishMesh CurrentOwner(GameObject model, Mesh bodyMesh)
        {
            Require(model && bodyMesh, "missing body for finish ownership");
            OwnedOriginalFinishMesh match = null;
            foreach (var owner in model.GetComponents<OwnedOriginalFinishMesh>())
            {
                if (!owner.Mesh) continue; // retired on this model, never a bypass
                Require(owner.Mesh == bodyMesh, "foreign live finish owner mesh");
                Require(match == null, "duplicate live finish owner claims");
                match = owner;
            }
            Require(match, "missing live finish owner");
            return match;
        }
        public static void OwnershipNegatives(SectorActorVisual actor, JObject expected)
        {
            var body = Body(actor.Model);
            var mesh = body.sharedMesh;
            var live = CurrentOwner(actor.Model, mesh);
            live.Mesh = null;
            try { Reject(() => Check(actor, expected, 0, true), "missing live finish owner"); }
            finally { live.Mesh = mesh; } // do not release the private mesh
            var duplicate = actor.Model.AddComponent<OwnedOriginalFinishMesh>();
            try
            {
                duplicate.Mesh = mesh;
                Reject(() => Check(actor, expected, 0, true), "duplicate live finish owner claims");
            }
            finally { duplicate.Mesh = null; UnityEngine.Object.DestroyImmediate(duplicate); }
            var foreign = UnityEngine.Object.Instantiate(mesh);
            var other = actor.Model.AddComponent<OwnedOriginalFinishMesh>();
            try
            {
                other.Mesh = foreign;
                Reject(() => Check(actor, expected, 0, true), "foreign live finish owner mesh");
            }
            finally
            {
                other.Mesh = null; UnityEngine.Object.DestroyImmediate(other);
                OwnedUnityResources.Release(foreign);
            }
            Require(CurrentOwner(actor.Model, mesh) == live,
                "malformed ownership negatives disturbed the real binding");
            Check(actor, expected, 0, true); // full comparator is still mandatory
        }
        public static Mesh Check(SectorActorVisual actor, JObject expected, int stage, bool detail)
        {
            Require(actor && !actor.Capital && actor.Model && expected != null, "actual ordinary actor");
            var loadout = (JObject)expected["lo"];
            Require((string)loadout["hull"] != null && Body(actor.Model).name == (string)loadout["hull"] + " body",
                "actual source hull model");
            var body = Body(actor.Model);
            var renderer = body.GetComponent<MeshRenderer>();
            Require(body && renderer && body.sharedMesh,
                "default-on actual derived body binding");
            CurrentOwner(actor.Model, body.sharedMesh); // ownership alone never exempts Compare below
            var source = OriginalArt.Ship(loadout, stage, null, OriginalArt.ColorOf((string)expected["teamColor"]));
            var second = OriginalArt.Ship(loadout, stage, null, OriginalArt.ColorOf((string)expected["teamColor"]));
            try
            {
                Mesh original = Body(source).sharedMesh;
                Require(original == Body(second).sharedMesh && original != body.sharedMesh,
                    "cached original template shared but derived mesh private");
                Require(Body(source).GetComponent<MeshRenderer>().sharedMaterial == OriginalArt.Lit,
                    "cached source Lit material unchanged");
                Compare(body.sharedMesh, original, loadout, stage);
                // Compare again after the derived mesh read, detecting any source-template mutation.
                Require(original == Body(second).sharedMesh && original != body.sharedMesh,
                    "original template changed by derived path");
                var mats = renderer.sharedMaterials;
                bool custom = OriginalArt.Catalog["paints"][(int)loadout["paint"]] is JArray p
                    && p.Count > 2 && p[2]?.Type == JTokenType.String;
                int trim = (int?)loadout["trim"] ?? 6;
                bool trimCustom = OriginalArt.Catalog["paints"][trim] is JArray t
                    && t.Count > 2 && t[2]?.Type == JTokenType.String;
                Require(mats.Length == (custom || trimCustom ? 4 : 3), "material group count");
                var env = mats[0].GetTexture("_Environment");
                Require(env is Cubemap cube && cube.width == 128, "owned sector finish environment");
                OriginalFinishSurfacePolicy.TryPaint(OriginalArt.Catalog, (int)loadout["paint"], out var paintPolicy);
                OriginalFinishSurfacePolicy.TryPaint(OriginalArt.Catalog, trim, out var trimPolicy);
                Style(mats[0], custom ? paintPolicy : OriginalFinishSurfacePolicy.Body, detail, env);
                Style(mats[1], OriginalFinishSurfacePolicy.Steel, detail, env);
                Style(mats[2], OriginalFinishSurfacePolicy.Recess, detail, env);
                if (mats.Length == 4) Style(mats[3], trimPolicy, detail, env);
                return body.sharedMesh;
            }
            finally { UnityEngine.Object.DestroyImmediate(source); UnityEngine.Object.DestroyImmediate(second); }
        }
        public static Texture Environment(SectorActorVisual actor) =>
            Body(actor.Model).GetComponent<MeshRenderer>().sharedMaterial.GetTexture("_Environment");
        // Mutate ONLY private derived mesh, never the cached source/art assets.
        // Marker ownership remains valid during all three injections: the checks
        // must reject the actual coordinates, winding and colors, not the marker.
        public static void Negatives(SectorActorVisual actor, JObject expected)
        {
            var mesh = Body(actor.Model).sharedMesh;
            var source = OriginalArt.Ship((JObject)expected["lo"], 0, null,
                OriginalArt.ColorOf((string)expected["teamColor"]));
            try
            {
                var original = Body(source).sharedMesh;
                var verts = mesh.vertices; var damaged = (Vector3[])verts.Clone();
                damaged[0].x += .125f; mesh.vertices = damaged;
                try { Reject(() => Compare(mesh, original, (JObject)expected["lo"], 0), "source vertex position 0"); }
                finally { mesh.vertices = verts; }
                var tris = mesh.GetTriangles(0); var bad = (int[])tris.Clone();
                int tmp = bad[0]; bad[0] = bad[1]; bad[1] = tmp;
                mesh.SetTriangles(bad, 0, false);
                try { Reject(() => Compare(mesh, original, (JObject)expected["lo"], 0), "triangle winding/group coverage"); }
                finally { mesh.SetTriangles(tris, 0, false); }
                // Moving a complete wound face to the wrong material group
                // preserves global coverage but must still be rejected.
                var steel = mesh.GetTriangles(1);
                var shifted = new int[tris.Length - 6];
                Array.Copy(tris, 6, shifted, 0, shifted.Length);
                var wrongGroup = new int[steel.Length + 6];
                Array.Copy(tris, 0, wrongGroup, 0, 6);
                Array.Copy(steel, 0, wrongGroup, 6, steel.Length);
                mesh.SetTriangles(shifted, 0, false); mesh.SetTriangles(wrongGroup, 1, false);
                try { Reject(() => Compare(mesh, original, (JObject)expected["lo"], 0), "triangle winding/group coverage"); }
                finally { mesh.SetTriangles(tris, 0, false); mesh.SetTriangles(steel, 1, false); }
                var colors = mesh.colors; var wrong = (Color[])colors.Clone();
                wrong[0].r += .125f; mesh.colors = wrong;
                try { Reject(() => Compare(mesh, original, (JObject)expected["lo"], 0), "source vertex color 0"); }
                finally { mesh.colors = colors; }
                // A private stand-in for a poisoned template must not be admitted.
                // Never write the real shared OriginalArt template even in a negative.
                var poisoned = UnityEngine.Object.Instantiate(original);
                try
                {
                    var p = poisoned.vertices; p[0].x += .015f; poisoned.vertices = p;
                    Reject(() => Compare(mesh, poisoned, (JObject)expected["lo"], 0), "source vertex position 0");
                }
                finally { OwnedUnityResources.Release(poisoned); }
                Compare(mesh, original, (JObject)expected["lo"], 0);
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
        }
        public static void CheckOff(SectorActorVisual actor, JObject expected, int stage, Mesh retired)
        {
            Require(!retired, "off retained a live private derived mesh");
            var source = OriginalArt.Ship((JObject)expected["lo"], stage, null,
                OriginalArt.ColorOf((string)expected["teamColor"]));
            try
            {
                var body = Body(actor.Model);
                Require(body.sharedMesh == Body(source).sharedMesh
                    && body.GetComponent<MeshRenderer>().sharedMaterial == OriginalArt.Lit,
                    "off did not restore cached original mesh and material");
            }
            finally { UnityEngine.Object.DestroyImmediate(source); }
            // The original pinned fixture assertions still run at the call site,
            // including source order, colors, full bounds and shield proxy guards.
        }
    }
}
