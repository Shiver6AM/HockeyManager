#nullable enable
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace HockeyGM.Game
{
    /// <summary>Layers the cameras treat differently (Unity's own names don't matter; nothing else uses these).</summary>
    public static class Layers
    {
        /// <summary>The ice and what's painted on it: the mirror doesn't see itself.</summary>
        public const int Ice = 4;
        /// <summary>What hangs over the rink. It isn't drawn for a camera above it, but the ice still reflects it.</summary>
        public const int Rafters = 8;
        /// <summary>The people in the seats.</summary>
        public const int Crowd = 9;
        /// <summary>A camera higher than this is over it (metres).</summary>
        public const float Hang = 18;

        public static void Put(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }
    }

    /// <summary>
    /// What the ice reflects: the rink filmed from as far under the ice as the camera is above it, at half its size or less (<see cref="Quality"/>), just
    /// before the camera's own picture. The ice shader reads it back to front.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [ExecuteAlways] // so that what it made is freed in the editor's tests too
    public sealed class IceMirror : MonoBehaviour
    {
        private static readonly int Mirror = Shader.PropertyToID("_Mirror"), On = Shader.PropertyToID("_MirrorOn");

        private Camera _camera = null!;
        private RenderTexture? _picture;

        /// <summary>The camera whose picture has the ice in it.</summary>
        public Camera? For;

        public static IceMirror Build(Transform parent, Camera watched)
        {
            var go = new GameObject("Ice mirror");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<IceMirror>();
            m._camera = go.AddComponent<Camera>();
            m._camera.depth = watched.depth - 10; // drawn first
            m._camera.clearFlags = CameraClearFlags.SolidColor;
            m._camera.backgroundColor = Color.black;
            m._camera.cullingMask = ~(1 << Layers.Ice | 1 << 5);
            m._camera.useOcclusionCulling = false;
            m._camera.enabled = false;
            var data = m._camera.GetUniversalAdditionalCameraData();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.requiresColorOption = CameraOverrideOption.Off;
            data.requiresDepthOption = CameraOverrideOption.Off;
            var pipeline = UniversalRenderPipeline.asset;
            if (pipeline != null && pipeline.rendererDataList.Length > 1) data.SetRenderer(1); // without the shading in corners
            m.For = watched;
            return m;
        }

        private void LateUpdate()
        {
            if (Application.isPlaying) Follow();
        }

        public void Follow()
        {
            var share = Application.isPlaying ? Quality.Mirror : 2;
            var on = share > 0 && For != null && For.isActiveAndEnabled && For.transform.position.y > 0.05f && UniversalRenderPipeline.asset != null;
            _camera.enabled = on;
            _camera.cullingMask = ~(1 << Layers.Ice | 1 << 5 | (Application.isPlaying && !Quality.MirrorsCrowd ? 1 << Layers.Crowd : 0));
            Shader.SetGlobalFloat(On, on ? 1 : 0);
            if (!on) return;
            int w = Mathf.Max(64, For!.pixelWidth / share), h = Mathf.Max(64, For.pixelHeight / share);
            if (_picture == null || _picture.width != w || _picture.height != h)
            {
                Drop();
                _picture = new RenderTexture(w, h, 24, RenderTextureFormat.DefaultHDR) { name = "Ice mirror", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
                _camera.targetTexture = _picture;
            }
            // Mirrored in the ice he'd be left-handed; turned round instead, the picture comes out left to right, which the shader undoes.
            var t = For.transform;
            Vector3 Down(Vector3 v) => new Vector3(v.x, -v.y, v.z);
            transform.SetPositionAndRotation(Down(t.position), Quaternion.LookRotation(Down(t.forward), Down(t.up)));
            (_camera.fieldOfView, _camera.aspect, _camera.nearClipPlane, _camera.farClipPlane) = (For.fieldOfView, For.aspect, For.nearClipPlane, For.farClipPlane);
            Shader.SetGlobalTexture(Mirror, _picture);
        }

        private void Drop()
        {
            if (_picture == null) return;
            _camera.targetTexture = null;
            _picture.Release();
            if (Application.isPlaying) Destroy(_picture);
            else DestroyImmediate(_picture);
            _picture = null;
        }

        private void OnDestroy()
        {
            Shader.SetGlobalFloat(On, 0);
            if (_camera != null) Drop();
        }
    }
}
