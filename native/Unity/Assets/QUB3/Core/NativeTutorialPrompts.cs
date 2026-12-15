using System;
using System.Collections.Generic;

namespace Qub3.Native
{
    // Browser TUT_STEPS prompt text (_partB.js ~2623): bound key names and the ship skill blurb.
    public static class NativeTutorialPrompts
    {
        public static readonly IReadOnlyDictionary<string, string> Blurbs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "flare", "Breaks every lock on you and throws off incoming rockets. 3 s of lock immunity." },
            { "repair", "Restores 35% of your hull over 4 s." },
            { "dash", "1 s at 2.6x speed. Close the gap or get clear." },
            { "overcharge", "6 s of 30% faster fire with no heat buildup." },
            { "bulwark", "6 s of 40% less damage, and 30% shields back for you and allies within 150 m." },
            { "cloak", "6 s hidden: no markers or locks; bots lose you. Firing ends it: +30% shot damage for 1.5 s." },
            { "deploy", "Drops a turret for 20 s that shoots enemies within 320 m and repairs allies within 90 m. One at a time." },
            { "siege", "7 s: 70% slower, +45% damage, +35% shot speed and range, 40% less heat." },
            { "tether", "Tether a target ahead within 300 m for 4 s: pull, no boost/Dash, 60% top speed. You: 80% speed. Flares/Cloak break it." },
            { "phantom", "2 decoys for 6 s: one copies you, one mirrors you. Breaks locks; rockets follow a decoy. One hit destroys a decoy." },
            { "wall", "A 40 m wall ahead of you for 6 s with 1,200 health. Enemy shots stop on it; your team shoots through." },
            { "shift", "7 s: shots use the struck shield's weakest damage type at 90% damage. Impact damage is unchanged." },
            { "mines", "5 mines: 140 explosive splash each, 30 s. Arm in 1.5 s. Visible at 80 m (Sapper: 160 m), or when revealed." },
            { "emp", "Ends enemy hull skills within 180 m, adds 5 s to their cooldowns, shuts turrets off and wipes mines, walls and beacons." },
            { "ram", "1.5 s at 2.2x speed, 50% turning; you take no impact damage. First enemy hit takes 220 hull damage and knockback." },
            { "recall", "Drop a beacon, then press again within 10 s to snap back to it with the shield you had. Enemies can shoot the beacon." },
            { "scan", "Reveals every enemy within 650 m to your team for 5 s, cloaked ones and decoys included. They take 12% more damage from your team." },
            { "vent", "Dumps your weapon heat as a 120 m explosive shockwave, up to 400 damage with both guns hot. Your guns cool at once." },
        };

        // key(action) returns the current binding label; skillName/skillKey may be null.
        public static string Text(int step, Func<string, string> key, string skillName, string skillKey)
        {
            switch (step)
            {
                case 0:
                    return "You start at rest. Hold " + key("thrUp") + " to accelerate. Move the mouse gently to steer through the glowing ring. You cannot take damage here.";
                case 1:
                    return "Hold " + key("brake") + " to come to a complete stop. Throttle stays at zero until you accelerate again.";
                case 2:
                    return "Aim at a training drone and hold " + key("fire1") + ". Aim at the small diamond to lead your shots. Release fire if the heat ring turns red. Destroy one drone.";
                case 3:
                    string blurb;
                    return "Press " + key("skill") + " for " + (skillName ?? "your ship skill") + ". "
                        + (skillKey != null && Blurbs.TryGetValue(skillKey, out blurb) ? blurb : "Watch the accepted cooldown.");
                case 4:
                    return "The Hub is your home. Follow the first-outing objective to mine in safe Haven and make your first fishing rig. Or open the menu and try an arena match.";
                default:
                    return "";
            }
        }
    }
}
