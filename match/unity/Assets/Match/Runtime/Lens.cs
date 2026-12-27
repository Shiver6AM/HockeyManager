#nullable enable
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace HockeyGM.Game
{
    /// <summary>
    /// The light in the building and how the camera takes it: lamps high over the ice, what the room gives back (a picture of it
    /// taken once from centre ice), and the television look on top (Resources/Look).
    /// </summary>
    public sealed class Lens : MonoBehaviour
    {
        private ReflectionProbe _room = null!;
        private Camera? _camera;
        private Light _lamp = null!;
        private int _level = 2;
        private DepthOfField? _depth;
        private int _wait = 3;

        public static Lens Build(Transform parent, Camera camera, Light lamp)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            var l = go.AddComponent<Lens>();
            l.Lamps(lamp);
            l.Room();
            l.Look(camera);
            return l;
        }

        private void Lamps(Light lamp)
        {
            _lamp = lamp;
            // One set of lamps throws the shadows that count; a building full of them fills in the rest.
            lamp.type = LightType.Directional;
            lamp.intensity = Bright;
            lamp.color = new Color(1f, 0.985f, 0.955f);
            lamp.shadows = LightShadows.Soft;
            lamp.shadowStrength = 0.72f;
            lamp.transform.rotation = Quaternion.Euler(68, 32, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Sky;
            RenderSettings.ambientEquatorColor = Round;
            RenderSettings.ambientGroundColor = Under; // off the ice
            RenderSettings.reflectionIntensity = 1;
            // From behind the far corners, for an edge of light down everyone's side.
            foreach (var (x, z) in new[] { (-24f, 17f), (24f, 17f), (-24f, -17f), (24f, -17f) })
            {
                var s = new GameObject("Corner lamp").AddComponent<Light>();
                s.transform.SetParent(transform, false);
                s.transform.localPosition = new Vector3(x, 15, z);
                s.transform.LookAt(transform.TransformPoint(new Vector3(-x * 0.15f, 0, -z * 0.2f)));
                (s.type, s.color, s.intensity, s.range, s.spotAngle, s.innerSpotAngle, s.shadows) = (LightType.Spot, new Color(0.86f, 0.93f, 1f), Corner, 60, 78, 30, LightShadows.None);
                _corners.Add(s);
            }
        }

        private void Room()
        {
            QualitySettings.realtimeReflectionProbes = true;
            _room = new GameObject("Room").AddComponent<ReflectionProbe>();
            _room.transform.SetParent(transform, false);
            _room.transform.localPosition = new Vector3(0, 3.2f, 0);
            _room.mode = ReflectionProbeMode.Realtime;
            _room.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _room.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            _room.resolution = 256;
            _room.hdr = true;
            _room.size = new Vector3(140, 1100, 110); // and the kit stage, far below
            _room.farClipPlane = 120;
            _room.clearFlags = ReflectionProbeClearFlags.SolidColor;
            _room.backgroundColor = new Color(0.01f, 0.012f, 0.018f);
            _room.cullingMask = ~(1 << 5);
        }

        /// <summary>
        /// Keep what's this many metres off sharp and let the stands behind it go soft, as a long lens does; 0 keeps everything sharp.
        /// For replays and close pictures: in play you need to see it all.
        /// </summary>
        /// <param name="after">From how far behind that it starts to blur, and how far behind it's as blurred as it gets.</param>
        public void Focus(float distance, float after = 5, float gone = 24)
        {
            if (_depth == null) return;
            var on = distance > 0;
            if (_depth.mode.value != DepthOfFieldMode.Off != on) _depth.mode.Override(on ? DepthOfFieldMode.Gaussian : DepthOfFieldMode.Off);
            if (!on) return;
            _depth.gaussianStart.Override(distance + after);
            _depth.gaussianEnd.Override(distance + gone);
        }

        /// <summary>A camera of its own (the kit editor's) that should see the way the match's does.</summary>
        public static void Television(Camera camera)
        {
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.dithering = true;
            camera.allowHDR = true;
        }

        private readonly System.Collections.Generic.List<Light> _corners = new System.Collections.Generic.List<Light>();

        /// <summary>
        /// How much of the building's light is on: 1 in a game, less when there's nobody in it. <paramref name="near"/> is for what's lit by
        /// lamps of its own, and only gets as much of the rest.
        /// </summary>
        public void Lit(float lamps, float near = 1)
        {
            _lamp.intensity = Bright * lamps;
            foreach (var c in _corners) c.intensity = Corner * lamps;
            (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = (Sky * near, Round * near, Under * near);
            RenderSettings.reflectionIntensity = near;
        }

        private const float Bright = 1.55f, Corner = 260;
        private static readonly Color Sky = new Color(0.50f, 0.53f, 0.59f), Round = new Color(0.40f, 0.425f, 0.47f), Under = new Color(0.50f, 0.53f, 0.58f);

        /// <summary>The room has changed (a new home team): take its picture again, once everything has been drawn.</summary>
        public void Again() => _wait = 3;

        private void LateUpdate() => See();

        /// <summary>From above the roof you look through it; the ice still shows the lamps.</summary>
        public void See()
        {
            if (_camera == null) return;
            var inside = _camera.transform.position.y < Layers.Hang;
            _camera.cullingMask = inside ? _camera.cullingMask | 1 << Layers.Rafters : _camera.cullingMask & ~(1 << Layers.Rafters);
        }

        private void Update()
        {
            if (_wait > 0 && --_wait == 0) _room.RenderProbe();
            if (_level == Quality.Level || _camera == null) return;
            _level = Quality.Level;
            _lamp.shadows = Quality.Soft ? LightShadows.Soft : LightShadows.Hard;
            if (UniversalRenderPipeline.asset is { } pipeline && pipeline.rendererDataList.Length > 1) _camera.GetUniversalAdditionalCameraData().SetRenderer(Quality.Renderer);
        }

        private void Look(Camera camera)
        {
            _camera = camera;
            Television(camera);
            var profile = Resources.Load<VolumeProfile>("Look");
            if (profile == null) return;
            var v = new GameObject("Look").AddComponent<Volume>();
            v.transform.SetParent(transform, false);
            v.isGlobal = true;
            v.priority = 10;
            v.sharedProfile = profile;
            if (Application.isPlaying) v.profile.TryGet(out _depth); // (its own copy, to change)
        }
    }
}
