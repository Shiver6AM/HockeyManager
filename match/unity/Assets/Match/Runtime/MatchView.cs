#nullable enable
using System;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Sim;
using HockeyGM.Match.View;
using UnityEngine;
using CoreMatch = HockeyGM.Match.Sim.Match;

namespace HockeyGM.Game
{
    /// <summary>
    /// Draws a match from <see cref="MatchFrame"/>s: skaters and goalies as capsules in team colours
    /// with a stick and a number above them, and the puck. It reads frames only, so live play and
    /// replays draw the same way, between two ticks.
    /// </summary>
    public sealed class MatchView : MonoBehaviour
    {
        private sealed class Figure
        {
            public Transform Root = null!;
            public Transform Body = null!;
            public Transform Shaft = null!;
            public Transform Blade = null!;
            public Transform Label = null!;
            public Transform Marker = null!;
            public Transform PassRing = null!;
            public float Height;
            public float Radius;
        }

        private Figure[] _figures = Array.Empty<Figure>();
        private Transform _puck = null!;

        public Transform Puck => _puck;
        public int Count => _figures.Length;
        public Transform Player(int i) => _figures[i].Root;

        public static MatchView Build(CoreMatch match, Transform? parent = null)
        {
            var go = new GameObject("Match view");
            if (parent != null) go.transform.SetParent(parent, false);
            var view = go.AddComponent<MatchView>();
            view.Bind(match);
            return view;
        }

        private void Bind(CoreMatch match)
        {
            var home = Shapes.Parse(match.Setup.Home.Colors.Count > 0 ? match.Setup.Home.Colors[0] : null, new Color(0.15f, 0.3f, 0.8f));
            var away = Shapes.Parse(match.Setup.Away.Colors.Count > 0 ? match.Setup.Away.Colors[0] : null, new Color(0.8f, 0.15f, 0.15f));
            // Two dark or two similar colours are hard to tell apart: the away side wears its second colour, or white.
            if (Distance(home, away) < 0.35f)
                away = Shapes.Parse(match.Setup.Away.Colors.Count > 1 ? match.Setup.Away.Colors[1] : null, Color.white);
            if (Distance(home, away) < 0.35f) away = Color.white;

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var stickMat = Mats.Solid(new Color(0.12f, 0.12f, 0.12f));
            var markerMat = Mats.Flat(new Color(1f, 0.85f, 0.1f));
            var passMat = Mats.Flat(new Color(0.2f, 0.9f, 1f));
            _figures = new Figure[match.Players.Count];
            for (var i = 0; i < match.Players.Count; i++)
            {
                var p = match.Players[i];
                var colour = p.Side == Side.Home ? home : away;
                if (p.IsGoalie) colour = Color.Lerp(colour, Color.black, 0.35f);
                var f = new Figure
                {
                    Height = (float)p.BodyHeight,
                    Radius = (float)(p.IsGoalie ? 0.5 : p.Radius),
                };
                f.Root = new GameObject(Label(p.Setup)).transform;
                f.Root.SetParent(transform, false);

                f.Body = Shapes.Primitive(PrimitiveType.Capsule, "Body", f.Root, Mats.Solid(colour)).transform;
                f.Body.localScale = new Vector3(2 * f.Radius, f.Height / 2, 2 * f.Radius);
                f.Body.localPosition = new Vector3(0, f.Height / 2, 0);

                f.Shaft = Shapes.Primitive(PrimitiveType.Cube, "Stick", transform, stickMat).transform;
                f.Blade = Shapes.Primitive(PrimitiveType.Cube, "Blade", transform, stickMat).transform;
                f.Blade.localScale = new Vector3(0.08f, 0.03f, 0.3f);

                var label = new GameObject("Number");
                label.transform.SetParent(f.Root, false);
                label.transform.localPosition = new Vector3(0, f.Height + 0.45f, 0);
                var text = label.AddComponent<TextMesh>();
                text.text = Label(p.Setup);
                text.font = font;
                text.fontSize = 48;
                text.characterSize = 0.05f;
                text.anchor = TextAnchor.MiddleCenter;
                text.color = Color.white;
                if (font != null) label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                f.Label = label.transform;

                f.Marker = Shapes.Primitive(PrimitiveType.Cylinder, "Controlled", f.Root, markerMat).transform;
                f.Marker.localScale = new Vector3(2 * f.Radius + 0.5f, 0.005f, 2 * f.Radius + 0.5f);
                f.Marker.localPosition = new Vector3(0, 0.01f, 0);
                f.Marker.gameObject.SetActive(false);

                f.PassRing = Shapes.Primitive(PrimitiveType.Cylinder, "Pass target", f.Root, passMat).transform;
                f.PassRing.localScale = new Vector3(2 * f.Radius + 0.3f, 0.004f, 2 * f.Radius + 0.3f);
                f.PassRing.localPosition = new Vector3(0, 0.012f, 0);
                f.PassRing.gameObject.SetActive(false);
                _figures[i] = f;
            }

            _puck = Shapes.Primitive(PrimitiveType.Cylinder, "Puck", transform, Mats.Solid(new Color(0.05f, 0.05f, 0.05f))).transform;
            _puck.localScale = new Vector3((float)(2 * PuckState.Radius), (float)(PuckState.Thickness / 2), (float)(2 * PuckState.Radius));
        }

        /// <summary>His number if he has one (HockeyManager doesn't assign them yet), else his last name.</summary>
        public static string Label(PlayerSetup p) => p.Number?.ToString() ?? (string.IsNullOrEmpty(p.LastName) ? p.Pos : p.LastName);

        private static float Distance(Color a, Color b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);

        /// <summary>Draw <paramref name="t"/> of the way from frame a to frame b (0..1).</summary>
        /// <param name="controlled">The skater you control (ringed in yellow), or -1.</param>
        /// <param name="passTarget">The teammate a pass would go to (ringed in cyan), or -1.</param>
        public void Apply(MatchFrame a, MatchFrame b, float t, int controlled = -1, Camera? camera = null, int passTarget = -1)
        {
            for (var i = 0; i < _figures.Length && i < b.Players.Length; i++)
            {
                var f = _figures[i];
                var pa = a.Players.Length > i ? a.Players[i] : b.Players[i];
                var pb = b.Players[i];
                var show = pb.OnIce;
                f.Root.gameObject.SetActive(show);
                f.Shaft.gameObject.SetActive(show);
                f.Blade.gameObject.SetActive(show);
                if (!show) continue;

                var pos = Coords.ToUnity(MatchFrame.Lerp(pa, pb, t));
                var facing = pa.OnIce ? MatchFrame.LerpAngle(pa.Facing, pb.Facing, t) : pb.Facing;
                f.Root.SetPositionAndRotation(pos, Coords.Facing(facing));
                // Down: the capsule lies on the ice.
                f.Body.localRotation = pb.Down ? Quaternion.Euler(80, 0, 0) : Quaternion.identity;
                f.Body.localPosition = pb.Down ? new Vector3(0, f.Radius, 0) : new Vector3(0, f.Height / 2, 0);
                f.Marker.gameObject.SetActive(i == controlled);
                f.PassRing.gameObject.SetActive(i == passTarget);

                // The stick runs from his hands down to the blade.
                var bladePos = Coords.ToUnity(MatchFrame.Lerp(
                    new PlayerFrame { Position = pa.Blade, OnIce = pa.OnIce },
                    new PlayerFrame { Position = pb.Blade, OnIce = pb.OnIce }, t), 0.015);
                var hands = pos + Vector3.up * (pb.Down ? 0.3f : f.Height * 0.55f) + Coords.Direction(facing) * 0.25f;
                var along = bladePos - hands;
                f.Shaft.position = (hands + bladePos) / 2;
                if (along.sqrMagnitude > 1e-6f) f.Shaft.rotation = Quaternion.LookRotation(along);
                f.Shaft.localScale = new Vector3(0.03f, 0.03f, along.magnitude);
                f.Blade.position = bladePos;
                f.Blade.rotation = Coords.Facing(facing) * Quaternion.Euler(0, 90, 0);

                if (camera != null) f.Label.rotation = Quaternion.LookRotation(f.Label.position - camera.transform.position);
            }
            _puck.position = Coords.ToUnity(MatchFrame.LerpPuck(a, b, t)) + Vector3.up * (float)(PuckState.Thickness / 2);
        }
    }
}
