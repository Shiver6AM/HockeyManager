#nullable enable
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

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

        [MenuItem("HockeyGM/Build for Windows")]
        public static void Windows()
        {
            MakeMaterials();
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
