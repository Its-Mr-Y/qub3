// Source voxGeo: full occupancy includes body AND glow, after deterministic damage cuts.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public static class OriginalVoxelCavity
    {
        public readonly struct Cell
        {
            public readonly int X,Y,Z;
            public readonly char Shade;
            public Cell(int x,int y,int z,char shade){X=x;Y=y;Z=z;Shade=shade;}
        }
        public static bool TryCells(JObject catalog,string hull,int stage,
            out Dictionary<(int,int,int),Cell> cells)
        {
            cells=null;
            if (string.IsNullOrEmpty(hull) || stage<0 || stage>3
                || !(catalog?["ships"]?[hull]?["vox"] is JArray vox)
                || !(catalog["ships"][hull]["cuts"] is JArray cuts)
                || vox.Count>1000000 || cuts.Count>1000000) return false;
            var skipped=new HashSet<string>(StringComparer.Ordinal);
            for (int i=0;i<Math.Floor(cuts.Count*.1*stage);i++)
            { if (cuts[i]?.Type!=JTokenType.String)return false; skipped.Add((string)cuts[i]); }
            var found=new Dictionary<(int,int,int),Cell>();
            foreach (JToken entry in vox)
            {
                if (!(entry is JArray row) || row.Count!=4
                    || row[0]?.Type!=JTokenType.Integer || row[1]?.Type!=JTokenType.Integer
                    || row[2]?.Type!=JTokenType.Integer || row[3]?.Type!=JTokenType.String
                    || !int.TryParse(row[0].ToString(),out int x) || !int.TryParse(row[1].ToString(),out int y)
                    || !int.TryParse(row[2].ToString(),out int z)
                    || Math.Abs((long)x)>100000 || Math.Abs((long)y)>100000 || Math.Abs((long)z)>100000)
                    return false;
                string shade=(string)row[3];
                if (shade.Length!=1 || OriginalFinishSurfacePolicy.Group(shade[0],false,false)<0)return false;
                if (shade=="g")continue; // v32.0: translucent glass is split into "<hull> canopy", not opaque body
                if (skipped.Contains(x+","+y+","+z))continue;
                if (!found.TryAdd((x,y,z),new Cell(x,y,z,shade[0])))return false;
            }
            if (found.Count==0)return false;
            cells=found;return true;
        }
        // Both adjacent neighbors occlude a corner regardless of diagonal; exact JS AO.
        public static double Corner(IReadOnlyDictionary<(int,int,int),Cell> cells,
            int x,int y,int z,int nx,int ny,int nz,int ux,int uy,int uz,int wx,int wy,int wz,
            int a,int b)
        {
            if (cells==null || (a!=-1 && a!=1) || (b!=-1 && b!=1))return double.NaN;
            bool sideA=cells.ContainsKey((x+nx+ux*a,y+ny+uy*a,z+nz+uz*a));
            bool sideB=cells.ContainsKey((x+nx+wx*b,y+ny+wy*b,z+nz+wz*b));
            bool diagonal=cells.ContainsKey((x+nx+ux*a+wx*b,y+ny+uy*a+wy*b,z+nz+uz*a+wz*b));
            return (sideA && sideB ? 3 : (sideA?1:0)+(sideB?1:0)+(diagonal?1:0))/3d;
        }
    }
}
