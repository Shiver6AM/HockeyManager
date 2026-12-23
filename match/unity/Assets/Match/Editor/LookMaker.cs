#nullable enable
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HockeyGM.Game.Editor
{
    /// <summary>
    /// Writes down the television look (Resources/Look), and the plainer renderer the ice's mirror uses, as assets: a build only
    /// keeps the effects some asset asks for. Change the numbers here and run it again.
    /// </summary>
    public static class LookMaker
    {
        private const string Profile = "Assets/Match/Resources/Look.asset";

        [MenuItem("HockeyGM/Make the look")]
        public static void Make()
        {
            AssetDatabase.DeleteAsset(Profile);
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, Profile);
            T Add<T>() where T : VolumeComponent
            {
                var c = p.Add<T>(false);
                c.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(c, p);
                return c;
            }
            var tone = Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            var bloom = Add<Bloom>();
            bloom.threshold.Override(1.15f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.62f);
            bloom.highQualityFiltering.Override(true);
            var colour = Add<ColorAdjustments>();
            colour.postExposure.Override(-0.18f);
            colour.contrast.Override(14);
            colour.saturation.Override(8);
            var split = Add<ShadowsMidtonesHighlights>();
            split.shadows.Override(new Vector4(0.94f, 0.98f, 1.08f, 0));
            split.highlights.Override(new Vector4(1.01f, 1.0f, 0.985f, 0));
            // Off until a replay asks for it (Lens.Focus); it's here so that a build has it.
            var depth = Add<DepthOfField>();
            depth.mode.Override(DepthOfFieldMode.Off);
            depth.gaussianMaxRadius.Override(1.1f);
            depth.highQualitySampling.Override(true);
            var edge = Add<Vignette>();
            edge.intensity.Override(0.20f);
            edge.smoothness.Override(0.5f);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("HockeyGM/Make the mirror's renderer")]
        public static void Mirror()
        {
            const string from = "Assets/Settings/PC_Renderer.asset", to = "Assets/Settings/Mirror_Renderer.asset";
            AssetDatabase.CopyAsset(from, to);
            var r = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(to);
            var o = new SerializedObject(r);
            foreach (var f in r.rendererFeatures.ToArray()) if (f != null) Object.DestroyImmediate(f, true);
            o.FindProperty("m_RendererFeatures").ClearArray();
            o.FindProperty("m_RendererFeatureMap").ClearArray();
            o.ApplyModifiedPropertiesWithoutUndo();
            var pipeline = new SerializedObject(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset"));
            var list = pipeline.FindProperty("m_RendererDataList");
            if (list.arraySize < 2) list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(1).objectReferenceValue = r;
            pipeline.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
    }
}
