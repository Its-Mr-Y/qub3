using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class Checks
{
    static int checks;
    static void Yes(bool okay,string message) {checks++;if(!okay)throw new Exception(message);}
    static V3 Point(JToken row) => new V3((double)row[0],(double)row[1],(double)row[2]);
    static World Published(JObject c)
    {
        var bodies=(JArray)c["bodies"];
        int count=bodies.Sum(b=>b["vox"] is JArray a?a.Count*4:0),mid=17;
        var w=new World {StrictSector=true};w.BeginSectorEpoch(1,mid);
        w.Read(new JObject { ["begin"]=true,["mid"]=mid,["sector"]=(string)c["sector"],
            ["mode"]=(string)c["sector"],["clouds"]=new JArray(),["gates"]=new JArray(),
            ["bound"]=3300,["voxelSize"]=1.5,["torus"]=new JObject { ["R"]=81,["r"]=13 },
            ["bodyCount"]=bodies.Count,["voxelIntegers"]=count });
        for(int index=0;index<bodies.Count;index++)
        {
            var b=(JObject)bodies[index];
            var message=new JObject { ["id"]=index,["kind"]=b["kind"].DeepClone(),
                ["sourceKind"]=b["sourceKind"].DeepClone(),["sourceId"]=index,
                ["p"]=b["p"].DeepClone(),["r"]=b["r"]?.DeepClone()??new JValue(.9) };
            if((string)b["kind"]=="voxels")
            {
                message["r"]=Math.Sqrt(((JArray)b["vox"]).Max(x=>{var q=Point(x);return q.Dot(q);}));
                message["r"]=(double)message["r"]+1;
                message["voxelIntegers"]=((JArray)b["vox"]).Count*4;
                if((string)b["sourceKind"]=="asteroid")message["tint"]=0;
            }
            if(b["half"]!=null)message["half"]=b["half"].DeepClone();
            w.Read(new JObject { ["mid"]=mid,["body"]=message });
            if(b["vox"] is JArray vox)
            {
                var cells=new JArray();foreach(JArray v in vox) foreach(var cell in v)cells.Add(cell.DeepClone());
                w.Read(new JObject { ["mid"]=mid,["id"]=index,["offset"]=0,["vox"]=cells });
            }
        }
        w.Read(new JObject { ["mid"]=mid,["end"]=true });
        if(c["removed"] is JArray removed)
        {
            foreach(var id in removed) Yes(w.Mine(0,(int)id,true),"accepted vx removal");
            if(c["restored"] is JArray restored)
                foreach(var id in restored) Yes(w.Mine(0,(int)id,false),"accepted vr restore");
        }
        Yes(w.Ready && w.StrictSector,"published strict world");
        return w;
    }
    static void Main(string[] args)
    {
        var data=JObject.Parse(File.ReadAllText(args[0]));
        foreach(JObject c in (JArray)data["cases"])
        {
            var world=Published(c);V3 origin=Point(c["o"]),direction=Point(c["d"]);
            var found=OwnBeamWorldClip.Evaluate(world,origin,direction,850);
            Yes(found.MayDraw,c["name"]+" known owned world status "+found.Status);
            Yes(Math.Abs(found.Length-(double)c["expected"])<=.0002,
                c["name"]+" native "+found.Length+" browser "+c["expected"]);
            Yes(found.Length<850 == (found.Status==OwnBeamWorldClip.Outcome.Clipped),
                c["name"]+" status matches actual length");
            Yes(OwnBeamWorldClip.Evaluate(new World {Ready=true},origin,direction,850).Status
                ==OwnBeamWorldClip.Outcome.UnavailableWorld,c["name"]+" unowned world cannot guess");
            Yes(OwnBeamWorldClip.Evaluate(world,new V3(double.NaN,0,0),direction,850).Status
                ==OwnBeamWorldClip.Outcome.UnknownInput,c["name"]+" invalid input cannot guess");
            Yes(OwnBeamWorldClip.Evaluate(world,origin,new V3(0,0,double.PositiveInfinity),850).Status
                ==OwnBeamWorldClip.Outcome.UnknownInput,c["name"]+" nonfinite direction refused");
            var incomplete = new World {StrictSector=true}; incomplete.BeginSectorEpoch(1,17);
            Yes(OwnBeamWorldClip.Evaluate(incomplete,origin,direction,850).Status
                ==OwnBeamWorldClip.Outcome.UnavailableWorld,c["name"]+" incomplete world refused");
            world.BeginSectorEpoch(2,18);
            Yes(OwnBeamWorldClip.Evaluate(world,origin,direction,850).Status
                ==OwnBeamWorldClip.Outcome.UnavailableWorld,c["name"]+" rebase retires old scope");
        }
        Console.WriteLine("BEAM WORLD CLIP PASS "+checks+" actual World.Read/Mine source comparisons and unknown/rebase controls");
    }
}
