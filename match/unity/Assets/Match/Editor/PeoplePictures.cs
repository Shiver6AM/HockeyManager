#nullable enable
using UnityEditor;
using UnityEngine;

namespace HockeyGM.Game.Editor
{
    /// <summary>How the pictures on faces and hair come in (match/art/scan/skins.py, build_people.py and build_crowd.py draw them).</summary>
    public sealed class PeoplePictures : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/People/")) return;
            var i = (TextureImporter)assetImporter;
            var (skin, hair, pores) = (assetPath.EndsWith(".jpg"), assetPath.EndsWith("Strands.png"), assetPath.EndsWith("Pores.png"));
            i.textureType = TextureImporterType.Default;
            i.sRGBTexture = skin;
            i.npotScale = TextureImporterNPOTScale.None; // the skins are half as wide again as they're high
            i.alphaSource = TextureImporterAlphaSource.FromInput;
            i.alphaIsTransparency = false;
            i.mipmapEnabled = true;
            // Small versions of the hair keep as much hair as the big one.
            i.mipMapsPreserveCoverage = hair;
            i.alphaTestReferenceValue = 0.35f;
            i.wrapModeU = pores || assetPath.Contains("Crowd") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            i.wrapModeV = pores ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            i.anisoLevel = assetPath.Contains("Crowd") ? 2 : 8;
            i.maxTextureSize = 4096;
            i.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Standalone", overridden = true, maxTextureSize = 4096, format = TextureImporterFormat.BC7 });
        }

        public override uint GetVersion() => 3;
    }
}
