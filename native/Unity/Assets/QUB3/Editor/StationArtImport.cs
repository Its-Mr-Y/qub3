using System;
using UnityEditor;

namespace Qub3.UnityClient.Editor
{
    // The 11 Workshop PNGs under StationArt/ have 2-line .meta stubs without a TextureImporter block,
    // so Unity 6000 otherwise defaulted them to 6-face Cubemaps (~32 MB each) causing
    // Resources.Load<Texture2D>("StationArt/...") to return null.
    public sealed class StationArtImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/QUB3/Runtime/Resources/StationArt/", StringComparison.Ordinal) ||
                !assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.textureShape = TextureImporterShape.Texture2D;
            // Preserves exact 1536x1024 3:2 aspect ratio.
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.mipmapEnabled = false;
            texture.alphaIsTransparency = true;
            texture.sRGBTexture = true;
            texture.maxTextureSize = 1024;
            texture.textureCompression = TextureImporterCompression.Compressed;
        }
    }
}
