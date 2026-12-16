using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Coordinator entry point. Requires imported real original sector resources.
    // Run the read-only Node source oracle first; this checks Unity mesh upload and lifecycle.
    public static class SectorGateChecks
    {
        static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidDataException("SectorGateChecks: " + label);
        }

        static JObject Json(string name)
        {
            var asset = Resources.Load<TextAsset>(CurrentSectorResources.Path(name));
            Require(asset, "missing " + name);
            return JObject.Parse(asset.text);
        }

        static JArray WireGates(JToken catalogGates)
        {
            var result = new JArray();
            foreach (var gate in catalogGates)
                result.Add(new JObject { ["p"] = gate["position"].DeepClone(), ["to"] = (string)gate["to"] });
            return result;
        }

        public static void Run()
        {
            Require(!Application.isPlaying, "run as an Edit-mode check");
            var catalog = Json("catalog");
            CurrentSectorResources.ValidateCatalog(catalog);
            var references = Json("references");
            var parent = new GameObject("Gate check parent");
            int cases = 0;
            try
            {
                foreach (string sector in CurrentSectorResources.Names)
                {
                    var wire = WireGates(catalog["sectors"][sector]["gates"]);
                    var helper = SectorGateVisual.Build(parent.transform, wire, new V3());
                    try
                    {
                        Require(helper.GateCount == wire.Count, sector + " gate count");
                        Require(helper.OwnedMeshCount <= 4, sector + " mesh budget");
                        Require(helper.GetComponentsInChildren<MeshFilter>().Length == wire.Count * 2,
                            sector + " renderers");
                        Require(helper.GetComponentsInChildren<Collider>().Length == 0, "visual gates cannot own triggers/colliders");
                        Require(helper.GetComponentsInChildren<LineRenderer>().Length == 0, "voxel mesh required");
                        var handles = new HashSet<Mesh>();
                        for (int i = 0; i < wire.Count; i++)
                        {
                            var gate = helper.transform.GetChild(i);
                            var p = wire[i]["p"];
                            Require(Vector3.Distance(gate.localPosition,
                                new Vector3((float)p[0], (float)p[1], -(float)p[2])) < 1e-4f,
                                sector + " authoritative position");
                            Require(gate.localRotation == Quaternion.identity && gate.localScale == Vector3.one * ((string)wire[i]["to"] == "quarry" ? 2.2f : 1f),
                                "standing XY source orientation/scale");
                            string variant = CurrentSectorResources.GateVariant(catalog, (string)wire[i]["to"]);
                            for (int part = 0; part < 2; part++)
                            {
                                string name = part == 0 ? "body" : "glow";
                                var filter = gate.GetChild(part).GetComponent<MeshFilter>();
                                var mesh = filter.sharedMesh;
                                handles.Add(mesh);
                                Require(mesh.vertexCount == (int)references["gates"][variant][name + "Vertices"],
                                    variant + " " + name + " source exposed vertex count");
                                var positions = mesh.vertices;
                                var colors = mesh.colors;
                                var triangles = mesh.triangles;
                                var refP = references["gates"][variant][name + "FirstPositions"];
                                var refC = references["gates"][variant][name + "FirstColors"];
                                for (int v = 0; v < 6; v++)
                                {
                                    Require(Vector3.Distance(positions[v], new Vector3((float)refP[v * 3],
                                        (float)refP[v * 3 + 1], -(float)refP[v * 3 + 2])) < 1e-5f,
                                        "executed-source first face position");
                                    Require(Math.Abs(colors[v].r - (float)refC[v * 3]) < 1e-6f
                                        && Math.Abs(colors[v].g - (float)refC[v * 3 + 1]) < 1e-6f
                                        && Math.Abs(colors[v].b - (float)refC[v * 3 + 2]) < 1e-6f,
                                        "untouched linear source RGB");
                                }
                                for (int t = 0; t < triangles.Length; t += 3)
                                    Require(triangles[t] == t && triangles[t + 1] == t + 2
                                        && triangles[t + 2] == t + 1, "reflected winding");
                                var renderer = filter.GetComponent<MeshRenderer>();
                                Require(renderer.sharedMaterial == (part == 0 ? OriginalArt.Lit : OriginalArt.Glow),
                                    "borrow shared source material without clone");
                                Require(!renderer.receiveShadows
                                    && renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off,
                                    "source gate shadow policy");
                            }
                        }
                        Require(handles.Count == helper.OwnedMeshCount, "tracked unique meshes");
                        if (sector == "hub")
                        {
                            Require(helper.transform.GetChild(0).GetChild(0).GetComponent<MeshFilter>().sharedMesh
                                == helper.transform.GetChild(1).GetChild(0).GetComponent<MeshFilter>().sharedMesh,
                                "normal gates share bounded meshes");
                        }
                        helper.Rebase(new V3(1000.25, -2000.5, 3000.75));
                        helper.Rebase(new V3());
                        var material = OriginalArt.Lit;
                        helper.Clear();
                        helper.Clear();
                        helper.Rebase(new V3());
                        Require(helper.GateCount == 0 && helper.OwnedMeshCount == 0
                            && helper.transform.childCount == 0, "idempotent immediate logical clear");
                        foreach (var mesh in handles) Require(!mesh, "owned mesh leaked after Edit-mode clear");
                        Require(material && OriginalArt.Glow, "shared source materials must survive clear");
                        cases++;
                    }
                    finally { UnityEngine.Object.DestroyImmediate(helper.gameObject); }
                }
                // Exercise the complete accepted Hub destination set, all PvE/cyan.
                var hubWire = new JArray();
                foreach (string destination in new[] { "quarry", "haven", "abyss", "drift", "foundry", "reach", "rim", "gravlab" })
                    hubWire.Add(new JObject { ["to"] = destination, ["p"] = destination == "gravlab"
                        ? new JArray(0, -700, -2300) : new JArray(100 * hubWire.Count, 0, 0) });
                var expanded = SectorGateVisual.Build(parent.transform, hubWire, new V3());
                try
                {
                    Require(expanded.GateCount == 8 && expanded.OwnedMeshCount == 2, "full Hub gate budget");
                    var lab = expanded.transform.Find("Gate to gravlab");
                    Require(lab && lab.localPosition == new Vector3(0, -700, 2300), "gravity portal position");
                    Require(lab.GetChild(1).GetComponent<MeshRenderer>().HasPropertyBlock()
                        && !expanded.transform.GetChild(1).GetChild(1).GetComponent<MeshRenderer>().HasPropertyBlock(),
                        "gravity portal lights do not change ordinary gates");
                }
                finally { UnityEngine.Object.DestroyImmediate(expanded.gameObject); }
                foreach (string destination in CurrentSectorResources.Names)
                {
                    var single = SectorGateVisual.Build(parent.transform,
                        new JArray(new JObject { ["to"] = destination, ["p"] = new JArray(0, 0, 0) }), new V3());
                    try {
                        var glow = single.transform.GetChild(0).GetChild(1).GetComponent<MeshFilter>().sharedMesh.colors[0];
                        bool pvp = (bool)catalog["sectors"][destination]["pvp"];
                        Require(Math.Abs(glow.r - (pvp ? 1f : .35f)) < 1e-6f, destination + " actual destination PvP color");
                    } finally { UnityEngine.Object.DestroyImmediate(single.gameObject); }
                }
                var far = new JArray(new JObject { ["to"] = "rim",
                    ["p"] = new JArray(1e9 + .125, -1e9 + .25, 1e9 + .375) });
                var precise = SectorGateVisual.Build(parent.transform, far, new V3(1e9, -1e9, 1e9));
                var preciseMeshes = precise.GetComponentsInChildren<MeshFilter>();
                var meshHandles = new List<Mesh>();
                foreach (var f in preciseMeshes) meshHandles.Add(f.sharedMesh);
                Require(Vector3.Distance(precise.transform.GetChild(0).localPosition,
                    new Vector3(.125f, .25f, -.375f)) < 1e-7f, "subtract doubles before casting far origin");
                precise.Rebase(new V3(1e9 + 1, -1e9 + 2, 1e9 + 3));
                Require(Vector3.Distance(precise.transform.GetChild(0).localPosition,
                    new Vector3(-.875f, -1.75f, 2.625f)) < 1e-7f, "absolute nonaccumulating rebase");
                UnityEngine.Object.DestroyImmediate(precise.gameObject);
                foreach (var mesh in meshHandles) Require(!mesh, "OnDestroy must release owned meshes");
                for (int cycle = 0; cycle < 20; cycle++)
                {
                    var repeated = SectorGateVisual.Build(parent.transform,
                        WireGates(catalog["sectors"]["hub"]["gates"]), new V3());
                    Require(repeated.OwnedMeshCount == 2, "rebuild mesh bound");
                    repeated.Clear();
                    UnityEngine.Object.DestroyImmediate(repeated.gameObject);
                }
                Require(parent.transform.childCount == 0, "repeated Build/Clear root leak");
                var empty = SectorGateVisual.Build(parent.transform, null, new V3());
                Require(empty.GateCount == 0 && empty.OwnedMeshCount == 0, "empty legacy gates");
                UnityEngine.Object.DestroyImmediate(empty.gameObject);
            }
            finally { UnityEngine.Object.DestroyImmediate(parent); }
            Debug.Log("PASS original gate mesh upload/materials/transforms, " + cases
                + " sectors, 20 rebuild cycles, far-origin and owned lifecycle (not a graphical/player acceptance)");
        }
    }
}
