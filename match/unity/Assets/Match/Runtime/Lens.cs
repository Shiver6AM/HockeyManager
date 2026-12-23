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
            // One set of lamps throws the shadows that count; a building full of them fills in the rest.
            lamp.type = LightType.Directional;
            lamp.intensity = 1.55f;
            lamp.color = new Color(1f, 0.985f, 0.955f);
            lamp.shadows = LightShadows.Soft;
            lamp.shadowStrength = 0.72f;
            lamp.transform.rotation = Quaternion.Euler(68, 32, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.44f, 0.47f, 0.53f);
            RenderSettings.ambientEquatorColor = new Color(0.22f, 0.245f, 0.29f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.39f, 0.44f); // off the ice
            RenderSettings.reflectionIntensity = 1;
            // From behind the far corners, for an edge of light down everyone's side.
            foreach (var (x, z) in new[] { (-24f, 17f), (24f, 17f), (-24f, -17f), (24f, -17f) })
            {
                var s = new GameObject("Corner lamp").AddComponent<Light>();
                s.transform.SetParent(transform, false);
                s.transform.localPosition = new Vector3(x, 15, z);
                s.transform.LookAt(transform.TransformPoint(new Vector3(-x * 0.15f, 0, -z * 0.2f)));
                (s.type, s.color, s.intensity, s.range, s.spotAngle, s.innerSpotAngle, s.shadows) = (LightType.Spot, new Color(0.86f, 0.93f, 1f), 260, 60, 78, 30, LightShadows.None);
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

        /// <summary>The room has changed (a new home team): take its picture again, once everything has been drawn.</summary>
        public void Again() => _wait = 3;

        private void LateUpdate()
        {
            // From above the roof you look through it; the ice still shows the lamps.
            if (_camera == null) return;
            var inside = _camera.transform.position.y < Layers.Hang;
            _camera.cullingMask = inside ? _camera.cullingMask | 1 << Layers.Rafters : _camera.cullingMask & ~(1 << Layers.Rafters);
        }

        private void Update()
        {
            if (_wait > 0 && --_wait == 0) _room.RenderProbe();
        }

        private void Look(Camera camera)
        {
            _camera = camera;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.dithering = true;
            camera.allowHDR = true;
            var profile = Resources.Load<VolumeProfile>("Look");
            if (profile == null) return;
            var v = new GameObject("Look").AddComponent<Volume>();
            v.transform.SetParent(transform, false);
            v.isGlobal = true;
            v.priority = 10;
            v.sharedProfile = profile;
        }
    }
}
