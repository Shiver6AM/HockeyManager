#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.UIElements;

namespace HockeyGM.Game.Editor
{
    /// <summary>
    /// Makes the Windows build: match/unity/Builds/Windows/HockeyGM.exe, with the fixture games inside.
    /// Run it from the menu, or in batch mode with -executeMethod HockeyGM.Game.Editor.PlayerBuilder.Windows.
    /// </summary>
    public static class PlayerBuilder
    {
        public const string Output = "Builds/Windows/HockeyGM.exe";
        private const string Materials = "Assets/Match/Resources/Materials";
        private const string Streaming = "Assets/StreamingAssets";

        /// <summary>The template materials <see cref="Mats"/> loads: being in Resources keeps their shaders in a build.</summary>
        [MenuItem("HockeyGM/Make material templates")]
        public static void MakeMaterials()
        {
            Directory.CreateDirectory(Materials);
            for (var kind = 0; kind < Mats.Templates.Length; kind++)
            {
                var path = $"{Materials}/{Mats.Templates[kind]}.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) continue;
                var m = new Material(Shader.Find(kind == 0 ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Unlit"));
                if (kind == 2) Mats.MakeClear(m);
                AssetDatabase.CreateAsset(m, path);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>The interface's panel: laid out for 1920 x 1080 and scaled to the window's height. As an asset, a build keeps its shaders.</summary>
        [MenuItem("HockeyGM/Make interface panel")]
        public static void MakePanel()
        {
            const string path = "Assets/Match/Resources/UI/Panel.asset";
            if (AssetDatabase.LoadAssetAtPath<PanelSettings>(path) != null) return;
            var p = ScriptableObject.CreateInstance<PanelSettings>();
            p.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>("Assets/Match/Resources/UI/Theme.tss");
            p.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            p.referenceResolution = new Vector2Int(1920, 1080);
            p.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            p.match = 1;
            AssetDatabase.CreateAsset(p, path);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("HockeyGM/Build for Windows")]
        public static void Windows()
        {
            MakeMaterials();
            MakePanel();
            var had = Directory.Exists(Streaming);
            var fixtures = Path.Combine(Streaming, "fixtures");
            try
            {
                Directory.CreateDirectory(fixtures);
                foreach (var f in Directory.GetFiles(MatchApp.FixturesDir(), "*.setup.json"))
                    File.Copy(f, Path.Combine(fixtures, Path.GetFileName(f)), true);
                AssetDatabase.Refresh();
                // The contract is read by reflection: nothing may be stripped.
                PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Disabled);
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { SceneBuilder.ScenePath },
                    locationPathName = Output,
                    target = BuildTarget.StandaloneWindows64,
                });
                Debug.Log($"Build {report.summary.result}: {report.summary.outputPath}, {report.summary.totalErrors} errors");
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new Exception("The build failed");
            }
            finally
            {
                AssetDatabase.DeleteAsset(had ? fixtures : Streaming);
            }
        }
    }
}
