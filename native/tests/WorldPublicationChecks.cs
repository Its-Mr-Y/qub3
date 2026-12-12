// World/Edits identity checks against actual portable Core and the recorded disposable-server begin.
// Legacy world behavior is independently covered by SectorWorldAdversarialChecks.
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class WorldPublicationChecks
{
    static int checks;
    static void Assert(bool yes, string name) { checks++; if (!yes) throw new Exception(name); }
    static void Different(object a, object b, string name) => Assert(a != null && b != null && !ReferenceEquals(a, b), name);
    static JObject Copy(JObject m) => (JObject)m.DeepClone();
    static int Main(string[] args)
    {
        if (args.Length != 1) throw new ArgumentException("Expected sanitized recorded-session fixture");
        var fixture = JObject.Parse(File.ReadAllText(args[0]));
        Assert((bool?)fixture["synthetic"] == true, "only synthetic fixture");
        var begin = Copy((JObject)((JArray)fixture["trace"]).OfType<JObject>()
            .First(row => (string)row["direction"] == "server" && (string)row["message"]?["t"] == "nw"
                && (bool?)row["message"]?["begin"] == true)["message"]);
        var w = new World { StrictSector = true };
        Assert(w.DeclaredBodyCount == -1 && w.ChangeWitness != null && w.Edits.ChangeWitness != null, "unknown not empty");
        var first = w.ChangeWitness;
        w.BeginSectorEpoch(1, 77);
        Different(first, w.ChangeWitness, "epoch witness");
        begin["mid"] = 77; begin["mode"] = "haven"; begin["sector"] = "haven";
        begin["clouds"] = new JArray(); begin["bodyCount"] = 1; begin["voxelIntegers"] = 4;
        var bad = Copy(begin); bad["bodyCount"] = -1;
        var old = w.ChangeWitness;
        try { w.Read(bad); throw new Exception("bad begin accepted"); } catch (InvalidOperationException) { }
        Different(old, w.ChangeWitness, "failed read withdraws witness");
        Assert(w.DeclaredBodyCount == -1, "bad begin cannot advertise count");
        old = w.ChangeWitness;
        w.Read(begin);
        Different(old, w.ChangeWitness, "accepted begin witness");
        Assert(w.DeclaredBodyCount == 1 && w.Bodies.Count == 0, "declaration is not observed count");
        old = w.ChangeWitness;
        var malformed = new JObject { ["mid"] = 77, ["begin"] = true, ["end"] = true };
        try { w.Read(malformed); throw new Exception("ambiguous frame accepted"); } catch (InvalidOperationException) { }
        Different(old, w.ChangeWitness, "ambiguous read retires marker");
        Assert(w.DeclaredBodyCount == -1, "attempted begin withdraws declaration");
        old = w.Edits.ChangeWitness;
        var pending = w.Mine(0, 0, true);
        Assert(!pending, "pending mine does not publish result");
        Different(old, w.Edits.ChangeWitness, "pending edit witness");
        old = w.Edits.ChangeWitness;
        w.Mine(0, 0, true);
        Assert(ReferenceEquals(old, w.Edits.ChangeWitness), "duplicate pending edit stable");
        w.Mine(0, 0, false);
        Different(old, w.Edits.ChangeWitness, "pending overwrite witness");
        old = w.Edits.ChangeWitness;
        w.Edits.Clear();
        Different(old, w.Edits.ChangeWitness, "retirement witness");
        Console.WriteLine("World publication assertions=" + checks + " actual Core/recorded begin; no Unity player acceptance");
        return 0;
    }
}
