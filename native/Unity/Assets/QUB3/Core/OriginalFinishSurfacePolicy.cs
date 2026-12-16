// Source _visuals.js constants; pure presentation and no modifications to shared art.
using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public static class OriginalFinishSurfacePolicy
    {
        public readonly struct Surface
        {
            public readonly double Metalness, Roughness, Clearcoat, CoatRoughness, Environment;
            public readonly double Grain;
            public Surface(double m, double r, double coat, double coatRough, double environment, double grain)
            { Metalness=m; Roughness=r; Clearcoat=coat; CoatRoughness=coatRough;
              Environment=environment; Grain=grain; }
        }
        public static readonly Surface Body = new Surface(.16,.4,.32,.22,.85,.018);
        public static readonly Surface Steel = new Surface(.92,.18,0,0,1.65,.045);
        public static readonly Surface Recess = new Surface(.08,.88,0,0,.4,.018);
        public const double SceneEnvironmentIntensity=.65;
        public static Surface Paint(double roughness,double metalness,bool metal) =>
            new Surface(metalness,roughness,metal ? .1+metalness*.22 : (1-roughness)*.11,
                roughness,.82+metalness*.64,.018);
        static bool Number(JToken token,out double n)
        {
            n=0;
            return token!=null && (token.Type==JTokenType.Float || token.Type==JTokenType.Integer)
                && double.TryParse(token.ToString(),System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out n)
                && !double.IsNaN(n) && !double.IsInfinity(n) && n>=0 && n<=1;
        }
        public static bool TryPaint(JObject catalog,int index,out Surface result)
        {
            result=default;
            if (!(catalog?["paints"] is JArray paints) || index<0 || index>=paints.Count
                || !(paints[index] is JArray row) || row.Count<2 || row.Count>3) return false;
            if (row.Count==2 || row[2]?.Type==JTokenType.Null) {result=Body;return true;}
            if (row[2]?.Type!=JTokenType.String || !(catalog["finishes"]?[(string)row[2]] is JObject finish)
                || !Number(finish["roughness"],out double rough)
                || !Number(finish["metalness"],out double metalness)
                || finish["surface"]?.Type!=JTokenType.String) return false;
            string surface=(string)finish["surface"];
            if (surface!="metal" && surface!="matte")return false;
            result=Paint(rough,metalness,surface=="metal");return true;
        }
        public static int Group(char shade,bool custom,bool trimPaint)
        {
            if ("pdgeswlmk".IndexOf(shade)<0) return -1;
            if (shade=='k') return 2;
            if (custom && (shade=='d' || (shade=='m' && trimPaint))) return 3;
            if (shade=='m' || shade=='w') return 1;
            return 0;
        }
        public static string Tint(string sector) => sector switch
        {
            "hub"=>"#749eae", "quarry"=>"#62c493", "haven"=>"#709b87", "abyss"=>"#9c6ab8", "drift"=>"#b08a61", "foundry"=>"#c86d42", "reach"=>"#4aa396", "rim"=>"#985457", _=>"#7e91a5"
        };
        public readonly struct Panel
        {
            public readonly double Width,Height,X,Y,Z,Intensity;
            public readonly string Color;
            public Panel(double w,double h,double x,double y,double z,string color,double intensity)
            { Width=w;Height=h;X=x;Y=y;Z=z;Color=color;Intensity=intensity; }
        }
        public static Panel[] Panels(string sector) => new[]
        {
            new Panel(70,32,45,55,-35,"#ffe3ba",2.6),
            new Panel(90,55,-60,15,25,Tint(sector),1.3),
            new Panel(160,160,0,-80,0,"#162330",.35),
            new Panel(12,90,-40,30,55,"#e0f2ff",4.5),
            new Panel(90,18,0,65,25,"#dceeff",2.8),
            new Panel(90,40,0,20,65,"#c9dfeb",1.8),
        };
        public static double CavityMultiplier(double cavity,double detail)=>1-detail*cavity*.32;
        public static double GrainPhase(double x,double y,double z)=>x*235+y*13+z*17;
        public static double RoughnessWithGrain(double rough,double detail,double phase,double phaseWidth,bool steel)
        {
            double grain=Math.Sin(phase)/(1+Math.Abs(phaseWidth));
            return Math.Max(.08,Math.Min(1,rough+detail*grain*(steel?.045:.018)));
        }
    }
}
