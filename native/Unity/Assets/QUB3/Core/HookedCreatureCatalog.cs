// Generated from genuine shared.js FISH/FISH_RAR and fishvox.model(); verified against existing immutable art catalog.
using System;
using System.Collections.Generic;
namespace Qub3.Native
{
    public sealed class HookedCreatureSpecies
    {
        public string Id { get; }
        public string Rarity { get; }
        public string Size { get; }
        public V3 Min { get; }
        public V3 Max { get; }
        public double RarityPull { get; }
        public double Span => Math.Max(Max.X-Min.X, Math.Max(Max.Y-Min.Y, Max.Z-Min.Z));
        public double Scale => SizeFor(Size)/Span;
        public static double SizeFor(string size) => size == "tiny" ? 2 : size == "small" ? 3 : size == "medium" ? 4.5 : size == "large" ? 6 : size == "huge" ? 8 : 3;
        internal HookedCreatureSpecies(string id, string rarity, string size, V3 min, V3 max, double rarityPull)
        { Id=id; Rarity=rarity; Size=size; Min=min; Max=max; RarityPull=rarityPull; }
    }
    public static class HookedCreatureCatalog
    {
        static readonly HookedCreatureSpecies[] entries = {
            new HookedCreatureSpecies("haven_crumbpod", "common", "tiny", new V3(-5.5,-2.5,-5.5), new V3(5.5,3.5,5.5), 0.34),
            new HookedCreatureSpecies("haven_pillowfin", "common", "small", new V3(-4.5,-2.5,-7.5), new V3(4.5,2.5,5.5), 0.34),
            new HookedCreatureSpecies("haven_buttonwhorl", "common", "tiny", new V3(-4.5,-0.5,-3.5), new V3(4.5,3.5,3.5), 0.34),
            new HookedCreatureSpecies("haven_peachskip", "common", "small", new V3(-5.5,-3.5,-6.5), new V3(5.5,4.5,5.5), 0.34),
            new HookedCreatureSpecies("haven_lintbell", "common", "small", new V3(-4.5,-4.5,-4.5), new V3(4.5,4.5,4.5), 0.34),
            new HookedCreatureSpecies("haven_teacrest", "uncommon", "medium", new V3(-5.5,-1.5,-9.5), new V3(5.5,7.5,6.5), 0.5),
            new HookedCreatureSpecies("haven_mittenray", "uncommon", "medium", new V3(-6.5,-3.5,-9.5), new V3(6.5,4.5,6.5), 0.5),
            new HookedCreatureSpecies("haven_nubbock", "uncommon", "medium", new V3(-4.5,-3.5,-5.5), new V3(4.5,5.5,5.5), 0.5),
            new HookedCreatureSpecies("haven_lanternloaf", "uncommon", "large", new V3(-5.5,-3.5,-8.5), new V3(5.5,4.5,9.5), 0.5),
            new HookedCreatureSpecies("haven_apronwing", "rare", "large", new V3(-8.5,-1.5,-11.5), new V3(8.5,1.5,8.5), 0.66),
            new HookedCreatureSpecies("haven_velvetknuckle", "rare", "large", new V3(-4.5,-3.5,-9.5), new V3(4.5,4.5,12.5), 0.66),
            new HookedCreatureSpecies("haven_porchback", "legendary", "huge", new V3(-8.5,-3.5,-13.5), new V3(8.5,5.5,13.5), 0.82),
            new HookedCreatureSpecies("drift_rivetgill", "common", "small", new V3(-2.5,-1.5,-7.5), new V3(3.5,1.5,4.5), 0.34),
            new HookedCreatureSpecies("drift_crookmantle", "common", "small", new V3(-5.5,-8.5,-4.5), new V3(5.5,5.5,6.5), 0.34),
            new HookedCreatureSpecies("drift_sootspindle", "common", "tiny", new V3(-3.5,-2.5,-6.5), new V3(4.5,4.5,6.5), 0.34),
            new HookedCreatureSpecies("drift_latchling", "common", "small", new V3(-3.5,-3.5,-4.5), new V3(3.5,2.5,4.5), 0.34),
            new HookedCreatureSpecies("drift_tarnishsail", "common", "medium", new V3(-6.5,-0.5,-12.5), new V3(7.5,2.5,7.5), 0.34),
            new HookedCreatureSpecies("drift_shimgrazer", "uncommon", "medium", new V3(-4.5,-3.5,-6.5), new V3(5.5,3.5,11.5), 0.5),
            new HookedCreatureSpecies("drift_gasketcoil", "uncommon", "medium", new V3(-6.5,-2.5,-5.5), new V3(6.5,2.5,7.5), 0.5),
            new HookedCreatureSpecies("drift_offsetdrum", "uncommon", "large", new V3(-8.5,-4.5,-9.5), new V3(7.5,4.5,9.5), 0.5),
            new HookedCreatureSpecies("drift_chimneyfrond", "uncommon", "large", new V3(-7.5,-6.5,-2.5), new V3(7.5,8.5,4.5), 0.5),
            new HookedCreatureSpecies("drift_mottlefork", "rare", "large", new V3(-5.5,-3.5,-10.5), new V3(4.5,2.5,12.5), 0.66),
            new HookedCreatureSpecies("drift_pleatstalker", "rare", "large", new V3(-4.5,-3.5,-9.5), new V3(5.5,4.5,8.5), 0.66),
            new HookedCreatureSpecies("drift_keelwander", "legendary", "huge", new V3(-5.5,-4.5,-13.5), new V3(5.5,8.5,12.5), 0.82),
            new HookedCreatureSpecies("rim_hushkite", "common", "small", new V3(-6.5,-1.5,-20.5), new V3(6.5,3.5,9.5), 0.34),
            new HookedCreatureSpecies("rim_rednotch", "common", "tiny", new V3(-4.5,-1.5,-3.5), new V3(4.5,1.5,4.5), 0.34),
            new HookedCreatureSpecies("rim_veilcomb", "common", "small", new V3(-4.5,-0.5,-5.5), new V3(4.5,2.5,4.5), 0.34),
            new HookedCreatureSpecies("rim_siltprism", "common", "medium", new V3(-5.5,-6.5,-4.5), new V3(5.5,5.5,5.5), 0.34),
            new HookedCreatureSpecies("rim_palesocket", "common", "small", new V3(-6.5,-2.5,-4.5), new V3(6.5,2.5,4.5), 0.34),
            new HookedCreatureSpecies("rim_foldmorrow", "uncommon", "medium", new V3(-5.5,-2.5,-8.5), new V3(5.5,1.5,7.5), 0.5),
            new HookedCreatureSpecies("rim_needlechoir", "uncommon", "medium", new V3(-6.5,-5.5,-7.5), new V3(8.5,7.5,9.5), 0.5),
            new HookedCreatureSpecies("rim_umberscreen", "uncommon", "large", new V3(-7.5,-5.5,-1.5), new V3(7.5,7.5,2.5), 0.5),
            new HookedCreatureSpecies("rim_hollowbead", "uncommon", "medium", new V3(-3.5,-2.5,-10.5), new V3(3.5,2.5,10.5), 0.5),
            new HookedCreatureSpecies("rim_stillcairn", "rare", "large", new V3(-4.5,-4.5,-4.5), new V3(7.5,13.5,5.5), 0.66),
            new HookedCreatureSpecies("rim_vesperglass", "rare", "large", new V3(-6.5,-8.5,-4.5), new V3(6.5,7.5,4.5), 0.66),
            new HookedCreatureSpecies("rim_farwake", "legendary", "huge", new V3(-5.5,-8.5,-13.5), new V3(5.5,7.5,13.5), 0.82),
            new HookedCreatureSpecies("junk_cargo_tab", "junk", "tiny", new V3(-3.5,-0.5,-3.5), new V3(3.5,1.5,3.5), 0.12),
            new HookedCreatureSpecies("junk_bent_clip", "junk", "tiny", new V3(-2.5,-0.5,-3.5), new V3(2.5,2.5,3.5), 0.12),
            new HookedCreatureSpecies("junk_packing_block", "junk", "small", new V3(-3.5,-3.5,-3.5), new V3(3.5,3.5,3.5), 0.12),
            new HookedCreatureSpecies("junk_blind_gauge", "junk", "small", new V3(-3.5,-1.5,-3.5), new V3(3.5,3.5,3.5), 0.12),
            new HookedCreatureSpecies("junk_frayed_sleeve", "junk", "small", new V3(-3.5,-3.5,-4.5), new V3(3.5,3.5,7.5), 0.12),
            new HookedCreatureSpecies("junk_loose_spacer", "junk", "tiny", new V3(-4.5,-0.5,-4.5), new V3(4.5,1.5,4.5), 0.12),
            new HookedCreatureSpecies("junk_blank_marker", "junk", "small", new V3(-3.5,-0.5,-4.5), new V3(3.5,1.5,4.5), 0.12),
            new HookedCreatureSpecies("junk_split_shroud", "junk", "medium", new V3(-5.5,-1.5,-5.5), new V3(5.5,1.5,5.5), 0.12),
            new HookedCreatureSpecies("junk_empty_mount", "junk", "small", new V3(-3.5,-0.5,-3.5), new V3(3.5,3.5,3.5), 0.12),
        };
        public static IReadOnlyList<HookedCreatureSpecies> All { get; } = Array.AsReadOnly(entries);
        static readonly Dictionary<string,HookedCreatureSpecies> byId = MakeIndex();
        static Dictionary<string,HookedCreatureSpecies> MakeIndex()
        { var d = new Dictionary<string,HookedCreatureSpecies>(StringComparer.Ordinal); foreach (var s in entries) d.Add(s.Id,s); return d; }
        public static bool TryGet(string id, out HookedCreatureSpecies species)
        { species=null; return id != null && byId.TryGetValue(id,out species); }
        // JS charCodeAt consumes UTF-16 code units; imul then >>>0 is uint wrap per unit.
        internal static uint SourceHash(string id)
        { uint h=0; unchecked { for (int i=0;i<id.Length;i++) h=(h ^ id[i])*16777619u; } return h; }
        public static double FishPull(string id, double age)
        {
            if (!TryGet(id,out var f)) return 0;
            uint h=SourceHash(id);
            double w1=.6+(h%97)/97.0*1.1, w2=1.7+((h>>8)%89)/89.0*1.6, ph=((h>>16)%100)/100.0*6.283;
            double p=f.RarityPull*(.5+.75*Math.Pow(Math.Max(0,Math.Sin(age*w1+ph)),3)+.22*Math.Sin(age*w2));
            return p<0 ? 0 : p>1 ? 1 : p;
        }
    }
}
