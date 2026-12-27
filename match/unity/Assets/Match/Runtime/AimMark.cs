#nullable enable
using HockeyGM.Match.Maths;
using HockeyGM.Match.Rink;
using UnityEngine;
using UnityEngine.Rendering;

namespace HockeyGM.Game
{
    /// <summary>
    /// Where your shot is going: a ring and a dot in the mouth of the net while you aim one (<see cref="HockeyGM.Match.View.ShotPicker"/>).
    /// Only for the man you have, only while you play. It's drawn over the goalie and the pipes, so it's never lost behind them.
    /// </summary>
    public sealed class AimMark
    {
        /// <summary>The ring's radius and how thick its line is, metres.</summary>
        private const float Radius = 0.15f, Thick = 0.035f;
        /// <summary>How fast it slides to a new spot, so it doesn't jump when the open side changes over.</summary>
        private const float Slide = 25;
        private const int N = 32;
        /// <summary>Unity's own UI layer: the ice doesn't mirror it.</summary>
        private const int Unmirrored = 5;
        private static readonly Color Ink = new Color(1f, 0.82f, 0.1f, 1f), Edge = new Color(0.03f, 0.05f, 0.1f, 0.65f);

        private readonly Transform _root;

        public bool On { get; private set; }
        /// <summary>Where it's drawn now.</summary>
        public Vector3 At => _root.position;

        public AimMark(Transform parent)
        {
            _root = new GameObject("Aim mark").transform;
            _root.SetParent(parent, false);
            var ink = Mats.Of("Mark");
            if (ink == null) ink = Mats.Lines();
            // The dark edge goes under the bright line: yellow alone is lost on the ice and on white pads.
            Ring("Edge", Radius, Thick * 2, Edge, ink, 0);
            Ring("Ring", Radius, Thick, Ink, ink, 1);
            Ring("Dot edge", 0.02f, 0.08f, Edge, ink, 0);
            Ring("Dot", 0.012f, 0.045f, Ink, ink, 1);
            _root.gameObject.SetActive(false);
        }

        /// <summary>A circle round the spot. The whole mark turns to face the camera, so it's a ring from above as well.</summary>
        private void Ring(string name, float radius, float width, Color colour, Material? ink, int order)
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
            l.startWidth = l.endWidth = width;
            l.startColor = l.endColor = colour;
            l.sortingOrder = order;
            l.shadowCastingMode = ShadowCastingMode.Off;
            l.receiveShadows = false;
        }

        /// <param name="aim">The spot in the net's mouth, in the core's coordinates, or nothing when no shot is being aimed.</param>
        public void Show(Vec3? aim, float dt, Camera? camera = null)
        {
            if (!(aim is Vec3 spot))
            {
                if (On) _root.gameObject.SetActive(false);
                On = false;
                return;
            }
            // Just in front of the goal line.
            var at = Coords.ToUnity(new Vec3(spot.X - (spot.X > 0 ? 1 : -1) * 2 * NetGeometry.PostRadius, spot.Y, spot.Z));
            _root.position = On ? Vector3.Lerp(_root.position, at, 1 - Mathf.Exp(-Slide * dt)) : at;
            _root.rotation = camera != null ? camera.transform.rotation : Quaternion.Euler(0, 90, 0);
            if (!On) _root.gameObject.SetActive(true);
            On = true;
        }
    }
}
