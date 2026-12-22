#nullable enable
using UnityEditor;

namespace HockeyGM.Game.Editor
{
    /// <summary>How the Blender models come in (match/art/build_models.py makes them): a plain rig, no clips, materials by name.</summary>
    public sealed class PlayerModels : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.Contains("/Resources/Players/")) return;
            var i = (ModelImporter)assetImporter;
            i.animationType = ModelImporterAnimationType.Generic;
            i.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            i.importAnimation = false;
            i.importCameras = false;
            i.importLights = false;
            i.optimizeGameObjects = false;
            i.isReadable = true;
            i.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            i.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }
    }
}
