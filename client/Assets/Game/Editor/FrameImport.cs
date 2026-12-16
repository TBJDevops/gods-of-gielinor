using UnityEditor;
using UnityEngine;

namespace Pantheon.Client.EditorTools
{
    /// <summary>The avatar borders are shown from 36 to 350 pixels: they need smooth smaller versions and clean edges.</summary>
    public sealed class FrameImport : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/Frames/")) return;
            var t = (TextureImporter)assetImporter;
            t.alphaIsTransparency = true;
            t.mipmapEnabled = true;
            t.filterMode = FilterMode.Trilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
