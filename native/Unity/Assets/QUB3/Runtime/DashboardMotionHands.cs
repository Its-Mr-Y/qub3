using System.Collections.Generic;
using UnityEngine;

namespace Qub3.UnityClient
{
    // OriginalArt.Voxels reflects Z: positive cell Z is towards the pilot. Stamp
    // one solid per grip so fingers, thumb switch and cuff move together.
    static class DashboardMotionHands
    {
        static readonly Color Ink = new Color32(16, 22, 41, 255);
        static readonly Color Rubber = new Color32(33, 45, 66, 255);
        static readonly Color Steel = new Color32(98, 117, 146, 255);
        static readonly Color Ice = new Color32(207, 234, 255, 255);

        sealed class Blocks
        {
            readonly Dictionary<(int, int, int), OriginalArt.Cell> cells = new Dictionary<(int, int, int), OriginalArt.Cell>();
            public int Side = 1;

            public void Box(Color color, int x0, int x1, int y0, int y1, int z0, int z1)
            {
                for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                    cells[(Side * x, y, z)] = new OriginalArt.Cell { X = Side * x, Y = y, Z = z, Color = color };
            }

            public Transform Finish(string name, Transform parent)
            {
                var model = OriginalArt.Voxels(name, new List<OriginalArt.Cell>(cells.Values), 1, Vector3.zero, null);
                model.AddComponent<OwnedUnityResources>().CaptureMeshes();
                model.transform.SetParent(parent, false);
                return model.transform;
            }
        }

        public static Transform Grip(Transform parent, string look, int side)
        {
            int species = look[0] - '0';
            Color tone = PilotArt.ColorFor(3, look[3] - '0', species);
            Color suit = PilotArt.ColorFor(4, look[4] - '0', species);
            Color trim = PilotArt.ColorFor(5, look[5] - '0', species);
            var b = new Blocks { Side = side };
            // Flared yoke handle with the seated model's red hat switch and ice telltale.
            b.Box(Ink, -2, 2, -2, 1, -2, 2);
            b.Box(Steel, -1, 1, 2, 3, -1, 1);
            b.Box(Ink, -1, 1, 4, 11, -1, 1);
            b.Box(Rubber, -2, 1, 10, 11, -1, 1);
            b.Box(new Color32(255, 103, 87, 255), -1, 0, 12, 12, 0, 1);
            b.Box(Ice, 0, 1, 10, 10, 2, 2);

            // Sleeve steps towards the seat. Piped cuff remains in frame even at 60°.
            b.Box(Color.Lerp(suit, Ink, .38f), 2, 7, -6, 0, 3, 7);
            b.Box(suit, 1, 6, -2, 3, 2, 6);
            b.Box(trim, 0, 6, 3, 4, 1, 6);
            b.Box(Rubber, -1, 4, 5, 8, 2, 4);
            b.Box(Rubber, 2, 4, 5, 9, -1, 2);
            b.Box(trim, 4, 4, 6, 8, 0, 3);
            b.Box(Rubber, -3, -1, 7, 9, 2, 3);
            // Padded gauntlet, webbed three-lobe glove, or articulated gripper.
            if (species == 0)
            {
                for (int y = 5; y <= 9; y += 2) b.Box(Steel, -3, -2, y, y, -1, 1);
                b.Box(suit, 0, 3, 6, 8, 5, 5);
                b.Box(trim, 1, 2, 7, 7, 6, 6);
                b.Box(Steel, -3, -2, 9, 9, 3, 4);
            }
            else if (species == 1)
            {
                b.Box(tone, -3, -2, 5, 6, -1, 1);
                b.Box(tone, -3, -2, 8, 9, -1, 1);
                b.Box(tone, -4, -2, 8, 9, 3, 4);
                b.Box(tone, 0, 3, 6, 9, 4, 5);
                for (int i = 0; i < 3; i++) b.Box(trim, i, i, 7 + i % 2, 7 + i % 2, 6, 6);
            }
            else
            {
                b.Box(tone, -1, 4, 5, 9, 4, 5);
                b.Box(Ink, 0, 3, 6, 8, 6, 6);
                b.Box(trim, 1, 2, 7, 7, 7, 7);
                b.Box(Steel, 5, 5, 5, 9, 0, 4);
                for (int y = 5; y <= 9; y += 4)
                {
                    b.Box(Ice, -4, -2, y, y + 1, -1, 1);
                    b.Box(tone, -4, -3, y, y + 1, 2, 3);
                }
            }
            return b.Finish(side < 0 ? "Cockpit pilot left hand" : "Cockpit pilot right hand", parent);
        }

        public static Transform Shelf(Transform parent)
        {
            // Bolted to the starboard canopy post, never parented to the spring.
            var b = new Blocks();
            b.Box(Ink, -1, 1, -10, -2, -2, -1);
            b.Box(Rubber, -2, 2, -3, -2, -2, 0);
            b.Box(Steel, -3, 3, -1, -1, -2, 1);
            b.Box(Ink, -4, 4, 0, 0, -2, 1);
            return b.Finish("Starboard dashboard riser", parent);
        }
    }
}
