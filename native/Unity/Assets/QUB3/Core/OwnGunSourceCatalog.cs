using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Qub3.Native
{
    // Source shared.js GUNS/GUNS2/HULLS.size/WEAPONS. Display only: an id
    // must still be established by an accepted, verified current loadout.
    public static class OwnGunSourceCatalog
    {
        public const double Voxel = .21;
        public const double OverchargeRate = 1.3;
        public const double SiegeProjectile = 1.35;
        public const double SiegeHeat = .6;
        public const double AimConeCosine = .9800665778412416; // Math.cos(.2) in original JS
        public const double CoolingPerSecond = .24;
        public sealed class Hull
        {
            public readonly string Key;
            public readonly double Size;
            public readonly V3 Primary, Secondary;
            public Hull(string key,double size,V3 primary,V3 secondary)
            { Key=key;Size=size;Primary=primary;Secondary=secondary; }
            public V3 Mount(int slot) => slot==0?Primary:slot==1?Secondary:
                throw new ArgumentOutOfRangeException(nameof(slot));
        }
        public sealed class Weapon
        {
            public readonly string Key;
            public readonly double Rate, Speed, Heat, Spread, Size, Life;
            public readonly int Color;
            public readonly bool Beam, Rocket;
            public Weapon(string key,double rate,double speed,double heat,double spread,double size,double life,int color,bool beam=false,bool rocket=false)
            {Key=key;Rate=rate;Speed=speed;Heat=heat;Spread=spread;Size=size;Life=life;Color=color;Beam=beam;Rocket=rocket;}
        }
        static V3 V(int x,int y,int z) => new V3(x,y,z);
        public static readonly IReadOnlyDictionary<string,Hull> Hulls = new ReadOnlyDictionary<string,Hull>(
            new Dictionary<string,Hull>(StringComparer.Ordinal) {
                {"interceptor",new Hull("interceptor",.85,V(8,-2,-8),V(2,-2,-16))},
                {"recon",new Hull("recon",.88,V(6,-2,-10),V(0,-2,-20))},
                {"fighter",new Hull("fighter",1,V(12,0,-12),V(6,-2,-10))},
                {"engineer",new Hull("engineer",1.15,V(8,-2,-8),V(2,-2,-14))},
                {"lancer",new Hull("lancer",1.2,V(4,0,-14),V(0,0,-30))},
                {"frigate",new Hull("frigate",1.25,V(10,6,-10),V(6,-4,-18))},
                {"harpoon",new Hull("harpoon",1,V(12,-2,-2),V(0,0,-24))},
                {"mirage",new Hull("mirage",.88,V(10,0,-8),V(0,0,-20))},
                {"aegis",new Hull("aegis",1.25,V(12,0,-12),V(0,-6,-22))},
                {"prism",new Hull("prism",1,V(10,-2,0),V(0,0,-22))},
                {"sapper",new Hull("sapper",1,V(12,-2,-6),V(0,-2,-20))},
                {"breaker",new Hull("breaker",1,V(6,-2,-12),V(0,-2,-20))},
                {"breacher",new Hull("breacher",1.2,V(12,-2,-8),V(0,-6,-12))},
                {"anchor",new Hull("anchor",.9,V(8,-2,-2),V(0,-2,-18))},
                {"oracle",new Hull("oracle",1,V(10,0,2),V(0,-2,-16))},
                {"furnace",new Hull("furnace",1.15,V(12,-2,0),V(0,-2,-22))}
            });
        public static readonly IReadOnlyDictionary<string,Weapon> Weapons = new ReadOnlyDictionary<string,Weapon>(
            new Dictionary<string,Weapon>(StringComparer.Ordinal) {
                {"laser",new Weapon("laser",.1,700,.038,0,.35,1.22,0x9ff4ff,beam:true)},
                {"kinetic",new Weapon("kinetic",.115,560,.05,.01,.5,.68,0xffd27a)},
                {"rocket",new Weapon("rocket",.52,280,.12,.004,.9,2.15,0xff8a3d,rocket:true)},
                {"mag",new Weapon("mag",1.15,1400,.2,0,.45,.75,0xc9a2ff)},
                {"flak",new Weapon("flak",.72,620,.16,.055,.42,.58,0xffb85c)},
                {"plasma",new Weapon("plasma",.88,340,.17,.012,1.05,1.85,0xff4db8)},
                {"mortar",new Weapon("mortar",.88,340,.17,.012,1.05,1.85,0xff4db8)},
                {"arc",new Weapon("arc",.24,920,.065,.008,.44,.85,0x3cf0ff)},
                {"gatling",new Weapon("gatling",.058,660,.022,.024,.32,.64,0xffe484)},
                {"medbeam",new Weapon("medbeam",.12,750,.032,0,.4,1.0,0x46ff9e,beam:true)}
            });
    }
}
