#nullable enable
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// Where the puck is when the boards on the camera's side are in front of it: a bright ring round a dark dot, seen through them.
    /// It comes and goes with a short fade, and is never there while the puck itself can be seen.
    /// </summary>
    public sealed class PuckMark
    {
        /// <summary>The ring's radius, metres, and at least this much of the picture's height, so it can be found from high up.</summary>
        private const float Radius = 0.26f, OnScreen = 0.019f;
        private const float Fade = 9;
        private const int N = 28;
        private const int Unmirrored = 5;
        private static readonly Color Ink = new Color(1f, 0.42f, 0.05f, 1f), Edge = new Color(0.02f, 0.03f, 0.06f, 0.8f);

        private readonly Transform _root;
        private readonly (LineRenderer Line, Color Colour)[] _lines;
        private float _shown;

        /// <summary>How plainly it's there, 0 to 1.</summary>
        public float Shown => _shown;

        public PuckMark(Transform parent)
        {
            _root = new GameObject("Puck mark").transform;
            _root.SetParent(parent, false);
            var ink = Mats.Of("Mark");
            if (ink == null) ink = Mats.Lines();
            _lines = new[] { (Ring("Edge", 1, 0.42f, ink, 0), Edge), (Ring("Ring", 1, 0.2f, ink, 1), Ink), (Ring("Puck", 0.1f, 0.5f, ink, 1), Edge) };
            _root.gameObject.SetActive(false);
        }

        private LineRenderer Ring(string name, float radius, float width, Material? ink, int order)
        {
            var l = new GameObject(name).AddComponent<LineRenderer>();
            l.gameObject.layer = Unmirrored;
            l.transform.SetParent(_root, false);
            l.sharedMaterial = ink;
            l.useWorldSpace = false;
            l.alignment = LineAlignment.View;
            l.loop = true;
            l.positionCount = N;
            for (var k = 0; k < N; k++) l.SetPosition(k, new Vector3(Mathf.Cos(k * 2 * Mathf.PI / N), Mathf.Sin(k * 2 * Mathf.PI / N), 0) * radius);
            l.widthMultiplier = width;
            l.sortingOrder = order;
            l.shadowCastingMode = ShadowCastingMode.Off;
            l.receiveShadows = false;
            return l;
        }

        /// <summary>The boards are between this camera and the puck.</summary>
        public static bool Hidden(Vector3 puck, Vector3 eye)
        {
            var at = new Vec2(puck.x, puck.z);
            var way = new Vec2(eye.x, eye.z) - at;
            var far = way.Length;
            if (far < 0.01 || eye.y <= puck.y || puck.y > RinkGeometry.BoardHeight || !RinkGeometry.Contains(at)) return false;
            var rise = (eye.y - puck.y) / far;
            way /= far;
            // Out along the line of sight: is it over the top of the boards by the time it reaches them?
            var reach = System.Math.Min(far, (RinkGeometry.BoardHeight - puck.y) / rise);
            return !RinkGeometry.Contains(at + way * reach);
        }

        public void Show(Vector3 puck, float dt, Camera? camera)
        {
            var on = camera != null && Hidden(puck, camera.transform.position);
            // (A still picture has no time in it: it's there at once.)
            _shown = Mathf.MoveTowards(_shown, on ? 1 : 0, dt > 0 ? Fade * dt : 1);
            var there = _shown > 0 && camera != null;
            if (_root.gameObject.activeSelf != there) _root.gameObject.SetActive(there);
            if (!there) return;
            var size = Mathf.Max(Radius, OnScreen * 2 * Vector3.Distance(camera!.transform.position, puck) * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2));
            _root.SetPositionAndRotation(puck, camera.transform.rotation);
            _root.localScale = Vector3.one * size;
            foreach (var (l, colour) in _lines)
            {
                l.widthMultiplier = size * (l.sortingOrder == 0 ? 0.42f : l.name == "Ring" ? 0.2f : 0.5f);
                l.startColor = l.endColor = new Color(colour.r, colour.g, colour.b, colour.a * _shown);
            }
        }
    }
}
