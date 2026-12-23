#nullable enable
using UnityEditor;
using UnityEngine;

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

        public override uint GetVersion() => 2;

        /// <summary>
        /// Every corner remembers where it was before anyone moved him (channels 2 and 3: metres from between his feet, and the way
        /// it faced), so the gear shader's weave and folds stay on the cloth however he bends.
        /// </summary>
        private void OnPostprocessModel(GameObject g)
        {
            if (!assetPath.Contains("/Resources/Players/")) return;
            void Keep(Mesh mesh, Transform on)
            {
                var to = g.transform.worldToLocalMatrix * on.localToWorldMatrix;
                Vector3[] at = mesh.vertices, normals = mesh.normals;
                for (var i = 0; i < at.Length; i++) at[i] = to.MultiplyPoint3x4(at[i]);
                for (var i = 0; i < normals.Length; i++) normals[i] = to.MultiplyVector(normals[i]).normalized;
                mesh.SetUVs(2, at);
                mesh.SetUVs(3, normals);
            }
            foreach (var s in g.GetComponentsInChildren<SkinnedMeshRenderer>()) Keep(s.sharedMesh, s.transform);
            foreach (var f in g.GetComponentsInChildren<MeshFilter>()) Keep(f.sharedMesh, f.transform);
        }
    }
}
