#nullable enable
using UnityEditor;
using UnityEngine;

namespace HockeyGM.Game.Editor
{
    /// <summary>How Unity takes in the pictures match/art/build_room.py makes: numbers, not colours, and never a power of two.</summary>
    public sealed class RoomPictures : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.Contains("/Resources/Room/")) return;
            var t = (TextureImporter)assetImporter;
            var name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            t.npotScale = TextureImporterNPOTScale.None;
            t.mipmapEnabled = false;
            t.wrapMode = TextureWrapMode.Clamp;
            t.sRGBTexture = name == "arena";
            t.alphaIsTransparency = false;
            t.filterMode = name.EndsWith("-sheet") ? FilterMode.Point : FilterMode.Bilinear;
            t.maxTextureSize = 4096;
            var p = t.GetPlatformTextureSettings("Standalone");
            p.overridden = true;
            p.maxTextureSize = 4096;
            p.format = assetPath.EndsWith(".exr") ? TextureImporterFormat.BC6H
                : name.EndsWith("-sheet") ? TextureImporterFormat.RG32
                : name == "look" ? TextureImporterFormat.RGBA64
                : TextureImporterFormat.BC7;
            t.SetPlatformTextureSettings(p);
        }
    }
}
