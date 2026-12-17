using System;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Canvas livery PNGs have minimal .meta stubs. Unity 6000 can otherwise
    // interpret their square images as Cubemaps, leaving Resources.Load<Texture2D> empty.
    public sealed class LiveryArtImport : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/QUB3/Runtime/Resources/OriginalLiveries/", StringComparison.Ordinal)
                || !assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                return;

            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.textureShape = TextureImporterShape.Texture2D;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.alphaIsTransparency = true;
            texture.sRGBTexture = true;
            texture.mipmapEnabled = true;
            texture.maxTextureSize = 512;
            texture.textureCompression = TextureImporterCompression.Uncompressed;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
        }
    }
}
