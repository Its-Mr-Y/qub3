using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
class Probe
{
    static int checks;
    static void Yes(bool yes,string note){checks++;if(!yes)throw new Exception(note);}
    static void Near(double a,double b,string note,double delta=1e-7)=>Yes(Math.Abs(a-b)<delta,note+": "+a+" vs "+b);
    static int I(JToken x)=>(int)x;
    static void Surface(OriginalFinishSurfacePolicy.Surface policy,JToken oracle,string note)
    {
        Near(policy.Metalness,(double)oracle["metalness"],note+" metal");
        Near(policy.Roughness,(double)oracle["roughness"],note+" roughness");
        Near(policy.Clearcoat,(double)oracle["clearcoat"],note+" coat");
        Near(policy.CoatRoughness,(double)oracle["coatRough"],note+" coat roughness");
        Near(policy.Environment,(double)oracle["environment"],note+" environment");
    }
    static void Main()
    {
        JObject source=JObject.Parse(File.ReadAllText("oracle.json"));
        var surfaces=(JArray)source["surfaces"];
        Surface(OriginalFinishSurfacePolicy.Body,surfaces[0],"body");
        Surface(OriginalFinishSurfacePolicy.Steel,surfaces[1],"steel");
        Surface(OriginalFinishSurfacePolicy.Recess,surfaces[2],"recess");
        var paint=(JArray)source["paint"];
        Surface(OriginalFinishSurfacePolicy.Paint(.32,.59,true),paint[0],"metal paint");
        Surface(OriginalFinishSurfacePolicy.Paint(.55,.13,false),paint[1],"matte paint");
        foreach(JObject item in (JArray)source["groups"])
            Yes(OriginalFinishSurfacePolicy.Group(((string)item["shade"])[0],(bool)item["custom"],(bool)item["trim"])
                ==I(item["group"]),"source shade group "+item);
        var cells=new Dictionary<(int,int,int),OriginalVoxelCavity.Cell>();
        foreach(JArray entry in (JArray)source["cells"])
        {
            int x=I(entry[0]),y=I(entry[1]),z=I(entry[2]);
            cells[(x,y,z)]=new OriginalVoxelCavity.Cell(x,y,z,'p');
        }
        foreach(JObject e in (JArray)source["cavity"])
        {
            double value=OriginalVoxelCavity.Corner(cells,0,0,0,I(e["nx"]),I(e["ny"]),I(e["nz"]),
                I(e["ux"]),I(e["uy"]),I(e["uz"]),I(e["wx"]),I(e["wy"]),I(e["wz"]),I(e["a"]),I(e["b"]));
            Near(value,(double)e["ao"],"source face cavity");
        }
        JObject artCatalog=JObject.Parse(File.ReadAllText("../../Unity/Assets/Resources/OriginalArt/catalog.json"));
        foreach(JObject original in (JArray)source["actualHulls"])
        {
            string hull=(string)original["hull"];int stage=I(original["stage"]);
            Yes(OriginalVoxelCavity.TryCells(artCatalog,hull,stage,out var actual)
                && actual.Count==I(original["count"]),"real exported hull occupancy "+hull+" stage "+stage);
            foreach(JObject e in (JArray)original["samples"])
            {
                JArray c=(JArray)e["cell"];
                double ao=OriginalVoxelCavity.Corner(actual,I(c[0]),I(c[1]),I(c[2]),
                    I(e["nx"]),I(e["ny"]),I(e["nz"]),I(e["ux"]),I(e["uy"]),I(e["uz"]),
                    I(e["wx"]),I(e["wy"]),I(e["wz"]),I(e["a"]),I(e["b"]));
                Near(ao,(double)e["ao"],"actual full-occupancy source hull AO");
            }
        }
        var environments=(JObject)source["environments"];
        foreach(var sector in environments.Properties())
        {
            var env=(JObject)sector.Value;
            var hex=OriginalFinishSurfacePolicy.Tint(sector.Name);
            Yes(Convert.ToInt32(hex.Substring(1),16)==I(env["background"]),"sector tint "+sector.Name);
            Near((double)env["tintScale"],.28,"source background tint scale");
            var panels=OriginalFinishSurfacePolicy.Panels(sector.Name);
            var rows=(JArray)env["panels"];
            Yes(panels.Length==rows.Count && panels.Length==6,"6 source environment panels");
            for(int j=0;j<panels.Length;j++)
            {
                var p=panels[j];var row=rows[j];var pos=row["pos"];
                Near(p.Width,(double)row["w"],"panel width");Near(p.Height,(double)row["h"],"panel height");
                Near(p.X,(double)pos[0],"panel X");Near(p.Y,(double)pos[1],"panel Y");Near(p.Z,(double)pos[2],"panel Z");
                Near(p.Intensity,(double)row["intensity"],"panel intensity");
                Yes(Convert.ToInt32(p.Color.Substring(1),16)==I(row["color"]),"panel color");
            }
        }
        JObject catalog=JObject.Parse(@"{""paints"":[[""bare"",""#ffffff""],[""metal"",""#eeeeee"",""m""],[""matte"",""#dddddd"",""n""]],""finishes"":{""m"":{""roughness"":0.32,""metalness"":0.59,""surface"":""metal""},""n"":{""roughness"":0.55,""metalness"":0.13,""surface"":""matte""}},""ships"":{""x"":{""vox"":[[0,0,0,""p""],[1,0,0,""g""]],""cuts"":[""1,0,0""]}}}");
        Yes(OriginalFinishSurfacePolicy.TryPaint(catalog,1,out var metal),"catalog paint admitted");Surface(metal,paint[0],"catalog metal");
        Yes(OriginalFinishSurfacePolicy.TryPaint(catalog,2,out var matte),"catalog matte admitted");Surface(matte,paint[1],"catalog matte");
        Yes(!OriginalFinishSurfacePolicy.TryPaint(catalog,3,out _),"unknown paint withheld");
        Yes(OriginalVoxelCavity.TryCells(catalog,"x",0,out var full)&&full.Count==2,"full occupancy includes glow");
        Yes(OriginalVoxelCavity.TryCells(catalog,"x",3,out var cut)&&cut.Count==2,"source .1*stage cut length floors");
        Yes(!OriginalVoxelCavity.TryCells(catalog,"unknown",0,out _),"unknown hull withheld");
        Yes(!OriginalVoxelCavity.TryCells(catalog,null,0,out _),"missing hull withheld");
        Yes(!OriginalVoxelCavity.TryCells(catalog,"x",4,out _),"unknown stage withheld");
        Yes(double.IsNaN(OriginalVoxelCavity.Corner(null,0,0,0,1,0,0,0,1,0,0,0,1,1,1)),"missing occupancy does not invent zero AO");
        Near(OriginalFinishSurfacePolicy.CavityMultiplier(1,1),.68,"cavity detail");
        Near(OriginalFinishSurfacePolicy.GrainPhase(1,2,3),312,"source axes grain phase");
        Near(OriginalFinishSurfacePolicy.RoughnessWithGrain(.5,1,Math.PI/2,0,true),.545,"steel filtered grain");
        Near(OriginalFinishSurfacePolicy.RoughnessWithGrain(.5,1,Math.PI/2,0,false),.518,"other filtered grain");
        Console.WriteLine("PASS original enhanced source executed 3 families,2 paints,24 groups,30 synthetic corners,9 original hull-stage variants,5 sectors: "+checks+" assertions");
    }
}
