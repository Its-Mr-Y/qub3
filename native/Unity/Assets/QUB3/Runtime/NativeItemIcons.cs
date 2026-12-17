using System;
using System.Collections.Generic;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Theme-clean, transparent 16x16 pixel-art item & gear icons for every QUB3 item, weapon,
    // module, ore, ingot, drop, Bio crop/seed/gas/ration/cell, and tooltip (cached, zero GC per frame).
    public static class NativeItemIcons
    {
        static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        public static Color RarityColor(string rarity, bool starter = false, bool oneOfOne = false)
        {
            if (starter) return new Color(0.56f, 0.70f, 0.84f, 1f);
            if (oneOfOne) return new Color(1.00f, 0.24f, 0.34f, 1f);
            switch ((rarity ?? "").ToLowerInvariant())
            {
                case "unique": return new Color(1.00f, 0.24f, 0.34f, 1f);
                case "legendary":
                case "ascended": return new Color(0.98f, 0.78f, 0.26f, 1f);
                case "exotic": return new Color(0.76f, 0.44f, 1.00f, 1f);
                case "rare": return new Color(0.32f, 0.78f, 1.00f, 1f);
                case "uncommon": return new Color(0.34f, 0.90f, 0.56f, 1f);
                default: return new Color(0.64f, 0.70f, 0.78f, 1f);
            }
        }

        public static void Draw(Rect rect, string itemKey, string slot = null, string weaponFamily = null)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!string.IsNullOrEmpty(itemKey) && NativeFishIcons.Has(itemKey))
            {
                NativeFishIcons.Draw(rect, itemKey);
                return;
            }
            Texture2D tex = Get(itemKey, slot, weaponFamily);
            if (tex == null) return;
            var prev = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(rect, tex, ScaleMode.ScaleToFit, true);
            GUI.color = prev;
        }

        public static Texture2D Get(string itemKey, string slot = null, string weaponFamily = null)
        {
            string kind = ResolveKind(itemKey, slot, weaponFamily, out Color primary, out Color accent);
            string cacheKey = kind + "|" + ColorUtility.ToHtmlStringRGB(primary) + "|" + ColorUtility.ToHtmlStringRGB(accent);
            if (Cache.TryGetValue(cacheKey, out var tex) && tex != null)
                return tex;
            tex = Bake(kind, primary, accent);
            Cache[cacheKey] = tex;
            return tex;
        }

        static string ResolveKind(string key, string slot, string fam, out Color p, out Color a)
        {
            string k = (key ?? "").ToLowerInvariant();
            string s = (slot ?? "").ToLowerInvariant();
            string f = (fam ?? "").ToLowerInvariant();

            // 1. Weapons (by family or Workshop key prefix)
            if (f == "laser" || k.StartsWith("plaser") || k.Contains("wep_laser"))
            { p = Hex(0x5fd5ff); a = Hex(0xe6fbff); return "wep_laser"; }
            if (f == "kinetic" || k.StartsWith("acan") || k.Contains("wep_kinetic"))
            { p = Hex(0xd8c38a); a = Hex(0xff9248); return "wep_kinetic"; }
            if (f == "rocket" || k.StartsWith("rpod") || k.Contains("wep_rocket"))
            { p = Hex(0xff6b52); a = Hex(0xffd166); return "wep_rocket"; }
            if (f == "mag" || k.StartsWith("mdrv") || k.Contains("wep_mag"))
            { p = Hex(0x7c8dff); a = Hex(0x9bf6ff); return "wep_mag"; }
            if (f == "flak" || k.StartsWith("sflak") || k.Contains("wep_flak"))
            { p = Hex(0xf4a261); a = Hex(0xffe1a8); return "wep_flak"; }
            if (f == "plasma" || k.StartsWith("pmort") || k.Contains("wep_plasma"))
            { p = Hex(0xc77dff); a = Hex(0xff70d9); return "wep_plasma"; }
            if (f == "arc" || k.StartsWith("aemit") || k.Contains("wep_arc"))
            { p = Hex(0x48e5ff); a = Hex(0xcaf0f8); return "wep_arc"; }
            if (f == "gatling" || k.StartsWith("rgat") || k.Contains("wep_gatling"))
            { p = Hex(0xadb5bd); a = Hex(0xffb703); return "wep_gatling"; }
            if (f == "medbeam" || k.StartsWith("mbeam") || k.Contains("wep_medbeam"))
            { p = Hex(0x3df5a7); a = Hex(0xd8ffef); return "wep_medbeam"; }

            // 2. Tools & Ship Modules
            if (k.StartsWith("mlaser")) { p = Hex(0xffb703); a = Hex(0xfff3b0); return "tool_mining"; }
            if (k.StartsWith("rig")) { p = Hex(0x4ecdc4); a = Hex(0xc7f9cc); return "tool_fishing"; }
            if (k.StartsWith("scoop") || f == "scoop") { p = Hex(0x38e8d8); a = Hex(0xffe066); return "tool_scoop"; }
            if (s == "shield" || k.StartsWith("sboost") || k.Contains("_shd_"))
            { p = Hex(0x4cc9f0); a = Hex(0xbde0fe); return "mod_shield"; }
            if (s == "thruster" || k.StartsWith("armor") || k.Contains("_thr_"))
            { p = Hex(0xff8c42); a = Hex(0xffe066); return "mod_thruster"; }
            if (s == "utility" || k.StartsWith("cargo") || k.StartsWith("wtune") || k.Contains("_utl_"))
            { p = Hex(0xa0c4ff); a = Hex(0x72efdd); return "mod_utility"; }
            if (s == "weapon")
            { p = Hex(0x5fd5ff); a = Hex(0xffffff); return "wep_laser"; }

            // 3. Ores (T1-T6 + Prismatic Qubite)
            if (k == "lumen") { p = Hex(0x48cae4); a = Hex(0xcaf0f8); return "ore"; }
            if (k == "pyrene") { p = Hex(0xff9f1c); a = Hex(0xffe599); return "ore"; }
            if (k == "qubite") { p = Hex(0x9d4edd); a = Hex(0xe0aaff); return "ore"; }
            if (k == "aetherium") { p = Hex(0x2ec4b6); a = Hex(0x9bf6ff); return "ore"; }
            if (k == "solarium") { p = Hex(0xffc300); a = Hex(0xfff3b0); return "ore"; }
            if (k == "voidstone") { p = Hex(0xe63946); a = Hex(0xc77dff); return "ore"; }
            if (k == "prism") { p = Hex(0xff59d6); a = Hex(0x72efdd); return "prism"; }

            // 4. Refined materials
            if (k == "plate") { p = Hex(0x8d99ae); a = Hex(0xedf2f4); return "ingot"; }
            if (k == "lens") { p = Hex(0x48bfe3); a = Hex(0xe0fbfc); return "lens"; }
            if (k == "charge") { p = Hex(0xf9c74f); a = Hex(0x90be6d); return "cell"; }
            if (k == "aetheringot") { p = Hex(0x2ec4b6); a = Hex(0xcbf3f0); return "ingot"; }
            if (k == "solarbar") { p = Hex(0xffb703); a = Hex(0xfff1a8); return "ingot"; }
            if (k == "voidprism") { p = Hex(0x9b5de5); a = Hex(0xf15bb5); return "prism"; }
            if (k == "liquidnitrogen") { p = Hex(0x97afff); a = Hex(0xeefcff); return "flask"; }

            // 5. Salvage & High-Zone Enemy Drops
            if (k == "salvage") { p = Hex(0x8a939e); a = Hex(0xd4a373); return "salvage"; }
            if (k == "circuitry") { p = Hex(0x52b788); a = Hex(0xffd166); return "chip"; }
            if (k == "core") { p = Hex(0x4cc9f0); a = Hex(0xf72585); return "core"; }
            if (k == "fluxcore") { p = Hex(0x56cfe1); a = Hex(0x7400b8); return "core"; }
            if (k == "plasmacell") { p = Hex(0xff7b00); a = Hex(0xffe169); return "cell"; }
            if (k == "voidheart") { p = Hex(0xff2a55); a = Hex(0xc77dff); return "core"; }
            if (k == "lattice") { p = Hex(0xb5179e); a = Hex(0x72efdd); return "prism"; }
            if (k == "wrecklead") { p = Hex(0xf4a261); a = Hex(0x5fd5ff); return "chip"; }

            // 6. Bio-Industry Trio (Seeds, Crops, Compost, Gases, Rations, Tactical Cells)
            if (k == "bio_compost") { p = Hex(0x52b788); a = Hex(0xb7e4c7); return "flask"; }
            if (k.StartsWith("seed_"))
            {
                p = k.Contains("void") ? Hex(0xc77dff) : k.Contains("orchid") ? Hex(0xff70a6)
                    : k.Contains("sol") ? Hex(0xffd166) : k.Contains("cryo") ? Hex(0x72efdd)
                    : k.Contains("pepper") ? Hex(0xff7b00) : Hex(0x52e59b);
                a = Hex(0xffffff);
                return "seed";
            }
            if (k.StartsWith("crop_"))
            {
                p = k.Contains("void") ? Hex(0xc77dff) : k.Contains("orchid") ? Hex(0xff70a6)
                    : k.Contains("sol") ? Hex(0xffd166) : k.Contains("cryo") ? Hex(0x72efdd)
                    : k.Contains("pepper") ? Hex(0xff6b35) : Hex(0x42e89d);
                a = Hex(0xd8f3dc);
                return "crop";
            }
            if (k.StartsWith("gas_"))
            {
                p = k == "gas_h2o" ? Hex(0x267cff) : k == "gas_nitrogen" ? Hex(0x97afff)
                    : k.Contains("void") ? Hex(0xd65db1) : k.Contains("aether") ? Hex(0x4cc9f0)
                    : k.Contains("slag") ? Hex(0xff6b35) : k.Contains("amber") ? Hex(0xffc857)
                    : k.Contains("velvet") ? Hex(0xc77dff) : Hex(0x48e5c2);
                a = Hex(0xeefcff);
                return "gas";
            }
            if (k.StartsWith("food_"))
            {
                p = k.Contains("void") ? Hex(0xe0aaff) : k.Contains("solar") ? Hex(0xffc300)
                    : k.Contains("cryo") ? Hex(0x72efdd) : Hex(0xff9f1c);
                a = Hex(0x52e59b);
                return "ration";
            }
            if (k == "cons_hull_patch") { p = Hex(0x3df5a7); a = Hex(0xffffff); return "cell_hull"; }
            if (k == "cons_shield_cell") { p = Hex(0x4cc9f0); a = Hex(0xe0fbfc); return "mod_shield"; }
            if (k == "cons_thermal_purge") { p = Hex(0xffb703); a = Hex(0xff595e); return "cell_vent"; }
            if (k == "cons_overdrive_cell") { p = Hex(0xff3864); a = Hex(0xffe066); return "cell_surge"; }

            // 7. Bait, Canisters, Finishes & Trails
            if (k.Contains("bait")) { p = Hex(0x4ecdc4); a = Hex(0xffe66d); return "bait"; }
            if (k.Contains("case") || k.Contains("pigment") || k.Contains("glow"))
            { p = Hex(0xf72585); a = Hex(0x4cc9f0); return "canister"; }
            if (k.Contains("trail")) { p = Hex(0x5fd5ff); a = Hex(0xff70d9); return "mod_thruster"; }

            p = Hex(0x88a8c8);
            a = Hex(0xd8ecff);
            return "salvage";
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        static Texture2D Bake(string kind, Color p, Color a)
        {
            const int S = 16;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "QUB3ItemIcon_" + kind
            };
            var px = new Color[S * S];
            Color dark = new Color(p.r * 0.42f, p.g * 0.42f, p.b * 0.42f, 1f);
            Color rim = new Color(0.08f, 0.12f, 0.18f, 0.85f);

            void Put(int x, int y, Color c)
            {
                if (x >= 0 && x < S && y >= 0 && y < S)
                    px[y * S + x] = c;
            }
            void RectFill(int x0, int y0, int w, int h, Color c)
            {
                for (int y = y0; y < y0 + h; y++)
                    for (int x = x0; x < x0 + w; x++)
                        Put(x, y, c);
            }
            void Diag(int x0, int y0, int len, Color c)
            {
                for (int i = 0; i < len; i++) Put(x0 + i, y0 + i, c);
            }

            switch (kind)
            {
                case "wep_laser":
                    RectFill(2, 6, 7, 4, dark); RectFill(3, 7, 5, 2, p);
                    RectFill(9, 7, 5, 2, a); Put(14, 7, p); Put(14, 8, p);
                    Put(4, 5, p); Put(4, 10, p);
                    break;
                case "wep_kinetic":
                    RectFill(2, 5, 6, 6, dark); RectFill(3, 6, 4, 4, p);
                    RectFill(8, 6, 6, 1, p); RectFill(8, 9, 6, 1, p);
                    Put(14, 6, a); Put(14, 9, a);
                    break;
                case "wep_rocket":
                    RectFill(3, 5, 7, 6, dark); RectFill(4, 6, 5, 4, p);
                    RectFill(10, 6, 2, 4, a); RectFill(12, 7, 2, 2, a);
                    Put(2, 5, a); Put(2, 10, a); Put(1, 7, a); Put(1, 8, a);
                    break;
                case "wep_mag":
                    RectFill(2, 5, 11, 2, p); RectFill(2, 9, 11, 2, p);
                    RectFill(3, 7, 9, 2, a); RectFill(1, 6, 2, 4, dark);
                    break;
                case "wep_flak":
                    RectFill(2, 6, 6, 4, dark); RectFill(3, 7, 5, 2, p);
                    Put(10, 8, a); Put(12, 10, a); Put(12, 6, a); Put(13, 8, p); Put(10, 11, p); Put(10, 5, p);
                    break;
                case "wep_plasma":
                    RectFill(2, 6, 5, 4, dark);
                    RectFill(8, 5, 5, 6, p); RectFill(9, 6, 3, 4, a);
                    Put(7, 7, p); Put(7, 8, p); Put(13, 7, p); Put(13, 8, p);
                    break;
                case "wep_arc":
                    RectFill(2, 5, 4, 6, dark); RectFill(3, 6, 2, 4, p);
                    Put(6, 8, a); Put(7, 9, a); Put(8, 8, a); Put(9, 7, a); Put(10, 8, a); Put(11, 10, a); Put(12, 9, p); Put(13, 7, a);
                    break;
                case "wep_gatling":
                    RectFill(2, 5, 5, 6, dark);
                    RectFill(7, 5, 7, 1, p); RectFill(7, 7, 7, 2, a); RectFill(7, 10, 7, 1, p);
                    RectFill(10, 4, 1, 8, dark);
                    break;
                case "wep_medbeam":
                    RectFill(6, 2, 4, 12, p); RectFill(2, 6, 12, 4, p);
                    RectFill(7, 3, 2, 10, a); RectFill(3, 7, 10, 2, a);
                    break;
                case "tool_mining":
                    Diag(3, 3, 9, dark); Diag(4, 3, 8, p);
                    RectFill(10, 10, 4, 4, a); Put(13, 13, p);
                    break;
                case "tool_fishing":
                    Diag(2, 2, 10, p);
                    for (int y = 5; y <= 11; y++) Put(12, y, a);
                    Put(11, 4, a); Put(10, 5, a); Put(12, 4, a);
                    break;
                case "tool_scoop":
                    // Flared nebula gas collector intake with glowing compression rings
                    RectFill(2, 6, 4, 4, dark); RectFill(3, 7, 3, 2, p);
                    RectFill(6, 5, 3, 6, p); RectFill(9, 4, 2, 8, dark);
                    RectFill(10, 4, 2, 8, p); RectFill(12, 3, 2, 10, a);
                    RectFill(7, 7, 4, 2, a); Put(14, 5, p); Put(14, 10, p);
                    break;
                case "mod_shield":
                    RectFill(4, 3, 8, 10, dark); RectFill(5, 4, 6, 8, p);
                    RectFill(6, 2, 4, 1, p); RectFill(6, 13, 4, 1, p);
                    RectFill(6, 6, 4, 4, a);
                    break;
                case "mod_thruster":
                    RectFill(5, 5, 8, 6, dark); RectFill(6, 6, 6, 4, p);
                    RectFill(2, 6, 3, 4, a); Put(1, 7, a); Put(1, 8, a);
                    break;
                case "mod_utility":
                    RectFill(3, 3, 10, 10, dark); RectFill(4, 4, 8, 8, p);
                    RectFill(6, 6, 4, 4, a);
                    break;
                case "ore":
                    RectFill(4, 3, 8, 8, dark); RectFill(5, 4, 6, 7, p);
                    RectFill(6, 6, 3, 5, a); RectFill(9, 4, 3, 4, p); Put(7, 12, a); Put(8, 11, p);
                    break;
                case "prism":
                    for (int y = 3; y <= 12; y++)
                    {
                        int half = 5 - Math.Abs(y - 8);
                        for (int x = 8 - half; x <= 7 + half; x++)
                            Put(x, y, (x + y) % 3 == 0 ? a : p);
                    }
                    break;
                case "ingot":
                    RectFill(2, 5, 12, 6, dark); RectFill(3, 6, 10, 4, p);
                    RectFill(4, 8, 8, 2, a);
                    break;
                case "lens":
                    RectFill(4, 4, 8, 8, p); RectFill(5, 5, 6, 6, a); RectFill(6, 6, 4, 4, dark);
                    Put(6, 9, Color.white); Put(7, 9, Color.white);
                    break;
                case "cell":
                    RectFill(5, 2, 6, 12, dark); RectFill(6, 3, 4, 10, p);
                    RectFill(7, 14, 2, 1, a); RectFill(6, 6, 4, 3, a);
                    break;
                case "cell_hull":
                    RectFill(3, 3, 10, 10, dark); RectFill(4, 4, 8, 8, p);
                    RectFill(7, 5, 2, 6, a); RectFill(5, 7, 6, 2, a);
                    break;
                case "cell_vent":
                    RectFill(3, 3, 10, 10, dark);
                    RectFill(4, 4, 8, 2, p); RectFill(4, 7, 8, 2, a); RectFill(4, 10, 8, 2, p);
                    break;
                case "cell_surge":
                    RectFill(8, 10, 4, 3, a); RectFill(6, 7, 5, 3, p); RectFill(4, 3, 4, 4, a);
                    Put(9, 13, a); Put(5, 2, p);
                    break;
                case "chip":
                    RectFill(4, 4, 8, 8, dark); RectFill(5, 5, 6, 6, p); RectFill(7, 7, 2, 2, a);
                    for (int i = 5; i <= 10; i += 2) { Put(i, 3, a); Put(i, 12, a); Put(3, i, a); Put(12, i, a); }
                    break;
                case "core":
                    RectFill(4, 4, 8, 8, dark); RectFill(5, 5, 6, 6, p); RectFill(6, 6, 4, 4, a);
                    Put(7, 2, a); Put(8, 2, a); Put(7, 13, a); Put(8, 13, a);
                    Put(2, 7, a); Put(2, 8, a); Put(13, 7, a); Put(13, 8, a);
                    break;
                case "flask":
                    RectFill(6, 11, 4, 3, a); RectFill(4, 3, 8, 8, dark); RectFill(5, 4, 6, 6, p);
                    RectFill(6, 6, 4, 2, a);
                    break;
                case "seed":
                    RectFill(6, 4, 4, 8, dark); RectFill(7, 5, 2, 6, p);
                    Put(8, 12, a); Put(9, 13, p); Put(6, 12, p);
                    break;
                case "crop":
                    RectFill(7, 2, 2, 6, dark);
                    RectFill(4, 7, 8, 5, p); RectFill(5, 8, 6, 3, a);
                    Put(7, 13, a); Put(8, 13, a);
                    break;
                case "gas":
                    RectFill(6, 12, 4, 2, rim); RectFill(4, 3, 8, 9, dark);
                    RectFill(5, 4, 6, 7, p); Put(6, 6, a); Put(8, 8, a); Put(9, 5, a); Put(7, 9, a);
                    break;
                case "ration":
                    RectFill(3, 4, 10, 4, dark); RectFill(4, 5, 8, 3, p);
                    Put(5, 10, a); Put(5, 12, a); Put(8, 11, a); Put(8, 13, a); Put(10, 10, a); Put(10, 12, a);
                    break;
                case "bait":
                    RectFill(4, 6, 7, 4, p); RectFill(6, 7, 4, 2, a); Put(12, 8, a); Put(13, 7, a);
                    break;
                case "canister":
                    RectFill(5, 2, 6, 12, dark); RectFill(6, 4, 4, 8, p); RectFill(6, 7, 4, 2, a);
                    break;
                default: // salvage
                    RectFill(3, 4, 10, 8, dark); RectFill(4, 5, 8, 6, p);
                    Put(6, 8, a); Put(9, 6, a); Put(10, 9, a);
                    break;
            }

            tex.SetPixels(px);
            tex.Apply(false, false);
            return tex;
        }
    }
}
