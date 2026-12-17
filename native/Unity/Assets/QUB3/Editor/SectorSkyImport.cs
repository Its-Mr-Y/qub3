using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Exact reviewed sky files only; never change arbitrary art, sprites, hulls or UI imports.
    public sealed class SectorSkyImport : AssetPostprocessor
    {
        public static bool IsSkyTexture(string path)
        {
            switch (path)
            {
                case "Assets/Resources/WorldSkies/haven-stars.png":
                case "Assets/Resources/WorldSkies/quarry-stars.png":
                case "Assets/Resources/WorldSkies/abyss-stars.png":
                case "Assets/Resources/WorldSkies/drift-stars.png":
                case "Assets/Resources/WorldSkies/foundry-stars.png":
                case "Assets/Resources/WorldSkies/reach-stars.png":
                case "Assets/Resources/WorldSkies/rim-stars.png":
                case "Assets/Resources/WorldSkies/gravlab-stars.png":
                case "Assets/Resources/WorldSkies/greenhouse-stars.png":
                case "Assets/Resources/WorldSkies/crucible-stars.png":
                case "Assets/Resources/WorldSkies/strike-stars.png":
                case "Assets/Resources/WorldSkies/sky-6.jpg":
                case "Assets/Resources/WorldSkies/sky-7.jpg":
                case "Assets/Resources/WorldSkies/sky-8.jpg":
                case "Assets/Resources/WorldSkies/sky-9.jpg":
                case "Assets/Resources/WorldSkies/sky-10.jpg":
                case "Assets/Resources/CurrentSectorsV325/qub3-skybox-4-b9d05f58.jpg":
                case "Assets/Resources/CurrentSectorsV325/qub3-skybox-1-starless-d0aab598.jpg":
                case "Assets/Resources/CurrentSectorsV325/qub3-skybox-3-unsmooth-315aa31f.jpg":
                case "Assets/Resources/CurrentSectorsV325/qub3-skybox-5-starless-5722bc71.jpg":
                case "Assets/Resources/OriginalSectors/qub3-skybox-4-b9d05f58.jpg":
                case "Assets/Resources/OriginalSectors/qub3-skybox-1-starless-d0aab598.jpg":
                case "Assets/Resources/OriginalSectors/qub3-skybox-3-unsmooth-315aa31f.jpg":
                case "Assets/Resources/OriginalSectors/qub3-skybox-5-starless-5722bc71.jpg":
                // Existing OriginalArt aliases keep their original mapping and source bytes.
                case "Assets/Resources/OriginalArt/hub-sky.jpg":
                case "Assets/Resources/OriginalArt/haven-sky.jpg":
                case "Assets/Resources/OriginalArt/drift-sky.jpg":
                case "Assets/Resources/OriginalArt/rim-sky.jpg":
                case "Assets/Resources/OriginalArt/stars.png":
                    return true;
                default:
                    return false;
            }
        }

        public override uint GetVersion() => 2;

        void OnPreprocessTexture()
        {
            if (!IsSkyTexture(assetPath))
                return;
            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.textureShape = TextureImporterShape.Texture2D;
            // Browser TextureLoader uses NoColorSpace with LinearSRGB output, no tonemapping.
            texture.sRGBTexture = false;
            texture.textureCompression = TextureImporterCompression.Uncompressed;
            texture.crunchedCompression = false;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.maxTextureSize = 4096;
            texture.mipmapEnabled = true;
            texture.filterMode = FilterMode.Trilinear;
            texture.wrapModeU = TextureWrapMode.Repeat;
            texture.wrapModeV = TextureWrapMode.Clamp;
            texture.wrapModeW = TextureWrapMode.Clamp;
            texture.isReadable = false;
            // Stale platform overrides must not silently reintroduce compression/resizing.
            foreach (string platform in new[] { "Standalone", "Android", "iPhone", "WebGL" })
                texture.ClearPlatformTextureSettings(platform);
        }
    }
}
