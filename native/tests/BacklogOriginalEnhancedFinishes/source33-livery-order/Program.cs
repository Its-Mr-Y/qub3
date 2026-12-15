// Package-free actual Core ShipLiveryCoordinates regression; no Unity Editor/player.
// browser-oracle.cjs executes the original _partA.js voxel emitter and original
// _liveries.js layout/body; the independent native emitter below implements
// OriginalArt.Voxels' actual float32 vertex permutation and identity indices.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Program
{
    static readonly Vector3[] Directions = {
        Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ,
    };
    static readonly (int x, int y)[] Corners = { (-1,-1), (1,-1), (1,1), (-1,1) };
    // Physical positions[0..5] from OriginalArt.Voxels, not browser's TRI order.
    static readonly int[] NativeCorners = { 0,2,1,0,3,2 };
    static V3 Source(Vector3 p) => new V3(p.X,p.Y,p.Z); // native mirror -Z, then ShipLiveryView.Source unmirrors
    static (int,int,int) Cell(Vector3 p) => ((int)p.X,(int)p.Y,(int)p.Z);
    static (int,int,int) Cell(JArray row) => ((int)row[0],(int)row[1],(int)row[2]);
    static string Key(JArray row) { var (x,y,z)=Cell(row); return x+","+y+","+z; }
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Near(double actual, double expected, string label)
    {
        // Two independent float32 construction orders (Unity Vector3 and JS Float32Array).
        if (Math.Abs(actual-expected)>0.000001) throw new Exception($"{label}: actual {actual:R} != original browser {expected:R}");
    }
    static Vector3 Position(Vector3 center, Vector3 u, Vector3 w, int corner, float size, Vector3 offset)
    {
        var cc=Corners[corner];
        return (center + u * (cc.x * .5f) + w * (cc.y * .5f)) * size + offset;
    }
    static void Main(string[] args)
    {
        Require(args.Length == 2, "Usage: <output-only browser oracle.json> <selected native corner offset>");
        var oracle = JObject.Parse(File.ReadAllText(args[0]));
        int selector=int.Parse(args[1]);
        Require(selector == (int)oracle["productionOppositeOffset"],"Production corner selection differs from source-bound browser oracle");
        var root=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../../"));
        // Prefer caller's repo root: the oracle is always outside the checkout.
        var repo=Environment.GetEnvironmentVariable("SOURCE33_REPO") ?? root;
        var catalog=JObject.Parse(File.ReadAllText(Path.Combine(repo,"native/Unity/Assets/Resources/OriginalArt/catalog.json")));
        float size=(float)(double)catalog["voxelSize"];
        double voxel=(double)catalog["voxelSize"];
        var offset=Vector3.One * (-size/2);
        int count=0, wrongOld=0, missingOld=0;
        foreach (var sample in (JArray)oracle["cases"])
        {
            string hull=(string)sample["hull"];
            int stage=(int)sample["stage"];
            var source=(JArray)catalog["ships"][hull]["vox"];
            var orderedCuts=(JArray)catalog["ships"][hull]["cuts"];
            var cut=new HashSet<string>(orderedCuts.Take((int)Math.Floor(orderedCuts.Count*0.1*stage)).Select(t=>(string)t));
            var whole=source.Cast<JArray>().ToArray();
            var cells=whole.Where(v=>!cut.Contains(Key(v))).ToArray();
            var solid=new HashSet<(int,int,int)>(cells.Select(Cell));
            var shades=new Dictionary<(int,int,int),char>(whole.ToDictionary(Cell,v=>((string)v[3])[0]));
            double minX=double.PositiveInfinity, minY=minX, minZ=minX;
            double maxX=double.NegativeInfinity, maxY=maxX, maxZ=maxX;
            foreach(var v in whole) {
                var (x,y,z)=Cell(v);
                minX=Math.Min(minX,(x-1)*voxel);maxX=Math.Max(maxX,x*voxel);
                minY=Math.Min(minY,(y-1)*voxel);maxY=Math.Max(maxY,y*voxel);
                minZ=Math.Min(minZ,(z-1)*voxel);maxZ=Math.Max(maxZ,z*voxel);
            }
            var box=new ShipLiveryBox(new V3(minX,minY,minZ),new V3(maxX,maxY,maxZ));
            var expected=(JArray)sample["faces"];
            int i=0;
            foreach(var v in cells)
            {
                char shade=((string)v[3])[0];
                if (shade=='g'||shade=='e'||shade=='s') continue;
                var cell=Cell(v);
                foreach(var normal in Directions)
                {
                    var neighbor=(cell.Item1+(int)normal.X,cell.Item2+(int)normal.Y,cell.Item3+(int)normal.Z);
                    if(solid.Contains(neighbor)) continue;
                    Require(i<expected.Count,$"{hull}:{stage} native has extra body face {i}");
                    var row=(JArray)expected[i];
                    var original=(x:(int)row[0],y:(int)row[1],z:(int)row[2]);
                    Require(original==cell&&((string)row[3])[0]==shade,$"{hull}:{stage} face {i} source cell/order/shade differs from unmodified browser");
                    var center=new Vector3(cell.Item1,cell.Item2,cell.Item3)+normal*.5f;
                    var u=normal.X!=0?Vector3.UnitY:Vector3.UnitX;
                    var w=Vector3.Cross(normal,u);
                    var p0=Position(center,u,w,NativeCorners[0],size,offset);
                    var opposite=Position(center,u,w,NativeCorners[selector],size,offset);
                    // Expect actual ORIGINAL browser first and opposite physical vertices,
                    // whose logical indices are 0 and 2, without changing its source template.
                    Near(p0.X,(double)row[4],"source first X");Near(p0.Y,(double)row[5],"source first Y");Near(p0.Z,(double)row[6],"source first Z");
                    if(selector==1) {
                        Near(opposite.X,(double)row[7],"source opposite X");Near(opposite.Y,(double)row[8],"source opposite Y");Near(opposite.Z,(double)row[9],"source opposite Z");
                    }
                    Require(ShipLiveryCoordinates.TryCell(Source(p0),Source(opposite),Source(normal),voxel,out int x,out int y,out int z),$"{hull}:{stage} face {i} actual Core TryCell refused");
                    var located=(x,y,z);
                    if (located!=original || !shades.TryGetValue(located,out char locatedShade) || locatedShade!=shade)
                    {
                        if(selector==2) throw new Exception($"OLD f+2 MUTANT REJECTED: {hull}:{stage} face {i} expected cell {original} shade {shade}, selected {located} {(shades.TryGetValue(located,out char s)?"shade "+s:"MISSING SHADE")} from actual Core TryCell; original browser cell and UV cannot bind");
                        throw new Exception($"{hull}:{stage} face {i} actual Core cell/shade differs from original browser: {located} vs {original}");
                    }
                    // Actual Core UV/color/coords for the two SOURCE corners compared
                    // directly against EXECUTED original browser liveryBody outputs.
                    var color=new V3((float).4,(float).5,(float).6);
                    Require(ShipLiveryCoordinates.TryVertex(Source(p0),color,locatedShade,box,out var first),$"{hull}:{stage} face {i} Core TryVertex first refused");
                    Near(first.U,(double)row[10],"first U");Near(first.V,(double)row[11],"first V");
                    Require(ShipLiveryCoordinates.TryVertex(Source(opposite),color,locatedShade,box,out var last),$"{hull}:{stage} face {i} Core TryVertex opposite refused");
                    Near(last.U,(double)row[12],"opposite U");Near(last.V,(double)row[13],"opposite V");
                    Near(first.X,(double)row[14],"first coordinate X");Near(first.Y,(double)row[15],"first coordinate Y");
                    Near(first.Z,(double)row[16],"first coordinate Z");Near(first.Bare,(double)row[17],"first bare flag");
                    Near(first.Color.X,(double)row[18],"first color R");Near(first.Color.Y,(double)row[19],"first color G");Near(first.Color.Z,(double)row[20],"first color B");
                    if(hull=="fighter"&&stage==0) {
                        var old=Position(center,u,w,NativeCorners[2],size,offset);
                        Require(ShipLiveryCoordinates.TryCell(Source(p0),Source(old),Source(normal),voxel,out int ox,out int oy,out int oz),"Old selector TryCell refused");
                        var oldCell=(ox,oy,oz);
                        if(oldCell!=cell) wrongOld++;
                        if(!shades.ContainsKey(oldCell)) missingOld++;
                    }
                    i++;count++;
                }
            }
            Require(i==expected.Count&&i==(int)sample["sourceBodyFaces"],$"{hull}:{stage} body face count differs from original browser: {i} vs {expected.Count}");
            Console.WriteLine($"PASS {hull} stage{stage}: {i} actual Core faces match original browser cell/shade/UV/coords/color");
        }
        Require(wrongOld==1255&&missingOld==110,"Old f+2 mutant must disagree on exactly 1255 fighter source cells and lose exactly 110 shades");
        Console.WriteLine($"PASS source33: {count} ordinary native float32 faces (six source fixture hulls, stages0/1); unchanged browser original positions/layout; fighter old f+2: {wrongOld} wrong cells, {missingOld} absent shades; actual production f+{selector}");
    }
}
