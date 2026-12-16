using UnityEditor;
using UnityEngine;

namespace Pantheon.Client.EditorTools
{
    /// <summary>Resources/Stuff: sheets of 4 by 4 surfaces (stone, grass, wood ...) that become a texture array, see ArenaView.Stuff.cs.</summary>
    public sealed class StuffImport : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/Stuff/")) return;
            var t = (TextureImporter)assetImporter;
            var s = new TextureImporterSettings();
            t.ReadTextureSettings(s);
            s.textureType = TextureImporterType.Default;
            s.textureShape = TextureImporterShape.Texture2DArray;
            s.flipbookColumns = 4;
            s.flipbookRows = 4;
            s.sRGBTexture = assetPath.Contains("colour");
            s.alphaSource = TextureImporterAlphaSource.None;
            s.mipmapEnabled = true;
            s.wrapMode = TextureWrapMode.Repeat;
            s.filterMode = FilterMode.Trilinear;
            s.aniso = 8;
            t.SetTextureSettings(s);
            t.maxTextureSize = 2048;
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }
    }
}
