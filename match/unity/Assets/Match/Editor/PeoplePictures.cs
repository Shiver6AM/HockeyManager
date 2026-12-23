#nullable enable
using UnityEditor;
using UnityEngine;

namespace HockeyGM.Game.Editor
{
    /// <summary>How the pictures on faces and hair come in (match/art/build_people.py and build_crowd.py draw them).</summary>
    public sealed class PeoplePictures : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/People/")) return;
            var i = (TextureImporter)assetImporter;
            var bump = assetPath.EndsWith("FaceBump.png");
            i.textureType = bump ? TextureImporterType.NormalMap : TextureImporterType.Default;
            i.sRGBTexture = assetPath.EndsWith("Face.png");
            i.alphaSource = TextureImporterAlphaSource.FromInput;
            i.alphaIsTransparency = false;
            i.mipmapEnabled = true;
            // Small versions of the hair keep as much hair as the big one.
            i.mipMapsPreserveCoverage = assetPath.EndsWith("Strands.png");
            i.alphaTestReferenceValue = 0.35f;
            i.wrapModeU = assetPath.EndsWith("Strands.png") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            i.wrapModeV = TextureWrapMode.Clamp;
            i.anisoLevel = assetPath.Contains("Crowd") ? 2 : 8;
            i.maxTextureSize = 2048;
            i.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Standalone", overridden = true, maxTextureSize = 2048, format = bump ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7 });
        }

        public override uint GetVersion() => 2;
    }
}
