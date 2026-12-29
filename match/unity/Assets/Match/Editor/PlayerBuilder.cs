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
    /// Makes the builds, with the fixture games inside: the website's (Builds/Web), and one for Windows to check and try
    /// things with (Builds/Windows/HockeyGM.exe). Run them from the menu, or in batch mode with
    /// -executeMethod HockeyGM.Game.Editor.PlayerBuilder.Web or .Windows.
    /// </summary>
    public static class PlayerBuilder
    {
        public const string Output = "Builds/Windows/HockeyGM.exe";
        public const string WebOutput = "Builds/Web";
        private const string Materials = "Assets/Match/Resources/Materials";
        private const string Packed = "Assets/Match/Resources/" + Fixtures.Packed;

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
            // The contract is read by reflection: nothing may be stripped.
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Standalone, ManagedStrippingLevel.Disabled);
            // -to <exe> builds somewhere else, so a copy someone is playing isn't written over.
            var args = Environment.GetCommandLineArgs();
            var to = Array.IndexOf(args, "-to");
            Build(BuildTarget.StandaloneWindows64, to >= 0 && to + 1 < args.Length ? args[to + 1] : Output);
        }

        /// <summary>
        /// The match the website opens: match/unity/Builds/Web. It isn't compressed here; `npm run ice` packs it and writes
        /// down what the website should fetch. In batch mode it needs -buildTarget WebGL.
        /// </summary>
        [MenuItem("HockeyGM/Build for the website")]
        public static void Web()
        {
            // (The least a Web build strips. link.xml keeps what the contract's reader finds by reflection.)
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Minimal);
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.nameFilesAsHashes = false;
            PlayerSettings.WebGL.dataCaching = false; // the page keeps the files itself
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.wasm2023 = true;
            PlayerSettings.WebGL.initialMemorySize = 256;
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSpeed);
            Build(BuildTarget.WebGL, WebOutput);
        }

        /// <summary>What other people made that's in the game goes out with their terms beside it.</summary>
        private static void Licences(string beside)
        {
            var to = Directory.CreateDirectory(Path.Combine(beside, "Licences")).FullName;
            foreach (var (from, pattern) in new[] { ("../art/scan", "LICENSE*"), ("../art/fonts", "LICENSE*"), ("Assets/Match/Resources/UI", "*LICENSE.txt"), ("Assets/Match/Resources/Sounds", "Credits.txt") })
                foreach (var f in Directory.GetFiles(from, pattern))
                    File.Copy(f, Path.Combine(to, Path.GetFileNameWithoutExtension(f) + (from.EndsWith("fonts") ? "-fonts" : from.EndsWith("Sounds") ? "-sounds" : "") + ".txt"), true);
        }

        /// <summary>A build that also says how long the graphics card takes over a frame (for -smoke dir -levels). Not one to play or hand out.</summary>
        public static void Measuring(string output) => Build(BuildTarget.StandaloneWindows64, output, BuildOptions.Development);

        private static void Build(BuildTarget target, string output, BuildOptions options = BuildOptions.None)
        {
            MakeMaterials();
            MakePanel();
            try
            {
                Directory.CreateDirectory(Packed);
                foreach (var f in Directory.GetFiles(Fixtures.Dir, "*.setup.json"))
                    File.Copy(f, Path.Combine(Packed, Path.GetFileName(f)), true);
                AssetDatabase.Refresh();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { SceneBuilder.ScenePath }, locationPathName = output, target = target, options = options });
                Debug.Log($"Build {report.summary.result}: {report.summary.outputPath}, {report.summary.totalErrors} errors");
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new Exception("The build failed");
                if (target == BuildTarget.StandaloneWindows64) Licences(Path.GetDirectoryName(output)!);
            }
            finally
            {
                AssetDatabase.DeleteAsset(Packed);
            }
        }
    }
}
