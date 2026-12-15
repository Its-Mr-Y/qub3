using System;
using System.Collections.Generic;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Immutable presentation only: original public/_partA.js static arena torus.
    // Server/world collision still uses shared.js RING; this never creates an
    // authoritative body, an ore cell, a hit, or a local gameplay event.
    public static class ArenaRingVisual
    {
        public static GameObject Build(Transform parent)
        {
            var cells = new List<OriginalArt.Cell>();
            for (int x = -64; x <= 64; x++)
                for (int z = -64; z <= 64; z++)
                    for (int y = -9; y <= 9; y++)
                    {
                        double q = Math.Sqrt(x * x + z * z) - 54;
                        if (q * q + y * y >= 8.4 * 8.4) continue;
                        double angle = Math.Atan2(z, x);
                        int segment = (int)Math.Floor(((angle + Math.PI) / (Math.PI * 2)) * 36);
                        bool outer = Math.Sqrt(x * x + z * z) > 60;
                        bool edge = (int)Math.Floor(((angle + Math.PI) / (Math.PI * 2)) * 36 * 8) % 8 == 0;
                        bool warm = y == 0 && outer && segment % 3 == 0;
                        bool cool = !warm && Math.Abs(y) >= 7 && segment % 6 == 1;
                        Color color;
                        if (warm) color = new Color(1f, .7f, .35f);
                        else if (cool) color = new Color(.25f, .9f, .85f);
                        else
                        {
                            uint hash = unchecked((uint)((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)));
                            double j = .85 + (hash % 7) * .04;
                            double k = edge ? .62 : segment % 2 != 0 ? .9 : 1;
                            color = new Color((float)(.33 * j * k), (float)(.36 * j * k), (float)(.42 * j * k));
                        }
                        cells.Add(new OriginalArt.Cell { X = x, Y = y, Z = z, Color = color, Glow = warm || cool });
                    }
            var ring = OriginalArt.Voxels("Original arena ring (visual only)", cells, 1.5f, Vector3.zero, parent);
            ring.AddComponent<OwnedUnityResources>().CaptureMeshes();
            return ring;
        }
    }
}
