#nullable enable
using System;
using System.Threading.Tasks;
using HockeyGM.Match.Contract;
using HockeyGM.Match.Design;
using UnityEngine;

namespace HockeyGM.Game
{
    /// <summary>A skater and a goalie standing far below the rink in the uniform being designed, filmed for the team editor.</summary>
    public sealed class KitStage
    {
        private static readonly Vector3 Place = new Vector3(0, -500, 0);

        public readonly RenderTexture Picture;
        /// <summary>Which way the player is turned, in degrees; 0 faces you.</summary>
        public float Turn = 25;
        public float Near = 1;
        /// <summary>How far above him the camera is, in degrees, to see the top of his head; 0 is about level.</summary>
        public float Tilt;
        /// <summary>Close up, look at his head (the mask) and not his chest.</summary>
        public bool Head;
        /// <summary>As close as it comes: a mask fills the picture.</summary>
        public float Closest => Head ? 9 : 4.5f;
        public bool Goalie;

        private readonly GameObject _root;
        private readonly Camera _camera;
        private readonly SkaterFigure[] _men = new SkaterFigure[2];
        private readonly (string Name, string Number)[] _who;
        private TeamKit? _kit, _old;
        private (TeamDesign Design, Uniform Uniform, string Team)? _next;
        private (TeamDesign Design, Uniform Uniform, string Team, Task<TeamKit.Woven> Cloth)? _making;
        private float _turn = 25, _tilt, _near = 1, _time;

        public KitStage(int width, int height, (string Name, string Number) skater, (string Name, string Number) goalie)
        {
            _who = new[] { skater, goalie };
            _root = new GameObject("Kit stage");
            _root.transform.position = Place;
            for (var k = 0; k < 2; k++)
            {
                _men[k] = new SkaterFigure(k == 0 ? "Skater" : "Goalie", k == 1, 1, 1.85f, 0.45f, _root.transform, null);
                _men[k].Label.gameObject.SetActive(false);
            }
            var floor = Shapes.Primitive(PrimitiveType.Cylinder, "Ice", _root.transform, Mats.Hard(new Color(0.42f, 0.48f, 0.57f), 0.82f));
            floor.transform.localPosition = new Vector3(0, -0.05f, 0);
            floor.transform.localScale = new Vector3(14, 0.05f, 14);
            Picture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4, name = "Kit stage" };
            _camera = new GameObject("Kit camera").AddComponent<Camera>();
            _camera.transform.SetParent(_root.transform, false);
            _camera.targetTexture = Picture;
            _camera.fieldOfView = 26;
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = 30;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.075f, 0.105f, 0.17f);
            Lens.Television(_camera);
            Step(0.001f);
        }

        /// <summary>Dress both in a uniform, as soon as it's painted; they wear the last one until then.</summary>
        public void Wear(TeamDesign d, Uniform u, string team)
        {
            // As it is now: it may be changed while it's painted.
            var copy = Designs.Copy(d);
            _next = (copy, u == d.Away ? copy.Away : u == d.Third ? copy.Third : copy.Home, team);
        }

        private void Tailor()
        {
            if (_old != null)
            {
                _kit!.Step();
                if (_kit.Waiting > 0) return;
                _old.Dispose();
                _old = null;
            }
            else if (_making is { } m)
            {
                if (!m.Cloth.IsCompleted) return;
                _making = null;
                if (m.Cloth.IsFaulted)
                {
                    Debug.LogException(m.Cloth.Exception);
                    return;
                }
                var first = _kit == null;
                var kit = new TeamKit(m.Design, m.Uniform, m.Team, m.Cloth.Result, live: true);
                for (var k = 0; k < 2; k++) kit.Dress(_men[k].Model, _who[k].Name, _who[k].Number, now: first, keep: true);
                (_old, _kit) = (_kit, kit);
            }
            else if (_next is { } n)
            {
                _next = null;
                _making = (n.Design, n.Uniform, n.Team, Work.Run(TeamKit.Weave(new Kit(Designs.Parts, n.Design, n.Uniform, n.Team))));
            }
        }

        public void Step(float dt)
        {
            Tailor();
            _turn = Mathf.LerpAngle(_turn, Turn, 1 - Mathf.Exp(-14 * dt));
            _tilt = Mathf.Lerp(_tilt, Tilt, 1 - Mathf.Exp(-14 * dt));
            _near = Mathf.Lerp(_near, Near, 1 - Mathf.Exp(-14 * dt));
            var facing = Quaternion.Euler(0, 180 + _turn, 0);
            for (var k = 0; k < 2; k++)
            {
                _men[k].Root.gameObject.SetActive(k == 1 == Goalie);
                if (k == 1 != Goalie) continue;
                _men[k].Draw(Place, (90 - facing.eulerAngles.y) * Math.PI / 180, new MotionInput { Blade = Place + facing * new Vector3(-0.1f, 0, 0.55f), Dt = dt });
                if (k == 0) _men[k].Motion.Stand(_time += dt); // upright, so the whole sweater shows
                _men[k].Marker.gameObject.SetActive(false);
            }
            var far = (Goalie ? 5.1f : 5.3f) / _near;
            var close = Mathf.InverseLerp(1, 2.2f, _near);
            var look = Place + new Vector3(0, Mathf.Lerp(Goalie ? 0.93f : 0.84f, 1.3f, close), 0);
            // All of his stick is in the picture too: it's out in front of him, so from the side he stands off the middle.
            if (!Goalie) look.x += (facing * Vector3.forward).x * 0.27f * (1 - close);
            if (Head)
            {
                var man = _men[Goalie ? 1 : 0].Model;
                look = Vector3.Lerp(look, man.Root.TransformPoint(man.At(Bone.Head)) + new Vector3(0, 0.09f, 0), Mathf.InverseLerp(1.5f, 3, _near));
            }
            var eye = look + Quaternion.Euler(5.7f + _tilt, 0, 0) * new Vector3(0, 0, -far);
            eye.y = Mathf.Max(eye.y, Place.y + 0.1f); // not from under the ice
            _camera.transform.position = eye;
            _camera.transform.LookAt(look);
        }

        public void Dispose()
        {
            _kit?.Dispose();
            _old?.Dispose();
            _camera.targetTexture = null;
            Drop(Picture);
            Drop(_root);
        }

        private static void Drop(UnityEngine.Object o)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
