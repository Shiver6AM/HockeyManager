#nullable enable
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace HockeyGM.Game.Editor
{
    /// <summary>
    /// Builds Assets/Match/Scenes/GrayBox.unity: a camera and one object with <see cref="MatchApp"/>,
    /// which builds the rink and everything else when it starts. Run it from the menu, or in batch
    /// mode with -executeMethod HockeyGM.Game.Editor.SceneBuilder.Build.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/Match/Scenes/GrayBox.unity";

        [MenuItem("HockeyGM/Build gray-box scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = new GameObject("Main Camera") { tag = "MainCamera" };
            cam.AddComponent<Camera>();
            cam.AddComponent<AudioListener>();
            cam.transform.position = new Vector3(0, 14, -28);
            cam.transform.LookAt(Vector3.zero);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sun.transform.rotation = Quaternion.Euler(60, 30, 0);
            new GameObject("Match").AddComponent<MatchApp>();

            System.IO.Directory.CreateDirectory("Assets/Match/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log($"Built {ScenePath}");
        }
    }
}
