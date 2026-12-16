// PROPOSED NOT INSTALLED. Generated from pinned original shared.js and _partB.js.
using System;
using System.Collections.Generic;
namespace Qub3.Native.FishingPolicy
{
 public static class FishingCatalog
 {
  public sealed class Fish { public readonly string Name,Sector,Rarity; public readonly int Level; public Fish(string n,string s,string r,int l){Name=n;Sector=s;Rarity=r;Level=l;} }
  public static readonly IReadOnlyDictionary<string,Fish> FishById = new System.Collections.ObjectModel.ReadOnlyDictionary<string,Fish>(new Dictionary<string,Fish> {
   {"haven_crumbpod",new Fish("Crumbpod","haven","common",1)},
   {"haven_pillowfin",new Fish("Pillowfin","haven","common",2)},
   {"haven_buttonwhorl",new Fish("Buttonwhorl","haven","common",4)},
   {"haven_peachskip",new Fish("Peachskip","haven","common",6)},
   {"haven_lintbell",new Fish("Lintbell","haven","common",8)},
   {"haven_teacrest",new Fish("Teacrest","haven","uncommon",10)},
   {"haven_mittenray",new Fish("Mittenray","haven","uncommon",12)},
   {"haven_nubbock",new Fish("Nubbock","haven","uncommon",14)},
   {"haven_lanternloaf",new Fish("Lanternloaf","haven","uncommon",16)},
   {"haven_apronwing",new Fish("Apronwing","haven","rare",19)},
   {"haven_velvetknuckle",new Fish("Velvetknuckle","haven","rare",22)},
   {"haven_porchback",new Fish("Porchback","haven","legendary",25)},
   {"drift_rivetgill",new Fish("Rivetgill","drift","common",10)},
   {"drift_crookmantle",new Fish("Crookmantle","drift","common",12)},
   {"drift_sootspindle",new Fish("Sootspindle","drift","common",15)},
   {"drift_latchling",new Fish("Latchling","drift","common",18)},
   {"drift_tarnishsail",new Fish("Tarnishsail","drift","common",20)},
   {"drift_shimgrazer",new Fish("Shimgrazer","drift","uncommon",24)},
   {"drift_gasketcoil",new Fish("Gasketcoil","drift","uncommon",27)},
   {"drift_offsetdrum",new Fish("Offsetdrum","drift","uncommon",30)},
   {"drift_chimneyfrond",new Fish("Chimneyfrond","drift","uncommon",33)},
   {"drift_mottlefork",new Fish("Mottlefork","drift","rare",37)},
   {"drift_pleatstalker",new Fish("Pleatstalker","drift","rare",41)},
   {"drift_keelwander",new Fish("Keelwander","drift","legendary",45)},
   {"rim_hushkite",new Fish("Hushkite","rim","common",30)},
   {"rim_rednotch",new Fish("Rednotch","rim","common",32)},
   {"rim_veilcomb",new Fish("Veilcomb","rim","common",34)},
   {"rim_siltprism",new Fish("Siltprism","rim","common",36)},
   {"rim_palesocket",new Fish("Palesocket","rim","common",38)},
   {"rim_foldmorrow",new Fish("Foldmorrow","rim","uncommon",41)},
   {"rim_needlechoir",new Fish("Needlechoir","rim","uncommon",44)},
   {"rim_umberscreen",new Fish("Umberscreen","rim","uncommon",47)},
   {"rim_hollowbead",new Fish("Hollowbead","rim","uncommon",50)},
   {"rim_stillcairn",new Fish("Stillcairn","rim","rare",53)},
   {"rim_vesperglass",new Fish("Vesperglass","rim","rare",56)},
   {"rim_farwake",new Fish("Farwake","rim","legendary",60)},
   {"junk_cargo_tab",new Fish("Cargo Tab","haven","junk",1)},
   {"junk_bent_clip",new Fish("Bent Clip","haven","junk",1)},
   {"junk_packing_block",new Fish("Packing Block","haven","junk",1)},
   {"junk_blind_gauge",new Fish("Blind Gauge","drift","junk",1)},
   {"junk_frayed_sleeve",new Fish("Frayed Sleeve","drift","junk",1)},
   {"junk_loose_spacer",new Fish("Loose Spacer","drift","junk",1)},
   {"junk_blank_marker",new Fish("Blank Marker","rim","junk",1)},
   {"junk_split_shroud",new Fish("Split Shroud","rim","junk",1)},
   {"junk_empty_mount",new Fish("Empty Mount","rim","junk",1)}
  });
  public static readonly IReadOnlyDictionary<string,bool> RigByCraftId = new System.Collections.ObjectModel.ReadOnlyDictionary<string,bool>(new Dictionary<string,bool> {
   {"mlaser2",false},
   {"cargo1",false},
   {"armor1",false},
   {"wtune1",false},
   {"sboost1",false},
   {"mlaser3",false},
   {"mlaser4",false},
   {"mlaser5",false},
   {"mlaser6",false},
   {"cargo2",false},
   {"cargo3",false},
   {"cargo4",false},
   {"cargo5",false},
   {"armor2",false},
   {"armor3",false},
   {"armor4",false},
   {"armor5",false},
   {"wtune2",false},
   {"wtune3",false},
   {"wtune4",false},
   {"wtune5",false},
   {"sboost2",false},
   {"sboost3",false},
   {"sboost4",false},
   {"sboost5",false},
   {"plaser1",false},
   {"plaser2",false},
   {"plaser3",false},
   {"plaser4",false},
   {"plaser5",false},
   {"acan1",false},
   {"acan2",false},
   {"acan3",false},
   {"acan4",false},
   {"acan5",false},
   {"rpod1",false},
   {"rpod2",false},
   {"rpod3",false},
   {"rpod4",false},
   {"rpod5",false},
   {"mdrv1",false},
   {"mdrv2",false},
   {"mdrv3",false},
   {"mdrv4",false},
   {"mdrv5",false},
   {"rig1",true},
   {"rig2",true},
   {"rig3",true},
   {"rig4",true},
   {"rig5",true},
   {"lattice",false},
   {"prismBait",false},
   {"softBait",false},
   {"peachBait",false},
   {"flashBait",false},
   {"pearlCase3",false}
  });
  public static readonly IReadOnlyDictionary<string,bool> SectorPve = new System.Collections.ObjectModel.ReadOnlyDictionary<string,bool>(new Dictionary<string,bool> {
   {"hub",false},
   {"quarry",false},
   {"haven",true},
   {"abyss",true},
   {"drift",true},
   {"foundry",true},
   {"reach",true},
   {"rim",true}
  });
  public static readonly IReadOnlyDictionary<string,string> BaitNames = new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string> {
   {"prismBait","Prism lure"},
   {"softBait","Soft-grip bait"},
   {"peachBait","Peachskip lure"},
   {"flashBait","Flash bait"}
  });
  public static readonly IReadOnlyDictionary<string,string> RarityNames = new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string> {
   {"junk","Junk"},
   {"common","Common"},
   {"uncommon","Uncommon"},
   {"rare","Rare"},
   {"legendary","Legendary"}
  });
  public static readonly IReadOnlyDictionary<string,string> RarityColors = new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string> {
   {"junk","#93a1ad"},
   {"common","#d9e4ea"},
   {"uncommon","#69ed9b"},
   {"rare","#5fb8ff"},
   {"legendary","#ffb84d"}
  });
  public static readonly IReadOnlyDictionary<string,string> RarityHints = new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string> {
   {"junk","Something light is on the line"},
   {"common","Something small is on the line"},
   {"uncommon","Something lively is on the line"},
   {"rare","Something strong is on the line"},
   {"legendary","Something enormous is on the line"}
  });
  private static readonly double[] XpAt = {0,0,83,174,276,388,512,650,801,969,1154,1358,1584,1833,2107,2411,2746,3115,3523,3973,4470,5018,5624,6291,7028,7842,8740,9730,10824,12031,13363,14833,16456,18247,20224,22406,24815,27473,30408,33648,37224,41171,45529,50339,55649,61512,67983,75127,83014,91721,101333,111945,123660,136594,150872,166636,184040,203254,224466,247886,273742};
  public static int LevelOf(double xp) { if(double.IsNaN(xp)||double.IsInfinity(xp)||xp<0)throw new ArgumentOutOfRangeException(nameof(xp)); int l=1; while(l<60 && xp>=XpAt[l+1]) l++; return l; }
 }
}
