using System;
using Qub3.Native;
using Qub3.UnityClient;
using UnityEngine;

class Program
{
    static int checks;
    static void Check(bool ok, string why) { checks++; if (!ok) throw new Exception("race ring: " + why); }
    static bool Near(float got, double wanted) => Math.Abs(got - wanted) < .0001;
    static SourceRace.Course Course(params double[] radii)
    {
        var gates = new SourceRace.Gate[radii.Length];
        for (int i = 0; i < gates.Length; i++) gates[i] = new SourceRace.Gate {
            Radius = radii[i], Center = new V3(i, i + 2, i + 4), Normal = new V3(0, 0, 1) };
        return new SourceRace.Course { Gates = gates };
    }
    static Vector3 Relative(V3 p) => new Vector3((float)p.x + 5, (float)p.y + 5, (float)p.z + 5);
    static void Ring(int index, double radius, float tube)
    {
        var go = GameObject.Created[index]; var mesh = go.Filter.sharedMesh;
        Check(mesh.vertices.Length == 9 * 57 && mesh.triangles.Length == 8 * 56 * 6,
            "source 8x56 subdivisions for ring " + index);
        Check(Near(mesh.vertices[0].x, radius + tube) && Near(mesh.vertices[4].x, radius - tube),
            "real unscaled world radius and tube for ring " + index);
        Check(Near(mesh.vertices[2].z, tube), "source tube on ring normal axis " + index);
        Check(Near(go.transform.position.x, index + 4) && go.Renderer != null,
            "ring attached at accepted gate center " + index);
    }
    static void Main()
    {
        var course = Course(20, 21, 7, 20, 20.001, 1, 100); // threshold, mixed, repeated, bounds
        var view = new SourceRaceView(course, new GameObject("parent").transform, Relative);
        for (int i = 0; i < course.Gates.Length; ++i)
            Ring(i + 1, course.Gates[i].Radius, course.Gates[i].Radius > 20 ? 1.4f : 1.1f);
        Check(Mesh.Created.Count == 6, "seven rings share only one identical-radius mesh");
        Check(object.ReferenceEquals(GameObject.Created[1].Filter.sharedMesh, GameObject.Created[4].Filter.sharedMesh),
            "duplicate radius shares mesh");
        Check(!object.ReferenceEquals(GameObject.Created[1].Filter.sharedMesh, GameObject.Created[2].Filter.sharedMesh),
            "different radii never share normalized mesh");
        view.Tick(new SourceRace { Running = true, Next = 1 }, 0);
        Check(Near(GameObject.Created[2].transform.localScale.x, 1), "pulse at zero is one");
        Check(Near(GameObject.Created[1].Renderer.sharedMaterial.color.a, .7f), "start remains gold/dim alpha");
        Check(Near(GameObject.Created[2].Renderer.sharedMaterial.color.a, .95f), "next cyan/current alpha");
        Check(Near(GameObject.Created[3].Renderer.sharedMaterial.color.a, .4f), "other gates dim");
        view.Tick(new SourceRace { Running = true, Next = 1 }, (140.0 / 1000) * Math.PI / 2);
        Check(Near(GameObject.Created[2].transform.localScale.x, 1.05f) &&
            Near(GameObject.Created[1].transform.localScale.x, 1), "only active gate pulses");
        var rebase = new Func<V3, Vector3>(v => new Vector3((float)v.x + 7, 0, 0));
        view.Rebase(rebase);
        Check(Near(GameObject.Created[2].transform.position.x, 8), "rebase uses accepted center");
        view.Dispose(); view.Dispose();
        for (int i = 1; i <= course.Gates.Length; i++)
            Check(GameObject.Created[i].Released && !GameObject.Created[i].Active &&
                OwnedUnityResources.Releases[GameObject.Created[i]] == 1 &&
                OwnedUnityResources.Releases[GameObject.Created[i].Renderer.sharedMaterial] == 1,
                "bounded gate and material release " + i);
        foreach (var mesh in Mesh.Created)
            Check(mesh.Released && OwnedUnityResources.Releases[mesh] == 1, "mesh released once");
        var next = new SourceRaceView(Course(18, 22), new GameObject("parent2").transform, Relative);
        Check(Mesh.Created.Count == 8, "replacement course owns fresh meshes");
        next.Dispose();
        Check(Mesh.Created[6].Released && Mesh.Created[7].Released, "replacement course releases meshes");
        var noCourse = new SourceRaceView(null, new GameObject("parent3").transform, Relative);
        noCourse.Dispose();
        Check(Mesh.Created.Count == 8, "null course never allocates meshes");
        Shader.Fail = true;
        try { new SourceRaceView(Course(30), new GameObject("parent4").transform, Relative); throw new Exception("expected shader failure"); }
        catch (InvalidOperationException e) { Check(e.Message.Contains("Missing translucent"), "shader failure propagated"); }
        Check(Mesh.Created[8].Released && GameObject.Created[GameObject.Created.Count - 1].Released,
            "partial construction releases mesh and ring");
        Shader.Fail = false; GameObject.FailRenderer = true;
        try { new SourceRaceView(Course(25), new GameObject("parent5").transform, Relative); throw new Exception("expected component failure"); }
        catch (InvalidOperationException e) { Check(e.Message.Contains("injected"), "component failure propagated"); }
        Check(GameObject.Created[GameObject.Created.Count - 1].Released,
            "partial component failure releases untracked gate");
        Console.WriteLine("PASS " + checks + " actual SourceRaceView fake-Unity geometry/threshold/lifecycle assertions");
    }
}
